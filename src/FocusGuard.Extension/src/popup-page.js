import { formatDuration, lockCaption, primaryLock, remainingSeconds } from './display.js';
import { MARK_SVG, incognitoNoun, send, wireIncognitoButton, wirePairForm } from '../ui/common.js';

const $ = (id) => document.getElementById(id);
let latest = null;

$('mark').insertAdjacentHTML('afterbegin', MARK_SVG);
wireIncognitoButton($('incognito-button'));
wirePairForm($('pair-form'), (state) => { latest = state; render(); });

const STATUS = { online: 'Connected', offline: 'Service offline', unpaired: 'Not connected', starting: 'Connecting' };

function plural(n, one, many) {
  return `${n} ${n === 1 ? one : many}`;
}

function summarize(response) {
  const parts = [];
  if (response.domains?.length) parts.push(plural(response.domains.length, 'site', 'sites'));
  if (response.urlPatterns?.length) parts.push(plural(response.urlPatterns.length, 'page rule', 'page rules'));
  const keywords = (response.urlKeywords?.length ?? 0) + (response.titleKeywords?.length ?? 0);
  if (keywords) parts.push(plural(keywords, 'keyword', 'keywords'));
  if (parts.length === 0) return '';
  const list = parts.length > 1 ? `${parts.slice(0, -1).join(', ')} and ${parts.at(-1)}` : parts[0];
  return `Blocking ${list}.`;
}

function render() {
  if (!latest) return;
  const { mode, response } = latest;
  $('status').dataset.mode = mode;
  $('status').textContent = STATUS[mode] ?? mode;

  $('offline').hidden = mode !== 'offline';
  $('pair').hidden = mode !== 'unpaired';

  const active = mode === 'online' && response?.webBlockActive;
  const lock = mode === 'online' ? primaryLock(response?.activeLocks) : null;
  const left = lock ? remainingSeconds(lock, latest.receivedAt) : null;

  $('countdown').hidden = !(lock && left != null);
  if (lock && left != null) {
    $('clock').textContent = formatDuration(left);
    $('clock-caption').textContent = lockCaption(lock);
  }

  let headline;
  if (mode === 'offline') headline = 'Every website is blocked';
  else if (mode === 'unpaired') headline = 'Every website is blocked';
  else if (mode === 'starting') headline = 'Checking with FocusGuard';
  else if (lock?.type === 'restart') headline = lockCaption(lock);
  else if (active && lock) headline = 'Your block is locked';
  else if (active) headline = 'A block is running';
  else headline = 'Nothing is blocked right now';
  $('headline').textContent = headline;

  let summary = '';
  if (active) summary = summarize(response) + (lock ? '' : ' You can stop it in the FocusGuard app.');
  else if (mode === 'online') summary = 'Start a block from the FocusGuard app.';
  $('summary').textContent = summary.trim();

  const needsIncognito = !latest.incognitoAllowed;
  $('incognito').hidden = !needsIncognito;
  if (needsIncognito) {
    const noun = incognitoNoun(latest.browser);
    $('incognito-title').textContent = `Turn on Allow in ${noun}`;
    $('incognito-detail').textContent =
      `FocusGuard needs to run in ${noun} windows. During a block, the browser closes until this is on.`;
  }

  $('foot').textContent = mode === 'online'
    ? (latest.tokenSource === 'managed' ? 'Connected automatically by the FocusGuard service.' : 'Connected with a pasted key.')
    : '';
}

async function refresh() {
  latest = await send({ type: 'getState' });
  render();
}

refresh().catch(() => {});
setInterval(() => refresh().catch(() => {}), 1000);
