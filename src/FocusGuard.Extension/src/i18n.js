// Runtime language for extension pages: Arabic by default, English on request. The choice is kept in
// chrome.storage.local ("uiLang") and shared live between the popup and every open blocked page.
import { DEFAULT_LANG, normalizeLang, parts, pluralKey, template, tr } from './strings.js';

const STORAGE_KEY = 'uiLang';
const listeners = new Set();
let lang = DEFAULT_LANG;

export function currentLang() {
  return lang;
}

export function t(key, ...args) {
  return tr(lang, key, ...args);
}

export function tPlural(key, count) {
  return tr(lang, pluralKey(lang, key, count), count);
}

/** Reads the stored choice and applies lang/dir before first paint of dynamic content. */
export async function initI18n() {
  try {
    const stored = await chrome.storage.local.get(STORAGE_KEY);
    lang = normalizeLang(stored?.[STORAGE_KEY]);
  } catch {
    lang = DEFAULT_LANG;
  }
  applyDocument();
  chrome.storage?.onChanged?.addListener((changes, area) => {
    if (area !== 'local' || !changes[STORAGE_KEY]) return;
    const next = normalizeLang(changes[STORAGE_KEY].newValue);
    if (next === lang) return;
    lang = next;
    applyDocument();
    listeners.forEach((fn) => fn(lang));
  });
  return lang;
}

export async function setLang(next) {
  next = normalizeLang(next);
  if (next === lang) return;
  lang = next;
  applyDocument();
  listeners.forEach((fn) => fn(lang));
  try {
    await chrome.storage.local.set({ [STORAGE_KEY]: next });
  } catch { /* the page still switched; the choice just isn't remembered */ }
}

export function onLangChange(fn) {
  listeners.add(fn);
}

/** Sets <html lang dir> and fills static [data-i18n] text, placeholders and accessible names. */
export function applyDocument(root = document) {
  const html = document.documentElement;
  html.lang = lang === 'ar' ? 'ar' : 'en';
  html.dir = lang === 'ar' ? 'rtl' : 'ltr';
  for (const el of root.querySelectorAll('[data-i18n]')) el.textContent = t(el.dataset.i18n);
  for (const el of root.querySelectorAll('[data-i18n-placeholder]')) el.placeholder = t(el.dataset.i18nPlaceholder);
  for (const el of root.querySelectorAll('[data-i18n-aria]')) el.setAttribute('aria-label', t(el.dataset.i18nAria));
}

/** Renders a template into an element, each {n} token as <bdi dir="ltr" class="ltr-token"> (domains, URLs, numbers). */
export function fill(el, tpl, args = []) {
  el.replaceChildren(...parts(tpl, args).map((p) => {
    if (p.text !== undefined) return document.createTextNode(p.text);
    const bdi = document.createElement('bdi');
    bdi.dir = 'ltr';
    bdi.className = 'ltr-token';
    bdi.textContent = p.token;
    return bdi;
  }));
}

/** Fills an element from a dictionary key with LTR-isolated tokens. */
export function fillKey(el, key, ...args) {
  fill(el, template(lang, key), args);
}

/** The "العربية / EN" toggle: shows both, marks the active one, flips on click. */
export function wireLangToggle(button) {
  const render = () => {
    button.replaceChildren();
    const arLabel = document.createElement('span');
    arLabel.lang = 'ar';
    arLabel.textContent = 'العربية';
    const sep = document.createTextNode(' / ');
    const enLabel = document.createElement('span');
    enLabel.lang = 'en';
    enLabel.textContent = 'EN';
    arLabel.setAttribute('aria-current', String(lang === 'ar'));
    enLabel.setAttribute('aria-current', String(lang === 'en'));
    button.append(arLabel, sep, enLabel);
    button.dir = 'rtl';
    button.setAttribute('aria-label', t('langToggleLabel'));
    button.title = t('langToggleLabel');
  };
  render();
  onLangChange(render);
  button.addEventListener('click', () => setLang(lang === 'ar' ? 'en' : 'ar'));
}
