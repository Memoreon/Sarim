import { test } from 'node:test';
import assert from 'node:assert/strict';
import { compileRules } from '../../../src/Sarim.Extension/src/rules.js';
import { buildDnrRules, LOCAL_REGEX } from '../../../src/Sarim.Extension/src/dnr.js';

const BLOCKED = 'chrome-extension://abc/blocked.html';
const compiled = compileRules({
  webBlockActive: true, domains: ['reddit.com'], urlPatterns: ['youtube.com/shorts/*'], urlKeywords: [], titleKeywords: ['trailer'],
});

const substitute = (rule, url) =>
  rule.action.redirect.regexSubstitution.replace('\\0', url.match(new RegExp(rule.condition.regexFilter, 'i'))[0]);

test('online mode redirects matching top-level pages and blocks matching frames', () => {
  const rules = buildDnrRules({ mode: 'online', compiled }, BLOCKED);

  const redirects = rules.filter((r) => r.action.type === 'redirect');
  const blocks = rules.filter((r) => r.action.type === 'block');
  assert.equal(redirects.length, 2);
  assert.equal(blocks.length, 2);
  assert.ok(redirects.every((r) => r.condition.resourceTypes.join() === 'main_frame'));
  assert.ok(blocks.every((r) => r.condition.resourceTypes.join() === 'sub_frame'));
  assert.ok(rules.every((r) => r.condition.isUrlFilterCaseSensitive === false));
});

test('rule ids are unique positive integers', () => {
  const rules = buildDnrRules({ mode: 'online', compiled }, BLOCKED);
  const ids = rules.map((r) => r.id);
  assert.equal(new Set(ids).size, ids.length);
  assert.ok(ids.every((id) => Number.isInteger(id) && id > 0));
});

test('domain redirect carries the reason and the original url', () => {
  const domainRedirect = buildDnrRules({ mode: 'online', compiled }, BLOCKED)
    .find((r) => r.action.type === 'redirect' && r.condition.requestDomains);
  assert.deepEqual(domainRedirect.condition.requestDomains, ['reddit.com']);
  // The blocked page asks the worker which rule matched (checkBlocked), so the rule needn't travel here.
  assert.equal(
    substitute(domainRedirect, 'https://www.reddit.com/r/all'),
    `${BLOCKED}?reason=domain#https://www.reddit.com/r/all`);
});

test('pattern redirect carries the reason, the rule and the original url', () => {
  const patternRedirect = buildDnrRules({ mode: 'online', compiled }, BLOCKED)
    .find((r) => r.action.type === 'redirect' && !r.condition.requestDomains);
  assert.equal(
    substitute(patternRedirect, 'https://www.youtube.com/shorts/x'),
    `${BLOCKED}?reason=pattern&rule=youtube.com%2Fshorts%2F*#https://www.youtube.com/shorts/x`);
});

test('plain domains use requestDomains, not one regex each (Chromium caps regex rules at 1000)', () => {
  const domains = Array.from({ length: 1500 }, (_, i) => `site${i}.example`);
  const rules = buildDnrRules({ mode: 'online', compiled: compileRules({
    webBlockActive: true, domains, urlPatterns: ['youtube.com/shorts/*'], urlKeywords: ['casino'], titleKeywords: [] }) }, BLOCKED);
  const regexRules = rules.filter((r) => r.condition.regexFilter);
  assert.ok(regexRules.length <= 5, `expected a handful of regex rules, got ${regexRules.length}`);
  const covered = new Set(rules.flatMap((r) => r.condition.requestDomains ?? []));
  assert.ok(domains.every((d) => covered.has(d)));
  const frameBlock = rules.find((r) => r.action.type === 'block' && r.condition.requestDomains);
  assert.equal(frameBlock.condition.regexFilter, undefined);
  assert.deepEqual(frameBlock.condition.resourceTypes, ['sub_frame']);
});

test('wildcard domains stay regex rules', () => {
  const rules = buildDnrRules({ mode: 'online', compiled: compileRules({
    webBlockActive: true, domains: ['*.tumblr.com'], urlPatterns: [], urlKeywords: [], titleKeywords: [] }) }, BLOCKED);
  assert.equal(rules.filter((r) => r.condition.requestDomains).length, 0);
  assert.equal(rules.filter((r) => r.condition.regexFilter).length, 2);
});

test('title keywords produce no network rules', () => {
  const rules = buildDnrRules({ mode: 'online', compiled: compileRules({
    webBlockActive: true, domains: [], urlPatterns: [], urlKeywords: [], titleKeywords: ['trailer'] }) }, BLOCKED);
  assert.deepEqual(rules, []);
});

test('offline mode allows loopback and redirects every other web page', () => {
  const rules = buildDnrRules({ mode: 'offline', compiled }, BLOCKED);
  const allow = rules.find((r) => r.action.type === 'allow');
  const redirect = rules.find((r) => r.action.type === 'redirect');

  assert.ok(allow.priority > redirect.priority);
  assert.ok(new RegExp(LOCAL_REGEX).test('http://127.0.0.1:41927/api/rules'));
  assert.ok(new RegExp(LOCAL_REGEX).test('http://localhost/'));
  assert.ok(!new RegExp(LOCAL_REGEX).test('http://localhost.evil.com/'));
  assert.equal(substitute(redirect, 'https://example.com/a'), `${BLOCKED}?reason=offline#https://example.com/a`);
  assert.ok(rules.some((r) => r.action.type === 'block' && r.condition.resourceTypes.includes('sub_frame')));
});

test('unpaired mode fails closed like offline mode', () => {
  const redirect = buildDnrRules({ mode: 'unpaired', compiled: null }, BLOCKED).find((r) => r.action.type === 'redirect');
  assert.match(redirect.action.redirect.regexSubstitution, /reason=unpaired/);
});

test('starting with no known rules adds nothing', () => {
  assert.deepEqual(buildDnrRules({ mode: 'starting', compiled: null }, BLOCKED), []);
});
