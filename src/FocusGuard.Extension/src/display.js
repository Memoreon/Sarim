// Presentation helpers shared by blocked.html and popup.html. No DOM access here, so it is unit-testable.

export function formatDuration(totalSeconds) {
  const s = Math.max(0, Math.floor(totalSeconds));
  const days = Math.floor(s / 86400);
  const hours = Math.floor((s % 86400) / 3600);
  const minutes = Math.floor((s % 3600) / 60);
  const seconds = s % 60;
  const pad = (n) => String(n).padStart(2, '0');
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

export function lockCaption(lock) {
  switch (lock?.type) {
    case 'timer': return 'left on your timer lock';
    case 'randomText': return 'left on this lock, unless you type the unlock text in the FocusGuard app';
    case 'schedule': return 'until this schedule window ends';
    case 'restart': return 'This block lasts until you restart your computer.';
    case 'frozenTurkey': return 'until your computer unlocks';
    default: return 'left on this block';
  }
}

function hostOf(url) {
  try {
    return new URL(url).hostname.replace(/^www\./, '');
  } catch {
    return '';
  }
}

/** Headline and explanation for a block, by reason. */
export function describeBlock(reason, rule, url) {
  const host = hostOf(url);
  switch (reason) {
    case 'domain':
      return { title: `${rule || host} is blocked`, detail: `${rule || host} is on one of your block lists, along with all of its subdomains.` };
    case 'pattern':
      return { title: `This page on ${host || 'this site'} is blocked`, detail: `Its address matches “${rule}”. Other pages on ${host || 'the site'} still open.` };
    case 'keyword':
      return { title: `This page is blocked`, detail: `Its address contains “${rule}”, a keyword on your block list.` };
    case 'title':
      return { title: `This page is blocked`, detail: `Its title contains “${rule}”, a keyword on your block list.` };
    case 'offline':
      return {
        title: 'Browsing is paused',
        detail: 'FocusGuard’s background service isn’t answering, so websites stay blocked until it’s back. This tab returns to your page by itself once it is.',
      };
    case 'unpaired':
      return {
        title: 'Connect this browser to FocusGuard',
        detail: 'Websites stay blocked until this extension is connected to the FocusGuard service on this computer.',
      };
    default:
      return { title: 'This page is blocked', detail: 'It matches one of your FocusGuard block lists.' };
  }
}

const QUOTES = [
  { text: 'How we spend our days is, of course, how we spend our lives.', author: 'Annie Dillard' },
  { text: 'It is not that we have a short time to live, but that we waste a lot of it.', author: 'Seneca' },
  { text: 'The successful warrior is the average man, with laser-like focus.', author: 'Bruce Lee' },
  { text: 'Concentrate all your thoughts upon the work at hand.', author: 'Alexander Graham Bell' },
  { text: 'You will never reach your destination if you stop and throw stones at every dog that barks.', author: 'Winston Churchill' },
  { text: 'Beware the barrenness of a busy life.', author: 'Socrates' },
  { text: 'What you stay focused on will grow.', author: 'Roy T. Bennett' },
  { text: 'Lost time is never found again.', author: 'Benjamin Franklin' },
];

export function quoteFor(seed) {
  const index = ((Math.floor(seed) % QUOTES.length) + QUOTES.length) % QUOTES.length;
  return QUOTES[index];
}
