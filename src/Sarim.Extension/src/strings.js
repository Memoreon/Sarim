// UI copy for the popup and blocked page, Arabic first. Pure data + helpers (no DOM, no chrome.*), so it is unit-testable.
// The browser's own UI (extension name, description, toolbar title) comes from _locales/*/messages.json.
// Placeholders {0}, {1} hold tokens (domains, URLs, numbers) that the pages render as LTR islands.

export const LANGS = ['ar', 'en'];
export const DEFAULT_LANG = 'ar';

const ar = {
  brand: 'صَارِم',
  brandSecondary: 'Sarim',
  langToggleLabel: 'تغيير اللغة',

  'status.online': 'متصل',
  'status.locked': 'القفل الصارم مُفعّل',
  'status.offline': 'الخدمة متوقفة',
  'status.unpaired': 'غير متصل',
  'status.starting': 'جارٍ الاتصال',

  'popup.checking': 'جارٍ التحقق مع صَارِم',
  'popup.allBlocked': 'كل المواقع محجوبة',
  'popup.locked': 'الحجب مقفل بقفل صارم',
  'popup.active': 'الحماية نشطة',
  'popup.idle': 'جاهز للتركيز',
  'popup.idleDetail': 'لا شيء محجوب الآن. ابدأ جلسة تركيز من تطبيق صَارِم.',
  'popup.stopInApp': 'يمكنك إيقافه من تطبيق صَارِم.',
  'popup.footManaged': 'اتصل تلقائيًا عبر خدمة صَارِم.',
  'popup.footPasted': 'متصل بمفتاح ملصوق.',
  'popup.offlineTitle': 'خدمة صَارِم لا تستجيب',
  'popup.offlineBody': 'تبقى المواقع محجوبة حتى تعود. إن لم تعد، أعد تشغيل خدمة صَارِم أو الجهاز.',
  'popup.pairTitle': 'اربط هذا المتصفح',
  'popup.pairBody': 'الصق السطر الموجود في الملف:',
  'summary.join': '{0} و{1}',
  'summary.list': 'يحجب الآن {0}.',
  'summary.sites.one': 'موقعًا واحدًا',
  'summary.sites.two': 'موقعين',
  'summary.sites.few': '{0} مواقع',
  'summary.sites.many': '{0} موقعًا',
  'summary.sites.other': '{0} موقع',
  'summary.pages.one': 'قاعدة صفحة واحدة',
  'summary.pages.two': 'قاعدتي صفحات',
  'summary.pages.few': '{0} قواعد صفحات',
  'summary.pages.many': '{0} قاعدة صفحات',
  'summary.pages.other': '{0} قاعدة صفحات',
  'summary.keywords.one': 'كلمة مفتاحية واحدة',
  'summary.keywords.two': 'كلمتين مفتاحيتين',
  'summary.keywords.few': '{0} كلمات مفتاحية',
  'summary.keywords.many': '{0} كلمة مفتاحية',
  'summary.keywords.other': '{0} كلمة مفتاحية',

  'pair.label': 'مفتاح الاتصال',
  'pair.connect': 'اتصال',
  'pair.invalid': 'هذا ليس مفتاح اتصال. انسخ السطر كاملًا من الملف auth.token.',
  'pair.rejected': 'لم يقبل صَارِم هذا المفتاح. تأكد أن الخدمة تعمل وأن المفتاح حديث.',
  'pair.blockedTitle': 'الصق مفتاح الاتصال',
  'pair.blockedBody': 'افتح الملف التالي وانسخ السطر الوحيد فيه:',

  'incognito.title': 'فعّل «السماح في وضع {0}»',
  'incognito.popupDetail': 'يحتاج صَارِم إلى العمل في نوافذ {0}. أثناء الحجب يُغلق المتصفح حتى تفعّل ذلك.',
  'incognito.blockedDetail': 'لا يرى صَارِم نوافذ {0} بعد. أثناء الحجب يُغلق المتصفح حتى تفعّل هذا الخيار.',
  'incognito.button': 'فتح إعدادات الإضافة',
  'incognito.Incognito': 'التصفح المتخفي',
  'incognito.InPrivate': 'InPrivate',
  'incognito.Private': 'التصفح الخاص',

  'caption.timer': 'متبقٍ على قفلك المؤقّت',
  'caption.randomText': 'متبقٍ على هذا القفل، ما لم تكتب رمز الفتح في تطبيق صَارِم',
  'caption.schedule': 'حتى تنتهي فترة هذا الجدول',
  'caption.restart': 'يستمر هذا الحجب حتى تعيد تشغيل جهازك.',
  'caption.workstationLock': 'حتى يُفتح قفل جهازك',
  'caption.default': 'متبقٍ على هذا الحجب',
  'remaining': 'الوقت المتبقي',

  'block.domainTitle': '{0} محجوب',
  'block.domainDetail': '{0} ضمن إحدى قوائم الحجب لديك، ومعه كل نطاقاته الفرعية.',
  'block.patternTitle': 'هذه الصفحة من {0} محجوبة',
  'block.patternDetail': 'عنوانها يطابق {1}. بقية صفحات {0} تُفتح كالمعتاد.',
  'block.thisSite': 'هذا الموقع',
  'block.keywordTitle': 'هذه الصفحة محجوبة',
  'block.keywordDetail': 'عنوانها يحتوي على {0}، وهي كلمة مفتاحية في قائمة الحجب.',
  'block.titleTitle': 'هذه الصفحة محجوبة',
  'block.titleDetail': 'عنوان الصفحة يحتوي على {0}، وهي كلمة مفتاحية في قائمة الحجب.',
  'block.offlineTitle': 'التصفح متوقف مؤقتًا',
  'block.offlineDetail': 'خدمة صَارِم لا تستجيب، لذا تبقى المواقع محجوبة حتى تعود. ستعود هذه الصفحة تلقائيًا عندما تعمل الخدمة.',
  'block.unpairedTitle': 'اربط هذا المتصفح بصَارِم',
  'block.unpairedDetail': 'تبقى المواقع محجوبة حتى تُربط هذه الإضافة بخدمة صَارِم على هذا الجهاز.',
  'block.defaultTitle': 'هذه الصفحة محجوبة',
  'block.defaultDetail': 'تطابق إحدى قوائم الحجب في صَارِم.',
  'block.pageTitle': '{0} · صَارِم',
  'block.address': 'العنوان المحجوب',
};

const en = {
  brand: 'Sarim',
  brandSecondary: 'صَارِم',
  langToggleLabel: 'Change language',

  'status.online': 'Connected',
  'status.locked': 'Strict lock on',
  'status.offline': 'Service offline',
  'status.unpaired': 'Not connected',
  'status.starting': 'Connecting',

  'popup.checking': 'Checking with Sarim',
  'popup.allBlocked': 'Every website is blocked',
  'popup.locked': 'Your block is locked',
  'popup.active': 'Protection is on',
  'popup.idle': 'Ready to focus',
  'popup.idleDetail': 'Nothing is blocked right now. Start a focus session from the Sarim app.',
  'popup.stopInApp': 'You can stop it in the Sarim app.',
  'popup.footManaged': 'Connected automatically by the Sarim service.',
  'popup.footPasted': 'Connected with a pasted key.',
  'popup.offlineTitle': 'Sarim service isn’t answering',
  'popup.offlineBody': 'Websites stay blocked until it’s back. If it doesn’t return, restart the Sarim service or your computer.',
  'popup.pairTitle': 'Connect this browser',
  'popup.pairBody': 'Paste the line from:',
  'summary.join': '{0} and {1}',
  'summary.list': 'Blocking {0}.',
  'summary.sites.one': '1 site',
  'summary.sites.other': '{0} sites',
  'summary.pages.one': '1 page rule',
  'summary.pages.other': '{0} page rules',
  'summary.keywords.one': '1 keyword',
  'summary.keywords.other': '{0} keywords',

  'pair.label': 'Connection key',
  'pair.connect': 'Connect',
  'pair.invalid': 'That isn’t a connection key. Copy the whole line from auth.token.',
  'pair.rejected': 'Sarim didn’t accept this key. Check that the service is running and the key is current.',
  'pair.blockedTitle': 'Paste your connection key',
  'pair.blockedBody': 'Open this file and copy its single line:',

  'incognito.title': 'Turn on Allow in {0}',
  'incognito.popupDetail': 'Sarim needs to run in {0} windows. During a block, the browser closes until this is on.',
  'incognito.blockedDetail': 'Sarim can’t see {0} windows yet. While a block is running, the browser closes until this is switched on.',
  'incognito.button': 'Open extension settings',
  'incognito.Incognito': 'Incognito',
  'incognito.InPrivate': 'InPrivate',
  'incognito.Private': 'Private',

  'caption.timer': 'left on your timer lock',
  'caption.randomText': 'left on this lock, unless you type the unlock text in the Sarim app',
  'caption.schedule': 'until this schedule window ends',
  'caption.restart': 'This block lasts until you restart your computer.',
  'caption.workstationLock': 'until your computer unlocks',
  'caption.default': 'left on this block',
  'remaining': 'Time remaining',

  'block.domainTitle': '{0} is blocked',
  'block.domainDetail': '{0} is on one of your blocklists, along with all of its subdomains.',
  'block.patternTitle': 'This page on {0} is blocked',
  'block.patternDetail': 'Its address matches {1}. Other pages on {0} still open.',
  'block.thisSite': 'this site',
  'block.keywordTitle': 'This page is blocked',
  'block.keywordDetail': 'Its address contains {0}, a keyword on your blocklist.',
  'block.titleTitle': 'This page is blocked',
  'block.titleDetail': 'Its title contains {0}, a keyword on your blocklist.',
  'block.offlineTitle': 'Browsing is paused',
  'block.offlineDetail': 'Sarim’s background service isn’t answering, so websites stay blocked until it’s back. This tab returns to your page by itself once it is.',
  'block.unpairedTitle': 'Connect this browser to Sarim',
  'block.unpairedDetail': 'Websites stay blocked until this extension is connected to the Sarim service on this computer.',
  'block.defaultTitle': 'This page is blocked',
  'block.defaultDetail': 'It matches one of your Sarim blocklists.',
  'block.pageTitle': '{0} · Sarim',
  'block.address': 'Blocked address',
};

export const CATALOG = { ar, en };

/** Normalizes anything to a supported language; unknown values fall back to Arabic. */
export function normalizeLang(value) {
  return LANGS.includes(value) ? value : DEFAULT_LANG;
}

/** Splits a template into text and {n} token parts, so pages can isolate tokens as LTR islands. */
export function parts(template, args = []) {
  const out = [];
  let last = 0;
  for (const m of template.matchAll(/\{(\d+)\}/g)) {
    if (m.index > last) out.push({ text: template.slice(last, m.index) });
    out.push({ token: String(args[Number(m[1])] ?? '') });
    last = m.index + m[0].length;
  }
  if (last < template.length) out.push({ text: template.slice(last) });
  return out;
}

const LRI = '⁦';
const PDI = '⁩';

/** Plain-string formatting. In Arabic each token is wrapped in Unicode isolates so it reads LTR. */
export function format(lang, template, args = []) {
  const isolate = normalizeLang(lang) === 'ar';
  return parts(template, args).map((p) => (p.text ?? (isolate ? LRI + p.token + PDI : p.token))).join('');
}

export function template(lang, key) {
  return CATALOG[normalizeLang(lang)][key] ?? CATALOG.en[key] ?? key;
}

export function tr(lang, key, ...args) {
  return format(lang, template(lang, key), args);
}

/** Plural key per CLDR (ar: zero/one/two/few/many/other), falling back to .other. */
export function pluralKey(lang, key, count) {
  const l = normalizeLang(lang);
  const category = new Intl.PluralRules(l === 'ar' ? 'ar' : 'en').select(count);
  const table = CATALOG[l];
  return table[`${key}.${category}`] !== undefined ? `${key}.${category}` : `${key}.other`;
}
