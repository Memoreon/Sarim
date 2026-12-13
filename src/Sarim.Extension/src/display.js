// Presentation helpers shared by blocked.html and popup.html. No DOM access here, so it is unit-testable.
// Every function takes the UI language ('ar' by default); copy lives in strings.js.
import { DEFAULT_LANG, format, normalizeLang, pluralKey, template, tr } from './strings.js';

/**
 * Countdown text, always Western digits and read LTR. English keeps "2d 04:00:05" for long locks; Arabic uses
 * total hours ("52:00:05"), so no Latin "d" sits inside Arabic text.
 */
export function formatDuration(totalSeconds, lang = DEFAULT_LANG) {
  const s = Math.max(0, Math.floor(totalSeconds));
  const days = Math.floor(s / 86400);
  const hours = Math.floor((s % 86400) / 3600);
  const minutes = Math.floor((s % 3600) / 60);
  const seconds = s % 60;
  const pad = (n) => String(n).padStart(2, '0');
  if (normalizeLang(lang) === 'ar') {
    const totalHours = Math.floor(s / 3600);
    return totalHours > 0 ? `${totalHours}:${pad(minutes)}:${pad(seconds)}` : `${minutes}:${pad(seconds)}`;
  }
  if (days > 0) return `${days}d ${pad(hours)}:${pad(minutes)}:${pad(seconds)}`;
  if (hours > 0) return `${hours}:${pad(minutes)}:${pad(seconds)}`;
  return `${minutes}:${pad(seconds)}`;
}

/** Seconds left now, given the service's figure at the time the rules arrived. */
export function remainingSeconds(lock, receivedAt, now = Date.now()) {
  if (lock?.remainingSeconds == null) return null;
  return Math.max(0, lock.remainingSeconds - (now - receivedAt) / 1000);
}

/** The lock that decides when browsing comes back: a restart lock, otherwise the longest countdown. */
export function primaryLock(locks) {
  const enforcing = (locks ?? []).filter((l) => l.isEnforcing !== false);
  if (enforcing.length === 0) return null;
  const restart = enforcing.find((l) => l.type === 'restart');
  if (restart) return restart;
  return enforcing.reduce((best, l) => ((l.remainingSeconds ?? -1) > (best.remainingSeconds ?? -1) ? l : best));
}

const CAPTIONS = ['timer', 'randomText', 'schedule', 'restart', 'workstationLock'];

export function lockCaption(lock, lang = DEFAULT_LANG) {
  const type = CAPTIONS.includes(lock?.type) ? lock.type : 'default';
  return tr(lang, `caption.${type}`);
}

function hostOf(url) {
  try {
    return new URL(url).hostname.replace(/^www\./, '');
  } catch {
    return '';
  }
}

function piece(lang, key, args = []) {
  const tpl = template(lang, key);
  return { tpl, args, text: format(lang, tpl, args) };
}

/**
 * Headline and explanation for a block, by reason. `title` and `detail` are plain strings (tokens isolated with
 * Unicode LRI/PDI in Arabic); `parts` keeps template + tokens so pages can render tokens as <bdi dir="ltr">.
 */
export function describeBlock(reason, rule, url, lang = DEFAULT_LANG) {
  const host = hostOf(url);
  const site = rule || host;
  const keys = {
    domain: ['block.domainTitle', [site], 'block.domainDetail', [site]],
    pattern: ['block.patternTitle', [host || tr(lang, 'block.thisSite')], 'block.patternDetail', [host || tr(lang, 'block.thisSite'), rule]],
    keyword: ['block.keywordTitle', [], 'block.keywordDetail', [rule]],
    title: ['block.titleTitle', [], 'block.titleDetail', [rule]],
    offline: ['block.offlineTitle', [], 'block.offlineDetail', []],
    unpaired: ['block.unpairedTitle', [], 'block.unpairedDetail', []],
  };
  const [titleKey, titleArgs, detailKey, detailArgs] = keys[reason] ?? ['block.defaultTitle', [], 'block.defaultDetail', []];
  const title = piece(lang, titleKey, titleArgs);
  const detail = piece(lang, detailKey, detailArgs);
  return { title: title.text, detail: detail.text, parts: { title, detail } };
}

/** "يحجب الآن 3 مواقع وكلمتين مفتاحيتين." / "Blocking 3 sites and 2 keywords." */
export function summarizeRules(response, lang = DEFAULT_LANG) {
  const counts = [
    ['summary.sites', response?.domains?.length ?? 0],
    ['summary.pages', response?.urlPatterns?.length ?? 0],
    ['summary.keywords', (response?.urlKeywords?.length ?? 0) + (response?.titleKeywords?.length ?? 0)],
  ].filter(([, n]) => n > 0);
  if (counts.length === 0) return '';
  const items = counts.map(([key, n]) => tr(lang, pluralKey(lang, key, n), n));
  // Arabic joins every item with "و"; English uses commas and a final "and".
  const sep = normalizeLang(lang) === 'ar' ? ' و' : ', ';
  const list = items.length > 1 ? tr(lang, 'summary.join', items.slice(0, -1).join(sep), items.at(-1)) : items[0];
  // The list is already formatted text; join without re-isolating it.
  return template(lang, 'summary.list').replace('{0}', stripIsolates(list));
}

function stripIsolates(s) {
  return s.replace(/[⁦⁩]/g, '');
}

/** Rotating motivation for the blocked page. Arabic lines are original product copy (no attribution). */
const QUOTES = {
  ar: [
    { text: 'وقتك أثمن من التشتت — عُد لما تصنع فيه أثراً.', author: '' },
    { text: 'هذا الموقع محجوب بإرادتك. أحسنت بحماية تركيزك.', author: '' },
    { text: 'الإنجاز الحقيقي يبدأ حين تُغلق الضوضاء وتتمسك بالهدف.', author: '' },
    { text: 'لحظة التزام واحدة الآن تختصر عليك ساعات من التراجع لاحقاً.', author: '' },
    { text: 'عقلك في وضع العمل العميق — لا تقطع التدفق.', author: '' },
    { text: 'أنت من يقود وقتك، لا الإشعارات ولا التصفح العشوائي.', author: '' },
    { text: 'خطوة صغيرة كل يوم على هدفك خير من قفزة متقطعة.', author: '' },
    { text: 'كل دقيقة تحميها اليوم تقرّبك من هدفك خطوة.', author: '' },
  ],
  en: [
    { text: 'How we spend our days is, of course, how we spend our lives.', author: 'Annie Dillard' },
    { text: 'It is not that we have a short time to live, but that we waste a lot of it.', author: 'Seneca' },
    { text: 'The successful warrior is the average man, with laser-like focus.', author: 'Bruce Lee' },
    { text: 'Concentrate all your thoughts upon the work at hand.', author: 'Alexander Graham Bell' },
    { text: 'You will never reach your destination if you stop and throw stones at every dog that barks.', author: 'Winston Churchill' },
    { text: 'Beware the barrenness of a busy life.', author: 'Socrates' },
    { text: 'What you stay focused on will grow.', author: 'Roy T. Bennett' },
    { text: 'Lost time is never found again.', author: 'Benjamin Franklin' },
  ],
};

export function quoteFor(seed, lang = DEFAULT_LANG) {
  const list = QUOTES[normalizeLang(lang)];
  const index = ((Math.floor(seed) % list.length) + list.length) % list.length;
  return list[index];
}
