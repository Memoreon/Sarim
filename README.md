# صَارِم — Sarim

**Sarim** (Arabic for "strict, resolute") is a tamper-resistant website, app and full-PC blocker for Windows 11.
You build blocklists, put them on weekly schedules, and lock them so they can't be edited, paused or stopped
until the lock ends: after a timer, at a scheduled time, at the next restart, or once you type out a long random string.

The UI is Arabic-first (English is available in Settings). Internally the project is still called **FocusGuard**:
namespaces, executables (`FocusGuard.*.exe`), the service names (`FocusGuard`, `FocusGuardGuardian`), the pipe
`FocusGuard_IPC_Pipe` and the data folder `%ProgramData%\FocusGuard` all keep that name.

## Architecture

| Component | Runs as | What it does |
|---|---|---|
| `FocusGuard.Service` | Windows service `FocusGuard`, LocalSystem | Evaluates schedules and locks. Enforces blocks through the `hosts` file (re-checked every 3 s), Chrome/Edge/Brave DoH policies and the app killer (1 s scan). Closes browsers whose extension stops sending heartbeats (6 s). Optionally disables Task Manager during strict locks. Hosts the named pipe for the UI and the loopback API for the extension. |
| `FocusGuard.Guardian` | Windows service `FocusGuardGuardian`, LocalSystem | Restarts the service if it is stopped. The service restarts the Guardian while a lock is enforcing (a mutual watchdog). |
| `FocusGuard.UI` | The signed-in user | WPF dashboard and tray icon: blocklists, schedule painter, lock wizard, settings. |
| `FocusGuard.Extension` | Chrome / Edge / Brave | Manifest V3. Blocks URL paths, keywords and page titles; polls `GET /api/rules` and sends `POST /api/heartbeat` every 2 s. |
| `FocusGuard.Core` | (library) | SQLite storage (WAL), schedule and lock engines, rule parsing, IPC contracts. |

```
 FocusGuard.UI ──named pipe "FocusGuard_IPC_Pipe"──┐
                                                  ▼
 Extension ──HTTP 127.0.0.1:41927 + token──▶ FocusGuard.Service ◀──watches──▶ FocusGuard.Guardian
                                                  │
                     hosts file · DoH policy · process killer · Task Manager policy
                     %ProgramData%\FocusGuard\focusguard.db
```

### Security model

- **Locks are enforced by the service, command by command.** Any pipe command that would loosen a lock is refused
  with `lock_active`. That covers removing rules, disabling or deleting lists, editing schedules, removing locks, and
  turning off DoH or Task Manager protection. Anyone signed in to Windows can connect to the pipe; the access rules
  only control who can connect, not what is allowed during a lock.
- **The UI only talks to the real service.** Release builds check that the pipe is owned by SYSTEM or
  Administrators, so a program that grabs the pipe name while the service is down can't pretend to be it.
- **The loopback API is guarded four ways.** It listens on `127.0.0.1` only and needs the `X-FocusGuard-Token`
  header, compared in constant time. Requests with a non-loopback `Host` or a web-page `Origin` are rejected.
  Request size and connection count are tightly limited. You can rotate the token by replacing `auth.token`; the
  service picks up the new one within 2 s.
- **File permissions** (applied by the installer, and again by the service every time it starts):

  | Path | SYSTEM, Administrators | Users |
  |---|---|---|
  | `C:\Program Files\Sarim` | Full control | Read & execute |
  | `C:\ProgramData\FocusGuard` | Full control | List the folder only: no create, write or delete |
  | `…\auth.token` | Full control | Read (so the app can show the pairing key) |
  | `…\focusguard.db*`, backups, `DEV_BYPASS.flag` | Full control | No access |

  Standard users are kept out by omitting rights from a DACL that doesn't inherit from `C:\ProgramData`, **not**
  by Deny entries. `BUILTIN\Users` also contains Administrators and SYSTEM, so a "Deny Users: Write" entry would
  lock out the service and the installer too.
- **Strict measures are off in Debug builds and whenever `C:\ProgramData\FocusGuard\DEV_BYPASS.flag` exists.**
  These are closing browsers, restarting services and disabling Task Manager. The flag also switches off the
  ordinary blocking, so it is the developer's kill switch. Only administrators can create it.

## Test the installer in Windows Sandbox first

Windows Sandbox is a disposable VM: closing it throws everything away, including any lock you couldn't get out of.

1. **Turn on Windows Sandbox** (once, elevated PowerShell, then reboot):
   `Enable-WindowsOptionalFeature -Online -FeatureName Containers-DisposableClientVM -All`
2. **Build an install package on your PC.** This needs the .NET 10 SDK but no admin rights:
   ```powershell
   cd <repo>
   powershell -ExecutionPolicy Bypass -File .\scripts\install-service.ps1 -PackageOnly
   ```
   This creates `artifacts\Sarim-package`, which holds the binaries, `Extension\`, `scripts\` and this README.
3. **Create `Sarim.wsb`** anywhere, with `HostFolder` pointing at that package:
   ```xml
   <Configuration>
     <MappedFolders>
       <MappedFolder>
         <HostFolder>C:\path\to\repo\artifacts\Sarim-package</HostFolder>
         <SandboxFolder>C:\Sarim</SandboxFolder>
         <ReadOnly>true</ReadOnly>
       </MappedFolder>
     </MappedFolders>
   </Configuration>
   ```
4. **Double-click `Sarim.wsb`.** Inside the sandbox, open PowerShell (the sandbox user is an administrator) and run:
   ```powershell
   Set-ExecutionPolicy -Scope Process Bypass -Force
   C:\Sarim\scripts\install-service.ps1 -PackageDir C:\Sarim
   ```
5. **Decide whether you want the escape hatch.** Inside the sandbox you can leave it off and test the real strict
   behaviour, because closing the sandbox is your way out. If you want blocks without the strict measures, run
   this from an elevated prompt, and delete the file again to re-arm:
   `New-Item C:\ProgramData\FocusGuard\DEV_BYPASS.flag -ItemType File`
6. **Things to check:**
   - `Get-Service FocusGuard, FocusGuardGuardian` shows both services running. Start Menu → **صَارِم (Sarim)** opens the app.
   - Load the extension in Edge from `C:\Program Files\Sarim\Extension` (see below) and allow it InPrivate.
   - Create a blocklist with `example.com`, then add a 10-minute **timer lock**. The site is blocked and the list
     can't be edited.
   - `Stop-Service FocusGuard -Force` → the Guardian starts it again within about 2 s. Stop the Guardian instead →
     the service starts it again within about 5 s.
   - Settings → **Disable Task Manager during strict locks**, then lock again: Task Manager is disabled. It comes
     back when the lock ends.
   - `C:\Sarim\scripts\uninstall-service.ps1` refuses while the lock is active. `-Force` works, and Task Manager,
     DoH policies and the `hosts` file are all restored.

## Load and lock the browser extension

The installer copies the extension to `C:\Program Files\Sarim\Extension`. Standard users can't change files there,
so load it from that folder rather than from the repository.

1. Open `chrome://extensions`, `edge://extensions` or `brave://extensions`.
2. Turn on **Developer mode**, click **Load unpacked**, and pick `C:\Program Files\Sarim\Extension`.
3. Check that the ID is `nchhojnakfljknoeapdbdifkhlfbekee`. The manifest `key` pins it, and the service only
   accepts that origin.
4. Open the extension's **Details** and turn on **Allow in Incognito** (Edge: **Allow in InPrivate**,
   Brave: **Allow in Private**). Heartbeats without it are refused on purpose: the extension can't see private
   windows, so they don't count as protected.
5. **Pairing** normally happens by itself: the service publishes the token as browser policy. If the popup says
   it isn't paired, open the app → Settings → **Copy pairing key** (نسخ مفتاح الربط in Arabic) and paste it into the extension popup.
6. **What locks it in place:** while a web block is active, any Chrome/Edge/Brave process with no heartbeat
   for 6 seconds is closed. That covers a disabled or removed extension, and private windows when incognito
   access is off. If the service is unreachable, the extension blocks every site except local addresses until it
   reconnects.

> Chrome may warn about developer-mode extensions on start-up; that's expected for an unpacked extension.

## Install on your main Windows 11 PC

Requirements: Windows 11 x64, the [.NET 10 SDK](https://dotnet.microsoft.com/download) (only needed to publish),
and an administrator account.

1. **Try a package in Windows Sandbox first** (above).
2. **Install.** From the repository, run:
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\install-service.ps1
   ```
   The script asks for elevation, then:
   - publishes self-contained single-file Release builds to `C:\Program Files\Sarim` and secures both folders
   - registers `FocusGuard` (display name `صَارِم — Sarim Focus Service`) and `FocusGuardGuardian` as automatic
     LocalSystem services, each restarting 1 s after a failure, up to 3 times a day
   - creates the Start Menu shortcut **صَارِم (Sarim)** and starts both services

   To install from a package built with `-PackageOnly` instead, use `-PackageDir <folder>`.
3. **Check** that `Get-Service FocusGuard, FocusGuardGuardian` shows both running. Then open **صَارِم (Sarim)**
   from Start and load the extension into every browser you use.
4. **Upgrade** by running the installer again. Blocklists, schedules and active locks are kept, and an active lock
   continues as soon as the new service starts.
5. **Uninstall:**
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\uninstall-service.ps1
   ```
   - It refuses while a strict lock is active. `-Force` is for development and recovery only.
   - It stops the Guardian first, then the service, and deletes both.
   - It restores Task Manager for every user, signed-out users included, and the browser DoH policies. It also
     removes the extension token policy and cleans the `hosts` file.
   - It removes `C:\Program Files\Sarim` and the shortcut, then asks whether to keep or delete
     `C:\ProgramData\FocusGuard`. Add `-Data Keep` or `-Data Delete` to skip the question.
   - Remove the extension from each browser yourself.

**If you're locked out by mistake:** create `C:\ProgramData\FocusGuard\DEV_BYPASS.flag` from an elevated prompt,
in Safe Mode if necessary. Every block lifts within a few seconds, and the uninstaller then works without `-Force`.

## Development

```powershell
dotnet build              # Debug: strict measures are compiled out
dotnet test               # xUnit: schedules, locks, rules, IPC, hardening
cd tests\FocusGuard.Extension.Tests; npm test; npm run e2e   # extension unit and end-to-end tests
```

`dotnet run --project src\FocusGuard.Service` uses `src\FocusGuard.Service\dev-data\`, including a copy of the hosts
file, so development never touches the real `hosts` file or `%ProgramData%`. See [CLAUDE.md](CLAUDE.md) for the spec.
