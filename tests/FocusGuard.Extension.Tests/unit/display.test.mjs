import { test } from 'node:test';
import assert from 'node:assert/strict';
import {
  formatDuration, primaryLock, remainingSeconds, lockCaption, describeBlock, quoteFor, summarizeRules,
} from '../../../src/FocusGuard.Extension/src/display.js';
import { CATALOG, format, normalizeLang, parts, pluralKey, tr } from '../../../src/FocusGuard.Extension/src/strings.js';

test('English durations are clock time, with days when needed', () => {
  assert.equal(formatDuration(0, 'en'), '0:00');
  assert.equal(formatDuration(59.4, 'en'), '0:59');
  assert.equal(formatDuration(61, 'en'), '1:01');
  assert.equal(formatDuration(3600, 'en'), '1:00:00');
  assert.equal(formatDuration(3 * 3600 + 7 * 60 + 9, 'en'), '3:07:09');
  assert.equal(formatDuration(2 * 86400 + 4 * 3600 + 5, 'en'), '2d 04:00:05');
  assert.equal(formatDuration(-5, 'en'), '0:00');
});

test('Arabic durations use total hours and Western digits only', () => {
  assert.equal(formatDuration(0), '0:00'); // Arabic is the default
  assert.equal(formatDuration(3 * 3600 + 7 * 60 + 9, 'ar'), '3:07:09');
  assert.equal(formatDuration(2 * 86400 + 4 * 3600 + 5, 'ar'), '52:00:05');
  assert.match(formatDuration(987654, 'ar'), /^[0-9:]+$/);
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
  assert.match(lockCaption({ type: 'timer' }, 'en'), /timer/i);
  assert.match(lockCaption({ type: 'restart' }, 'en'), /restart/i);
  assert.match(lockCaption({ type: 'randomText' }, 'en'), /unlock text/i);
  assert.match(lockCaption({ type: 'schedule' }, 'en'), /schedule/i);
  assert.match(lockCaption({ type: 'frozenTurkey' }, 'en'), /computer/i);
  assert.match(lockCaption({ type: 'timer' }), /قفلك المؤقّت/);
  assert.match(lockCaption({ type: 'restart' }, 'ar'), /تعيد تشغيل/);
  assert.match(lockCaption({ type: 'mystery' }, 'ar'), /متبقٍ/);
});

test('block descriptions name the rule that matched', () => {
  assert.match(describeBlock('domain', 'reddit.com', 'https://www.reddit.com/', 'en').title, /reddit\.com/);
  assert.match(describeBlock('pattern', 'youtube.com/shorts/*', 'https://youtube.com/shorts/x', 'en').detail, /youtube\.com\/shorts\/\*/);
  assert.match(describeBlock('keyword', 'casino', 'https://x.com/casino', 'en').detail, /casino/);
  assert.match(describeBlock('title', 'trailer', 'https://x.com/', 'en').detail, /title/);
  assert.match(describeBlock('offline', null, 'https://x.com/', 'en').title, /paused/i);
  assert.match(describeBlock('unpaired', null, '', 'en').title, /connect/i);
  assert.ok(describeBlock('mystery', null, 'garbage', 'en').title.length > 0);
});

test('Arabic block descriptions isolate domains as LTR tokens', () => {
  const d = describeBlock('domain', 'reddit.com', 'https://www.reddit.com/');
  assert.equal(d.title, '\u2066reddit.com\u2069 محجوب');
  assert.deepEqual(d.parts.title.args, ['reddit.com']);
  const p = describeBlock('pattern', 'youtube.com/shorts/*', 'https://youtube.com/shorts/x', 'ar');
  assert.match(p.detail, /\u2066youtube\.com\/shorts\/\*\u2069/);
  assert.match(describeBlock('offline', null, '', 'ar').title, /متوقف/);
});

test('rule summaries pluralize by language', () => {
  const response = { domains: ['a', 'b', 'c'], urlPatterns: [], urlKeywords: ['k'], titleKeywords: ['t'] };
  assert.equal(summarizeRules(response, 'en'), 'Blocking 3 sites and 2 keywords.');
  assert.equal(summarizeRules(response, 'ar'), 'يحجب الآن 3 مواقع وكلمتين مفتاحيتين.');
  assert.equal(summarizeRules({ domains: ['a'] }, 'ar'), 'يحجب الآن موقعًا واحدًا.');
  assert.equal(summarizeRules({ domains: new Array(11).fill('x') }, 'ar'), 'يحجب الآن 11 موقعًا.');
  assert.equal(summarizeRules({ domains: ['a'], urlPatterns: ['p'], urlKeywords: ['k', 'l'] }, 'ar'),
    'يحجب الآن موقعًا واحدًا وقاعدة صفحة واحدة وكلمتين مفتاحيتين.');
  assert.equal(summarizeRules({ domains: ['a'], urlPatterns: ['p'], urlKeywords: ['k', 'l'] }, 'en'),
    'Blocking 1 site, 1 page rule and 2 keywords.');
  assert.equal(summarizeRules({}, 'ar'), '');
});

test('quotes are stable for a given seed, Arabic by default', () => {
  assert.deepEqual(quoteFor(3), quoteFor(3));
  assert.ok(quoteFor(12345).text.length > 0);
  assert.match(quoteFor(0).text, /[\u0600-\u06FF]/);
  assert.ok(quoteFor(-1, 'en').author.length > 0);
  const arabic = new Set(Array.from({ length: 8 }, (_, i) => quoteFor(i, 'ar').text));
  assert.ok(arabic.size >= 6 && arabic.size <= 8);
  assert.ok(arabic.has('وقتك أثمن من التشتت — عُد لما تصنع فيه أثراً.'));
  assert.ok(arabic.has('أنت من يقود وقتك، لا الإشعارات ولا التصفح العشوائي.'));
});

test('strings: both catalogs carry the same keys apart from plural forms', () => {
  const base = (k) => k.replace(/\.(zero|one|two|few|many|other)$/, '');
  const ar = new Set(Object.keys(CATALOG.ar).map(base));
  const en = new Set(Object.keys(CATALOG.en).map(base));
  assert.deepEqual([...ar].filter((k) => !en.has(k)), []);
  assert.deepEqual([...en].filter((k) => !ar.has(k)), []);
});

test('strings: no positive letter-spacing or Latin brand leftovers in Arabic copy', () => {
  for (const [key, value] of Object.entries(CATALOG.ar)) {
    if (key === 'brandSecondary' || key.startsWith('incognito.InPrivate')) continue;
    assert.doesNotMatch(value, /FocusGuard/, key);
  }
  for (const value of Object.values(CATALOG.en)) assert.doesNotMatch(value, /FocusGuard/);
});

test('strings: helpers', () => {
  assert.equal(normalizeLang('fr'), 'ar');
  assert.equal(normalizeLang('en'), 'en');
  assert.deepEqual(parts('a {0} b {1}', ['X', 'Y']), [{ text: 'a ' }, { token: 'X' }, { text: ' b ' }, { token: 'Y' }]);
  assert.equal(format('en', '{0} is blocked', ['x.com']), 'x.com is blocked');
  assert.equal(pluralKey('ar', 'summary.sites', 2), 'summary.sites.two');
  assert.equal(pluralKey('ar', 'summary.sites', 0), 'summary.sites.other');
  assert.equal(pluralKey('en', 'summary.sites', 1), 'summary.sites.one');
  assert.equal(tr('ar', 'status.online'), 'متصل');
});
