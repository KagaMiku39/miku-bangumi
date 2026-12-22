#!/usr/bin/env node
'use strict';

/*
 * Standalone BitTorrent v1 piece verifier.
 *
 * Everything it may touch must stay below the current working directory.
 * Torrent paths are treated as hostile input: absolute paths, "..", drive
 * letters, alternate data streams, reserved device names, trailing dots/spaces,
 * backslashes, symlinks, junctions and multiply-linked files are rejected.
 * File contents are streamed in bounded chunks; no video is ever loaded whole.
 */

const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const { TextDecoder } = require('node:util');

const MAX_TORRENT_BYTES = 16 * 1024 * 1024;
const READ_CHUNK_BYTES = 1024 * 1024;
const MAX_BENCODE_DEPTH = 64;
const MAX_SAFE = Number.MAX_SAFE_INTEGER;
const utf8 = new TextDecoder('utf-8', { fatal: true });

const USAGE = `Usage:
  node verify-pieces.cjs <torrent> <download-dir> [--skip <file>]... [--json]

Arguments:
  <torrent>        Path to a .torrent file, relative to the current directory.
  <download-dir>   Download root, relative to the current directory.
  --skip <file>    Skip this torrent-relative file (for example: dir/episode.mkv).
                   Repeatable. Every piece overlapping a skipped file is
                   reported as unverified and is not hashed or read.
  --json           Print the full machine-readable report.

Security:
  - torrent and download-dir must be relative paths below the current directory
  - no ".." components and no absolute/drive/UNC paths
  - no symlinks or junctions in any path component
  - unsafe torrent paths (absolute, "..", backslash, colon/ADS, device names,
    trailing dot/space, duplicate/colliding paths) abort before any file read
  - only regular, non-hardlinked files are accepted
  - contents are hashed in chunks of at most ${READ_CHUNK_BYTES} bytes

Exit codes:
  0  every non-skipped piece verified (unverified pieces are due to --skip only)
  1  missing/size-mismatched/unreadable files or corrupt pieces
  2  usage error, unsafe path, unreadable/invalid torrent, or fatal I/O error
`;

class VerifyError extends Error {
  constructor(message, code = 'FATAL') {
    super(message);
    this.name = 'VerifyError';
    this.code = code;
  }
}

class DataReadError extends Error {
  constructor(reason, filePath, message) {
    super(message);
    this.name = 'DataReadError';
    this.reason = reason; // 'missing' | 'size_mismatch' | 'read_error'
    this.filePath = filePath;
  }
}

function fatal(message, code = 'FATAL') {
  throw new VerifyError(message, code);
}

function isDict(value) {
  return value !== null && typeof value === 'object' && !Array.isArray(value) && !Buffer.isBuffer(value);
}

function decodeUtf8(value, label) {
  if (!Buffer.isBuffer(value)) fatal(`${label} must be a byte string`, 'TORRENT_FORMAT');
  try {
    return utf8.decode(value);
  } catch {
    fatal(`${label} is not valid UTF-8`, 'TORRENT_FORMAT');
  }
}

/* ------------------------------------------------------------------ */
/* Strict bencode parser (buffers for byte strings, safe integers)    */
/* ------------------------------------------------------------------ */

function parseBencode(buf) {
  if (!Buffer.isBuffer(buf)) fatal('bencode input must be a Buffer', 'TORRENT_FORMAT');
  let pos = 0;

  function bad(message) {
    fatal(`invalid bencode at byte ${pos}: ${message}`, 'TORRENT_FORMAT');
  }

  function parseStringRaw() {
    const start = pos;
    while (pos < buf.length && buf[pos] !== 0x3a) {
      if (buf[pos] < 0x30 || buf[pos] > 0x39) bad('malformed byte-string length');
      pos += 1;
    }
    if (pos >= buf.length) bad('unterminated byte-string length');
    if (pos === start) bad('empty byte-string length');
    const digits = buf.toString('latin1', start, pos);
    if (digits.length > 1 && digits[0] === '0') bad('leading zero in byte-string length');
    const length = Number(digits);
    if (!Number.isSafeInteger(length)) bad('byte-string length is too large');
    pos += 1; // skip ':'
    if (length > buf.length - pos) bad('byte string exceeds input');
    const out = buf.subarray(pos, pos + length);
    pos += length;
    return out;
  }

  function parse(depth) {
    if (depth > MAX_BENCODE_DEPTH) bad('nesting is too deep');
    if (pos >= buf.length) bad('unexpected end of input');

    const token = buf[pos];
    if (token === 0x69) { // i
      pos += 1;
      const start = pos;
      const end = buf.indexOf(0x65, pos); // e
      if (end < 0) bad('unterminated integer');
      if (end === start) bad('empty integer');
      const text = buf.toString('latin1', start, end);
      if (!/^(0|-?[1-9][0-9]*)$/.test(text)) bad('malformed integer');
      const value = Number(text);
      if (!Number.isSafeInteger(value)) bad('integer outside safe range');
      pos = end + 1;
      return value;
    }

    if (token === 0x6c) { // l
      pos += 1;
      const list = [];
      while (true) {
        if (pos >= buf.length) bad('unterminated list');
        if (buf[pos] === 0x65) {
          pos += 1;
          return list;
        }
        list.push(parse(depth + 1));
      }
    }

    if (token === 0x64) { // d
      pos += 1;
      const dict = Object.create(null);
      const seen = new Set();
      while (true) {
        if (pos >= buf.length) bad('unterminated dictionary');
        if (buf[pos] === 0x65) {
          pos += 1;
          return dict;
        }
        if (buf[pos] < 0x30 || buf[pos] > 0x39) bad('dictionary key must be a byte string');
        const key = parseStringRaw().toString('latin1');
        if (seen.has(key)) bad('duplicate dictionary key');
        seen.add(key);
        dict[key] = parse(depth + 1);
      }
    }

    if (token >= 0x30 && token <= 0x39) return parseStringRaw();
    bad('unexpected token');
  }

  const value = parse(0);
  if (pos !== buf.length) bad('trailing bytes after top-level value');
  return value;
}

/* ------------------------------------------------------------------ */
/* Torrent metadata                                                    */
/* ------------------------------------------------------------------ */

function validateComponent(component, label) {
  if (typeof component !== 'string' || component.length === 0) {
    fatal(`${label} must be a non-empty string`, 'TORRENT_PATH');
  }
  if (component === '.' || component === '..') {
    fatal(`${label} contains a forbidden path component: ${JSON.stringify(component)}`, 'TORRENT_PATH');
  }
  if (/[\/\\:\0]/.test(component)) {
    fatal(`${label} contains a forbidden path character: ${JSON.stringify(component)}`, 'TORRENT_PATH');
  }
  if (/[\u0000-\u001f\u007f]/.test(component)) {
    fatal(`${label} contains a control character`, 'TORRENT_PATH');
  }
  if (/[. ]$/.test(component)) {
    fatal(`${label} has a trailing dot or space: ${JSON.stringify(component)}`, 'TORRENT_PATH');
  }
  if (/^(con|prn|aux|nul|conin\$|conout\$|clock\$|com[1-9¹²³]|lpt[1-9¹²³])(\..*)?$/i.test(component)) {
    fatal(`${label} uses a reserved device name: ${JSON.stringify(component)}`, 'TORRENT_PATH');
  }
  if (component.length > 255) {
    fatal(`${label} exceeds 255 characters`, 'TORRENT_PATH');
  }
  return component;
}

function parseTorrent(buf) {
  const root = parseBencode(buf);
  if (!isDict(root)) fatal('torrent root must be a dictionary', 'TORRENT_FORMAT');
  const info = root.info;
  if (!isDict(info)) fatal('torrent is missing the info dictionary', 'TORRENT_FORMAT');

  if (!Object.prototype.hasOwnProperty.call(info, 'pieces')) {
    fatal('v1 info.pieces is missing (v2-only torrents are not supported)', 'TORRENT_FORMAT');
  }
  const pieceHashes = info.pieces;
  if (!Buffer.isBuffer(pieceHashes) || pieceHashes.length === 0 || pieceHashes.length % 20 !== 0) {
    fatal('info.pieces must be a non-empty byte string whose length is a multiple of 20', 'TORRENT_FORMAT');
  }

  const pieceLength = info['piece length'];
  if (!Number.isSafeInteger(pieceLength) || pieceLength <= 0) {
    fatal('info.piece length must be a positive safe integer', 'TORRENT_FORMAT');
  }

  if (!Object.prototype.hasOwnProperty.call(info, 'name')) {
    fatal('info.name is missing', 'TORRENT_FORMAT');
  }
  const rootName = validateComponent(decodeUtf8(info.name, 'info.name'), 'info.name');

  const hasLength = Object.prototype.hasOwnProperty.call(info, 'length');
  const hasFiles = Object.prototype.hasOwnProperty.call(info, 'files');
  if (hasLength === hasFiles) {
    fatal('v1 info must contain exactly one of length or files', 'TORRENT_FORMAT');
  }

  const files = [];

  if (hasLength) {
    const length = info.length;
    if (!Number.isSafeInteger(length) || length < 0) {
      fatal('info.length must be a non-negative safe integer', 'TORRENT_FORMAT');
    }
    files.push({ path: rootName, length, components: [rootName] });
  } else {
    if (!Array.isArray(info.files) || info.files.length === 0) {
      fatal('info.files must be a non-empty list', 'TORRENT_FORMAT');
    }
    for (let index = 0; index < info.files.length; index += 1) {
      const entry = info.files[index];
      const label = `info.files[${index}]`;
      if (!isDict(entry)) fatal(`${label} must be a dictionary`, 'TORRENT_FORMAT');
      const length = entry.length;
      if (!Number.isSafeInteger(length) || length < 0) {
        fatal(`${label}.length must be a non-negative safe integer`, 'TORRENT_FORMAT');
      }
      if (!Array.isArray(entry.path) || entry.path.length === 0) {
        fatal(`${label}.path must be a non-empty list`, 'TORRENT_FORMAT');
      }
      const components = [rootName];
      for (let part = 0; part < entry.path.length; part += 1) {
        const component = validateComponent(
          decodeUtf8(entry.path[part], `${label}.path[${part}]`),
          `${label}.path[${part}]`,
        );
        components.push(component);
      }
      files.push({ path: components.join('/'), length, components });
    }
  }

  // Reject duplicate names and file/directory prefix collisions.
  const seen = new Map();
  for (const file of files) {
    const folded = file.path.toLowerCase();
    if (seen.has(folded)) {
      fatal(`duplicate path in torrent: ${file.path} and ${seen.get(folded)}`, 'TORRENT_PATH');
    }
    seen.set(folded, file.path);
  }
  for (const file of files) {
    const parts = file.path.split('/');
    for (let i = 1; i < parts.length; i += 1) {
      const prefix = parts.slice(0, i).join('/').toLowerCase();
      if (seen.has(prefix)) {
        fatal(`path collision in torrent: ${seen.get(prefix)} conflicts with ${file.path}`, 'TORRENT_PATH');
      }
    }
  }

  let totalBytes = 0;
  for (const file of files) {
    if (totalBytes > MAX_SAFE - file.length) fatal('total torrent size exceeds safe range', 'TORRENT_FORMAT');
    totalBytes += file.length;
  }
  if (totalBytes <= 0) fatal('torrent has no content', 'TORRENT_FORMAT');

  const expectedPieces = Math.floor((totalBytes - 1) / pieceLength) + 1;
  const pieceCount = pieceHashes.length / 20;
  if (pieceCount !== expectedPieces) {
    fatal(
      `info.pieces count ${pieceCount} does not match expected ${expectedPieces} for ${totalBytes} bytes`,
      'TORRENT_FORMAT',
    );
  }

  return { rootName, pieceLength, pieceHashes, pieceCount, totalBytes, files };
}

/* ------------------------------------------------------------------ */
/* Path confinement                                                    */
/* ------------------------------------------------------------------ */

function pathKey(value) {
  const resolved = path.resolve(value);
  return process.platform === 'win32' ? resolved.toLowerCase() : resolved;
}

function isInside(root, target) {
  const rel = path.relative(root, target);
  if (rel === '') return true;
  if (path.isAbsolute(rel)) return false;
  return rel !== '..' && !rel.startsWith(`..${path.sep}`);
}

function assertNoLinkAndInside(candidate, expected, rootReal, label) {
  let real;
  try {
    real = fs.realpathSync.native(candidate);
  } catch (error) {
    fatal(`cannot resolve ${label}: ${error.code || error.message}`, 'PATH_SECURITY');
  }
  if (pathKey(real) !== pathKey(expected)) {
    fatal(`unsafe ${label}: symlink or junction is not allowed`, 'PATH_SECURITY');
  }
  if (!isInside(rootReal, real)) {
    fatal(`unsafe ${label}: resolved path escapes the current directory`, 'PATH_SECURITY');
  }
  return real;
}

function resolveCliPath(rootReal, input, label, expect) {
  if (typeof input !== 'string' || input.length === 0) fatal(`${label} must be a non-empty path`, 'USAGE');
  if (input.includes('\0')) fatal(`${label} contains a NUL byte`, 'PATH_SECURITY');

  const normalized = input.replace(/\\/g, '/');
  if (
    path.isAbsolute(input)
    || path.posix.isAbsolute(normalized)
    || path.win32.isAbsolute(input)
    || /^[A-Za-z]:/.test(input)
  ) {
    fatal(`${label} must be a relative path (absolute paths are not allowed)`, 'PATH_SECURITY');
  }

  const rawParts = normalized.split('/');
  if (rawParts.some((part) => part === '..')) {
    fatal(`${label} must not contain '..'`, 'PATH_SECURITY');
  }

  const parts = rawParts.filter((part) => part !== '' && part !== '.');
  for (const part of parts) validateComponent(part, `${label} path component`);

  if (parts.length === 0) {
    if (expect !== 'dir') fatal(`${label} must name a file below the current directory`, 'PATH_SECURITY');
    let stat;
    try {
      stat = fs.lstatSync(rootReal);
    } catch (error) {
      fatal(`cannot access ${label}: ${error.code || error.message}`, 'PATH_SECURITY');
    }
    if (!stat.isDirectory()) fatal(`${label} is not a directory`, 'PATH_SECURITY');
    return { abs: rootReal, stat };
  }

  const candidate = path.resolve(rootReal, ...parts);
  if (!isInside(rootReal, candidate)) {
    fatal(`${label} escapes the current directory`, 'PATH_SECURITY');
  }

  let current = rootReal;
  let stat = null;
  for (let i = 0; i < parts.length; i += 1) {
    current = path.join(current, parts[i]);
    try {
      stat = fs.lstatSync(current);
    } catch (error) {
      fatal(`cannot access ${label} (${path.relative(rootReal, current)}): ${error.code || error.message}`, 'PATH_SECURITY');
    }
    if (stat.isSymbolicLink()) {
      fatal(`unsafe ${label}: symlink is not allowed (${path.relative(rootReal, current)})`, 'PATH_SECURITY');
    }
    assertNoLinkAndInside(current, current, rootReal, `${label} (${path.relative(rootReal, current)})`);
    if (i < parts.length - 1 && !stat.isDirectory()) {
      fatal(`${label}: parent is not a directory (${path.relative(rootReal, current)})`, 'PATH_SECURITY');
    }
  }

  if (expect === 'dir' && !stat.isDirectory()) fatal(`${label} is not a directory`, 'PATH_SECURITY');
  if (expect === 'file' && !stat.isFile()) fatal(`${label} is not a regular file`, 'PATH_SECURITY');

  return { abs: current, stat };
}

/*
 * Walk every torrent target from the validated download root. Existing
 * components must not be links/junctions; final files must be regular and
 * have a single link. Missing final paths are allowed here and reported later.
 */
function resolveTargets(rootReal, downloadRoot, torrentFiles) {
  const targets = [];
  for (const file of torrentFiles) {
    let current = downloadRoot;
    let stat = null;
    let missing = false;

    for (let i = 0; i < file.components.length; i += 1) {
      const component = file.components[i];
      const next = path.join(current, component);
      if (!isInside(downloadRoot, next) || !isInside(rootReal, next)) {
        fatal(`unsafe target path: ${file.path}`, 'PATH_SECURITY');
      }

      let nextStat;
      try {
        nextStat = fs.lstatSync(next, { bigint: true });
      } catch (error) {
        if (error.code === 'ENOENT' || error.code === 'ENOTDIR') {
          missing = true;
          current = path.join(downloadRoot, ...file.components);
          stat = null;
          break;
        }
        fatal(`cannot access target ${file.path}: ${error.code || error.message}`, 'PATH_SECURITY');
      }

      if (nextStat.isSymbolicLink()) {
        fatal(`unsafe target ${file.path}: symlink is not allowed`, 'PATH_SECURITY');
      }
      assertNoLinkAndInside(next, next, rootReal, `target ${file.path}`);

      if (i < file.components.length - 1) {
        if (!nextStat.isDirectory()) {
          fatal(`invalid target ${file.path}: path component is not a directory`, 'PATH_SECURITY');
        }
      } else {
        if (!nextStat.isFile()) {
          fatal(`unsafe target ${file.path}: not a regular file`, 'PATH_SECURITY');
        }
        if (nextStat.nlink > 1n) {
          fatal(`unsafe target ${file.path}: file has multiple hard links`, 'PATH_SECURITY');
        }
        stat = nextStat;
      }

      current = next;
    }

    if (missing) {
      // Recompute the lexical absolute path for the missing target.
      current = path.join(downloadRoot, ...file.components);
      stat = null;
    }
    if (!isInside(downloadRoot, current) || !isInside(rootReal, current)) {
      fatal(`unsafe target path: ${file.path}`, 'PATH_SECURITY');
    }
    targets.push({ abs: current, stat });
  }
  return targets;
}

/* ------------------------------------------------------------------ */
/* Streaming file reads                                                */
/* ------------------------------------------------------------------ */

function readSegmentIntoHash(record, fileOffset, length, hash, buffer) {
  let fd;
  try {
    const flags = fs.constants.O_RDONLY | (fs.constants.O_NOFOLLOW || 0);
    try {
      fd = fs.openSync(record.absPath, flags);
    } catch (error) {
      if (error.code === 'ENOENT') {
        throw new DataReadError('missing', record.path, `file disappeared: ${record.path}`);
      }
      throw new DataReadError('read_error', record.path, `cannot open ${record.path}: ${error.code || error.message}`);
    }

    const stat = fs.fstatSync(fd, { bigint: true });
    if (!stat.isFile()) {
      throw new DataReadError('read_error', record.path, `not a regular file: ${record.path}`);
    }
    if (record.dev !== null && (stat.dev !== record.dev || stat.ino !== record.ino)) {
      throw new DataReadError('read_error', record.path, `file identity changed: ${record.path}`);
    }
    if (stat.size !== BigInt(record.length)) {
      throw new DataReadError('size_mismatch', record.path, `file size changed: ${record.path}`);
    }

    let remaining = length;
    let position = fileOffset;
    while (remaining > 0) {
      const toRead = Math.min(remaining, buffer.length);
      const bytesRead = fs.readSync(fd, buffer, 0, toRead, position);
      if (bytesRead <= 0) {
        throw new DataReadError('read_error', record.path, `unexpected end of file: ${record.path}`);
      }
      hash.update(buffer.subarray(0, bytesRead));
      position += bytesRead;
      remaining -= bytesRead;
    }
  } catch (error) {
    if (error instanceof DataReadError) throw error;
    throw new DataReadError('read_error', record.path, `cannot read ${record.path}: ${error.code || error.message}`);
  } finally {
    if (fd !== undefined) {
      try {
        fs.closeSync(fd);
      } catch {
        // Ignore close errors; the read result or earlier error is authoritative.
      }
    }
  }
}

/* ------------------------------------------------------------------ */
/* Verification                                                        */
/* ------------------------------------------------------------------ */

function normalizeSkips(rawSkips, files) {
  const known = new Set(files.map((file) => file.path));
  const skips = new Set();
  for (const skip of rawSkips) {
    if (typeof skip !== 'string' || skip.length === 0) fatal('--skip needs a file name', 'USAGE');
    if (!known.has(skip)) {
      fatal(`--skip does not match a file in the torrent: ${JSON.stringify(skip)}`, 'USAGE');
    }
    skips.add(skip);
  }
  return skips;
}

function readTorrentFile(record) {
  if (record.stat.size > BigInt(MAX_TORRENT_BYTES)) {
    fatal(`torrent file is larger than ${MAX_TORRENT_BYTES} bytes`, 'TORRENT_FORMAT');
  }
  let fd;
  try {
    const flags = fs.constants.O_RDONLY | (fs.constants.O_NOFOLLOW || 0);
    fd = fs.openSync(record.abs, flags);
    const stat = fs.fstatSync(fd, { bigint: true });
    if (!stat.isFile()) fatal('torrent is not a regular file', 'TORRENT_FORMAT');
    if (stat.size > BigInt(MAX_TORRENT_BYTES)) {
      fatal(`torrent file is larger than ${MAX_TORRENT_BYTES} bytes`, 'TORRENT_FORMAT');
    }
    const buf = Buffer.alloc(Number(stat.size));
    let offset = 0;
    while (offset < buf.length) {
      const bytesRead = fs.readSync(fd, buf, offset, buf.length - offset, offset);
      if (bytesRead <= 0) fatal('unexpected end while reading torrent', 'TORRENT_FORMAT');
      offset += bytesRead;
    }
    return buf;
  } catch (error) {
    if (error instanceof VerifyError) throw error;
    fatal(`cannot read torrent: ${error.code || error.message}`, 'TORRENT_FORMAT');
  } finally {
    if (fd !== undefined) {
      try {
        fs.closeSync(fd);
      } catch {
        // Ignore close errors.
      }
    }
  }
}

function pieceReasonForFileStatus(status) {
  if (status === 'skipped') return 'skipped';
  if (status === 'missing') return 'missing_file';
  if (status === 'size_mismatch') return 'size_mismatch';
  if (status === 'read_error') return 'read_error';
  return null;
}

function verifyTorrent(options) {
  const cwd = path.resolve(options.cwd || process.cwd());
  let rootReal;
  try {
    rootReal = fs.realpathSync.native(cwd);
  } catch (error) {
    fatal(`cannot resolve current directory: ${error.code || error.message}`, 'PATH_SECURITY');
  }

  const torrentRecord = resolveCliPath(rootReal, options.torrent, 'torrent', 'file');
  const downloadRecord = resolveCliPath(rootReal, options.downloadDir, 'download directory', 'dir');
  const torrentBytes = readTorrentFile(torrentRecord);
  const torrent = parseTorrent(torrentBytes);
  const skipSet = normalizeSkips(options.skips || [], torrent.files);
  const targets = resolveTargets(rootReal, downloadRecord.abs, torrent.files);

  // Preflight every target before reading any content.
  const fileRecords = torrent.files.map((file, index) => {
    const target = targets[index];
    const skipped = skipSet.has(file.path);
    let status;
    let actualLength = null;
    const present = target.stat !== null;

    if (present) {
      actualLength = Number(target.stat.size);
      if (skipped) {
        status = 'skipped';
      } else if (target.stat.size !== BigInt(file.length)) {
        status = 'size_mismatch';
      } else {
        status = 'ok';
      }
    } else {
      status = skipped ? 'skipped' : 'missing';
    }

    return {
      path: file.path,
      length: file.length,
      actualLength,
      present,
      status,
      absPath: target.abs,
      dev: target.stat ? target.stat.dev : null,
      ino: target.stat ? target.stat.ino : null,
      start: 0,
      end: 0,
    };
  });

  let offset = 0;
  for (const record of fileRecords) {
    record.start = offset;
    offset += record.length;
    record.end = offset;
  }

  // Overlap lookup over files sorted by their byte ranges.
  function overlappingFiles(pieceStart, pieceEnd) {
    let lo = 0;
    let hi = fileRecords.length;
    while (lo < hi) {
      const mid = (lo + hi) >> 1;
      if (fileRecords[mid].end > pieceStart) hi = mid;
      else lo = mid + 1;
    }
    const overlaps = [];
    for (let i = lo; i < fileRecords.length && fileRecords[i].start < pieceEnd; i += 1) {
      const record = fileRecords[i];
      if (record.start === record.end) continue; // zero-length file covers no bytes
      if (record.end <= pieceStart || record.start >= pieceEnd) continue;
      const segStart = Math.max(pieceStart, record.start);
      const segEnd = Math.min(pieceEnd, record.end);
      overlaps.push({ record, segStart, segEnd });
    }
    return overlaps;
  }

  const fileByPath = new Map(fileRecords.map((record) => [record.path, record]));
  const pieces = [];

  for (let index = 0; index < torrent.pieceCount; index += 1) {
    const start = index * torrent.pieceLength;
    const end = Math.min(torrent.totalBytes, start + torrent.pieceLength);
    const overlaps = overlappingFiles(start, end);
    const reasons = new Set();

    for (const { record } of overlaps) {
      const reason = pieceReasonForFileStatus(record.status);
      if (reason) reasons.add(reason);
    }

    const expected = torrent.pieceHashes.subarray(index * 20, index * 20 + 20).toString('hex');
    pieces.push({
      index,
      offset: start,
      length: end - start,
      expected,
      actual: null,
      status: reasons.size > 0 ? 'unverified' : 'pending',
      reasons: [...reasons].sort(),
      segments: overlaps.map(({ record, segStart, segEnd }) => ({
        path: record.path,
        fileOffset: segStart - record.start,
        length: segEnd - segStart,
      })),
    });
  }

  const chunkSize = Math.min(READ_CHUNK_BYTES, Math.max(1, Math.min(torrent.pieceLength, READ_CHUNK_BYTES)));
  const readBuffer = Buffer.allocUnsafe(chunkSize);

  for (const piece of pieces) {
    if (piece.status !== 'pending') continue;

    // A file may have changed since preflight; re-check current statuses.
    if (piece.segments.length === 0) {
      piece.status = 'unverified';
      piece.reasons = ['read_error'];
      continue;
    }

    const lateReasons = new Set();
    for (const segment of piece.segments) {
      const record = fileByPath.get(segment.path);
      const reason = record ? pieceReasonForFileStatus(record.status) : 'read_error';
      if (reason) lateReasons.add(reason);
    }
    if (lateReasons.size > 0) {
      piece.status = 'unverified';
      piece.reasons = [...lateReasons].sort();
      continue;
    }

    const hash = crypto.createHash('sha1');
    try {
      for (const segment of piece.segments) {
        const record = fileByPath.get(segment.path);
        readSegmentIntoHash(record, segment.fileOffset, segment.length, hash, readBuffer);
      }
    } catch (error) {
      const reason = error instanceof DataReadError ? error.reason : 'read_error';
      piece.status = 'unverified';
      piece.reasons = [reason === 'missing' ? 'missing_file' : reason];
      if (error instanceof DataReadError) {
        const record = fileByPath.get(error.filePath);
        if (record) record.status = reason;
      }
      continue;
    }

    const actual = hash.digest('hex');
    piece.actual = actual;
    piece.status = actual === piece.expected ? 'verified' : 'corrupt';
  }

  const summary = {
    verified: 0,
    corrupt: 0,
    unverified: 0,
    skippedFiles: [],
    missingFiles: [],
    sizeMismatchFiles: [],
    readErrorFiles: [],
  };

  for (const piece of pieces) {
    if (piece.status === 'verified') summary.verified += 1;
    else if (piece.status === 'corrupt') summary.corrupt += 1;
    else if (piece.status === 'unverified') summary.unverified += 1;
  }
  for (const record of fileRecords) {
    if (record.status === 'skipped') summary.skippedFiles.push(record.path);
    else if (record.status === 'missing') summary.missingFiles.push(record.path);
    else if (record.status === 'size_mismatch') summary.sizeMismatchFiles.push(record.path);
    else if (record.status === 'read_error') summary.readErrorFiles.push(record.path);
  }

  const badUnverified = pieces.some(
    (piece) => piece.status === 'unverified' && piece.reasons.some((reason) => reason !== 'skipped'),
  );
  const badFile = fileRecords.some(
    (record) => record.status === 'missing' || record.status === 'size_mismatch' || record.status === 'read_error',
  );
  const ok = summary.corrupt === 0 && !badUnverified && !badFile;

  return {
    ok,
    torrent: path.relative(rootReal, torrentRecord.abs).split(path.sep).join('/'),
    downloadDir: path.relative(rootReal, downloadRecord.abs).split(path.sep).join('/') || '.',
    pieceLength: torrent.pieceLength,
    totalBytes: torrent.totalBytes,
    pieceCount: torrent.pieceCount,
    skip: [...skipSet],
    files: fileRecords.map((record) => ({
      path: record.path,
      length: record.length,
      actualLength: record.actualLength,
      present: record.present,
      status: record.status,
      offset: record.start,
    })),
    pieces: pieces.map((piece) => ({
      index: piece.index,
      offset: piece.offset,
      length: piece.length,
      expected: piece.expected,
      actual: piece.actual,
      status: piece.status,
      reasons: piece.reasons,
      segments: piece.segments,
    })),
    summary,
  };
}

/* ------------------------------------------------------------------ */
/* CLI                                                                 */
/* ------------------------------------------------------------------ */

function parseArgs(argv) {
  let json = false;
  let help = false;
  const skips = [];
  const positional = [];
  let optionsDone = false;

  for (let i = 0; i < argv.length; i += 1) {
    const arg = argv[i];
    if (!optionsDone && arg === '--') {
      optionsDone = true;
      continue;
    }
    if (!optionsDone && arg === '--json') {
      json = true;
      continue;
    }
    if (!optionsDone && (arg === '--help' || arg === '-h')) {
      help = true;
      continue;
    }
    if (!optionsDone && arg === '--skip') {
      if (i + 1 >= argv.length) fatal('--skip requires a value', 'USAGE');
      skips.push(argv[i + 1]);
      i += 1;
      continue;
    }
    if (!optionsDone && arg.startsWith('--skip=')) {
      skips.push(arg.slice('--skip='.length));
      continue;
    }
    if (!optionsDone && arg.startsWith('-') && arg !== '-') {
      fatal(`unknown option: ${arg}`, 'USAGE');
    }
    positional.push(arg);
  }

  if (help) return { help, json, skips, positional };
  if (positional.length !== 2) {
    fatal('expected exactly two positional arguments: <torrent> <download-dir>', 'USAGE');
  }
  return {
    help: false,
    json,
    skips,
    positional,
    torrent: positional[0],
    downloadDir: positional[1],
  };
}

function formatReport(report) {
  const lines = [];
  lines.push(
    `${report.ok ? 'OK' : 'FAILED'}  verified=${report.summary.verified} `
    + `corrupt=${report.summary.corrupt} unverified=${report.summary.unverified} `
    + `pieces=${report.pieceCount} pieceLength=${report.pieceLength} bytes=${report.totalBytes}`,
  );
  lines.push(`torrent: ${report.torrent}`);
  lines.push(`download-dir: ${report.downloadDir}`);
  if (report.skip.length > 0) lines.push(`skipped: ${report.skip.join(', ')}`);
  for (const file of report.files) {
    const actual = file.present ? `actual=${file.actualLength}` : 'actual=missing';
    lines.push(`  file [${file.status}] ${file.path} expected=${file.length} ${actual}`);
  }
  for (const piece of report.pieces) {
    if (piece.status === 'verified') continue;
    const why = piece.reasons.length > 0 ? ` (${piece.reasons.join(',')})` : '';
    lines.push(`  piece #${piece.index} [${piece.status}] offset=${piece.offset} length=${piece.length}${why}`);
  }
  return `${lines.join('\n')}\n`;
}

function runCli(argv, io = {}) {
  const cwd = io.cwd ? path.resolve(io.cwd) : process.cwd();
  const stdout = io.stdout || ((text) => process.stdout.write(text));
  const stderr = io.stderr || ((text) => process.stderr.write(text));
  const wantJson = argv.includes('--json');

  try {
    const args = parseArgs(argv);
    if (args.help) {
      stdout(USAGE);
      return 0;
    }
    const report = verifyTorrent({
      torrent: args.torrent,
      downloadDir: args.downloadDir,
      skips: args.skips,
      cwd,
    });
    stdout(wantJson ? `${JSON.stringify(report, null, 2)}\n` : formatReport(report));
    return report.ok ? 0 : 1;
  } catch (error) {
    const message = error instanceof Error ? error.message : String(error);
    if (wantJson) {
      stdout(`${JSON.stringify({ ok: false, error: message }, null, 2)}\n`);
    } else {
      stderr(`ERROR: ${message}\n${error && error.code === 'USAGE' ? `\n${USAGE}` : ''}`);
    }
    return 2;
  }
}

function main(argv = process.argv.slice(2)) {
  return runCli(argv);
}

if (require.main === module) {
  process.exitCode = main(process.argv.slice(2));
}

module.exports = {
  runCli,
  main,
  verifyTorrent,
  parseBencode,
  parseTorrent,
};
