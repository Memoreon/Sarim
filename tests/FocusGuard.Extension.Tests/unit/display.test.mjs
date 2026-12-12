import { test } from 'node:test';
import assert from 'node:assert/strict';
import { formatDuration, primaryLock, remainingSeconds, lockCaption, describeBlock, quoteFor } from '../../../src/FocusGuard.Extension/src/display.js';

test('formats durations as clock time, with days when needed', () => {
  assert.equal(formatDuration(0), '0:00');
  assert.equal(formatDuration(59.4), '0:59');
  assert.equal(formatDuration(61), '1:01');
  assert.equal(formatDuration(3600), '1:00:00');
  assert.equal(formatDuration(3 * 3600 + 7 * 60 + 9), '3:07:09');
  assert.equal(formatDuration(2 * 86400 + 4 * 3600 + 5), '2d 04:00:05');
  assert.equal(formatDuration(-5), '0:00');
});

test('remaining time counts down from when the rules arrived', () => {
  const lock = { remainingSeconds: 100 };
  assert.equal(remainingSeconds(lock, 1_000, 31_000), 70);
  assert.equal(remainingSeconds(lock, 1_000, 999_000), 0);
  assert.equal(remainingSeconds({ remainingSeconds: null }, 0, 0), null);
});

test('primary lock prefers a restart lock, then the longest countdown', () => {
  const timer = { type: 'timer', remainingSeconds: 600, isEnforcing: true };
  const longer = { type: 'randomText', remainingSeconds: 6000, isEnforcing: true };
  const restart = { type: 'restart', remainingSeconds: null, isEnforcing: true };
  assert.equal(primaryLock([timer, longer]), longer);
  assert.equal(primaryLock([timer, restart, longer]), restart);
  assert.equal(primaryLock([]), null);
  assert.equal(primaryLock(undefined), null);
});

test('lock captions describe when the block can end', () => {
  assert.match(lockCaption({ type: 'timer' }), /timer/i);
  assert.match(lockCaption({ type: 'restart' }), /restart/i);
  assert.match(lockCaption({ type: 'randomText' }), /unlock text/i);
  assert.match(lockCaption({ type: 'schedule' }), /schedule/i);
  assert.match(lockCaption({ type: 'frozenTurkey' }), /computer/i);
});

test('block descriptions name the rule that matched', () => {
  assert.match(describeBlock('domain', 'reddit.com', 'https://www.reddit.com/').title, /reddit\.com/);
  assert.match(describeBlock('pattern', 'youtube.com/shorts/*', 'https://youtube.com/shorts/x').detail, /youtube\.com\/shorts\/\*/);
  assert.match(describeBlock('keyword', 'casino', 'https://x.com/casino').detail, /casino/);
  assert.match(describeBlock('title', 'trailer', 'https://x.com/').detail, /title/);
  assert.match(describeBlock('offline', null, 'https://x.com/').title, /paused/i);
  assert.match(describeBlock('unpaired', null, '').title, /connect/i);
  assert.ok(describeBlock('mystery', null, 'garbage').title.length > 0);
});

test('quotes are stable for a given seed', () => {
  assert.deepEqual(quoteFor(3), quoteFor(3));
  assert.ok(quoteFor(12345).text.length > 0);
  assert.ok(quoteFor(-1).author.length > 0);
});
