import { test } from 'node:test';
import assert from 'node:assert/strict';
import {
  compileRules, evaluateUrl, evaluateTitle, decide, isLocalUrl, isWebUrl, escapeRegex,
} from '../../../src/Sarim.Extension/src/rules.js';

const rules = compileRules({
  webBlockActive: true,
  domains: ['reddit.com', 'news.ycombinator.com'],
  urlPatterns: ['youtube.com/shorts/*', 'twitter.com/*/status', '*.tumblr.com/tagged/'],
  urlKeywords: ['casino', 'c++'],
  titleKeywords: ['trailer'],
});

const blocked = (url) => evaluateUrl(rules, url);

test('domain rules block the domain and its subdomains', () => {
  assert.deepEqual(blocked('https://reddit.com/'), { reason: 'domain', rule: 'reddit.com' });
  assert.equal(blocked('https://www.reddit.com/r/all')?.rule, 'reddit.com');
  assert.equal(blocked('https://old.reddit.com')?.rule, 'reddit.com');
  assert.equal(blocked('http://reddit.com:8080/x?y#z')?.rule, 'reddit.com');
  assert.equal(blocked('https://news.ycombinator.com/item?id=1')?.rule, 'news.ycombinator.com');
});

test('domain rules match fully-qualified hosts with a trailing dot (SEC-005)', () => {
  assert.deepEqual(blocked('https://reddit.com./'), { reason: 'domain', rule: 'reddit.com' });
  assert.equal(blocked('https://old.reddit.com./r/all')?.rule, 'reddit.com');
  assert.equal(blocked('https://reddit.com.:443/x')?.rule, 'reddit.com');
  assert.equal(blocked('https://reddit.com.evil.org./'), null);
  assert.equal(blocked('https://www.youtube.com./shorts/abc')?.rule, 'youtube.com/shorts/*');
});

test('domain rules do not block look-alike domains', () => {
  assert.equal(blocked('https://notreddit.com/'), null);
  assert.equal(blocked('https://reddit.com.evil.org/'), null);
  assert.equal(blocked('https://ycombinator.com/'), null);
  assert.equal(blocked('https://example.com/?u=reddit.com'), null);
});

test('path patterns block only the matching path', () => {
  assert.deepEqual(blocked('https://www.youtube.com/shorts/abc123'), { reason: 'pattern', rule: 'youtube.com/shorts/*' });
  assert.equal(blocked('https://m.youtube.com/shorts/abc')?.rule, 'youtube.com/shorts/*');
  assert.equal(blocked('https://www.youtube.com/'), null);
  assert.equal(blocked('https://www.youtube.com/watch?v=shorts'), null);
  assert.equal(blocked('https://www.youtube.com/feed/shorts'), null);
});

test('path patterns support wildcards inside the path and host', () => {
  assert.equal(blocked('https://twitter.com/someone/status/123')?.rule, 'twitter.com/*/status');
  assert.equal(blocked('https://twitter.com/someone'), null);
  assert.equal(blocked('https://art.tumblr.com/tagged/cats')?.rule, '*.tumblr.com/tagged/');
});

test('url keywords match anywhere in the address, case-insensitively', () => {
  assert.deepEqual(blocked('https://example.com/best-CASINO-games'), { reason: 'keyword', rule: 'casino' });
  assert.equal(blocked('https://casino.example.org')?.rule, 'casino');
  assert.equal(blocked('https://example.com/learn/c++')?.rule, 'c++');
  assert.equal(blocked('https://example.com/learn/cpp'), null);
});

test('domain rules win over patterns and keywords', () => {
  assert.equal(blocked('https://reddit.com/casino')?.reason, 'domain');
});

test('only web addresses are evaluated', () => {
  assert.equal(blocked('chrome://extensions/'), null);
  assert.equal(blocked('chrome-extension://abc/blocked.html#https://reddit.com'), null);
  assert.equal(blocked('file:///C:/casino.html'), null);
});

test('title keywords match case-insensitively', () => {
  assert.deepEqual(evaluateTitle(rules, 'Official TRAILER - YouTube'), { reason: 'title', rule: 'trailer' });
  assert.equal(evaluateTitle(rules, 'Lecture 4 - YouTube'), null);
  assert.equal(evaluateTitle(rules, ''), null);
});

test('regex escaping neutralises special characters', () => {
  assert.equal(new RegExp(`^${escapeRegex('a.b*c?(d)[e]{f}|g^h$i\\j+')}$`).test('a.b*c?(d)[e]{f}|g^h$i\\j+'), true);
});

test('local and web url classification', () => {
  assert.equal(isLocalUrl('http://localhost:3000/'), true);
  assert.equal(isLocalUrl('http://127.0.0.1:41927/api/rules'), true);
  assert.equal(isLocalUrl('http://[::1]/'), true);
  assert.equal(isLocalUrl('https://example.com/'), false);
  assert.equal(isWebUrl('https://example.com/'), true);
  assert.equal(isWebUrl('ftp://example.com/'), false);
  assert.equal(isWebUrl('about:blank'), false);
});

test('decide blocks every non-local web page when the service is offline', () => {
  const state = { mode: 'offline', compiled: rules };
  assert.deepEqual(decide(state, 'https://example.com/'), { reason: 'offline', rule: null });
  assert.equal(decide(state, 'http://localhost:8080/'), null);
  assert.equal(decide(state, 'chrome://settings/'), null);
});

test('decide blocks every non-local web page when the browser is not paired', () => {
  assert.equal(decide({ mode: 'unpaired', compiled: null }, 'https://example.com/')?.reason, 'unpaired');
});

test('decide applies rules when online, including titles', () => {
  const state = { mode: 'online', compiled: rules };
  assert.equal(decide(state, 'https://example.com/'), null);
  assert.equal(decide(state, 'https://reddit.com/')?.reason, 'domain');
  assert.equal(decide(state, 'https://example.com/', 'New trailer')?.reason, 'title');
});

test('decide checks titles on non-http tabs but never on browser or extension pages (SEC-012)', () => {
  const state = { mode: 'online', compiled: rules };
  assert.equal(decide(state, 'view-source:https://example.com/', 'Official trailer')?.reason, 'title');
  assert.equal(decide(state, 'blob:https://example.com/0b1c-22', 'Trailer clip')?.reason, 'title');
  assert.equal(decide(state, 'data:text/html,<title>trailer</title>', 'trailer')?.reason, 'title');
  assert.equal(decide(state, 'data:text/html,hi', 'Lecture notes'), null);
  assert.equal(decide(state, 'chrome://history/', 'trailer'), null);
  assert.equal(decide(state, 'edge://settings/', 'trailer'), null);
  assert.equal(decide(state, 'chrome-extension://abc/blocked.html?rule=trailer', 'Blocked: trailer'), null);
  assert.equal(decide(state, 'about:blank', 'trailer'), null);
  assert.equal(decide(state, '', 'trailer'), null);
  // Non-web tabs are not swept up by the fail-closed web block.
  assert.equal(decide({ mode: 'offline', compiled: rules }, 'data:text/html,hi', 'hi'), null);
});

test('decide uses last known rules while starting up', () => {
  assert.equal(decide({ mode: 'starting', compiled: rules }, 'https://reddit.com/')?.reason, 'domain');
  assert.equal(decide({ mode: 'starting', compiled: null }, 'https://reddit.com/'), null);
});

test('inactive web block compiles to no rules', () => {
  const empty = compileRules({ webBlockActive: false, domains: ['reddit.com'], urlPatterns: [], urlKeywords: [], titleKeywords: [] });
  assert.equal(evaluateUrl(empty, 'https://reddit.com/'), null);
  assert.equal(compileRules(null).url.length, 0);
});
