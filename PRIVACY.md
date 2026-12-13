# Privacy Policy

**Sarim** (صَارِم): the Windows app, its background services and the Sarim browser extension for Chrome, Edge and
Brave.

Effective date: 13 December 2026

## Summary

- Sarim collects **no personal data**. Nothing you do in Sarim or in your browser is sent to the developer or to
  anyone else.
- Sarim makes **no external network calls**: no analytics, telemetry, crash reporting, advertising, accounts, cloud
  sync or update checks.
- The browser extension talks **only** to the Sarim service on your own computer, at `http://127.0.0.1:41927`. That
  address is the loopback interface: it never leaves your PC, and the service does not accept connections from the
  network.

## What the browser extension does with browsing data

To block what you chose to block, the extension checks the address and the title of the tabs you open against your
block rules. That check happens entirely inside your browser. Addresses, titles and browsing history are never
stored by the extension, never sent to the Sarim service and never sent anywhere else.

The extension exchanges exactly two things with the local Sarim service:

| Request | Direction | Content |
|---|---|---|
| `GET /api/rules` (every 2 s) | service → extension | Your block rules and the remaining lock time |
| `POST /api/heartbeat` | extension → service | The browser name (chrome, edge or brave), the extension version, whether it is allowed in Incognito, and a random ID for this browser profile |

Every request carries a pairing key that is created on your PC (`C:\ProgramData\Sarim\auth.token`). It proves the
extension is talking to your own Sarim service, and it is never sent anywhere else.

The extension keeps the following in the browser's extension storage on your device (`chrome.storage.local`, and
`chrome.storage.session` for its running state):

- the pairing key
- the last rules it received, so blocks keep working while the service restarts
- the random profile ID
- your interface language

It does not use `chrome.storage.sync`, so none of this is synced to your browser account.

### Permissions

| Permission | Why |
|---|---|
| `declarativeNetRequest` | Redirects blocked pages to the extension's own "blocked" page |
| `tabs` | Reads tab addresses and titles, on your device only, so URL-path, keyword and page-title rules can be applied |
| `alarms` | Keeps the extension's background worker running, so rules keep being checked |
| `storage` | Stores the items listed above on your device |
| Host access to all sites | Needed to apply your block rules on any site you choose to block |

## What the Windows app stores

The Sarim app and services keep their data only on your PC, in `C:\ProgramData\Sarim`:

- `sarim.db`: your block lists, schedules, locks, settings and an activity log (for example which app or site was
  blocked and when)
- backups of the system settings Sarim changes during a block, so they can be restored exactly afterwards

These system settings are:

- the Windows `hosts` file
- browser DNS-over-HTTPS policies for Chrome, Edge, Brave and Firefox
- the browser Guest mode policy for Chrome, Edge and Brave
- optionally, the Task Manager policy

None of this data is transmitted. Uninstalling Sarim restores those settings and lets you delete
`C:\ProgramData\Sarim`.

## Third parties

Sarim shares no data with third parties, because it does not send data anywhere. If the required Microsoft .NET 10
runtimes are missing, the installer does not download them. It offers to open Microsoft's official download page in
your browser. If you install with winget, winget installs them as dependencies. Either way, that download is between
you and Microsoft and is covered by Microsoft's privacy statement.

## Children

Sarim does not knowingly collect any information from anyone, including children under 13.

## Changes

If this policy changes, the new version will be published at this address with a new effective date. Sarim's source
code is public, so anyone can check these statements.

## Contact

Questions about this policy: open an issue at <https://github.com/Memoreon/Sarim/issues>.
