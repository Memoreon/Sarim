// Pure rule logic shared by the service worker, the DNR rule builder and the extension pages.
// Every rule compiles to one regular expression whose source is valid in both JavaScript and RE2
// (declarativeNetRequest's regex engine), so the pre-load DNR block and the in-tab check agree.

const SCHEME = '^https?://(?:[^/?#@]*@)?';
const HOST_CHARS = '[^/?#:@]';

export function escapeRegex(text) {
  return text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
}

/**
 * Host part of a rule ("reddit.com", "*.tumblr.com") → regex that also accepts subdomains and the
 * fully-qualified form with a trailing dot ("reddit.com."), which browsers resolve to the same site.
 */
function hostRegex(host) {
  const parts = host.split('*').map(escapeRegex);
  return `(?:${HOST_CHARS}*\\.)?${parts.join(`${HOST_CHARS}*`)}\\.?(?::\\d+)?`;
}

/** A domain rule without wildcards: DNR can match it with requestDomains instead of a regex. */
export function isPlainDomain(rule) {
  return /^[a-z0-9-]+(?:\.[a-z0-9-]+)*$/.test(rule);
}

export function domainRegexSource(domain) {
  return `${SCHEME}${hostRegex(domain)}(?:[/?#].*)?$`;
}

/**
 * "youtube.com/shorts/*" → host youtube.com (and subdomains), path prefix /shorts/.
 * "*" matches any run of characters; the path is a prefix match.
 */
export function patternRegexSource(pattern) {
  const slash = pattern.indexOf('/');
  if (slash < 0) return domainRegexSource(pattern);
  const host = pattern.slice(0, slash);
  const path = pattern.slice(slash).split('*').map(escapeRegex).join('.*');
  return `${SCHEME}${hostRegex(host)}${path}.*$`;
}

export function keywordRegexSource(keyword) {
  return `^https?://.*${escapeRegex(keyword)}.*$`;
}

function compileOne(reason, rule, source) {
  return { reason, rule, source, re: new RegExp(source, 'i') };
}

/** Turns a GET /api/rules response into matchers. Order matters: the first match is reported. */
export function compileRules(response) {
  if (!response || !response.webBlockActive) return { url: [], title: [] };
  const lower = (list) => (list ?? []).map((v) => String(v).trim().toLowerCase()).filter(Boolean);
  return {
    url: [
      ...lower(response.domains).map((d) => compileOne('domain', d, domainRegexSource(d))),
      ...lower(response.urlPatterns).map((p) => compileOne('pattern', p, patternRegexSource(p))),
      ...lower(response.urlKeywords).map((k) => compileOne('keyword', k, keywordRegexSource(k))),
    ],
    title: lower(response.titleKeywords).map((k) => ({ reason: 'title', rule: k })),
  };
}

export function isWebUrl(url) {
  return /^https?:\/\//i.test(url ?? '');
}

// Browser and extension UI (settings, history, our own blocked page): never judged. Anything else that
// is not http(s) — view-source:, blob:, data:, file: — still has a page title worth checking.
const INTERNAL_SCHEME = /^(?:chrome|chrome-extension|chrome-untrusted|chrome-search|devtools|edge|brave|opera|vivaldi|about|extension|moz-extension):/i;

export function isBrowserInternalUrl(url) {
  return INTERNAL_SCHEME.test(url ?? '');
}

export function isLocalUrl(url) {
  try {
    const host = new URL(url).hostname;
    return host === 'localhost' || host === '[::1]' || /^127\.\d{1,3}\.\d{1,3}\.\d{1,3}$/.test(host);
  } catch {
    return false;
  }
}

export function evaluateUrl(compiled, url) {
  if (!compiled || !isWebUrl(url)) return null;
  const hit = compiled.url.find((r) => r.re.test(url));
  return hit ? { reason: hit.reason, rule: hit.rule } : null;
}

export function evaluateTitle(compiled, title) {
  if (!compiled || !title) return null;
  const lower = title.toLowerCase();
  const hit = compiled.title.find((r) => lower.includes(r.rule));
  return hit ? { reason: 'title', rule: hit.rule } : null;
}

/**
 * Should this tab be blocked? mode is 'online' | 'offline' | 'unpaired' | 'starting'.
 * Offline and unpaired fail closed: every non-local web page is blocked until the service answers.
 */
export function decide(state, url, title) {
  if (!url || isBrowserInternalUrl(url)) return null;
  if (!isWebUrl(url)) {
    // Not a web address, so neither URL rules nor the fail-closed web block apply, but a title
    // keyword must still catch e.g. view-source:, blob: and data: pages.
    return state.mode === 'offline' || state.mode === 'unpaired' ? null : evaluateTitle(state.compiled, title);
  }
  if (state.mode === 'offline' || state.mode === 'unpaired') {
    return isLocalUrl(url) ? null : { reason: state.mode, rule: null };
  }
  return evaluateUrl(state.compiled, url) ?? evaluateTitle(state.compiled, title);
}

/** URL of the extension's blocked page; the original address travels in the fragment. */
export function blockedPageUrl(base, decision, originalUrl) {
  const query = new URLSearchParams({ reason: decision.reason });
  if (decision.rule) query.set('rule', decision.rule);
  return `${base}?${query}${originalUrl ? `#${originalUrl}` : ''}`;
}
