# CLAUDE.md — Sarim (Windows Productivity & App/Web Blocker)

## 1. Project Overview & Tech Stack
Build **Sarim**, a tamper-resistant Windows website, application, and PC lockout blocker modeled after Cold Turkey Blocker.
- **Runtime & Language:** C# / .NET 10 LTS (`net10.0-windows`)
- **Desktop UI:** WPF using `Wpf.Ui` (Lepoco WPF-UI Fluent Design theme) + System Tray integration
- **Background Enforcement:** .NET Worker Service (`Microsoft.Extensions.Hosting.WindowsServices`) running as `LocalSystem`
- **Watchdog Guardian:** Lightweight secondary C# console/background executable (`Sarim.Guardian`)
- **Browser Extension:** Chrome/Edge/Brave Manifest V3 extension (`declarativeNetRequest` + `tabs` + `scripting` + `alarms`)
- **Database:** SQLite (`Microsoft.Data.Sqlite`) stored in `%ProgramData%\Sarim\sarim.db` with WAL mode enabled
- **IPC:**
  - UI <-> Service: Named Pipes (`Sarim_IPC_Pipe`) with ACLs restricting write access when a strict lock is active
  - Extension <-> Service: Local loopback HTTP server (`http://127.0.0.1:41927`) secured via a shared token stored in `%ProgramData%\Sarim\auth.token`

## 2. Solution Structure
```text
Sarim.sln
├── src/
│   ├── Sarim.Core/          # Shared models, SQLite repository, schedule engine, IPC DTOs
│   ├── Sarim.Service/       # LocalSystem Windows Service (hosts, firewall, process killer, HTTP & Pipe servers)
│   ├── Sarim.Guardian/      # Watchdog process monitoring Sarim.Service
│   ├── Sarim.UI/            # WPF-UI desktop dashboard & system tray app
│   └── Sarim.Extension/     # Manifest V3 browser extension (JS/HTML/CSS)
├── tests/
│   └── Sarim.Core.Tests/    # xUnit tests for schedule evaluation, rule matching, and lock state transitions
└── scripts/
    └── install-service.ps1       # Admin script to install/uninstall the Windows Service & Guardian
```

**Key files (so you don't need to survey the repo):**
- IPC contracts & DTOs: `src/Sarim.Core/Ipc/IpcContracts.cs` (+ `ServiceStatusExtensions.cs`); service dispatch: `src/Sarim.Service/Ipc/CommandDispatcher.cs`; DI wiring: `src/Sarim.Service/ServiceSetup.cs`
- BiDi name isolation: `src/Sarim.Core/Globalization/BidiText.cs` (UI calls `L.Name()` in `src/Sarim.UI/Services/LocalizationService.cs`)
- Theme: `src/Sarim.UI/Resources/Themes/SaudiLight.xaml` / `SaudiDark.xaml` (keep key-identical), `src/Sarim.UI/Theme/Styles.xaml`, `Theme/SaudiTheme.cs`
- Strings: `src/Sarim.UI/Resources/Localization/Strings.ar-SA.xaml` / `Strings.en-US.xaml`
- Dialogs/toasts: `src/Sarim.UI/Services/UiFeedback.cs`; pages in `src/Sarim.UI/Views/Pages/`, wizard/unlock/picker in `Views/Dialogs/`
- Installer: `installer/Sarim.iss`, `scripts/build-installer.ps1` → `artifacts/Sarim-Setup-<ver>.exe` (never run on the dev host; test in Windows Sandbox); `scripts/uninstall-service.ps1`
- Extension tests: `tests/Sarim.Extension.Tests` (node unit + Playwright e2e)

## 3. Core Enforcement Mechanisms

1. **Domain Blocking (`hosts` + DoH Policy):**
   * Manage entries inside `C:\Windows\System32\drivers\etc\hosts` strictly bounded by `# === SARIM START ===` and `# === SARIM END ===`.
   * Re-verify `hosts` file integrity every 3 seconds during active blocks.
   * Apply Windows Registry policies to disable DNS-over-HTTPS (DoH) and built-in async DNS in Chrome/Edge/Brave (`HKLM\SOFTWARE\Policies\Google\Chrome` & `Microsoft\Edge`: `DnsOverHttpsMode = "off"`, `BuiltInDnsClientEnabled = 0`) while a web block is active, restoring previous values when all blocks expire.

2. **Granular URL, Keyword & Page-Title Blocking (Browser Extension):**
   * Poll `http://127.0.0.1:41927/api/rules` every 2 seconds and push heartbeats to `POST /api/heartbeat`.
   * Block specific URL paths (e.g., `youtube.com/shorts/*` while allowing `youtube.com`), URL keywords, and page titles, redirecting blocked tabs to a clean extension `blocked.html` page showing remaining lock time and a motivational quote.

3. **Browser Anti-Bypass Watchdog:**
   * During any active web block, if `chrome.exe`, `msedge.exe`, or `brave.exe` is running and no valid extension heartbeat has been received within **6 seconds**, `Sarim.Service` terminates that browser process (prevents disabling the extension or opening Incognito without extension permission).

4. **Application & Full-PC ("Frozen Turkey") Blocking:**
   * Scan running processes every 1 second; terminate processes matching active blocklists (by executable name or normalized file path).
   * "Frozen Turkey" mode locks the workstation (`LockWorkStation` Win32 API) and blocks interactive desktop apps for a scheduled or countdown duration.

5. **Lock Modes (Strict Enforcement):**
   * **Unlocked:** User can edit/stop blocks freely.
   * **Timer Lock:** Cannot be edited, paused, or stopped until the target UTC timestamp passes (uses monotonic uptime tracking alongside wall-clock time to resist system clock tampering).
   * **Schedule Lock:** Enforces recurring weekly time windows automatically.
   * **Random Text Lock:** Requires typing a 40–80 character random string to unlock early.
   * **Restart Lock:** Remains active until the next system reboot.

## 4. CRITICAL DEVELOPMENT SAFETY RULES (`#if DEBUG`)

To prevent locking the developer out of the machine during testing:

* **Never** modify `DisableTaskMgr` in the Registry, **never** auto-kill browsers for missing extension heartbeats, and **never** auto-respawn killed services when compiled in `DEBUG` mode or when `C:\ProgramData\Sarim\DEV_BYPASS.flag` exists.
* Guard all destructive system actions behind an `ISystemEnvironmentGuard` interface with an explicit `IsStrictEnforcementAllowed()` check.

## 5. Coding Standards & Workflow

* Use `context7` to verify `.NET 10`, `Wpf.Ui`, and Manifest V3 API syntax before writing boilerplate.
* Follow TDD: write xUnit tests in `Sarim.Core.Tests` for all schedule, lock-state, and rule-parsing logic before implementing services.
* Keep async cancellation tokens (`CancellationToken`) wired cleanly through every background loop.
