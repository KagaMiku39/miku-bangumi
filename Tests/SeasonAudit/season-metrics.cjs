#!/usr/bin/env node
'use strict';

const fs = require('fs');

const MIB = 1024 * 1024;
const STALL_THRESHOLD_SEC = 20;
const EPS = 1e-9;

const SAMPLE_RE = /^sample[ \t]+([0-9]+(?:\.[0-9]+)?)[ \t]+count=([0-9]+)\/([0-9]+)[ \t]+speed=([0-9]+)[ \t]+received=([0-9]+)[ \t]+qb=([0-9]+)[ \t]+trials=([0-9]+)(?:[ \t]+(.*))?$/;
const TASK_RE = /^([0-9]+):([A-Za-z][A-Za-z0-9_]*):([0-9]+(?:\.[0-9]+)?):([0-9]+)$/;
const RESTART_RE = /(?:\brestart(?:ed|ing)?\b|\breboot(?:ed|ing)?\b|\bshutdown\b|\bstartup\b|\bsession[ \t]+(?:start|begin|restart)\b|\bnew[ \t_-]+session\b|\bboot(?:ed|ing)?\b|重启|重新启动)/i;
const ACTIVE_DOWNLOAD_STATES = new Set(['downloading', 'forcedDL']);

function round(value, digits = 6) {
  const factor = Math.pow(10, digits);
  return Math.round((value + Number.EPSILON) * factor) / factor;
}

function parseSampleLine(line) {
  const clean = String(line == null ? '' : line).replace(/^\uFEFF/, '').trim();
  const match = SAMPLE_RE.exec(clean);
  if (!match) return null;

  const time = Number(match[1]);
  const completed = Number(match[2]);
  const total = Number(match[3]);
  const speed = Number(match[4]);
  const received = Number(match[5]);
  const qb = Number(match[6]);
  const trials = Number(match[7]);

  if (!Number.isFinite(time) || time < 0) return null;
  if (![completed, total, speed, received, qb, trials].every(Number.isSafeInteger)) return null;
  if (completed > total) return null;

  const tasksText = match[8] === undefined ? '' : match[8].trim();
  const tasks = [];
  const seenIds = new Set();

  if (tasksText) {
    for (const rawTask of tasksText.split(',')) {
      const taskMatch = TASK_RE.exec(rawTask.trim());
      if (!taskMatch) return null;
      const id = Number(taskMatch[1]);
      const state = taskMatch[2];
      const progress = Number(taskMatch[3]);
      const peers = Number(taskMatch[4]);
      if (!Number.isSafeInteger(id) || seenIds.has(id)) return null;
      if (!Number.isFinite(progress) || progress < 0 || progress > 1) return null;
      if (!Number.isSafeInteger(peers)) return null;
      seenIds.add(id);
      tasks.push({ id, state, progress, peers });
    }
  } else if (total > 0 && completed < total) {
    return null;
  }

  let downloading = 0;
  let queued = 0;
  let stalled = 0;
  for (const task of tasks) {
    if (ACTIVE_DOWNLOAD_STATES.has(task.state)) downloading++;
    if (/^queued/i.test(task.state)) queued++;
    if (/^stalled/i.test(task.state)) stalled++;
  }

  return {
    time,
    completed,
    total,
    speed,
    received,
    qb,
    trials,
    tasks,
    ids: tasks.map((task) => task.id),
    downloading,
    queued,
    stalled,
  };
}

function analyzeLog(input) {
  const text = Buffer.isBuffer(input) ? input.toString('utf8') : String(input == null ? '' : input);
  const lines = text.replace(/^\uFEFF/, '').split(/\r\n|\n|\r/);
  while (lines.length > 0 && lines[lines.length - 1] === '') lines.pop();

  let current = null;
  let segments = 0;
  let restarts = 0;
  let validSamples = 0;
  let corrupt = 0;
  let ignored = 0;
  let totalBytes = 0;
  let totalDuration = 0;
  let peak = null;
  let peakReportedBytesPerSec = 0;
  let stallStart = null;
  const stallEvents = [];
  let starve = null;
  const starveEpisodes = [];
  let starveTotalSec = 0;
  let starveSampleCount = 0;
  let starveMaxQueued = 0;
  const completedIds = new Set(); let lastSnapshot = null;
  const activity = new Map();

  function closeStarve(endTime, recovered) {
    if (!starve) return;
    const duration = Math.max(0, endTime - starve.startSec);
    starveTotalSec += duration;
    starveEpisodes.push({
      startSec: starve.startSec,
      endSec: endTime,
      durationSec: duration,
      samples: starve.samples,
      maxQueued: starve.maxQueued,
      recovered: !!recovered,
    });
    starve = null;
  }

  function finishSegment() {
    if (!current) return;
    segments++;
    const first = current.first;
    const last = current.last;
    const duration = last.time - first.time;
    if (duration > 0) {
      totalDuration += duration;
      totalBytes += last.received - first.received;
    }
    stallStart = null;
    if (starve) closeStarve(last.time, false);
    current = null;
  }

  function processState(sample) {
    for (const task of sample.tasks) {
      let record = activity.get(task.id);
      if (!record) {
        record = { seen: 0, alwaysQueued: true };
        activity.set(task.id, record);
      }
      record.seen++;
      if (!/^queued/i.test(task.state)) record.alwaysQueued = false;
    }

    if (sample.speed > peakReportedBytesPerSec) peakReportedBytesPerSec = sample.speed;

    const starved = sample.queued > 0 && sample.downloading === 0;
    if (starved) {
      starveSampleCount++;
      if (!starve) starve = { startSec: sample.time, samples: 0, maxQueued: 0 };
      starve.samples++;
      if (sample.queued > starve.maxQueued) starve.maxQueued = sample.queued;
      if (sample.queued > starveMaxQueued) starveMaxQueued = sample.queued;
    } else if (starve) {
      closeStarve(sample.time, true);
    }

    lastSnapshot = sample;
  }

  function accept(sample) {
    if (current) {
      const prev = current.last;
      if (sample.time < prev.time || sample.received < prev.received) {
        finishSegment();
        restarts++;
      } else if (sample.time === prev.time) {
        if (sample.received === prev.received) {
          ignored++;
        } else {
          corrupt++;
        }
        return;
      }
    }

    if (!current) {
      current = { first: sample, last: sample };
      validSamples++;
      processState(sample);
      return;
    }

    const prev = current.last;
    const dt = sample.time - prev.time;
    const delta = sample.received - prev.received;

    if (delta > 0) {
      const rate = delta / dt;
      if (peak === null || rate > peak.bytesPerSec) {
        peak = {
          fromSec: prev.time,
          toSec: sample.time,
          seconds: dt,
          bytes: delta,
          bytesPerSec: rate,
        };
      }
      if (stallStart !== null) {
        const duration = sample.time - stallStart;
        if (duration + EPS >= STALL_THRESHOLD_SEC) {
          stallEvents.push({
            stalledAtSec: stallStart,
            recoveredAtSec: sample.time,
            durationSec: duration,
          });
        }
        stallStart = null;
      }
    } else if (stallStart === null) {
      stallStart = prev.time;
    }

    current.last = sample;
    validSamples++;
    processState(sample);
  }

  for (const rawLine of lines) {
    const line = rawLine.replace(/^\uFEFF/, '').trim();
    const done = /^complete (\d+) \d+$/.exec(line); if(done) completedIds.add(Number(done[1])); if (!line) {
      ignored++;
      continue;
    }

    if (/^sample(?:\s|$)/.test(line)) {
      const sample = parseSampleLine(line);
      if (!sample) {
        corrupt++;
        continue;
      }
      accept(sample);
      continue;
    }

    if (RESTART_RE.test(line)) {
      if (current) {
        finishSegment();
        restarts++;
      }
    }
    ignored++;
  }

  finishSegment();

  const completed = lastSnapshot ? lastSnapshot.completed : 0;
  const total = lastSnapshot ? lastSnapshot.total : 0;
  const listed = lastSnapshot ? lastSnapshot.tasks.length : 0;
  const remaining = Math.max(0, total - completed);
  const missing = Math.max(0, total - completed - listed);

  let missingTaskIds = [];
  if (lastSnapshot && missing && completedIds.size === completed) {
    const present = new Set(lastSnapshot.ids);
    for (let id = 1; id <= total; id++) {
      if (!present.has(id) && !completedIds.has(id)) missingTaskIds.push(id);
    }
  }

  let neverStartedQueued = 0;
  for (const record of activity.values()) {
    if (record.seen > 0 && record.alwaysQueued) neverStartedQueued++;
  }

  const stalls = stallEvents.map((event) => ({
    stalledAtSec: round(event.stalledAtSec),
    recoveredAtSec: round(event.recoveredAtSec),
    durationSec: round(event.durationSec),
  }));
  const stallRecoverySeconds = stallEvents.length > 0
    ? round(Math.max(...stallEvents.map((event) => event.durationSec)))
    : 0;

  const averageMiBps = totalDuration > 0 ? totalBytes / MIB / totalDuration : 0;

  return {
    ok: true,
    file: null,
    lines: {
      read: lines.length,
      validSamples,
      corrupt,
      ignored,
    },
    restarts,
    segments,
    durationSec: round(totalDuration),
    receivedBytes: totalBytes,
    averageMiBps: round(averageMiBps),
    peakMiBps: round(peak ? peak.bytesPerSec / MIB : 0),
    peakReportedMiBps: round(peakReportedBytesPerSec / MIB),
    peakInterval: peak
      ? {
          fromSec: round(peak.fromSec),
          toSec: round(peak.toSec),
          seconds: round(peak.seconds),
          bytes: peak.bytes,
          mibPerSec: round(peak.bytesPerSec / MIB),
        }
      : null,
    stallThresholdSec: STALL_THRESHOLD_SEC,
    stallRecoverySeconds,
    stalls,
    completed,
    missing,
    remaining,
    total,
    listed,
    missingTaskIds,
    queueStarvation: {
      samples: starveSampleCount,
      seconds: round(starveTotalSec),
      maxQueued: starveMaxQueued,
      neverStartedQueued,
      episodes: starveEpisodes.map((episode) => ({
        startSec: round(episode.startSec),
        endSec: round(episode.endSec),
        durationSec: round(episode.durationSec),
        samples: episode.samples,
        maxQueued: episode.maxQueued,
        recovered: episode.recovered,
      })),
    },
  };
}

function analyzeFile(filePath) {
  const text = fs.readFileSync(filePath, 'utf8');
  const result = analyzeLog(text);
  result.file = filePath;
  return result;
}

function runTests() {
  const results = [];

  function test(name, fn) {
    try {
      fn();
      results.push({ name, ok: true });
    } catch (error) {
      results.push({ name, ok: false, error: error && error.message ? error.message : String(error) });
    }
  }

  function assert(condition, message) {
    if (!condition) throw new Error(message || 'assertion failed');
  }

  function near(actual, expected, message) {
    if (!(Math.abs(actual - expected) <= 1e-6)) {
      throw new Error((message || 'near') + ': expected ' + expected + ', got ' + actual);
    }
  }

  function task(id, state, progress = 0, peers = 0) {
    return id + ':' + state + ':' + progress.toFixed(4) + ':' + peers;
  }

  function logLine(time, received, options = {}) {
    const total = options.total === undefined ? 3 : options.total;
    const completed = options.completed === undefined ? 0 : options.completed;
    const speed = options.speed === undefined ? 0 : options.speed;
    const tasks = options.tasks === undefined
      ? [task(1, 'downloading'), task(2, 'queuedDL'), task(3, 'queuedDL')]
      : options.tasks;
    const qb = options.qb === undefined ? tasks.length : options.qb;
    const trials = options.trials === undefined ? 0 : options.trials;
    return 'sample ' + time + ' count=' + completed + '/' + total +
      ' speed=' + speed + ' received=' + received +
      ' qb=' + qb + ' trials=' + trials + ' ' + tasks.join(',');
  }

  test('parses sample lines and rejects damaged lines', () => {
    const sample = parseSampleLine(logLine(3.5, 123, {
      total: 2,
      tasks: [task(2, 'downloading', 0.5, 4)],
      qb: 1,
    }));
    assert(sample !== null, 'valid line should parse');
    assert(sample.time === 3.5 && sample.received === 123 && sample.total === 2 && sample.completed === 0, 'header fields');
    assert(sample.tasks.length === 1 && sample.tasks[0].state === 'downloading' && sample.downloading === 1, 'task parsing');
    assert(parseSampleLine('sample nope') === null, 'bad header');
    assert(parseSampleLine('sample 1 count=0/2 speed=1 received=0 qb=1 trials=0 1:downloading:0:0,bad') === null, 'bad task');
    assert(parseSampleLine('sample 1 count=3/2 speed=1 received=0 qb=1 trials=0 1:downloading:0:0') === null, 'completed > total');
  });

  test('computes average and peak from received bytes and time', () => {
    const tasks = [task(1, 'downloading')];
    const result = analyzeLog([
      logLine(0, 0, { total: 1, tasks }),
      logLine(10, 10 * MIB, { total: 1, tasks, speed: 5 * MIB }),
      logLine(20, 30 * MIB, { total: 1, tasks, speed: 2 * MIB }),
    ].join('\n'));
    near(result.averageMiBps, 1.5, 'average');
    near(result.peakMiBps, 2, 'peak');
    near(result.peakReportedMiBps, 5, 'reported peak');
    assert(result.receivedBytes === 30 * MIB, 'received bytes');
    near(result.durationSec, 20, 'duration');
    assert(result.peakInterval && result.peakInterval.bytes === 20 * MIB, 'peak interval');
  });

  test('detects a stall of exactly 20 seconds and its recovery', () => {
    const tasks = [task(1, 'downloading')];
    const result = analyzeLog([
      logLine(0, 0, { total: 1, tasks }),
      logLine(10, 0, { total: 1, tasks }),
      logLine(20, 1 * MIB, { total: 1, tasks }),
    ].join('\n'));
    assert(result.stalls.length === 1, 'stall count');
    near(result.stallRecoverySeconds, 20, 'recovery');
    near(result.stalls[0].stalledAtSec, 0, 'stall start');
    near(result.stalls[0].recoveredAtSec, 20, 'stall end');
  });

  test('ignores short stalls and measures recovered long stalls', () => {
    const tasks = [task(1, 'downloading')];
    const result = analyzeLog([
      logLine(0, 0, { total: 1, tasks }),
      logLine(5, 1 * MIB, { total: 1, tasks }),
      logLine(10, 1 * MIB, { total: 1, tasks }),
      logLine(15, 1 * MIB, { total: 1, tasks }),
      logLine(20, 2 * MIB, { total: 1, tasks }),
      logLine(25, 2 * MIB, { total: 1, tasks }),
      logLine(30, 2 * MIB, { total: 1, tasks }),
      logLine(50, 3 * MIB, { total: 1, tasks }),
    ].join('\n'));
    assert(result.stalls.length === 1, 'one long stall');
    near(result.stalls[0].durationSec, 30, 'long stall duration');
    near(result.stallRecoverySeconds, 30, 'recovery');
    near(result.averageMiBps, 3 / 50, 'average');
  });

  test('splits on implicit restarts and ignores cross-restart intervals', () => {
    const tasks = [task(2, 'downloading')];
    const result = analyzeLog([
      logLine(10, 0, { total: 2, tasks }),
      logLine(20, 10 * MIB, { total: 2, tasks }),
      logLine(5, 0, { total: 2, tasks }),
      logLine(15, 20 * MIB, { total: 2, tasks }),
    ].join('\n'));
    assert(result.restarts === 1 && result.segments === 2, 'restart and segments');
    assert(result.receivedBytes === 30 * MIB, 'bytes');
    near(result.durationSec, 20, 'duration');
    near(result.averageMiBps, 1.5, 'average');
    near(result.peakMiBps, 2, 'peak');
    assert(result.stalls.length === 0, 'no false stall');
  });

  test('ignores corrupt lines and non-sample text', () => {
    const tasks = [task(1, 'downloading')];
    const result = analyzeLog([
      logLine(0, 0, { total: 1, tasks }),
      'random text',
      'sample 5 count=0/1 speed=nope received=0 qb=1 trials=0 1:downloading:0:0',
      'sample 6 count=0/1 speed=1 received=0 qb=1 trials=0 1:downloading:0:0,broken',
      logLine(10, 10 * MIB, { total: 1, tasks }),
    ].join('\n'));
    assert(result.lines.read === 5, 'read lines');
    assert(result.lines.validSamples === 2, 'valid samples');
    assert(result.lines.corrupt === 2, 'corrupt lines');
    assert(result.lines.ignored === 1, 'ignored lines');
    near(result.averageMiBps, 1, 'average spans corrupt lines');
  });

  test('completed ids never count as missing', () => {
    const end=logLine(4,100,{total:3,completed:1,tasks:[task(2,'downloading')]});
    assert(analyzeLog('complete 3 123\n'+end).missingTaskIds.join()==='1','skip already done');
    assert(!analyzeLog(end).missingTaskIds.length,'avoid guessing completed ids');
  });
  test('reports completed, missing tasks, and queue starvation', () => {
    const downloading = [task(2, 'downloading'), task(3, 'queuedDL'), task(4, 'queuedDL')];
    const stalled = [task(2, 'stalledDL'), task(3, 'queuedDL'), task(4, 'queuedDL')];
    const result = analyzeLog([
      logLine(0, 0, { total: 4, tasks: downloading }),
      logLine(10, 1 * MIB, { total: 4, tasks: stalled }),
      logLine(20, 2 * MIB, { total: 4, tasks: stalled }),
      logLine(30, 3 * MIB, { total: 4, tasks: downloading }),
    ].join('\n'));
    assert(result.completed === 0 && result.total === 4 && result.listed === 3, 'task totals');
    assert(result.missing === 1 && result.remaining === 4, 'missing and remaining');
    assert(result.missingTaskIds.length === 1 && result.missingTaskIds[0] === 1, 'missing id');
    assert(result.queueStarvation.samples === 2, 'starved samples');
    near(result.queueStarvation.seconds, 20, 'starved seconds');
    assert(result.queueStarvation.maxQueued === 2, 'max queued');
    assert(result.queueStarvation.neverStartedQueued === 2, 'never started queued');
    assert(result.queueStarvation.episodes.length === 1, 'starvation episodes');
    assert(result.queueStarvation.episodes[0].recovered === true, 'starvation recovered');
    near(result.queueStarvation.episodes[0].startSec, 10, 'episode start');
    near(result.queueStarvation.episodes[0].endSec, 30, 'episode end');
  });

  test('honors restart markers and drops unrecovered stalls at restarts', () => {
    const tasks = [task(2, 'downloading')];
    const result = analyzeLog([
      logLine(0, 0, { total: 2, tasks }),
      logLine(10, 1 * MIB, { total: 2, tasks }),
      logLine(30, 1 * MIB, { total: 2, tasks }),
      '--- RESTART ---',
      logLine(5, 0, { total: 2, tasks }),
      logLine(15, 1 * MIB, { total: 2, tasks }),
      logLine(25, 2 * MIB, { total: 2, tasks }),
    ].join('\n'));
    assert(result.restarts === 1 && result.segments === 2, 'restart and segments');
    assert(result.stalls.length === 0, 'stall must not cross restart');
    assert(result.receivedBytes === 3 * MIB, 'bytes');
    near(result.durationSec, 50, 'duration');
    near(result.averageMiBps, 0.06, 'average');
  });

  test('handles empty and corrupt-only logs with zero metrics', () => {
    const result = analyzeLog('nonsense\nsample broken\n');
    assert(result.ok === true, 'ok');
    assert(result.lines.validSamples === 0 && result.lines.corrupt === 1 && result.lines.ignored === 1, 'line counts');
    assert(result.averageMiBps === 0 && result.peakMiBps === 0 && result.stallRecoverySeconds === 0, 'zero metrics');
    assert(result.stalls.length === 0 && result.completed === 0 && result.missing === 0, 'empty tasks');
    assert(result.queueStarvation.samples === 0 && result.queueStarvation.seconds === 0, 'no starvation');
  });

  test('accepts a completed snapshot with an empty task list', () => {
    const result = analyzeLog('sample 0 count=2/2 speed=0 received=0 qb=0 trials=0');
    assert(result.lines.validSamples === 1, 'valid sample');
    assert(result.completed === 2 && result.total === 2 && result.missing === 0, 'completed snapshot');
  });

  const passed = results.filter((entry) => entry.ok).length;
  const failed = results.length - passed;
  return {
    ok: failed === 0,
    passed,
    failed,
    tests: results,
  };
}

function main(argv = process.argv) {
  const arg = argv[2];

  if (arg === '--test') {
    const report = runTests();
    process.stdout.write(JSON.stringify(report, null, 2) + '\n');
    if (!report.ok) process.exitCode = 1;
    return report;
  }

  if (arg === '--help' || arg === '-h') {
    const help = {
      ok: true,
      usage: 'node miku-sample-analyzer.js <log-file> | --test',
      description: 'Read-only, zero-dependency sample log analyzer. Outputs JSON.',
    };
    process.stdout.write(JSON.stringify(help, null, 2) + '\n');
    return help;
  }

  const target = arg || 'sample.log';
  try {
    const result = analyzeFile(target);
    process.stdout.write(JSON.stringify(result, null, 2) + '\n');
    return result;
  } catch (error) {
    const report = {
      ok: false,
      file: target,
      error: error && error.code ? error.code : 'READ_ERROR',
      message: error && error.message ? error.message : String(error),
    };
    process.stderr.write(JSON.stringify(report, null, 2) + '\n');
    process.exitCode = 1;
    return report;
  }
}

if (require.main === module) main();

module.exports = {
  MIB,
  STALL_THRESHOLD_SEC,
  parseSampleLine,
  analyzeLog,
  analyzeFile,
  runTests,
  main,
};
