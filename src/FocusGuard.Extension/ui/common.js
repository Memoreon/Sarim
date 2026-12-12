// DOM helpers shared by blocked.html and popup.html.

export function send(message) {
  return chrome.runtime.sendMessage(message);
}

export const MARK_SVG =
  '<svg viewBox="0 0 20 20" aria-hidden="true"><circle class="mark-disc" cx="10" cy="10" r="10"/><rect class="mark-bar" x="4.2" y="8.2" width="11.6" height="3.6"/></svg>';

/** Wires a .pair-form: the user pastes the key from %ProgramData%\FocusGuard\auth.token. */
export function wirePairForm(form, onPaired) {
  const input = form.querySelector('input');
  const error = form.querySelector('.error');
  form.addEventListener('submit', async (event) => {
    event.preventDefault();
    error.hidden = true;
    const result = await send({ type: 'setToken', token: input.value });
    if (result?.ok) {
      input.value = '';
      onPaired?.(result.state);
      return;
    }
    error.textContent = result?.error === 'invalid'
      ? 'That isn’t a connection key. Copy the whole line from auth.token.'
      : 'FocusGuard didn’t accept this key. Check that the service is running and the key is current.';
    error.hidden = false;
  });
}

export function wireIncognitoButton(button) {
  button.addEventListener('click', () => send({ type: 'openExtensionSettings' }));
}

export function incognitoNoun(browser) {
  return browser === 'edge' ? 'InPrivate' : browser === 'brave' ? 'Private' : 'Incognito';
}
