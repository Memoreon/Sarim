// Sarim service worker: talks to Sarim.Service on the loopback API, mirrors its rules into
// declarativeNetRequest, checks tabs (SPA navigations, titles) and fails closed when the service is gone.
import { compileRules, decide, blockedPageUrl, evaluateUrl, isWebUrl } from './rules.js';
import { buildDnrRules } from './dnr.js';

const API_BASE = 'http://127.0.0.1:41927';
const TOKEN_HEADER = 'X-Sarim-Token';
const POLL_MS = 2000;
const REQUEST_TIMEOUT_MS = 1500;
// Two missed polls (~4 s) before failing closed, so a service restart doesn't flash every tab.
const FAILURES_BEFORE_OFFLINE = 2;
const TOKEN_PATTERN = /^[A-Za-z0-9_-]{43,128}$/;
const BLOCKED_PAGE = chrome.runtime.getURL('blocked.html');

/** In-memory state; mirrored to storage.session (survives worker restarts) and storage.local (browser restarts). */
const state = {
  mode: 'starting',          // 'starting' | 'online' | 'offline' | 'unpaired'
  response: null,            // last GET /api/rules body
  compiled: null,
  receivedAt: 0,             // Date.now() when response arrived (for countdowns)
  lastContactAt: 0,
  failures: 0,
  heartbeat: { accepted: null, rejection: null },
  browser: 'chrome',
  incognitoAllowed: false,
  tokenSource: null,         // 'managed' | 'manual' | null
};

let token = null;
let loopTimer = null;
let tickRunning = false;
let appliedSignature = null;
let instanceId = null;

// ---------- startup ----------

const ready = init();

async function init() {
  state.browser = await detectBrowser();
  state.incognitoAllowed = await chrome.extension.isAllowedIncognitoAccess();

  const local = await chrome.storage.local.get(['lastResponse', 'lastMode', 'instanceId']);
  const session = await chrome.storage.session.get(['state']);
  instanceId = local.instanceId ?? crypto.randomUUID();
  if (!local.instanceId) await chrome.storage.local.set({ instanceId });

  const saved = session.state ?? (local.lastResponse ? { response: local.lastResponse, mode: local.lastMode } : null);
  if (saved?.response) {
    state.response = saved.response;
    state.compiled = compileRules(saved.response);
    state.receivedAt = saved.receivedAt ?? 0;
  }
  // Keep failing closed across restarts if that is where we left off; DNR rules persisted anyway.
  if (saved?.mode === 'offline' || saved?.mode === 'unpaired') state.mode = saved.mode;

  await loadToken();
  startLoop();
}

async function detectBrowser() {
  try {
    if (navigator.brave && (await navigator.brave.isBrave())) return 'brave';
  } catch { /* not Brave */ }
  const brands = navigator.userAgentData?.brands?.map((b) => b.brand) ?? [];
  if (brands.some((b) => /edge/i.test(b)) || /\bEdg\//.test(navigator.userAgent)) return 'edge';
  if (brands.some((b) => /brave/i.test(b))) return 'brave';
  return 'chrome';
}

/** Managed policy (written by Sarim.Service into HKLM) wins over a token pasted into the popup. */
async function loadToken() {
  let managed = null;
  try {
    managed = (await chrome.storage.managed.get('authToken')).authToken ?? null;
  } catch { /* no managed storage on this platform */ }
  if (managed && TOKEN_PATTERN.test(managed)) {
    token = managed;
    state.tokenSource = 'managed';
    return;
  }
  const { manualToken } = await chrome.storage.local.get('manualToken');
  token = manualToken && TOKEN_PATTERN.test(manualToken) ? manualToken : null;
  state.tokenSource = token ? 'manual' : null;
}

function startLoop() {
  if (loopTimer) return;
  loopTimer = setInterval(tick, POLL_MS);
  tick();
}

// ---------- polling ----------

async function request(path, init = {}) {
  const controller = new AbortController();
  const timeout = setTimeout(() => controller.abort(), REQUEST_TIMEOUT_MS);
  try {
    return await fetch(API_BASE + path, {
      ...init,
      cache: 'no-store',
      signal: controller.signal,
      headers: { ...init.headers, [TOKEN_HEADER]: token ?? '' },
    });
  } finally {
    clearTimeout(timeout);
  }
}

async function tick() {
  if (tickRunning) return;
  tickRunning = true;
  try {
    await ready;
    state.incognitoAllowed = await chrome.extension.isAllowedIncognitoAccess();
    if (!token) {
      await setMode('unpaired');
      return;
    }

    const [rules, beat] = await Promise.allSettled([
      request('/api/rules'),
      request('/api/heartbeat', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          browser: state.browser,
          extensionVersion: chrome.runtime.getManifest().version,
          incognitoAllowed: state.incognitoAllowed,
          instanceId,
        }),
      }),
    ]);

    if (rules.status === 'rejected') {
      state.failures++;
      if (state.failures >= FAILURES_BEFORE_OFFLINE) await setMode('offline');
      return;
    }

    const response = rules.value;
    if (response.status === 401) {
      state.failures = 0;
      state.lastContactAt = Date.now();
      await setMode('unpaired');
      return;
    }
    if (!response.ok) {
      state.failures++;
      if (state.failures >= FAILURES_BEFORE_OFFLINE) await setMode('offline');
      return;
    }

    state.failures = 0;
    state.lastContactAt = Date.now();
    state.response = await response.json();
    state.compiled = compileRules(state.response);
    state.receivedAt = Date.now();

    if (beat.status === 'fulfilled' && beat.value.ok) {
      const body = await beat.value.json();
      state.heartbeat = { accepted: body.accepted, rejection: body.rejection ?? null };
    }

    await setMode('online');
    await promptForIncognitoAccess();
  } catch (error) {
    console.error('Sarim tick failed', error);
  } finally {
    tickRunning = false;
  }
}

async function setMode(mode) {
  state.mode = mode;
  await applyEnforcement();
  await chrome.storage.session.set({ state: snapshot() });
  if (mode === 'online') await chrome.storage.local.set({ lastResponse: state.response, lastMode: mode });
  else if (mode !== 'starting') await chrome.storage.local.set({ lastMode: mode });
}

// ---------- enforcement ----------

async function applyEnforcement() {
  const signature = JSON.stringify([state.mode, state.compiled?.url.map((r) => r.source), state.compiled?.title.map((r) => r.rule)]);
  if (signature === appliedSignature) return;

  const addRules = buildDnrRules(state, BLOCKED_PAGE);
  const existing = await chrome.declarativeNetRequest.getDynamicRules();
  try {
    await chrome.declarativeNetRequest.updateDynamicRules({ removeRuleIds: existing.map((r) => r.id), addRules });
  } catch (error) {
    // A rule the browser rejects (e.g. an over-complex regex) must not disable the rest: add them one by one.
    console.warn('Bulk DNR update failed, adding rules individually', error);
    await chrome.declarativeNetRequest.updateDynamicRules({ removeRuleIds: existing.map((r) => r.id) });
    for (const rule of addRules) {
      try {
        await chrome.declarativeNetRequest.updateDynamicRules({ addRules: [rule] });
      } catch (ruleError) {
        console.warn('Skipped DNR rule; tab checks still enforce it', rule.condition.regexFilter, ruleError);
      }
    }
  }
  appliedSignature = signature;
  await sweepTabs();
}

async function sweepTabs() {
  const tabs = await chrome.tabs.query({});
  await Promise.all(tabs.map((tab) => enforceTab(tab.id, tab.url, tab.title, tab.pendingUrl)));
}

// tabId → { target, at }: redirects already sent, so repeated tab events don't restart the navigation.
const pendingRedirects = new Map();
const REDIRECT_DEBOUNCE_MS = 3000;

async function enforceTab(tabId, url, title, pendingUrl) {
  if (tabId == null || !url) return;
  // While the redirect is in flight the tab reports a "Loading chrome-extension://…/blocked.html?rule=…"
  // title. That text contains the rule itself, so judging it would redirect again and restart the load.
  if (pendingUrl?.startsWith(BLOCKED_PAGE)) return;
  const decision = decide(state, url, title);
  if (!decision) return;

  // Only a web address can be restored when the block ends; data:, blob: and view-source: pages can't be
  // navigated back to from an extension page (and a data: address can be megabytes long).
  const target = blockedPageUrl(BLOCKED_PAGE, decision, isWebUrl(url) ? url : null);
  const previous = pendingRedirects.get(tabId);
  if (previous && previous.target === target && Date.now() - previous.at < REDIRECT_DEBOUNCE_MS) return;
  pendingRedirects.set(tabId, { target, at: Date.now() });
  try {
    await chrome.tabs.update(tabId, { url: target });
  } catch { /* tab closed meanwhile */ }
}

chrome.tabs.onUpdated.addListener((tabId, changeInfo, tab) => {
  if (changeInfo.url?.startsWith(BLOCKED_PAGE)) pendingRedirects.delete(tabId); // arrived; judge later visits afresh
  if (changeInfo.url || changeInfo.title) ready.then(() => enforceTab(tabId, tab.url, tab.title, tab.pendingUrl));
});
chrome.tabs.onRemoved.addListener((tabId) => pendingRedirects.delete(tabId));

// ---------- incognito ----------

async function promptForIncognitoAccess() {
  if (state.incognitoAllowed || !state.response?.webBlockActive) return;
  const { incognitoPromptShown } = await chrome.storage.session.get('incognitoPromptShown');
  if (incognitoPromptShown) return;
  await chrome.storage.session.set({ incognitoPromptShown: true });
  await openExtensionSettings();
}

function openExtensionSettings() {
  return chrome.tabs.create({ url: `chrome://extensions/?id=${chrome.runtime.id}` });
}

// ---------- messages from popup.html / blocked.html ----------

function snapshot() {
  return {
    mode: state.mode,
    response: state.response,
    receivedAt: state.receivedAt,
    lastContactAt: state.lastContactAt,
    heartbeat: state.heartbeat,
    browser: state.browser,
    incognitoAllowed: state.incognitoAllowed,
    tokenSource: state.tokenSource,
  };
}

/**
 * What should blocked.html do now? Lets it restore the original page once its block ends, or switch its
 * explanation (e.g. from "service offline" to the rule that still applies).
 */
function checkBlocked({ url, reason, rule }) {
  if (state.mode === 'offline' || state.mode === 'unpaired') return { blocked: true, decision: { reason: state.mode, rule: null } };
  if (state.mode === 'starting') return { blocked: true, decision: { reason, rule } };
  if (reason === 'title' && state.compiled?.title.some((r) => r.rule === rule)) return { blocked: true, decision: { reason, rule } };
  const decision = evaluateUrl(state.compiled, url);
  return { blocked: !!decision, decision };
}

async function handleMessage(message) {
  await ready;
  switch (message?.type) {
    case 'getState':
      return snapshot();
    case 'checkBlocked':
      return { ...checkBlocked(message), state: snapshot() };
    case 'setToken': {
      const value = String(message.token ?? '').trim();
      if (!TOKEN_PATTERN.test(value)) return { ok: false, error: 'invalid' };
      await chrome.storage.local.set({ manualToken: value });
      await loadToken();
      appliedSignature = null;
      await tick();
      return { ok: state.mode === 'online', state: snapshot() };
    }
    case 'openExtensionSettings':
      await openExtensionSettings();
      return { ok: true };
    default:
      return { ok: false, error: 'unknown_message' };
  }
}

chrome.runtime.onMessage.addListener((message, sender, sendResponse) => {
  if (sender.id !== chrome.runtime.id) return false;
  handleMessage(message).then(sendResponse, (error) => sendResponse({ ok: false, error: String(error) }));
  return true; // async response
});

// ---------- lifetime ----------

chrome.storage.onChanged.addListener((changes, area) => {
  if (area === 'managed' || (area === 'local' && changes.manualToken)) {
    loadToken().then(() => tick());
  }
});

// The worker is suspended when idle; this alarm (and the browser starting) brings the poll loop back.
chrome.alarms.create('sarim-keepalive', { periodInMinutes: 0.5 });
chrome.alarms.onAlarm.addListener(() => ready.then(startLoop));
chrome.runtime.onStartup.addListener(() => ready.then(startLoop));
chrome.runtime.onInstalled.addListener(() => ready.then(startLoop));
