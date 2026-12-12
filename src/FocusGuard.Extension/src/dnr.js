// Builds declarativeNetRequest dynamic rules from the compiled rule set. DNR blocks pages before any
// byte loads; the service worker's tab checks (rules.js decide) cover SPA navigations and titles.

export const LOCAL_REGEX = '^https?://(?:localhost|127\\.\\d{1,3}\\.\\d{1,3}\\.\\d{1,3}|\\[::1\\])(?::\\d+)?(?:[/?#].*)?$';

const RULE_PRIORITY = 1;
const ALLOW_PRIORITY = 2;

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
    const everything = '^https?://.*$';
    rules.push(
      { id: id++, priority: ALLOW_PRIORITY, action: { type: 'allow' }, condition: { ...condition(LOCAL_REGEX, 'main_frame'), resourceTypes: ['main_frame', 'sub_frame'] } },
      { id: id++, priority: RULE_PRIORITY, action: redirectTo(blockedBase, state.mode, null), condition: condition(everything, 'main_frame') },
      { id: id++, priority: RULE_PRIORITY, action: { type: 'block' }, condition: condition(everything, 'sub_frame') },
    );
    return rules;
  }

  for (const r of state.compiled?.url ?? []) {
    rules.push(
      { id: id++, priority: RULE_PRIORITY, action: redirectTo(blockedBase, r.reason, r.rule), condition: condition(r.source, 'main_frame') },
      { id: id++, priority: RULE_PRIORITY, action: { type: 'block' }, condition: condition(r.source, 'sub_frame') },
    );
  }
  return rules;
}
