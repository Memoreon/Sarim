# صَارِم — Sarim

**Sarim** (Arabic for "strict, resolute") is a tamper-resistant website, app and full-PC blocker for Windows 11.
You build blocklists, put them on weekly schedules, and lock them so they can't be edited, paused or stopped
until the lock ends: after a timer, at a scheduled time, at the next restart, or once you type out a long random string.

The UI is Arabic-first (English is available in Settings). The same name is used throughout: namespaces,
executables (`Sarim.*.exe`), the service names (`Sarim`, `SarimGuardian`), the pipe `Sarim_IPC_Pipe` and the
data folder `%ProgramData%\Sarim`.

## Features

- **Website blocking** through a managed section of the Windows `hosts` file, with DNS-over-HTTPS turned off in
  Chrome, Edge and Brave while a web block is active so the browser can't route around it.
- **URL path, keyword and page-title blocking** through the browser extension, for example `youtube.com/shorts/*`
  while the rest of `youtube.com` stays open. Blocked tabs show a clean page with the time left.
- **App blocking**: blocked programs are closed within about a second, matched by executable name or path.
- **Workstation Lock**: locks the Windows session and keeps desktop apps blocked for a set time.
- **Lock modes**: Timer, Schedule (recurring weekly windows), Random Text (type a long random string to unlock
  early) and Restart (until the next reboot).
- **Tamper resistance**: two services that restart each other, a browser watchdog for a disabled extension or
  private windows, and an installer that refuses to upgrade or uninstall during a strict lock.
- **Arabic-first interface** with English available, plus a tray icon.

## Requirements

- Windows 11, x64, and an administrator account to install.
- **.NET 10 Desktop Runtime (x64)** and **ASP.NET Core Runtime 10 (x64)**, both installed machine-wide. Since 0.5.0
  the installer doesn't bundle .NET; Setup checks for both runtimes and refuses to install (exit code 1) if either
  is missing. Per-user installs don't count, because the Sarim services run as LocalSystem. To install them:
  ```powershell
  winget install -e --id Microsoft.DotNet.DesktopRuntime.10
  winget install -e --id Microsoft.DotNet.AspNetCore.10
  ```
- Chrome, Edge or Brave for URL, keyword and page-title blocking.

## Download and install

1. Download `Sarim-Setup-<version>.exe` and `SHA256SUMS.txt` from the project's **GitHub Releases** page.
2. Check the download (optional but recommended), in PowerShell in the download folder:
   ```powershell
   (Get-FileHash .\Sarim-Setup-0.5.0.exe -Algorithm SHA256).Hash.ToLower()   # compare with SHA256SUMS.txt
   ```
3. Run it and accept the administrator prompt. Setup speaks Arabic on Arabic Windows and English elsewhere.
   It installs to `C:\Program Files\Sarim`, registers both services, creates the Start Menu shortcut
   **صَارِم (Sarim)** and secures `C:\ProgramData\Sarim`. Then load the browser extension (see
   [Load and lock the browser extension](#load-and-lock-the-browser-extension)).
4. **Upgrade** by running a newer `Sarim-Setup-<version>.exe`. Blocklists, schedules, settings and the pairing key in
   `C:\ProgramData\Sarim` are kept.
5. **Uninstall** from **Settings → Apps → Installed apps → صَارِم (Sarim)**. Setup restores Task Manager, the browser
   DoH policies, the extension token policy and the `hosts` file, then asks whether to keep your data.

**Strict locks protect the installer too.** While a strict lock is enforcing, both upgrading and uninstalling refuse
to start, before anything is stopped or removed. `/FORCE` overrides that for development or recovery, and so does
`C:\ProgramData\Sarim\DEV_BYPASS.flag`.

### Silent install (IT, scripts, winget)

```powershell
Sarim-Setup-0.5.0.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART            # install or upgrade
& "C:\Program Files\Sarim\unins000.exe" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART   # uninstall, keeps data
& "C:\Program Files\Sarim\unins000.exe" /VERYSILENT /SUPPRESSMSGBOXES /PURGEDATA   # uninstall and delete data
```

| Exit code | Meaning |
|---|---|
| 0 | Success |
| 1 | Refused at startup: a strict lock is active, the lock check failed, or a required .NET 10 runtime is missing. Uninstall: refused or cleanup failed, nothing removed |
| 7 | Refused in *Preparing to install*: a lock started meanwhile, or the services couldn't be stopped |
| 10 | Files installed, but registering or starting the services failed |

Other codes are Inno Setup's own.

**Logs.** Setup always writes its own log to `%TEMP%\Setup Log <date> #<n>.txt`, and the setup scripts' output is
copied into it. The scripts themselves never run from or log to `%TEMP%`. Setup stages them in a new admin-only
folder, `%SystemRoot%\Temp\SarimSetup-<random>` (usually `C:\Windows\Temp\SarimSetup-<random>`), and deletes that
folder when it finishes. If a script fails, only its transcript is kept, at
`C:\Windows\Temp\SarimSetup-<random>\Sarim-Setup-scripts.log`, and the error message shows the full path. The
folder is readable by administrators only, so open the log from an elevated prompt.

### winget

Not published yet. Once the manifest is accepted into `microsoft/winget-pkgs` (see
[installer/WINGET.md](installer/WINGET.md)):

```powershell
winget install --id Memoreon.Sarim -e
winget upgrade --id Memoreon.Sarim -e
winget uninstall --id Memoreon.Sarim -e
```

winget then installs the two required .NET 10 runtimes automatically, as package dependencies.

## Architecture

| Component | Runs as | What it does |
|---|---|---|
| `Sarim.Service` | Windows service `Sarim`, LocalSystem | Evaluates schedules and locks. Enforces blocks through the `hosts` file (re-checked every 3 s), Chrome/Edge/Brave/Firefox DoH policies, the Chrome/Edge/Brave Guest mode policy during strict locks, and the app killer (1 s scan). Closes browsers whose extension stops sending heartbeats (6 s). Optionally disables Task Manager during strict locks. Hosts the named pipe for the UI and the loopback API for the extension. |
| `Sarim.Guardian` | Windows service `SarimGuardian`, LocalSystem | Restarts the service if it is stopped. The service restarts the Guardian while a lock is enforcing (a mutual watchdog). |
| `Sarim.UI` | The signed-in user | WPF dashboard and tray icon: blocklists, schedule painter, lock wizard, settings. |
| `Sarim.Extension` | Chrome / Edge / Brave | Manifest V3. Blocks URL paths, keywords and page titles; polls `GET /api/rules` and sends `POST /api/heartbeat` every 2 s. |
| `Sarim.Core` | (library) | SQLite storage (WAL), schedule and lock engines, rule parsing, IPC contracts. |

```
 Sarim.UI ──named pipe "Sarim_IPC_Pipe"──┐
                                                  ▼
 Extension ──HTTP 127.0.0.1:41927 + token──▶ Sarim.Service ◀──watches──▶ Sarim.Guardian
                                                  │
                     hosts file · DoH policy · process killer · Task Manager policy
                     %ProgramData%\Sarim\sarim.db
```

### Security model

- **Locks are enforced by the service, command by command.** Any pipe command that would loosen a lock is refused
  with `lock_active`. That covers removing rules, disabling or deleting lists, editing schedules, removing locks, and
  turning off DoH or Task Manager protection. Anyone signed in to Windows can connect to the pipe; the access rules
  only control who can connect, not what is allowed during a lock.
- **The UI only talks to the real service.** Release builds check that the pipe is owned by SYSTEM or
  Administrators, so a program that grabs the pipe name while the service is down can't pretend to be it.
- **The loopback API is guarded four ways.** It listens on `127.0.0.1` only and needs the `X-Sarim-Token`
  header, compared in constant time. Requests with a non-loopback `Host` or a web-page `Origin` are rejected.
  Request size and connection count are tightly limited. You can rotate the token by replacing `auth.token`; the
  service picks up the new one within 2 s.
- **File permissions** (applied by the installer, and again by the service every time it starts):

  | Path | SYSTEM, Administrators | Users |
  |---|---|---|
  | `C:\Program Files\Sarim` | Full control | Read & execute |
  | `C:\ProgramData\Sarim` | Full control | List the folder only: no create, write or delete |
  | `…\auth.token` | Full control | Read (so the app can show the pairing key) |
  | `…\sarim.db*`, backups, `DEV_BYPASS.flag` | Full control | No access |

  Standard users are kept out by omitting rights from a DACL that doesn't inherit from `C:\ProgramData`, **not**
  by Deny entries. `BUILTIN\Users` also contains Administrators and SYSTEM, so a "Deny Users: Write" entry would
  lock out the service and the installer too.
- **Strict measures are off in Debug builds and whenever `C:\ProgramData\Sarim\DEV_BYPASS.flag` exists.**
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
   `New-Item C:\ProgramData\Sarim\DEV_BYPASS.flag -ItemType File`
6. **Things to check:**
   - `Get-Service Sarim, SarimGuardian` shows both services running. Start Menu → **صَارِم (Sarim)** opens the app.
   - Load the extension in Edge from `C:\Program Files\Sarim\Extension` (see below) and allow it InPrivate.
   - Create a blocklist with `example.com`, then add a 10-minute **timer lock**. The site is blocked and the list
     can't be edited.
   - `Stop-Service Sarim -Force` → the Guardian starts it again within about 2 s. Stop the Guardian instead →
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

Requirements: everything under [Requirements](#requirements), plus the [.NET 10 SDK](https://dotnet.microsoft.com/download) (only needed to publish).

1. **Try a package in Windows Sandbox first** (above).
2. **Install.** From the repository, run:
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\install-service.ps1
   ```
   The script asks for elevation, then:
   - publishes Release builds to `C:\Program Files\Sarim` and secures both folders
   - registers `Sarim` (display name `صَارِم — Sarim Focus Service`) and `SarimGuardian` as automatic
     LocalSystem services, each restarting 1 s after a failure, up to 3 times a day
   - creates the Start Menu shortcut **صَارِم (Sarim)** and starts both services

   To install from a package built with `-PackageOnly` instead, use `-PackageDir <folder>`.
3. **Check** that `Get-Service Sarim, SarimGuardian` shows both running. Then open **صَارِم (Sarim)**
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
     `C:\ProgramData\Sarim`. Add `-Data Keep` or `-Data Delete` to skip the question.
   - Remove the extension from each browser yourself.

**If you're locked out by mistake:** create `C:\ProgramData\Sarim\DEV_BYPASS.flag` from an elevated prompt,
in Safe Mode if necessary. Every block lifts within a few seconds, and the uninstaller then works without `-Force`.

## Strict Lock and system enforcement notice

Strict locks (Timer, Schedule, Random Text and Restart locks) and Workstation Lock are **designed to be hard to
bypass**. While one is active, Sarim may:

- close blocked apps, and close Chrome, Edge or Brave when the Sarim extension stops responding
- edit the `hosts` file and browser DNS policies, and lock the Windows session
- disable Task Manager
- refuse to stop, edit or uninstall Sarim (the installer and `uninstall-service.ps1` both check) until the lock ends

You choose every block and lock you set, and you are responsible for it. Before you lock, check that you won't
need a blocked app, site or the PC during that time. Sarim is provided **"as is", without warranty of any kind**;
the authors are not liable for lost work, missed deadlines or any other loss caused by a lock you configured. See
[LICENSE](LICENSE) for the full terms. If you lock yourself in by mistake, the recovery step above
(`DEV_BYPASS.flag`) lifts every block, but it needs administrator rights, so keep an admin account you can use.

## Privacy

Sarim collects no personal data and makes no external network calls. The browser extension talks only to the Sarim
service on your own PC at `http://127.0.0.1:41927`, and everything Sarim stores stays in `C:\ProgramData\Sarim`. See
[PRIVACY.md](PRIVACY.md) for the full privacy policy. Its public URL is the privacy policy URL for the Chrome Web
Store and Edge Add-ons listings.

## License and third-party notices

Sarim is open source under the [MIT License](LICENSE). It includes the IBM Plex Sans Arabic font (SIL Open Font
License 1.1) and third-party libraries such as WPF-UI, CommunityToolkit.Mvvm, Microsoft.Data.Sqlite and SQLitePCLRaw;
their copyright notices and license texts are in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt). The installer
copies `LICENSE.txt` and `THIRD-PARTY-NOTICES.txt` into `C:\Program Files\Sarim`.

Sarim is an independent project. It is not affiliated with, endorsed by or sponsored by the makers of any other
productivity, focus or blocking software. All trademarks belong to their respective owners.

## Development

```powershell
dotnet build              # Debug: strict measures are compiled out
dotnet test               # xUnit: schedules, locks, rules, IPC, hardening
cd tests\Sarim.Extension.Tests; npm test; npm run e2e   # extension unit and end-to-end tests
```

`dotnet run --project src\Sarim.Service` uses `src\Sarim.Service\dev-data\`, including a copy of the hosts
file, so development never touches the real `hosts` file or `%ProgramData%`. See [CLAUDE.md](CLAUDE.md) for the spec.

### Build the installer

Needs the .NET 10 SDK and Inno Setup 6.3 or newer (`winget install -e --id JRSoftware.InnoSetup`). No admin rights,
and nothing is installed on the build machine:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build-installer.ps1             # version from Sarim.UI.csproj
powershell -ExecutionPolicy Bypass -File .\scripts\build-installer.ps1 -Version 0.5.0
```

It runs `install-service.ps1 -PackageOnly` (→ `artifacts\Sarim-package`), compiles `installer\Sarim.iss` into
`artifacts\Sarim-Setup-<version>.exe` and writes `artifacts\SHA256SUMS.txt`. Setup itself only copies files: it
calls `install-service.ps1 -StopOnly` / `-SkipCopy` and `uninstall-service.ps1 -CheckLockOnly` / `-KeepInstallDir`
for everything else, so the manual scripts and the installer share one implementation. The Arabic wizard text is
vendored in `installer\Languages\Arabic.isl`, so builds don't depend on which translations Inno Setup ships.
`AppId` in `Sarim.iss` must never change: upgrades and winget find the installed app by it.

### Release

Bump `<Version>` in `src\Sarim.UI\Sarim.UI.csproj`, commit, then push a matching tag:

```powershell
git tag v0.5.0
git push origin v0.5.0
```

`.github/workflows/release.yml` checks that the tag matches `<Version>`, runs `dotnet test -c Release`, builds the
installer and publishes a GitHub Release with `Sarim-Setup-<version>.exe` and `SHA256SUMS.txt`. Running it by hand
(**Actions → Release → Run workflow**) creates a draft release for the current `<Version>` instead.
