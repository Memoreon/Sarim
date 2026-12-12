import { formatDuration, lockCaption, primaryLock, remainingSeconds, summarizeRules } from './display.js';
import { MARK_SVG, incognitoNoun, send, wireIncognitoButton, wirePairForm } from '../ui/common.js';
import { currentLang, fillKey, initI18n, onLangChange, t, wireLangToggle } from './i18n.js';

const $ = (id) => document.getElementById(id);
let latest = null;

await initI18n();
$('mark').insertAdjacentHTML('afterbegin', MARK_SVG);
wireLangToggle($('lang-toggle'));
wireIncognitoButton($('incognito-button'));
wirePairForm($('pair-form'), (state) => { latest = state; render(); });
onLangChange(() => render());

function render() {
  if (!latest) return;
  const lang = currentLang();
  const { mode, response } = latest;

  const active = mode === 'online' && response?.webBlockActive;
  const lock = mode === 'online' ? primaryLock(response?.activeLocks) : null;
  const left = lock ? remainingSeconds(lock, latest.receivedAt) : null;

  // Pill: the connection state (colour and words agree). A strict lock is shown by the crimson hero + headline.
  $('status').dataset.mode = mode;
  $('status').textContent = t(`status.${mode}`);

  $('offline').hidden = mode !== 'offline';
  $('pair').hidden = mode !== 'unpaired';

  $('countdown').hidden = !(lock && left != null);
  if (lock && left != null) {
    $('clock').textContent = formatDuration(left, lang);
    $('clock-caption').textContent = lockCaption(lock, lang);
  }

  let headline;
  if (mode === 'offline' || mode === 'unpaired') headline = t('popup.allBlocked');
  else if (mode === 'starting') headline = t('popup.checking');
  else if (lock?.type === 'restart') headline = lockCaption(lock, lang);
  else if (active && lock) headline = t('popup.locked');
  else if (active) headline = t('popup.active');
  else headline = t('popup.idle');
  $('headline').textContent = headline;
  $('now').dataset.state = mode !== 'online' ? 'offline' : lock ? 'locked' : active ? 'active' : 'idle';

  let summary = '';
  if (active) summary = `${summarizeRules(response, lang)} ${lock ? '' : t('popup.stopInApp')}`;
  else if (mode === 'online') summary = t('popup.idleDetail');
  $('summary').textContent = summary.trim();

  const needsIncognito = !latest.incognitoAllowed;
  $('incognito').hidden = !needsIncognito;
  if (needsIncognito) {
    const noun = incognitoNoun(latest.browser);
    fillKey($('incognito-title'), 'incognito.title', noun);
    fillKey($('incognito-detail'), 'incognito.popupDetail', noun);
  }

  $('foot').textContent = mode === 'online'
    ? t(latest.tokenSource === 'managed' ? 'popup.footManaged' : 'popup.footPasted')
    : '';
}

async function refresh() {
  latest = await send({ type: 'getState' });
  render();
}

refresh().catch(() => {});
setInterval(() => refresh().catch(() => {}), 1000);
