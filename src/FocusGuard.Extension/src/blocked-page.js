import { describeBlock, formatDuration, lockCaption, primaryLock, quoteFor, remainingSeconds } from './display.js';
import { MARK_SVG, incognitoNoun, send, wireIncognitoButton, wirePairForm } from '../ui/common.js';
import { currentLang, fill, fillKey, initI18n, onLangChange, t, wireLangToggle } from './i18n.js';

const params = new URLSearchParams(location.search);
const originalUrl = location.hash.slice(1);
let decision = { reason: params.get('reason') ?? 'domain', rule: params.get('rule') };
let latest = null;

const $ = (id) => document.getElementById(id);
const sheet = document.querySelector('.sheet');
const quoteSeed = Math.floor(Date.now() / 3_600_000); // changes hourly, stable across reloads

await initI18n();
$('mark').insertAdjacentHTML('afterbegin', MARK_SVG);
wireLangToggle($('lang-toggle'));
wireIncognitoButton($('incognito-button'));
wirePairForm($('pair-form'), () => refresh());

if (originalUrl) {
  $('address').textContent = originalUrl;
  $('address').title = originalUrl;
  $('address-row').hidden = false;
}

function renderQuote() {
  const quote = quoteFor(quoteSeed, currentLang());
  $('quote-text').textContent = quote.text;
  $('quote-author').textContent = quote.author;
}

function renderReason() {
  const { title, parts } = describeBlock(decision.reason, decision.rule, originalUrl, currentLang());
  fill($('title'), parts.title.tpl, parts.title.args);
  fill($('detail'), parts.detail.tpl, parts.detail.args);
  document.title = t('block.pageTitle', title.replace(/[\u2066\u2069]/g, ''));
  const closed = decision.reason === 'offline' || decision.reason === 'unpaired';
  sheet.classList.toggle('closed', closed);
  $('pair').hidden = decision.reason !== 'unpaired';
}

function renderClock() {
  const lang = currentLang();
  const online = latest?.mode === 'online' || latest?.mode === 'starting';
  const lock = online ? primaryLock(latest?.response?.activeLocks) : null;
  const left = lock ? remainingSeconds(lock, latest.receivedAt) : null;

  const caption = $('clock-caption');
  if (lock && lock.type === 'restart') {
    $('clock').hidden = true;
    caption.textContent = lockCaption(lock, lang);
    caption.classList.add('only');
  } else if (left != null) {
    $('clock').hidden = false;
    $('clock').textContent = formatDuration(left, lang);
    caption.textContent = lockCaption(lock, lang);
    caption.classList.remove('only');
  }
  const showClock = !!lock && (lock.type === 'restart' || left != null);
  $('countdown').hidden = !showClock;
  sheet.classList.toggle('no-clock', !showClock);
  $('card').classList.toggle('locked', !!lock);
}

function renderIncognito() {
  const needed = latest && !latest.incognitoAllowed && latest.response?.webBlockActive;
  $('incognito').hidden = !needed;
  if (!needed) return;
  const noun = incognitoNoun(latest.browser);
  fillKey($('incognito-title'), 'incognito.title', noun);
  fillKey($('incognito-detail'), 'incognito.blockedDetail', noun);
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

onLangChange(() => {
  renderQuote();
  renderReason();
  renderIncognito();
  renderClock();
});

renderQuote();
renderReason();
renderClock();
refresh().catch(() => {});
setInterval(() => refresh().catch(() => {}), 1000);
