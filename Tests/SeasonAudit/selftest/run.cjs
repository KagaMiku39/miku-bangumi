#!/usr/bin/env node
'use strict';

/*
 * Self-test for verify-pieces.cjs.
 * It only creates and reads synthetic fixtures under selftest/work--.
 * It never opens the real .torrent, any real media, the network, or a torrent client.
 */

const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const { runCli } = require('../verify-pieces.cjs');

const selftestDir = path.resolve(__dirname);
const workspace = path.resolve(selftestDir, '..');
const workDir = fs.mkdtempSync(path.join(selftestDir, 'work-'));
process.on('exit', () => fs.rmSync(workDir, { recursive: true, force: true }));

const logLines = [];

function log(text) {
  logLines.push(text);
  console.log(text);
}

function relPath(absPath) {
  return path.relative(workspace, absPath).split(path.sep).join('/');
}

function bytes(length, seed) {
  const buf = Buffer.alloc(length);
  for (let i = 0; i < length; i += 1) {
    buf[i] = (seed * 37 + i * 17 + 11) & 0xff;
  }
  return buf;
}

function sha1(buf) {
  return crypto.createHash('sha1').update(buf).digest();
}

function bencode(value) {
  if (Buffer.isBuffer(value)) {
    return Buffer.concat([Buffer.from(`${value.length}:`, 'ascii'), value]);
  }
  if (typeof value === 'string') return bencode(Buffer.from(value, 'utf8'));
  if (typeof value === 'number') {
    if (!Number.isSafeInteger(value)) throw new Error('bencode test helper only supports safe integers');
    return Buffer.from(`i${value}e`, 'ascii');
  }
  if (Array.isArray(value)) {
    return Buffer.concat([Buffer.from('l', 'ascii'), ...value.map(bencode), Buffer.from('e', 'ascii')]);
  }
  if (value && typeof value === 'object') {
    const keys = Object.keys(value)
      .map((key) => ({ key, raw: Buffer.from(key, 'utf8') }))
      .sort((a, b) => Buffer.compare(a.raw, b.raw));
    const parts = [Buffer.from('d', 'ascii')];
    for (const { key } of keys) {
      parts.push(bencode(key), bencode(value[key]));
    }
    parts.push(Buffer.from('e', 'ascii'));
    return Buffer.concat(parts);
  }
  throw new Error(`unsupported bencode test value: ${typeof value}`);
}

function buildTorrent({ name, pieceLength, data, files = null }) {
  const pieces = [];
  for (let offset = 0; offset < data.length; offset += pieceLength) {
    pieces.push(sha1(data.subarray(offset, Math.min(data.length, offset + pieceLength))));
  }
  const info = {
    name,
    'piece length': pieceLength,
    pieces: Buffer.concat(pieces),
  };
  if (files === null) {
    info.length = data.length;
  } else {
    info.files = files.map((file) => ({ length: file.data.length, path: file.path }));
  }
  return bencode({
    announce: 'http://unused.invalid/announce',
    info,
  });
}

function writeTorrent(fileName, data) {
  const abs = path.join(workDir, 'torrents', fileName);
  fs.mkdirSync(path.dirname(abs), { recursive: true });
  fs.writeFileSync(abs, data);
  return abs;
}

function writeFile(root, components, data) {
  const abs = path.join(root, ...components);
  fs.mkdirSync(path.dirname(abs), { recursive: true });
  fs.writeFileSync(abs, data);
  return abs;
}

function runVerify(args) {
  let stdout = '';
  let stderr = '';
  const code = runCli(['--json', ...args], {
    cwd: workspace,
    stdout: (text) => { stdout += text; },
    stderr: (text) => { stderr += text; },
  });
  let json;
  try {
    json = JSON.parse(stdout);
  } catch {
    throw new Error(`verify did not emit JSON (exit ${code}): stdout=${JSON.stringify(stdout)} stderr=${JSON.stringify(stderr)}`);
  }
  return { code, json, stdout, stderr };
}

function assert(condition, message) {
  if (!condition) throw new Error(message);
}

function equal(actual, expected, label) {
  const a = JSON.stringify(actual);
  const e = JSON.stringify(expected);
  if (a !== e) throw new Error(`${label}: expected ${e}, got ${a}`);
}

function match(actual, regex, label) {
  if (typeof actual !== 'string' || !regex.test(actual)) {
    throw new Error(`${label}: expected ${regex}, got ${JSON.stringify(actual)}`);
  }
}

const tests = [];
let allPassed = true;

function test(name, fn) {
  try {
    const info = fn() || {};
    const entry = { name, passed: true };
    if (info.exitCode !== undefined) entry.exitCode = info.exitCode;
    if (info.summary !== undefined) entry.summary = info.summary;
    if (info.error !== undefined) entry.error = info.error;
    if (info.detail !== undefined) entry.detail = info.detail;
    tests.push(entry);
    log(`PASS ${name}${info.detail ? ` — ${info.detail}` : ''}`);
  } catch (error) {
    allPassed = false;
    tests.push({ name, passed: false, error: error.message });
    log(`FAIL ${name} — ${error.message}`);
  }
}

function main() {
  // Guard the only recursive delete in this script.
  if (path.dirname(workDir) !== selftestDir || !path.basename(workDir).startsWith('work-')) {
    throw new Error('refusing to clean unexpected self-test directory');
  }

  fs.mkdirSync(workDir, { recursive: true });

  const pieceLength = 16;
  const dataA = bytes(10, 1);
  const dataB = bytes(17, 2);
  const dataC = bytes(7, 3);
  const payload = Buffer.concat([dataA, dataB, dataC]); // 34 bytes -> 3 pieces
  const files = [
    { path: ['a.bin'], data: dataA },
    { path: ['sub', 'b.bin'], data: dataB },
    { path: ['c.bin'], data: dataC },
  ];
  const validTorrentBytes = buildTorrent({ name: 'bundle', pieceLength, data: payload, files });
  const validTorrentAbs = writeTorrent('valid.torrent', validTorrentBytes);

  const validDirAbs = path.join(workDir, 'valid');
  for (const file of files) {
    writeFile(validDirAbs, ['bundle', ...file.path], file.data);
  }

  const missingDirAbs = path.join(workDir, 'missing');
  fs.cpSync(validDirAbs, missingDirAbs, { recursive: true });
  fs.rmSync(path.join(missingDirAbs, 'bundle', 'sub', 'b.bin'));

  const corruptDirAbs = path.join(workDir, 'corrupt');
  fs.cpSync(validDirAbs, corruptDirAbs, { recursive: true });
  const corruptFileAbs = path.join(corruptDirAbs, 'bundle', 'sub', 'b.bin');
  const corruptBytes = fs.readFileSync(corruptFileAbs);
  corruptBytes[10] ^= 0xff; // absolute offset 10 + 10 = 20 -> piece #1
  fs.writeFileSync(corruptFileAbs, corruptBytes);

  // Single-file torrent.
  const singleData = bytes(19, 7); // piece length 8 -> 3 pieces
  const singleTorrentAbs = writeTorrent(
    'single.torrent',
    buildTorrent({ name: 'single.bin', pieceLength: 8, data: singleData }),
  );
  const singleDirAbs = path.join(workDir, 'single-download');
  writeFile(singleDirAbs, ['single.bin'], singleData);

  // Malicious path torrents. No matching data exists; rejection must happen first.
  const badPayload = Buffer.from('X');
  function badTorrent(label, pathComponents) {
    return writeTorrent(
      `bad-${label}.torrent`,
      buildTorrent({
        name: 'bad',
        pieceLength: 16,
        data: badPayload,
        files: [{ path: pathComponents, data: badPayload }],
      }),
    );
  }

  // A junction inside the download root points at a matching file outside the root.
  const outsideDirAbs = path.join(workDir, 'outside');
  const leakData = bytes(16, 23);
  writeFile(outsideDirAbs, ['leak.bin'], leakData);
  const junctionDirAbs = path.join(workDir, 'junction-download');
  const junctionPkgAbs = path.join(junctionDirAbs, 'pkg');
  fs.mkdirSync(junctionPkgAbs, { recursive: true });
  fs.symlinkSync(outsideDirAbs, path.join(junctionPkgAbs, 'link'), 'junction');
  const junctionTorrentAbs = writeTorrent(
    'junction.torrent',
    buildTorrent({
      name: 'pkg',
      pieceLength: 16,
      data: leakData,
      files: [{ path: ['link', 'leak.bin'], data: leakData }],
    }),
  );
  // Sanity check that the fixture really is a link resolving outside the root.
  assert(
    fs.realpathSync.native(path.join(junctionPkgAbs, 'link')) === fs.realpathSync.native(outsideDirAbs),
    'junction fixture was not created as expected',
  );

  // A junction used as the command-line download directory.
  const junctionRootAbs = path.join(workDir, 'valid-link');
  fs.symlinkSync(validDirAbs, junctionRootAbs, 'junction');
  assert(
    fs.realpathSync.native(junctionRootAbs) === fs.realpathSync.native(validDirAbs),
    'download-root junction fixture was not created as expected',
  );

  // A hard link inside the download root points at the same inode as a file outside it.
  const hardData = bytes(16, 29);
  const hardOutsideAbs = writeFile(outsideDirAbs, ['hard.bin'], hardData);
  const hardlinkDirAbs = path.join(workDir, 'hardlink-download');
  const hardlinkFileAbs = path.join(hardlinkDirAbs, 'pkg', 'link.bin');
  fs.mkdirSync(path.dirname(hardlinkFileAbs), { recursive: true });
  fs.linkSync(hardOutsideAbs, hardlinkFileAbs);
  const hardlinkTorrentAbs = writeTorrent(
    'hardlink.torrent',
    buildTorrent({
      name: 'pkg',
      pieceLength: 16,
      data: hardData,
      files: [{ path: ['link.bin'], data: hardData }],
    }),
  );

  const validTorrent = relPath(validTorrentAbs);
  const validDir = relPath(validDirAbs);
  const missingDir = relPath(missingDirAbs);
  const corruptDir = relPath(corruptDirAbs);
  const singleTorrent = relPath(singleTorrentAbs);
  const singleDir = relPath(singleDirAbs);
  const junctionTorrent = relPath(junctionTorrentAbs);
  const junctionDir = relPath(junctionDirAbs);
  const junctionRoot = relPath(junctionRootAbs);
  const hardlinkTorrent = relPath(hardlinkTorrentAbs);
  const hardlinkDir = relPath(hardlinkDirAbs);

  test('valid multifile torrent, pieces crossing file boundaries', () => {
    const r = runVerify([validTorrent, validDir]);
    equal(r.code, 0, 'exit code');
    equal(r.json.ok, true, 'ok');
    equal(r.json.pieceCount, 3, 'piece count');
    equal(r.json.summary.verified, 3, 'verified count');
    equal(r.json.summary.corrupt, 0, 'corrupt count');
    equal(r.json.summary.unverified, 0, 'unverified count');
    equal(r.json.files.map((f) => f.status), ['ok', 'ok', 'ok'], 'file statuses');
    equal(
      r.json.pieces[0].segments,
      [
        { path: 'bundle/a.bin', fileOffset: 0, length: 10 },
        { path: 'bundle/sub/b.bin', fileOffset: 0, length: 6 },
      ],
      'piece #0 segments',
    );
    equal(
      r.json.pieces[1].segments,
      [
        { path: 'bundle/sub/b.bin', fileOffset: 6, length: 11 },
        { path: 'bundle/c.bin', fileOffset: 0, length: 5 },
      ],
      'piece #1 segments',
    );
    equal(
      r.json.pieces[2].segments,
      [{ path: 'bundle/c.bin', fileOffset: 5, length: 2 }],
      'piece #2 segments',
    );
    return {
      exitCode: r.code,
      summary: r.json.summary,
      detail: 'verified=3/3; pieces #0 and #1 span two files',
    };
  });

  test('missing file', () => {
    const r = runVerify([validTorrent, missingDir]);
    equal(r.code, 1, 'exit code');
    equal(r.json.ok, false, 'ok');
    equal(r.json.summary.verified, 1, 'verified count');
    equal(r.json.summary.unverified, 2, 'unverified count');
    equal(r.json.summary.corrupt, 0, 'corrupt count');
    equal(r.json.summary.missingFiles, ['bundle/sub/b.bin'], 'missing files');
    equal(r.json.pieces.map((p) => p.status), ['unverified', 'unverified', 'verified'], 'piece statuses');
    equal(r.json.pieces[0].reasons, ['missing_file'], 'piece #0 reasons');
    equal(r.json.pieces[1].reasons, ['missing_file'], 'piece #1 reasons');
    return {
      exitCode: r.code,
      summary: r.json.summary,
      detail: 'missing file detected; #0/#1 unverified, #2 verified',
    };
  });

  test('corrupt file', () => {
    const r = runVerify([validTorrent, corruptDir]);
    equal(r.code, 1, 'exit code');
    equal(r.json.ok, false, 'ok');
    equal(r.json.summary.verified, 2, 'verified count');
    equal(r.json.summary.corrupt, 1, 'corrupt count');
    equal(r.json.summary.unverified, 0, 'unverified count');
    equal(r.json.pieces.map((p) => p.status), ['verified', 'corrupt', 'verified'], 'piece statuses');
    equal(r.json.pieces[1].index, 1, 'corrupt piece index');
    assert(r.json.pieces[1].actual !== r.json.pieces[1].expected, 'corrupt piece hashes should differ');
    return {
      exitCode: r.code,
      summary: r.json.summary,
      detail: 'piece #1 corrupt; #0/#2 verified',
    };
  });

  test('skip one file; overlapping pieces stay unverified and are not read', () => {
    const r = runVerify([validTorrent, corruptDir, '--skip', 'bundle/sub/b.bin']);
    equal(r.code, 0, 'exit code');
    equal(r.json.ok, true, 'ok');
    equal(r.json.summary.verified, 1, 'verified count');
    equal(r.json.summary.corrupt, 0, 'corrupt count');
    equal(r.json.summary.unverified, 2, 'unverified count');
    equal(r.json.summary.skippedFiles, ['bundle/sub/b.bin'], 'skipped files');
    equal(r.json.pieces.map((p) => p.status), ['unverified', 'unverified', 'verified'], 'piece statuses');
    equal(r.json.pieces[0].reasons, ['skipped'], 'piece #0 reasons');
    equal(r.json.pieces[1].reasons, ['skipped'], 'piece #1 reasons');
    return {
      exitCode: r.code,
      summary: r.json.summary,
      detail: 'corrupt skipped file ignored; #0/#1 unverified(skipped), #2 verified',
    };
  });

  test('single-file torrent', () => {
    const r = runVerify([singleTorrent, singleDir]);
    equal(r.code, 0, 'exit code');
    equal(r.json.ok, true, 'ok');
    equal(r.json.pieceCount, 3, 'piece count');
    equal(r.json.summary.verified, 3, 'verified count');
    EqualSingle(r.json);
    return {
      exitCode: r.code,
      summary: r.json.summary,
      detail: 'verified=3/3',
    };
  });

  function EqualSingle(report) {
    equal(report.files.map((f) => f.path), ['single.bin'], 'single-file path');
    equal(report.pieces[2].length, 3, 'last piece length');
  }

  const badCases = [
    ['dotdot', ['..', 'escape.bin'], /forbidden path component/],
    ['absolute-unix', ['/abs.bin'], /forbidden path character/],
    ['windows-drive', ['C:\\evil.bin'], /forbidden path character/],
    ['backslash', ['dir\\evil.bin'], /forbidden path character/],
    ['ads-colon', ['evil.bin:stream'], /forbidden path character/],
    ['reserved-device', ['CON'], /reserved device name/],
    ['trailing-dot', ['evil.bin.'], /trailing dot or space/],
  ];

  for (const [label, pathComponents, expectedError] of badCases) {
    test(`reject unsafe torrent path: ${label}`, () => {
      const torrentRel = relPath(badTorrent(label, pathComponents));
      const r = runVerify([torrentRel, validDir]);
      equal(r.code, 2, 'exit code');
      equal(r.json.ok, false, 'ok');
      match(r.json.error, expectedError, 'error');
      return { exitCode: r.code, error: r.json.error, detail: 'rejected before reading data' };
    });
  }

  test('reject junction in torrent target path', () => {
    const r = runVerify([junctionTorrent, junctionDir]);
    equal(r.code, 2, 'exit code');
    equal(r.json.ok, false, 'ok');
    match(r.json.error, /symlink|junction/, 'error');
    return { exitCode: r.code, error: r.json.error, detail: 'target junction refused' };
  });

  test('reject junction as command-line download directory', () => {
    const r = runVerify([validTorrent, junctionRoot]);
    equal(r.code, 2, 'exit code');
    equal(r.json.ok, false, 'ok');
    match(r.json.error, /symlink|junction/, 'error');
    return { exitCode: r.code, error: r.json.error, detail: 'download-root junction refused' };
  });

  test('reject hard-linked target file', () => {
    const r = runVerify([hardlinkTorrent, hardlinkDir]);
    equal(r.code, 2, 'exit code');
    equal(r.json.ok, false, 'ok');
    match(r.json.error, /multiple hard links/, 'error');
    return { exitCode: r.code, error: r.json.error, detail: 'hard link refused' };
  });

  test('reject absolute and dot-dot command-line paths', () => {
    const absTorrent = path.resolve(workspace, validTorrent);
    const absDir = path.resolve(workspace, validDir);
    const r1 = runVerify([absTorrent, validDir]);
    equal(r1.code, 2, 'absolute torrent exit code');
    match(r1.json.error, /absolute paths are not allowed/, 'absolute torrent error');

    const r2 = runVerify([validTorrent, absDir]);
    equal(r2.code, 2, 'absolute download-dir exit code');
    match(r2.json.error, /absolute paths are not allowed/, 'absolute download-dir error');

    const r3 = runVerify([validTorrent, `${validDir}/../valid`]);
    equal(r3.code, 2, 'dot-dot exit code');
    match(r3.json.error, /must not contain '\.\.'/, 'dot-dot error');

    const r4 = runVerify([`${path.posix.dirname(validTorrent)}/../torrents/valid.torrent`, validDir]);
    equal(r4.code, 2, 'dot-dot torrent exit code');
    match(r4.json.error, /must not contain '\.\.'/, 'dot-dot torrent error');

    return {
      exitCode: [r1.code, r2.code, r3.code, r4.code],
      error: r1.json.error,
      detail: 'absolute and .. paths refused for torrent and download-dir',
    };
  });

  test('reject unknown --skip name', () => {
    const r = runVerify([validTorrent, validDir, '--skip', 'bundle/not-there.bin']);
    equal(r.code, 2, 'exit code');
    equal(r.json.ok, false, 'ok');
    match(r.json.error, /does not match a file in the torrent/, 'error');
    return { exitCode: r.code, error: r.json.error, detail: 'typo skips are fatal' };
  });

  const result = {
    generatedAt: new Date().toISOString(),
    workspace: '.',
    fixtureDir: 'selftest/work',
    allPassed,
    passed: tests.filter((t) => t.passed).length,
    failed: tests.filter((t) => !t.passed).length,
    tests,
  };

  const summaryLine = `SELFTEST ${allPassed ? 'PASS' : 'FAIL'} passed=${result.passed} failed=${result.failed}`;
  log(summaryLine);
  fs.writeFileSync(path.join(selftestDir, 'results.json'), `${JSON.stringify(result, null, 2)}\n`);
  fs.writeFileSync(path.join(selftestDir, 'results.txt'), `${logLines.join('\n')}\n`);
  process.exitCode = allPassed ? 0 : 1;
}

if (require.main === module) {
  main();
}
