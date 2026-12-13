// End-to-end check: real Sarim.Service (Debug build, temp data folder) + the unpacked extension in a
// real Chromium browser (Brave/Chrome/Edge, whichever is installed) driven by playwright-core.
//
//   cd tests/Sarim.Extension.Tests && npm install && npm run e2e
//
// Safety: refuses to run elevated (the Debug service would then really write browser policies to HKLM),
// uses a throw-away browser profile, a temp database/hosts copy and a private pipe name. The Debug build
// never kills browsers (CLAUDE.md §4).
import { spawn, execFileSync } from 'node:child_process';
import { createServer } from 'node:http';
import { existsSync, mkdirSync, readFileSync, rmSync } from 'node:fs';
import net from 'node:net';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright-core';

// The popup speaks Arabic by default (uiLang unset); English if the toggle was used.
const CONNECTED = ['متصل', 'Connected'];

const here = path.dirname(fileURLToPath(import.meta.url));
const repo = path.resolve(here, '..', '..', '..');
const extensionDir = path.join(repo, 'src', 'Sarim.Extension');
const serviceDir = path.join(repo, 'src', 'Sarim.Service', 'bin', 'Debug', 'net10.0-windows');
const EXPECTED_ID = 'nchhojnakfljknoeapdbdifkhlfbekee';
const API = 'http://127.0.0.1:41927';

const runId = `${Date.now()}`;
const work = path.join(os.tmpdir(), 'sarim-e2e', runId);
const shots = process.env.SARIM_E2E_SCREENSHOTS ?? path.join(work, 'screenshots');
const pipeName = `Sarim_E2E_${runId}`;
mkdirSync(shots, { recursive: true });

const results = [];
function check(name, ok, detail = '') {
  results.push({ name, ok });
  console.log(`${ok ? 'PASS' : 'FAIL'}  ${name}${detail ? `  (${detail})` : ''}`);
}
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
async function until(fn, timeoutMs, stepMs = 200) {
  const end = Date.now() + timeoutMs;
  while (Date.now() < end) {
    try {
      const value = await fn();
      if (value) return value;
    } catch { /* retry */ }
    await sleep(stepMs);
  }
  return null;
}

// ---------- preconditions ----------

try {
  execFileSync('net', ['session'], { stdio: 'ignore' });
  if (!process.argv.includes('--allow-elevated')) {
    console.error('Refusing to run elevated: the Debug service would write real browser policies. Use a normal shell.');
    process.exit(2);
  }
} catch { /* not elevated: good */ }

function findBrowser() {
  const candidates = [
    process.env.SARIM_E2E_BROWSER,
    'C:/Program Files/BraveSoftware/Brave-Browser/Application/brave.exe',
    'C:/Program Files/Google/Chrome/Application/chrome.exe',
    `${process.env.LOCALAPPDATA}/Google/Chrome/Application/chrome.exe`,
    'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe',
    'C:/Program Files/Microsoft/Edge/Application/msedge.exe',
  ];
  return candidates.find((p) => p && existsSync(p));
}
const browserPath = findBrowser();
if (!browserPath) {
  console.error('No Chromium browser found. Set SARIM_E2E_BROWSER to brave.exe/chrome.exe/msedge.exe.');
  process.exit(2);
}
if (!existsSync(path.join(serviceDir, 'Sarim.Service.dll'))) {
  console.error(`Build the service first: dotnet build (missing ${serviceDir}).`);
  process.exit(2);
}

// ---------- Sarim.Service ----------

let service = null;
function startService() {
  service = spawn('dotnet', [
    'Sarim.Service.dll',
    `--Sarim:DataDirectory=${path.join(work, 'data')}`,
    `--Sarim:HostsFilePath=${path.join(work, 'data', 'hosts')}`,
    `--Sarim:PipeName=${pipeName}`,
    '--Sarim:PublishExtensionPolicy=false',
  ], { cwd: serviceDir, env: { ...process.env, DOTNET_ENVIRONMENT: 'Development' }, stdio: ['ignore', 'pipe', 'pipe'] });
  service.stdout.on('data', (d) => process.env.SARIM_E2E_VERBOSE && process.stdout.write(`[service] ${d}`));
  service.stderr.on('data', (d) => process.stderr.write(`[service] ${d}`));
  return until(async () => (await fetch(`${API}/api/rules`)).status === 401, 20000);
}
async function stopService() {
  if (!service) return;
  const exited = new Promise((r) => service.once('exit', r));
  service.kill();
  await exited;
  service = null;
  await until(async () => { try { await fetch(`${API}/api/rules`); return false; } catch { return true; } }, 5000);
}

/** Named-pipe IPC: 4-byte little-endian length + UTF-8 JSON, one request per connection. */
function ipc(command, payload) {
  return new Promise((resolve, reject) => {
    const socket = net.connect(`\\\\.\\pipe\\${pipeName}`);
    const body = Buffer.from(JSON.stringify({ command, payload, requestId: crypto.randomUUID() }));
    const header = Buffer.alloc(4);
    header.writeInt32LE(body.length);
    let received = Buffer.alloc(0);
    socket.on('connect', () => socket.write(Buffer.concat([header, body])));
    socket.on('data', (chunk) => {
      received = Buffer.concat([received, chunk]);
      if (received.length >= 4 && received.length >= 4 + received.readInt32LE(0)) {
        const response = JSON.parse(received.subarray(4, 4 + received.readInt32LE(0)).toString('utf8'));
        socket.end();
        response.success ? resolve(response.payload) : reject(new Error(`${command}: ${response.error}`));
      }
    });
    socket.on('error', reject);
  });
}

// ---------- local test websites (*.test → 127.0.0.1) ----------

const web = createServer((req, res) => {
  const host = (req.headers.host ?? '').split(':')[0];
  const title = req.url.includes('trailer') ? 'Official trailer' : `Test page ${host}${req.url}`;
  res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' });
  res.end(`<!doctype html><title>${title}</title><h1>${host}${req.url}</h1>`);
});
await new Promise((r) => web.listen(0, '127.0.0.1', r));
const port = web.address().port;
const site = (host, p = '/') => `http://${host}:${port}${p}`;

// ---------- run ----------

let context;
try {
  check('service starts and requires the token', !!(await startService()));
  const token = readFileSync(path.join(work, 'data', 'auth.token'), 'utf8').trim();

  const list = await ipc('blocklists.create', { name: 'E2E distractions' });
  for (const [type, value] of [['domain', 'social.test'], ['urlPattern', 'video.test/shorts/*'], ['urlKeyword', 'casino'], ['titleKeyword', 'trailer']]) {
    await ipc('rules.add', { blockListId: list.id, type, value });
  }
  await ipc('blocklists.enable', { id: list.id, enabled: true });
  await ipc('locks.create', { type: 'timer', blockListId: list.id, durationSeconds: 2 * 3600 + 15 * 60 });

  const rules = await (await fetch(`${API}/api/rules`, { headers: { 'X-Sarim-Token': token } })).json();
  check('GET /api/rules serves the seeded rules', rules.webBlockActive && rules.domains.includes('social.test') && rules.activeLocks.length === 1);

  context = await chromium.launchPersistentContext(path.join(work, 'profile'), {
    executablePath: browserPath,
    headless: !process.env.HEADED,
    viewport: { width: 1280, height: 860 },
    args: [
      `--disable-extensions-except=${extensionDir}`,
      `--load-extension=${extensionDir}`,
      `--host-resolver-rules=MAP *.test 127.0.0.1`,
      '--no-first-run',
      '--no-default-browser-check',
    ],
  });

  let worker = context.serviceWorkers().find((w) => w.url().startsWith('chrome-extension://'))
    ?? await context.waitForEvent('serviceworker', { timeout: 15000 });
  const extensionId = new URL(worker.url()).host;
  check('extension loads with the fixed ID from manifest "key"', extensionId === EXPECTED_ID, extensionId);

  // Before pairing the extension fails closed.
  let page = await context.newPage();
  const goto = async (url) => {
    try { await page.goto(url, { waitUntil: 'commit', timeout: 10000 }); } catch { /* redirected to the extension */ }
  };
  const blockedReason = async () => {
    await page.waitForURL(/blocked\.html/, { timeout: 8000 }).catch(() => {});
    const url = page.url();
    return url.includes('blocked.html') ? new URL(url).searchParams.get('reason') : null;
  };

  await until(async () => (await worker.evaluate(() => chrome.storage.session.get('state'))).state?.mode === 'unpaired', 8000);
  await goto(site('video.test'));
  check('unpaired extension blocks every site (fail closed)', (await blockedReason()) === 'unpaired');
  await page.waitForLoadState('load');
  await page.screenshot({ path: path.join(shots, 'blocked-unpaired.png') });

  // Pair through the blocked page form, exactly as a user would.
  await page.fill('#pair-form input', token);
  await page.click('#pair-form button[type="submit"]');
  await page.waitForURL(site('video.test'), { timeout: 8000 }).catch(() => {});
  check('pasting the key connects and restores the page', page.url() === site('video.test'), page.url());

  await goto(site('social.test', '/feed'));
  check('domain rule redirects to blocked.html', (await blockedReason()) === 'domain');
  await page.waitForSelector('#countdown:not([hidden])', { timeout: 5000 }).catch(() => {});
  const clockText = await page.textContent('#clock');
  check('blocked page shows the lock countdown', /^2:1\d:\d\d$/.test(clockText ?? ''), clockText);
  check('blocked page carries the original address', (await page.textContent('#address')) === site('social.test', '/feed'));
  // SEC-017: only blocked.html is web accessible; its own CSS and bundled font must still load on the extension origin.
  const styled = await page.evaluate(async () => {
    await document.fonts.ready;
    const sheets = [...document.styleSheets].filter((s) => { try { return s.cssRules.length > 0; } catch { return false; } });
    return { sheets: sheets.length, font: document.fonts.check('16px "IBM Plex Sans Arabic"'),
      family: getComputedStyle(document.body).fontFamily };
  });
  check('blocked page loads its stylesheets and bundled font', styled.sheets === 3 && styled.font && /IBM Plex Sans Arabic/.test(styled.family),
    JSON.stringify(styled));
  await page.screenshot({ path: path.join(shots, 'blocked-domain.png') });

  await goto(site('www.social.test'));
  check('domain rule covers subdomains', (await blockedReason()) === 'domain');

  await goto(site('video.test'));
  await page.waitForLoadState('load');
  check('site root stays reachable when only a path is blocked', page.url() === site('video.test'));

  await goto(site('video.test', '/shorts/abc'));
  check('path pattern video.test/shorts/* is blocked', (await blockedReason()) === 'pattern');
  await page.screenshot({ path: path.join(shots, 'blocked-pattern.png') });

  await goto(site('video.test', '/watch'));
  await page.waitForLoadState('load');
  await page.evaluate(() => history.pushState({}, '', '/shorts/spa'));
  check('in-page (SPA) navigation to a blocked path is caught', (await blockedReason()) === 'pattern');

  await goto(site('news.test', '/best-casino-games'));
  check('URL keyword is blocked', (await blockedReason()) === 'keyword');

  await goto(site('news.test', '/movie-trailer-page'));
  // The URL also contains "trailer", but only as a title keyword, so the title check must fire.
  check('page-title keyword is blocked', (await blockedReason()) === 'title', page.url());

  // Incognito access is off for an unpacked extension: heartbeats are rejected and the user is told.
  const settingsTab = await until(() => context.pages().find((p) => p.url().includes('extensions')), 6000);
  check('extension opens its settings when incognito access is missing during a block', !!settingsTab);
  const status1 = await ipc('status.get');
  check('heartbeat without incognito access does not count', !status1.browsers.some((b) => b.connected));

  const popup = await context.newPage();
  await popup.setViewportSize({ width: 340, height: 600 });
  await popup.goto(`chrome-extension://${extensionId}/popup.html`);
  await popup.waitForFunction(() => document.getElementById('status').dataset.mode === 'online', null, { timeout: 8000 }).catch(() => {});
  check('popup shows Connected (Arabic by default)', CONNECTED.includes(await popup.textContent('#status')));
  check('popup shows the incognito prompt', await popup.isVisible('#incognito'));
  check('popup shows the countdown', await popup.isVisible('#countdown'));
  await popup.screenshot({ path: path.join(shots, 'popup.png'), fullPage: true });

  // Turn on "Allow in Incognito" the way a user would; the extension reloads and heartbeats count.
  const ext = settingsTab ?? await context.newPage();
  await ext.goto(`chrome://extensions/?id=${extensionId}`);
  // Unpacked extensions only survive a reload with Developer mode on (as when a developer loads it).
  const devMode = ext.locator('#devMode');
  if ((await devMode.getAttribute('aria-pressed')) !== 'true') await devMode.click({ timeout: 8000 });
  await ext.locator('#allow-incognito').click({ timeout: 8000 });
  // Toggling reloads the extension: its pages close and a new service worker starts.
  const reloaded = await until(async () => {
    const w = context.serviceWorkers().find((sw) => sw.url().startsWith(`chrome-extension://${extensionId}/`));
    return w && (await w.evaluate(() => chrome.extension.isAllowedIncognitoAccess())) ? w : null;
  }, 10000);
  check('"Allow in Incognito" switched on and extension reloaded', !!reloaded);
  const status2 = await until(async () => {
    const s = await ipc('status.get');
    return s.browsers.find((b) => b.connected) ? s : null;
  }, 10000);
  check('heartbeat reaches the service once incognito access is on', !!status2, status2?.browsers.map((b) => `${b.browser}:${b.connected}`).join(','));

  const popup2 = await context.newPage();
  await popup2.setViewportSize({ width: 340, height: 600 });
  await popup2.goto(`chrome-extension://${extensionId}/popup.html`);
  await popup2.waitForFunction(() => document.getElementById('status').dataset.mode === 'online', null, { timeout: 8000 }).catch(() => {});
  check('popup hides the incognito prompt once allowed', CONNECTED.includes(await popup2.textContent('#status')) && !(await popup2.isVisible('#incognito')));
  await popup2.screenshot({ path: path.join(shots, 'popup-allowed.png'), fullPage: true });
  await popup2.close();

  // Extension pages (including the blocked tab) closed when the extension reloaded.
  if (page.isClosed()) page = await context.newPage();

  // Dark mode + narrow screen render.
  await goto(site('social.test'));
  await blockedReason();
  await page.emulateMedia({ colorScheme: 'dark' });
  await page.screenshot({ path: path.join(shots, 'blocked-domain-dark.png') });
  await page.setViewportSize({ width: 390, height: 844 });
  await page.screenshot({ path: path.join(shots, 'blocked-domain-narrow.png') });
  await page.setViewportSize({ width: 1280, height: 860 });
  await page.emulateMedia({ colorScheme: 'light' });

  // Fail closed when the service disappears, and recover when it returns.
  await stopService();
  await sleep(5500);
  await goto(site('video.test', '/after-crash'));
  check('service down: ordinary sites are blocked (fail closed)', (await blockedReason()) === 'offline');
  await page.waitForLoadState('load');
  await page.screenshot({ path: path.join(shots, 'blocked-offline.png') });

  const local = await context.newPage();
  await local.goto(`http://127.0.0.1:${port}/local`).catch(() => {});
  check('service down: loopback pages stay reachable', local.url() === `http://127.0.0.1:${port}/local`);
  await local.close();

  check('service restarts', !!(await startService()));
  await page.waitForURL(site('video.test', '/after-crash'), { timeout: 10000 }).catch(() => {});
  check('blocked tab returns to its page once the service is back', page.url() === site('video.test', '/after-crash'), page.url());
  await goto(site('social.test'));
  check('rules apply again after the service restarts', (await blockedReason()) === 'domain');
} catch (error) {
  console.error(error);
  check('e2e run completed without errors', false, error.message);
} finally {
  await context?.close().catch(() => {});
  await stopService().catch(() => {});
  web.close();
  rmSync(path.join(work, 'profile'), { recursive: true, force: true });
}

const failed = results.filter((r) => !r.ok).length;
console.log(`\n${results.length - failed}/${results.length} checks passed. Screenshots: ${shots}`);
process.exit(failed ? 1 : 0);
