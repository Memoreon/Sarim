import { describeBlock, formatDuration, lockCaption, primaryLock, quoteFor, remainingSeconds } from './display.js';
import { MARK_SVG, incognitoNoun, send, wireIncognitoButton, wirePairForm } from '../ui/common.js';

const params = new URLSearchParams(location.search);
const originalUrl = location.hash.slice(1);
let decision = { reason: params.get('reason') ?? 'domain', rule: params.get('rule') };
let latest = null;

const $ = (id) => document.getElementById(id);
const sheet = document.querySelector('.sheet');

$('mark').insertAdjacentHTML('afterbegin', MARK_SVG);
const quote = quoteFor(Math.floor(Date.now() / 3_600_000)); // changes hourly, stable across reloads
$('quote-text').textContent = quote.text;
$('quote-author').textContent = quote.author;
wireIncognitoButton($('incognito-button'));
wirePairForm($('pair-form'), () => refresh());

if (originalUrl) {
  $('address').textContent = originalUrl;
  $('address').title = originalUrl;
  $('address').hidden = false;
}

function renderReason() {
  const { title, detail } = describeBlock(decision.reason, decision.rule, originalUrl);
  $('title').textContent = title;
  $('detail').textContent = detail;
  document.title = `${title} · FocusGuard`;
  const closed = decision.reason === 'offline' || decision.reason === 'unpaired';
  sheet.classList.toggle('closed', closed);
  $('pair').hidden = decision.reason !== 'unpaired';
}

function renderClock() {
  const online = latest?.mode === 'online' || latest?.mode === 'starting';
  const lock = online ? primaryLock(latest?.response?.activeLocks) : null;
  const left = lock ? remainingSeconds(lock, latest.receivedAt) : null;

  const caption = $('clock-caption');
  if (lock && lock.type === 'restart') {
    $('clock').hidden = true;
    caption.textContent = lockCaption(lock);
    caption.classList.add('only');
  } else if (left != null) {
    $('clock').hidden = false;
    $('clock').textContent = formatDuration(left);
    caption.textContent = lockCaption(lock);
    caption.classList.remove('only');
  }
  const showClock = !!lock && (lock.type === 'restart' || left != null);
  $('countdown').hidden = !showClock;
  sheet.classList.toggle('no-clock', !showClock);
}

function renderIncognito() {
  const needed = latest && !latest.incognitoAllowed && latest.response?.webBlockActive;
  $('incognito').hidden = !needed;
  if (!needed) return;
  const noun = incognitoNoun(latest.browser);
  $('incognito-title').textContent = `Turn on Allow in ${noun}`;
  $('incognito-detail').textContent =
    `FocusGuard can’t see ${noun} windows yet. While a block is running, the browser closes until this is switched on.`;
}

async function refresh() {
  if (!originalUrl) {
    latest = await send({ type: 'getState' });
  } else {
    const result = await send({ type: 'checkBlocked', url: originalUrl, ...decision });
    latest = result.state;
    if (!result.blocked) {
      location.replace(originalUrl); // the block ended or the service came back
      return;
    }
    if (result.decision && (result.decision.reason !== decision.reason || result.decision.rule !== decision.rule)) {
      decision = result.decision;
      renderReason();
    }
  }
  renderIncognito();
  renderClock();
}

renderReason();
renderClock();
refresh().catch(() => {});
setInterval(() => refresh().catch(() => {}), 1000);
