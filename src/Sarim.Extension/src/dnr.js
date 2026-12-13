// Builds declarativeNetRequest dynamic rules from the compiled rule set. DNR blocks pages before any
// byte loads; the service worker's tab checks (rules.js decide) cover SPA navigations and titles.
//
// Chromium caps an extension at 1000 regex rules (MAX_NUMBER_OF_REGEX_RULES); past it the whole bulk
// update fails. Plain domains therefore share requestDomains rules (one catch-all regex in total, only
// so the redirect can carry the original address), and per-rule regexes are kept for wildcard domains,
// path patterns and keywords.

import { isPlainDomain } from './rules.js';

export const LOCAL_REGEX = '^https?://(?:localhost|127\\.\\d{1,3}\\.\\d{1,3}\\.\\d{1,3}|\\[::1\\])(?::\\d+)?(?:[/?#].*)?$';

const RULE_PRIORITY = 1;
const ALLOW_PRIORITY = 2;
const ANY_WEB_URL = '^https?://.*$';

function redirectTo(blockedBase, reason, rule) {
  const query = new URLSearchParams({ reason });
  if (rule) query.set('rule', rule);
  // \0 is the whole matched URL; every regex here matches the full address.
  return { type: 'redirect', redirect: { regexSubstitution: `${blockedBase}?${query}#\\0` } };
}

function condition(regexFilter, resourceType) {
  return { regexFilter, resourceTypes: [resourceType], isUrlFilterCaseSensitive: false };
}

/** @param state {{mode: string, compiled: ReturnType<import('./rules.js').compileRules> | null}} */
export function buildDnrRules(state, blockedBase) {
  let id = 1;
  const rules = [];

  if (state.mode === 'offline' || state.mode === 'unpaired') {
    const everything = ANY_WEB_URL;
    rules.push(
      { id: id++, priority: ALLOW_PRIORITY, action: { type: 'allow' }, condition: { ...condition(LOCAL_REGEX, 'main_frame'), resourceTypes: ['main_frame', 'sub_frame'] } },
      { id: id++, priority: RULE_PRIORITY, action: redirectTo(blockedBase, state.mode, null), condition: condition(everything, 'main_frame') },
      { id: id++, priority: RULE_PRIORITY, action: { type: 'block' }, condition: condition(everything, 'sub_frame') },
    );
    return rules;
  }

  const urlRules = state.compiled?.url ?? [];
  const plainDomains = [...new Set(urlRules.filter((r) => r.reason === 'domain' && isPlainDomain(r.rule)).map((r) => r.rule))];
  if (plainDomains.length > 0) {
    // requestDomains also matches subdomains. The blocked page asks the worker which rule matched.
    rules.push(
      { id: id++, priority: RULE_PRIORITY, action: redirectTo(blockedBase, 'domain', null),
        condition: { ...condition(ANY_WEB_URL, 'main_frame'), requestDomains: plainDomains } },
      { id: id++, priority: RULE_PRIORITY, action: { type: 'block' },
        condition: { requestDomains: plainDomains, resourceTypes: ['sub_frame'], isUrlFilterCaseSensitive: false } },
    );
  }

  for (const r of urlRules) {
    if (r.reason === 'domain' && isPlainDomain(r.rule)) continue;
    rules.push(
      { id: id++, priority: RULE_PRIORITY, action: redirectTo(blockedBase, r.reason, r.rule), condition: condition(r.source, 'main_frame') },
      { id: id++, priority: RULE_PRIORITY, action: { type: 'block' }, condition: condition(r.source, 'sub_frame') },
    );
  }
  return rules;
}
