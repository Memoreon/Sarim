# صَارِم — Sarim browser extension (Manifest V3)

Internal project name: FocusGuard (IDs, paths, service and pipe names are unchanged).

Chrome, Edge and Brave. Talks to `FocusGuard.Service` on `http://127.0.0.1:41927`.

- **Load for development:** `chrome://extensions` → Developer mode → *Load unpacked* → this folder.
  The manifest `key` pins the ID to `nchhojnakfljknoeapdbdifkhlfbekee` (private key: git-ignored `.keys/`).
- **Then turn on "Allow in Incognito"** (Edge: InPrivate, Brave: Private). Heartbeats without it are refused,
  so in a Release build the service closes the browser during a web block.
- **Connection key:** the installed service publishes `auth.token` as browser policy
  (`HKLM\SOFTWARE\Policies\<browser>\3rdparty\extensions\<id>\policy\authToken` → `chrome.storage.managed`).
  If that isn't available (e.g. `dotnet run`), paste the key from `auth.token` into the popup or blocked page.
- **Fail closed:** with no key, or if the service misses two polls (~4 s), every non-loopback web page is blocked
  until contact resumes; blocked tabs return to their page by themselves.

Layout: `src/rules.js` (matching, pure), `src/dnr.js` (declarativeNetRequest rules, pure), `src/strings.js`
(Arabic/English copy, pure), `src/display.js` (countdowns, block reasons, quotes; pure), `src/i18n.js` (page language:
Arabic by default, `uiLang` in `chrome.storage.local`, `dir`/`lang` switching, LTR `<bdi>` tokens), `src/background.js` (service worker), `blocked.html`, `popup.html`, `ui/`.
Browser-level strings (name, description, toolbar title) are in `_locales/{ar,en}` (`default_locale: ar`).
Fonts: IBM Plex Sans Arabic woff2 in `assets/fonts` (OFL), declared in `assets/css/fonts.css`; nothing loads from the network.
Icons: `node scripts/generate-extension-icons.mjs`. Tests: `tests/FocusGuard.Extension.Tests` (`npm test`, `npm run e2e`).
