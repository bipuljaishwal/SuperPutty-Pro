# SuperPutty Pro — Full Phase-by-Phase Implementation Plan

> **Target Runtime:** `.NET 10` (`net10.0` for `SuperPutty.Core` / `SuperPutty.Security` / `SuperPutty.PluginSdk`; `net10.0-windows10.0.19041.0` for `SuperPutty.Windows` / `SuperPutty` / `SuperPuttyUnitTests`)  
> **Starting Baseline:** `v1.8.12.0` (34/34 CI tests passing, Dark Mode polished, Working Uninstaller, `What's New` release workflow & `.agents/skills/superputty-release/SKILL.md`)  
> **License:** MIT (preserving Jim Radford's original SuperPuTTY copyright & license headers in all existing files, `License.txt`, and `AboutBox1`)

---

## Engineering Standards & Definition of Done (Applies to EVERY Phase)

1. **Zero shortcuts or placeholders:** Every class, button, menu item, shortcut, and setting must be fully implemented, wired into the UI (`Tools` / `View` / `Ctrl+K` / `Options`), and functional end-to-end. No `// TODO: implement` stubs.
2. **Security by default:**
   - Never pass secrets via CLI args by default (`-pw` remains opt-in `false` by default).
   - Every log line, audit entry, snapshot metadata row, and error dialog passes through `CoreSecretRedactor` / `SensitiveDataRedactor`.
   - All XML readers enforce `DtdProcessing.Prohibit` and `XmlResolver = null`.
   - Never store plaintext credentials in `Sessions.XML`, `session-journal.json`, `team-inventory.json`, `server-map.json`, or cloud bundles.
3. **Clean Architecture & Testability:**
   - Pure logic, schemas, parsers, state machines, and interfaces live in `SuperPutty.Core` (`net10.0`, **zero NuGet dependencies**).
   - Cryptography & key storage live in `SuperPutty.Security` (`net10.0`, existing `Konscious.Security.Cryptography.Argon2`).
   - Windows/OS/SSH/SQLite/OAuth implementations live in `SuperPutty.Windows` (`net10.0-windows10.0.19041.0`).
   - WinForms UI controls, DockPanel windows, High-DPI (`PerMonitorV2`), and `ModernTheme` (Dark / Light / System / Slate Blue) live in `SuperPutty`.
4. **Full UI Quality:**
   - DPI-safe relative/flow layouts (never overlapping or clipped at 100%, 125%, 150%, 200%).
   - Full Dark Mode & Light Mode parity (`ModernTheme.ApplyTheme`, dark title bars, dark scrollbars, custom GDI+ double-buffered rendering).
5. **Phase Release Gate (per `.agents/skills/superputty-release/SKILL.md`):**
   - Add dedicated unit/integration test class for every feature and **register it in `.github/workflows/ci-cd.yml`'s `dotnet test --filter`**.
   - Local `dotnet test` (100% pass) + `dotnet build SuperPuttySetup\SuperPuttySetup.csproj -c Release` (0 warnings, 0 errors).
   - Update `docs/USER_GUIDE.md` & GitHub Wiki with newly shipped features.
   - Write curated `.github/release-notes/v<version>.md`, push, run CI/CD, and verify all 8 release assets + `isDraft: false`.

---

## Feature & Phase Overview Matrix

| Phase | Target Release | Features Included | New NuGet Packages |
|---|---|---|---|
| **Phase 1** | `v1.9.0.0` | **1.** Crash Recovery<br>**2A.** Broadcast Command to All Tabs (per-tab ON/OFF toggle)<br>**2B.** Saved Commands / Snippets + 2-char Auto-Completion | None |
| **Phase 2** | `v1.9.5.0` | **3.** Built-in SFTP File Browser (FileZilla-style, Queue, `chmod`, Drag-Drop)<br>**4.** Secure Vault (`.ppk`/`.pem` encrypted blobs, Auto-Unlock & Idle/Lock/Sleep Auto-Lock) | None |
| **Phase 3** | `v2.0.0.0` | **5.** Sidebar Server Dashboard (GDI+ sparkline graphs, Green/Yellow/Red health)<br>**7A.** Full Activity Audit History (Searchable SQLite FTS5, non-AI) | `Microsoft.Data.Sqlite` (in `SuperPutty.Windows` only) |
| **Phase 4** | `v2.1.0.0` | **6.** Encrypted Sessions Sync (OneDrive / Google Drive OAuth PKCE + Local Folder)<br>**7C.** Auto-Doctor (Background health watcher, alerts & 1-click fixes) | None |
| **Phase 5** | `v2.2.0.0` | **7B.** Visual Server Map (Drag-drop infra graph + visual tunnel drawing)<br>**7D.** Command Undo (Pre-execution snapshots + `Ctrl+Alt+Z` / `Ctrl+Z` restore)<br>**8.** Microsoft Store Submission Readiness (`9NFXVMH6J4D9`) | None |

```mermaid
flowchart LR
    P1["Phase 1 — v1.9.0.0\nCrash Recovery\nBroadcast + Per-Tab Toggle\nSnippets + Autocomplete"] --> P2["Phase 2 — v1.9.5.0\nSFTP Browser + Queue\nVault Keys (.ppk/.pem)\nAuto-Unlock & Auto-Lock"]
    P2 --> P3["Phase 3 — v2.0.0.0\nServer Dashboard Graphs\nSQLite FTS5 Audit Log"]
    P3 --> P4["Phase 4 — v2.1.0.0\nCloud Sync (Drive/OneDrive)\nAuto-Doctor + 1-Click Fix"]
    P4 --> P5["Phase 5 — v2.2.0.0\nVisual Server Map\nScoped Command Undo"]
```

---

## Phase 1 (`v1.9.0.0`) — Core Resilience & Productivity

### 1. Crash Recovery
**Goal:** If SuperPutty Pro crashes, gets killed, or Windows restarts, reopen all tabs, panes, custom titles, active tab focus, backend type, and broadcast state on next launch — with zero corruption and zero secret storage.

- **Existing baseline:** `AutoRestoreLayout.XML` saved mainly on graceful close (`frmSuperPutty.cs`); `SplashScreenForm.cs` already renders smooth startup restoration.
- **New files:**
  - `src/SuperPutty.Core/Storage/WorkspaceSnapshotJournal.cs` — pure JSON journal model (`schemaVersion = 1`), atomic temp-write + `Flush(true)` + `File.Replace` semantics, stale-PID detection logic, merge/filter selected tabs.
  - `src/SuperPutty.Windows/Recovery/RestartManagerInterop.cs` — `RegisterApplicationRestart` / `UnregisterApplicationRestart` P/Invoke so Windows Update / reboot automatically relaunches SuperPutty Pro with `--recover`.
  - `SuperPutty/Gui/CrashRecoveryDialog.cs` — themed modal/banner allowing **Restore All**, **Choose Tabs...** (checkbox list with session name, folder, host, backend, timestamp), or **Discard**.
- **Modified files:**
  - `SuperPutty/frmSuperPutty.cs` — dirty flag tracking on tab open/close/reorder/rename/broadcast-toggle/dock-change; 2s debounced save + 30s heartbeat; `running.pid` lock file written on startup and marked `cleanShutdown: true` on graceful exit; snapshot `layout.snapshot.xml` alongside `session-journal.json`; non-blocking recovery prompt on unclean startup.
  - `SuperPutty/Program.cs` — register Restart Manager and pass `--recover` handling safely.
  - `SuperPutty/Utils/CommandLineOptions.cs` — parse `--recover` flag without breaking existing CLI flags.
  - `SuperPutty/dlgFindPutty.cs` — add **Enable Crash Recovery & Auto-Restore Snapshot** checkbox + snapshot interval selector (default: ON, 30s) in **Options → Advanced**.
- **Journal location:** `%LOCALAPPDATA%\SuperPuttyPro\recovery\session-journal.json` (zero passwords/tokens — references `SessionId` only).
- **Automated tests (`SuperPuttyUnitTests/Phase4ResilienceAndProductivityTests.cs`):**
  - Atomic save writes cleanly and preserves previous snapshot if target write fails.
  - Corrupt JSON / truncated `.tmp` file falls back gracefully to last good snapshot without throwing.
  - Unclean shutdown (`cleanShutdown == false` or stale PID) triggers recovery; clean shutdown does not.
  - Selective tab restore filters out unchecked tabs and handles deleted sessions safely.
  - Zero sensitive fields (`Password`, `-pw`, `ApiToken`) serialized into journal JSON.
- **Definition of Done:**
  - [ ] Kill `SuperPuttyPro.exe` via Task Manager with 3+ tabs open (including custom tab name, active tab, and broadcast toggle OFF on 1 tab) → relaunch → prompt appears → **Restore All** reopens all tabs in exact order with titles & toggles intact.
  - [ ] Normal exit → relaunch → no false crash banner.

### 2A. Broadcast Command to All Tabs (with Per-Tab ON/OFF Toggle)
**Goal:** Type once, execute simultaneously across 5 / 10 / 50 open PuTTY **and** ConPTY tabs, with instant visual per-tab ON/OFF control and mandatory PROD safety gating.

- **Existing baseline:** `acceptCommandsToolStripMenuItem` on `ctlPuttyPanel`, `tsSendCommandCombo`, and `SafetyGuardService.EvaluateBroadcast(...)`.
- **New files:**
  - `SuperPutty/Gui/BroadcastBarControl.cs` — toggleable bar (`View → Broadcast Command Bar`, hotkey `Ctrl+Shift+B`, and `Ctrl+K` entry) with:
    - Arm toggle (**Broadcast: OFF / ON** — amber/red border accent when armed on 1+ `PROD` tab).
    - Target filter pills (`All`, `DEV`, `STAGING`, `PROD`, `Checked`).
    - Quick actions (`All ON`, `All OFF`, `Invert`, `Send`).
    - Live target counter (`Target: 8/12 tabs [2 PROD]`).
    - Execution summary pill (`Last: 8 OK, 0 failed`).
    - **Note:** Line-buffered Enter-to-send by default (safest for multi-server ops); no silent partial keystroke broadcast.
- **Modified files:**
  - `SuperPutty/ctlPuttyPanel.cs` — expose `bool AcceptBroadcast` synced with `acceptCommandsToolStripMenuItem`, plus `Task<bool> SendCommandAsync(string payload)`.
  - `SuperPutty/Gui/ConPtyTerminalPanel.cs` — expose matching `bool AcceptBroadcast` and `Task<bool> SendCommandAsync(string payload)` so ConPTY tabs participate identically alongside PuTTY tabs!
  - `SuperPutty/Gui/TerminalTabBar.cs` — render clickable per-tab broadcast indicator dot (`●` green = ON, `○` muted = OFF) when Broadcast Mode is active; clicking toggles only that tab without switching tabs.
  - `SuperPutty/frmSuperPutty.cs` — `SemaphoreSlim(10)` async fan-out so broadcasting to 50 tabs never blocks the UI thread; integrates `SafetyGuardService.EvaluateBroadcast(...)` confirmation when 2+ targets include `PROD` or multi-line input; handles disconnected tabs gracefully.
- **Automated tests (in `Phase4ResilienceAndProductivityTests.cs`):**
  - Per-tab ON/OFF filtering skips disabled and disconnected tabs.
  - Environment filter chips (`All` / `DEV` / `STAGING` / `PROD`) select exact target subsets.
  - 50-target fan-out runs concurrently within semaphore limit and returns accurate OK/Failed counts.
  - `PROD` + multi-target triggers `RequiresConfirmation = true`.
- **Definition of Done:**
  - [ ] Works seamlessly across mixed PuTTY + ConPTY tabs.
  - [ ] Per-tab dot toggle works with 1 click directly in the tab bar.
  - [ ] Disconnected tabs never crash or hang the batch; summary shows exact counts.

### 2B. Saved Commands (Snippets) + 2-Character Auto-Completion
**Goal:** Save reusable commands (`docker ps`, `sudo systemctl restart nginx`, parameterized `kubectl logs {{pod}}`), auto-suggest after typing **2 characters**, and run in 1 click on any tab.

- **Existing baseline:** `SavedSnippet` in `SuperPutty/Config/AppConfigModel.cs`; execution in `CommandPaletteForm.cs` (`Ctrl+K`) and `frmSuperPutty.ExecuteSnippetOnActiveSession`.
- **New files:**
  - `src/SuperPutty.Core/Snippets/SnippetSuggestionEngine.cs` — pure engine with:
    - Prefix matching on `Alias`, `Name`, and `CommandText` (triggers at length ≥ 2, or immediately on `Ctrl+Space`).
    - Fuzzy fallback + frecency scoring (`UseCount`, `LastUsedUtc`).
    - `{{variable}}` placeholder extractor & safe renderer.
  - `SuperPutty/Gui/SnippetPopupControl.cs` — borderless, owner-drawn, DPI-aware dark/light autocomplete popup anchored beneath `BroadcastBarControl` and `tsSendCommandCombo` (`Up`/`Down`, `Tab` insert, `Enter` run, `Esc` dismiss).
  - `SuperPutty/Gui/SnippetManagerDialog.cs` — full CRUD manager (**Add / Edit / Delete / Duplicate / Import JSON / Export JSON**) with `Name`, `Alias`, `Category`, `CommandText`, `Description`, `Tags`, `AppendNewLine`, `IsDangerous`.
  - `SuperPutty/Gui/SnippetsPanel.cs` — dockable **Snippets** sidebar (`View → Snippets Panel`) grouped by category with search box, **▶ Run** (active tab), **Broadcast**, and **Copy** buttons.
  - `SuperPutty/Gui/SnippetVariablesDialog.cs` — compact dynamic form prompted when a snippet contains `{{var}}` placeholders.
- **Modified files:**
  - `SuperPutty/Config/AppConfigModel.cs` — extend `SavedSnippet` with backward-compatible optional fields (`Alias`, `Category`, `UseCount`, `LastUsedUtc`, `IsDangerous`).
  - `SuperPutty/Config/JsonSettingsStore.cs` — seed a small set of helpful non-destructive default snippets on first creation only (e.g., `docker ps`, `df -h`, `free -h`, `uptime`).
  - `SuperPutty/Gui/ConPtyTerminalPanel.cs` — wire `Ctrl+Space` snippet insertion into ConPTY tabs safely.
  - `SuperPutty/frmSuperPutty.cs` — add **Tools → Manage Snippets...**, **View → Snippets Panel**, `Ctrl+K` entries, and autocomplete hook on `tsSendCommandCombo` + `BroadcastBarControl`.
- **Honest Boundary:** Inside external `putty.exe` windows, raw keystroke interception for popup autocomplete is not reliably supported without invasive Win32 hooks; autocomplete operates cleanly in the **Broadcast / Command Bar**, **Snippets sidebar**, **Command Palette (`Ctrl+K`)**, and **ConPTY tabs**.
- **Automated tests (in `Phase4ResilienceAndProductivityTests.cs`):**
  - 2-char prefix matching returns ranked suggestions (alias > name prefix > command prefix > fuzzy).
  - 1-char query returns empty unless `forceAll = true` (`Ctrl+Space`).
  - Frecency bumps used snippets higher over time.
  - `{{var}}` extraction and substitution handles repeated variables and rejects missing required values.
  - JSON export/import round-trips cleanly without losing backward compatibility with older `SavedSnippet` JSON.
- **Definition of Done:**
  - [ ] Type `do` in Command Bar or Broadcast Bar → popup suggests `docker ps` → `Tab` inserts or `Enter` runs immediately.
  - [ ] Snippets sidebar executes in 1 click on active tab and updates `UseCount`.
  - [ ] `{{service}}` snippet prompts cleanly before running and confirms if `IsDangerous` or `PROD`.

---

## Phase 2 (`v1.9.5.0`) — FileZilla-Style SFTP & Complete Encrypted Vault

### 3. Built-in SFTP File Browser (Full WinSCP / FileZilla Replacement)
**Goal:** Full-featured docked right-side dual-pane SFTP browser with bidirectional drag-drop, transfer queue (progress/speed/ETA/pause/cancel/retry), recursive folders, `chmod`, overwrite policy, remote edit-and-save, and SHA-256 verification.

- **Existing baseline:** `SftpSidePanel.cs`, `SftpDockWindow.cs`, `SshNetServices.cs` (`SshConnectionFactory.Build`), `IntegrityVerifier.cs`.
- **New files:**
  - `src/SuperPutty.Core/Sftp/TransferModels.cs` — `TransferDirection`, `TransferState`, `OverwritePolicy` (`Ask`, `Overwrite`, `Skip`, `Rename`), `TransferJobSnapshot`, `SftpPermissions` (octal parser/formatter `0755` ↔ `rwxr-xr-x`).
  - `src/SuperPutty.Windows/Sftp/SftpTransferQueue.cs` — bounded concurrency queue (2–3 concurrent transfers), byte progress callbacks, rolling speed/ETA calculator, per-job `CancellationTokenSource`, retry failed, recursive directory upload/download, optional SHA-256 verification via `IntegrityVerifier`.
  - `SuperPutty/Gui/dlgChmod.cs` — owner/group/other checkbox grid + live octal box (`0644`, `0755`, etc.) + optional recursive apply checkbox.
  - `SuperPutty/Gui/dlgTransferConflict.cs` — `Overwrite` / `Skip` / `Rename` / `Apply to all` dialog showing local vs. remote size & modified time.
- **Modified files:**
  - `SuperPutty/Gui/SftpSidePanel.cs` — upgrade into complete FileZilla-style UI:
    - Toolbar: `Back`, `Up`, `Refresh`, `New Folder`, `New File`, `Upload`, `Download`, `Sync Active Tab`, `Delete`.
    - Breadcrumb path bars + local/remote sorting by Name / Size / Modified / Permissions.
    - Bidirectional drag-and-drop: Local → Remote (files & folders) AND Remote → Local (files & folders), plus drag from Local pane → Remote pane **and** Remote pane → Local pane + external Explorer file drop onto Remote pane.
    - Context menus: Open/Edit (remote temp file + `FileSystemWatcher` auto-upload on save), Rename, Delete (confirmed), `chmod` Permissions..., Copy Remote Path, Verify SHA-256, Download/Upload.
    - Collapsible bottom **Transfer Queue** `DataGridView`/`ListView` with progress bar, speed, ETA, Cancel, Retry, Clear Completed.
  - `SuperPutty/Gui/SftpDockWindow.cs` — dock right by default (`DockState.DockRight`), auto-follow active SSH tab (resolving PuTTY registry profile + `VaultReferenceId` + session's saved `LocalPath`/`RemotePath`), show clear connection status & Disconnect button.
- **Automated tests (`SuperPuttyUnitTests/Phase5SftpAndVaultTests.cs`):**
  - `SftpPermissions` octal ↔ bitmask ↔ `rwxr-xr-x` round-trip tests (including invalid inputs).
  - `SftpTransferQueue` ordering, cancellation, retry, speed/ETA calculation, and SHA-256 mismatch failure handling.
  - Recursive path normalization prevents directory traversal (`..`) escape on local download targets.
- **Definition of Done:**
  - [ ] Connect from active SSH tab with 1 click (PuTTY profile or Vault key/password).
  - [ ] Drag folder from Windows Explorer or Local pane onto Remote pane → queue shows live progress, speed, ETA, and SHA-256 verified badge.
  - [ ] Drag file from Remote pane to Local pane → downloads cleanly with conflict prompt if file exists.
  - [ ] `chmod`, Rename, New Folder, Delete, and remote Edit-and-Save all work end-to-end.

### 4. Secure Vault (Passwords + `.ppk` / `.pem` Keys, Auto-Unlock & Auto-Lock)
**Goal:** Encrypt passwords, passphrases, API tokens, **and full `.ppk`/`.pem`/OpenSSH private key files** under one Master Password (Argon2id + AES-256-GCM), with opt-in Windows DPAPI/Hello auto-unlock on login and automatic locking on idle, screen lock, or sleep.

- **Existing baseline:** `AesGcmArgon2Vault.cs`, `WindowsHelloVaultUnlock.cs`, `CredentialVaultPanel.cs`, `SessionData.VaultReferenceId`.
- **New files:**
  - `src/SuperPutty.Windows/Vault/VaultAutoLockMonitor.cs` — monitors:
    - Win32 `GetLastInputInfo` idle timer (configurable: `1 / 5 / 15 / 30 min / Never`, default `15 min`).
    - `SystemEvents.SessionSwitch` (`SessionLock`, `SessionLogoff` → lock immediately).
    - `SystemEvents.PowerModeChanged` (`Suspend` → lock immediately).
  - `src/SuperPutty.Windows/Vault/VaultKeyMaterializer.cs`:
    - **SSH.NET (SFTP, Tunnels, Telemetry, Auto-Doctor):** pure in-memory `PrivateKeyFile(new MemoryStream(bytes), passphrase)` — **zero bytes ever written to disk**.
    - **ConPTY `ssh.exe`:** pipes key to `ssh-add -` via stdin when OpenSSH Agent is running (zero temp file).
    - **PuTTY (`putty.exe`):** prefers **Pageant** IPC loading when available; fallback writes a short-lived current-user-ACL-only temp key under `%LOCALAPPDATA%\SuperPuttyPro\tmp\` and **zeros + deletes** it on session close or app exit.
  - `SuperPutty/Gui/VaultSettingsDialog.cs` — configure:
    - Unlock mode: `Master Password Only` / `Windows Hello Quick-Unlock (DPAPI)` / `Auto-Unlock on Windows Login (DPAPI CurrentUser — opt-in)`.
    - Idle auto-lock timeout dropdown.
    - Lock on screen lock / sleep checkboxes (default ON).
    - Change Master Password (re-encrypts all entries atomically!).
    - Export encrypted vault backup / Restore backup.
- **Modified files:**
  - `src/SuperPutty.Core/Models/CredentialModels.cs` — add `CredentialKind.PrivateKeyContent` (plus optional companion passphrase reference ID stored inside vault metadata).
  - `src/SuperPutty.Security/Vault/AesGcmArgon2Vault.cs` — add `StorePrivateKeyBytes(refId, bytes, passphraseRefId)`, `GetPrivateKeyBytes(refId)`, `ChangeMasterPassphrase(oldPass, newPass)` (atomic temp-file replace + verify key-check before swapping!), and `Lock()` deterministic zeroing of `_masterKey` and cached data.
  - `src/SuperPutty.Windows/Ssh/SshNetServices.cs` — update `SshConnectionFactory.Build(...)` to accept in-memory `byte[]? privateKeyBytes` + `passphrase`.
  - `SuperPutty/Gui/CredentialVaultPanel.cs` — add **Import Key (`.ppk`/`.pem`)...** (drag-drop supported, optional secure prompt to remove plaintext source file after verified round-trip), **Export Key...** (re-authenticates before exporting), **Vault Settings...**, live auto-lock countdown indicator, and zero sensitive fields when locked.
  - `SuperPutty/frmSuperPutty.cs` — wire `VaultAutoLockMonitor` on startup, auto-unlock on login if opted-in, and wire `VaultKeyMaterializer` into SFTP / Tunnels / Telemetry / ConPTY.
- **Automated tests (in `Phase5SftpAndVaultTests.cs`):**
  - `PrivateKeyContent` round-trips exact binary/UTF-8 bytes through Argon2id + AES-256-GCM; wrong passphrase fails cleanly.
  - `ChangeMasterPassphrase` preserves every secret and invalidates the old passphrase.
  - `Lock()` clears key buffers and rejects reads until re-unlocked.
  - `VaultAutoLockMonitor` idle-threshold logic triggers lock deterministically via injectable clock/idle provider.
  - Temp fallback file ACL restricts access to current Windows user and zero-wipes on `Dispose()`.
- **Definition of Done:**
  - [ ] Import a `.pem` / `.ppk` key into Vault, connect SFTP + Tunnel + Telemetry with **zero plaintext key on disk**.
  - [ ] Changing idle timeout to 1 min locks Vault automatically and clears UI; locking Windows (`Win+L`) locks Vault immediately.
  - [ ] Changing Master Password works cleanly without losing any entry.

---

## Phase 3 (`v2.0.0.0`) — Sidebar Server Dashboard & Activity Audit History

### 5. Sidebar Server Dashboard (Visual Graphs + Green / Yellow / Red Health)
**Goal:** Dockable sidebar showing live CPU %, RAM %, Disk %, Uptime, Load, and optional Network RX/TX for **all connected SSH servers** with smooth GDI+ sparklines and Green / Yellow / Red health cards.

- **Existing baseline:** `LinuxTelemetryParser.cs` (clean stdin POSIX probe), `TelemetryBarControl.cs`, `ProbeViaPlinkAsync`, `SshNetTelemetryCollector`.
- **New files:**
  - `src/SuperPutty.Core/Telemetry/TelemetryHistoryStore.cs` — bounded ring buffer (default 60 samples = 5 min) per server key, computes:
    - **True CPU %** from delta of two `/proc/stat` samples (keeps Load Average as secondary metric).
    - **Network RX/TX KB/s** from delta of `/proc/net/dev`.
    - **Health state:** `Healthy` (Green: CPU < 70%, RAM < 75%, Disk < 80%), `Warning` (Yellow: CPU 70–90%, RAM 75–90%, Disk 80–90%), `Critical` (Red: > 90% or unreachable), `Offline` (Gray).
    - Configurable thresholds model (`TelemetryThresholds`).
  - `SuperPutty/Gui/ServerDashboardPanel.cs` — dockable `ToolWindow` (`View → Server Dashboard`, `Ctrl+K` entry) featuring:
    - Filter bar (`All`, `Healthy`, `Warning`, `Critical`) + Pause/Resume + Refresh Now + Interval selector (`5s / 10s / 30s`).
    - Custom double-buffered GDI+ **`ServerHealthCard`** controls (zero third-party chart bloat, crisp High-DPI, Dark/Light aware):
      - Left color health stripe (`Green` / `Yellow` / `Red` / `Gray`).
      - Hostname + Env badge (`PROD`/`STAGING`/`DEV`) + Uptime.
      - Live **CPU % sparkline** + **RAM % sparkline** with translucent area fill.
      - Horizontal **Disk `/` bar** colored by threshold.
      - Click card → focuses that server's tab; right-click → `Open SFTP`, `Open Tunnel Manager`, `Copy Metrics`, `Reconnect`.
      - Hover tooltip → Load 1/5/15m, Used/Total GB, RX/TX, probe source (`plink` / `SSH.NET`).
- **Modified files:**
  - `src/SuperPutty.Core/Telemetry/LinuxTelemetryParser.cs` — extend `ProbeScript` / `ProbeCommand` to include `/proc/stat` aggregate `cpu` line and `/proc/net/dev` total bytes (fully backward compatible with existing `Parse()` tests!).
  - `src/SuperPutty.Core/Models/TelemetrySnapshot.cs` — add optional `CpuIdleTicks`, `CpuTotalTicks`, `NetRxBytes`, `NetTxBytes`, `Load1m`, `Load5m`, `Load15m`.
  - `SuperPutty/frmSuperPutty.cs` — shared background multi-server polling coordinator (`SemaphoreSlim(4)` concurrency cap, staggered intervals, exponential backoff 5s → 15s → 60s for unreachable hosts) feeding **both** `TelemetryBarControl` (active tab) and `ServerDashboardPanel` (all connected tabs) and **Auto-Doctor** (Phase 4)!
- **Automated tests (`SuperPuttyUnitTests/Phase6DashboardAndAuditTests.cs`):**
  - `/proc/stat` delta calculates exact CPU % (handles counter wrap / first-sample `null` cleanly).
  - `/proc/net/dev` delta computes RX/TX KB/s and ignores loopback `lo`.
  - Threshold classifier returns exact `Healthy` / `Warning` / `Critical` boundaries.
  - Ring buffer stays strictly bounded at capacity (e.g., 60 samples) after 1,000 pushes.
- **Definition of Done:**
  - [ ] Open 3+ SSH tabs → Sidebar Dashboard renders live sparkline cards colored Green/Yellow/Red for every connected server simultaneously.
  - [ ] Clicking any card focuses its terminal tab instantly.
  - [ ] Smooth rendering with zero flicker in both Dark and Light modes.

### 7A. Full Activity Audit History (Searchable, Non-AI)
**Goal:** Log every login, disconnect, command (ConPTY, Command Bar, Broadcast, Snippets), SFTP upload/download/delete/`chmod`, tunnel action, Auto-Doctor remediation, and Command Undo — with timestamp, server, remote user, local user, environment, and **guaranteed secret redaction**, searchable in < 10 ms via SQLite FTS5.

- **Honest Boundary:**
  - ConPTY tabs, Command Bar, Broadcast Bar, Snippets, SFTP, Tunnels, Auto-Doctor, Undo, and session connect/disconnect are **100% captured**.
  - Interactive keystrokes typed directly inside an external `putty.exe` window are **not** hooked/logged (to avoid fragile hooks and password leaks). Optional explicit **Import `~/.bash_history` (Sanitized)** action lets users pull historical Linux shell commands on demand.
- **New NuGet package (Windows project only):** `Microsoft.Data.Sqlite` in `src/SuperPutty.Windows/SuperPutty.Windows.csproj`.
- **New files:**
  - `src/SuperPutty.Core/Abstractions/IAuditLogStore.cs` — pure interface + `AuditEventRecord`, `AuditEventType`, `AuditQueryFilter`.
  - `src/SuperPutty.Windows/Audit/SqliteAuditLogStore.cs` — SQLite WAL-mode DB at `%LOCALAPPDATA%\SuperPuttyPro\audit\activity.db` with `audit_events` table + `audit_fts` FTS5 virtual table, automatic `CoreSecretRedactor.Redact(...)` **before insert**, retention pruning (`30 / 90 / 365 days / Forever`), JSON & CSV export.
  - `SuperPutty/Gui/AuditHistoryDialog.cs` — sleek searchable dialog (`Tools → Activity Audit History...`, `Ctrl+Shift+H`, `Ctrl+K` entry):
    - FTS5 free-text search box.
    - Server dropdown, Event Type filter chips, Environment filter (`PROD`/`STAGING`/`DEV`).
    - Quick date presets (`Today`, `Yesterday`, `Last 7 Days`, `Last 30 Days`, `Custom`).
    - Details pane showing full redacted payload, bytes, SHA-256, and **Copy** / **Export CSV** / **Export JSON** / **Clear History**.
- **Modified files:**
  - `SuperPutty/Gui/ConPtyTerminalPanel.cs` — record commands submitted while NOT in detected password/passphrase prompt (`Password:`, `passphrase`, `[sudo] password`).
  - `SuperPutty/frmSuperPutty.cs`, `SuperPutty/Gui/BroadcastBarControl.cs`, `SuperPutty/Gui/SftpSidePanel.cs`, `SuperPutty/Gui/TunnelManagerPanel.cs` — emit audit events cleanly.
- **Automated tests (in `Phase6DashboardAndAuditTests.cs`):**
  - Insert + FTS5 search query (*"Server 3" + yesterday + COMMAND*) returns exact matching rows in milliseconds.
  - Secret redactor scrubs `-pw secret`, `Bearer tok`, `password=...`, and private key headers before DB persistence.
  - Retention pruner deletes rows older than cutoff while keeping newer rows.
  - CSV/JSON export escapes quotes and newlines cleanly.
- **Definition of Done:**
  - [ ] Connect, run snippet, broadcast command, upload SFTP file, start tunnel → open **Activity Audit History** → filter by server + `Today` → every event appears with exact timestamp, user, server, and zero leaked secrets.

---

## Phase 4 (`v2.1.0.0`) — Encrypted Cloud Sync & Auto-Doctor

### 6. Sessions Sync via Microsoft OneDrive / Google Drive (Zero-Knowledge Encrypted)
**Goal:** Encrypt sessions, folders, snippets, tunnels, server map, layouts, and *optionally* vault keys locally with **AES-256-GCM + Argon2id**, sync to **OneDrive** or **Google Drive** (plus zero-OAuth local synced folders), and restore everything in 1 click on a new laptop.

- **Existing baseline:** `TeamInventorySyncService.cs`, `SplitConfigSchemas.cs`, `AesGcmArgon2Vault.cs`.
- **New files:**
  - `src/SuperPutty.Core/Sync/SyncBundleModels.cs` — `.spbundle.enc` envelope schema (`superputty-pro-sync`, `version = 1`, `kdf = argon2id`, `salt`, `nonce`, `ciphertext`, `tag`), inner payload with `SessionTombstone` (`DeletedUtc`) for accurate multi-device deletes, and deterministic merge engine (`SyncMergeEngine.Merge(local, remote)` detecting field/session conflicts).
  - `src/SuperPutty.Core/Sync/ICloudSyncProvider.cs` — `SignInAsync`, `SignOutAsync`, `UploadBundleAsync`, `DownloadLatestAsync`, `GetRemoteMetadataAsync`.
  - `src/SuperPutty.Security/Sync/SyncBundleCrypto.cs` — encrypts/decrypts `.spbundle.enc` using `Konscious.Security.Cryptography.Argon2` + `AesGcm` with AAD bound to format + version.
  - `src/SuperPutty.Windows/Sync/LocalFolderSyncProvider.cs` — works immediately with `%OneDrive%`, Google Drive Desktop, Dropbox, or iCloud Drive folders (zero OAuth setup required).
  - `src/SuperPutty.Windows/Sync/OAuthPkceLoopbackClient.cs` — reusable RFC 8252 loopback OAuth 2.0 Authorization Code + PKCE helper (`http://127.0.0.1:<port>/callback`, system browser sign-in, DPAPI-encrypted refresh token storage).
  - `src/SuperPutty.Windows/Sync/OneDriveSyncProvider.cs` — Microsoft Graph AppFolder (`Files.ReadWrite.AppFolder`, `offline_access`) storing `/Apps/SuperPutty Pro/sync.spbundle.enc`.
  - `src/SuperPutty.Windows/Sync/GoogleDriveSyncProvider.cs` — Google Drive v3 `drive.appdata` hidden folder (cannot read any other Drive files).
  - `SuperPutty/Gui/CloudSyncDialog.cs` — `Tools → Cloud Sync...`:
    - Choose provider (`OneDrive`, `Google Drive`, `Local Synced Folder`).
    - Sign In / Sign Out (status badge), configurable OAuth Client ID (public PKCE desktop app — no client secret ever embedded).
    - Sync Passphrase entry + explicit **"Include Encrypted Vault Keys"** opt-in checkbox (off by default for extra separation).
    - **Sync Now**, **Auto-Sync on Save** toggle, **Restore Everything (New Laptop)** 1-click wizard.
    - **Conflict Resolution Dialog** (`Keep Local` / `Keep Cloud` / `Keep Both`).
- **Automated tests (`SuperPuttyUnitTests/Phase7CloudSyncAndDoctorTests.cs`):**
  - `.spbundle.enc` encrypt/decrypt round-trip; wrong passphrase fails; 1-bit tamper fails GCM tag authentication.
  - `SyncMergeEngine` handles non-overlapping edits, newer-wins, tombstones (deletes propagate without resurrecting!), and flags true offline conflicts.
  - `LocalFolderSyncProvider` upload/download/metadata end-to-end against temp directory.
  - OAuth PKCE code verifier/challenge generation matches RFC 7636 S256 spec.
- **Definition of Done:**
  - [ ] Export encrypted bundle to folder/OneDrive/Google Drive → inspect raw file on cloud (100% opaque ciphertext, zero readable hostnames or passwords).
  - [ ] Fresh profile → **Restore Everything** → all sessions, folders, snippets, tunnels, layouts restored cleanly.

### 7C. Auto-Doctor (Background Health Watcher + 1-Click Fix)
**Goal:** Deterministically monitor services, disk, CPU, RAM, reboot-required, and SSL cert expiry in the background; raise subtle non-spammy alerts with cooldown/snooze and **explicit user-confirmed 1-click fixes** logged to Activity Audit History.

- **Existing baseline:** `TelemetryHistoryStore` (Phase 3), `ProbeViaPlinkAsync` / `SshNetTelemetryCollector`, `SafetyGuardService`.
- **New files:**
  - `src/SuperPutty.Core/Doctor/DoctorRuleModels.cs` — `DoctorRule` (`ServiceActive`, `DiskPercent`, `CpuPercent`, `RamPercent`, `SslExpiryDays`, `RebootRequired`), `DoctorAlert`, `DoctorSeverity`, `DoctorRemediation`.
  - `src/SuperPutty.Core/Doctor/DoctorRuleEngine.cs` — pure evaluator with:
    - Consecutive failure threshold (`N` samples before firing, prevents flapping).
    - Cooldown & per-`(server, rule)` snooze map (`15m / 1h / 24h`).
    - Auto-resolve when metric returns healthy.
    - Safe remediation command builder (strict allowlist validation on service names `[a-zA-Z0-9_.@-]+` to prevent command injection!).
  - `src/SuperPutty.Windows/Doctor/DoctorProbeRunner.cs` — executes rule checks and confirmed remediations over existing SSH.NET / `plink.exe -batch` channel (zero CLI passwords).
  - `SuperPutty/Gui/AutoDoctorPanel.cs` — dockable drawer (`View → Auto-Doctor`) with:
    - Active Alerts list (`Inspect Logs`, **1-Click Fix**, `Snooze 1h`, `Dismiss`).
    - Rule Manager (Add / Edit / Delete / Enable / Disable rules per server or tag, e.g., watch `nginx` on `PROD`).
    - Header notification badge (`Doctor: 1 alert`) + optional Windows balloon/toast notification.
    - **Mandatory safety gate:** NEVER auto-runs a fix silently; `PROD` fixes show the exact command and require confirmation. Every fix logs `DOCTOR` event to `activity.db`.
- **Automated tests (in `Phase7CloudSyncAndDoctorTests.cs`):**
  - Service name validator blocks shell injection (`nginx; rm -rf /`, `$(id)`, etc.).
  - Flapping guard suppresses single transient failure and fires on `N` consecutive failures.
  - Snooze suppresses duplicate alerts until expiry; recovery auto-resolves alert.
  - SSL expiry parser flags certs `< 14` days cleanly.
- **Definition of Done:**
  - [ ] Add `nginx` rule on test server → stop `nginx` → alert fires after 2 checks → click **Restart nginx** → confirm exact command → service restarts, alert auto-resolves, and `DOCTOR` entry appears in Audit History.

---

## Phase 5 (`v2.2.0.0`) — Visual Server Map & Scoped Command Undo

### 7B. Visual Server Map (Drag-Drop Infra Graph + Visual Tunnel Drawing)
**Goal:** Interactive GDI+ infrastructure map where you drag servers (`Web → App → DB → Redis`), see live health rings from the Server Dashboard, click a node to connect, and **draw lines between nodes to create live SSH tunnels or `ProxyJump` rules visually**.

- **Existing baseline:** `TunnelDefinition.cs`, `SshNetTunnelManager`, `TunnelManagerPanel.cs`, `TelemetryHistoryStore` (Phase 3).
- **New files:**
  - `src/SuperPutty.Core/Models/ServerMapModel.cs` — `server-map.json` schema (non-sensitive, included in Team Sync & Cloud Sync):
    - `MapNode`: `{ Id, SessionId, Label, Role (Web/App/Db/Redis/Bastion/Other), X, Y, CustomColorHex }`
    - `MapEdge`: `{ Id, SourceNodeId, TargetNodeId, Kind (Dependency/ProxyJump/LocalTunnel/RemoteTunnel/SocksTunnel), LocalPort, RemoteHost, RemotePort, TunnelId, AutoStart }`
  - `src/SuperPutty.Core/Map/ServerMapLayoutEngine.cs` — pure geometry & hit-testing (`HitTestNode`, `HitTestEdge`, snap-to-grid, auto-layered left-to-right layout, cycle-safe `ProxyJump` validator).
  - `SuperPutty/Gui/ServerMapPanel.cs` — dockable `ToolWindowDocument` (`View → Visual Server Map`, `Ctrl+K` entry):
    - Custom double-buffered GDI+ canvas supporting smooth pan (middle-drag / Space+drag), zoom (mouse wheel), snap-to-grid, auto-layout, export PNG.
    - Drag sessions directly from `SessionTreeview` onto canvas to drop new nodes.
    - Live health border ring synced from `TelemetryHistoryStore` (`Green` / `Yellow` / `Red` / `Gray`).
    - Double-click node → connect/focus tab; right-click → `Connect`, `Open SFTP`, `Set Role`, `Delete Node`.
    - **Draw Connection Mode** (`Shift+Drag` from node A → node B, or Link toolbar toggle) → popover dialog (`dlgEdgeProperties.cs`):
      - `Documentation link only`
      - `Local Tunnel (-L)` → creates & optionally starts `TunnelDefinition` in `SshNetTunnelManager`!
      - `Remote Tunnel (-R)`
      - `SOCKS Proxy (-D)`
      - `SSH ProxyJump Bastion`
    - Active tunnels render animated dashed lines with port labels & status dots; click edge to start/stop/edit/delete tunnel.
- **Automated tests (`SuperPuttyUnitTests/Phase8MapAndUndoTests.cs`):**
  - Hit-testing, snap-to-grid, and auto-layout handle empty, single-node, multi-tier, and cyclic graphs.
  - `server-map.json` serialization round-trips cleanly and contains zero secrets.
  - `ProxyJump` cycle detector prevents self-loops and `A → B → A` infinite jump chains.
- **Definition of Done:**
  - [ ] Drag 3 sessions onto map, arrange `Web → DB → Redis`, draw tunnel line `Web → DB` (`-L 5432 → db:5432`), start tunnel from the canvas, verify active animation & real port forwarding, save & reload cleanly.

### 7D. Command Undo (Pre-Execution Snapshot + `Ctrl+Alt+Z` / `Ctrl+Z` Restore)
**Goal:** Before running supported mutating filesystem commands (or SFTP delete/overwrite), safely snapshot targets within strict disk/size limits so users can undo cleanly in 1 click (or **`Ctrl+Alt+Z`** inside active terminals / **`Ctrl+Z`** inside the Command Bar & Undo Drawer — **never breaking Linux `Ctrl+Z` SIGTSTP** inside `vim`/`nano`/`less`!).

- **Honest Technical Boundary:**
  - Arbitrary command undo (`DROP TABLE`, `dd`, `mkfs`, `curl -X DELETE`, `shutdown`) is **not** possible on Linux — those are clearly flagged as **Non-Reversible** with an explicit warning gate.
  - **Supported Reversible Operations:**
    - Scoped `rm` (non-root) → copy/move targets to `~/.superputty-undo/<id>/payload` + `manifest.json`.
    - `mv <src> <dst>` → map src↔dst + back up overwritten `<dst>`.
    - `cp <src> <dst>` (when `<dst>` exists) → back up previous `<dst>`.
    - `sed -i`, `truncate`, or `> <file>` → back up target file before write.
    - `chmod` / `chown` → record original `stat -c '%a %u %g %n'`.
    - `SFTP Delete / Overwrite` → keep local/remote backup copy before mutation.
  - *(Bonus Tier: detects Btrfs/ZFS/LVM on host and surfaces optional snapshot hint for package upgrades.)*
- **New files:**
  - `src/SuperPutty.Core/Safety/CommandSnapshotPlanner.cs` — pure POSIX-aware command tokenizer & risk analyzer:
    - Classifies command as `Reversible` (with exact target paths), `NonReversible` (block/warn), or `ReadOnly` (skip).
    - Hard-refuses dangerous system paths (`/`, `/bin`, `/boot`, `/dev`, `/etc/shadow`, `/lib`, `/proc`, `/sys`, `/usr`).
    - Enforces configurable max snapshot size (default **250 MB**) and minimum free space check (`free >= 2 × targetSize`).
    - Generates exact, injection-safe shell snapshot & restore scripts (single-quote POSIX escaping!).
  - `src/SuperPutty.Core/Abstractions/IUndoSnapshotStore.cs` — interface & `UndoSnapshotRecord`.
  - `src/SuperPutty.Windows/Safety/RemoteSnapshotService.cs` — runs pre-check + snapshot + restore over SSH.NET / `plink.exe -batch`, persists index in SQLite `undo_snapshots` table (linked to `activity.db`), and auto-prunes expired snapshots (`> 7 days` or `> 1 GB`).
  - `SuperPutty/Gui/UndoHistoryPanel.cs` — dockable/modal **Undo History** showing reversible commands per server, snapshot size, expiry, **Restore (Undo)**, **Inspect Manifest**, and **Delete Snapshot**.
- **Modified files:**
  - `SuperPutty/Gui/BroadcastBarControl.cs`, `SuperPutty/Gui/ConPtyTerminalPanel.cs`, `SuperPutty/frmSuperPutty.cs` — run `CommandSnapshotPlanner` before executing mutating commands; show toast notification with **Undo** button when a snapshot is created.
  - `SuperPutty/Gui/SftpSidePanel.cs` — optional snapshot backup before SFTP delete/overwrite.
  - `SuperPutty/Properties/Settings.settings` & `dlgFindPutty.cs` — add configurable Undo settings (enable toggle, max snapshot MB, retention days, hotkey).
- **Automated tests (in `Phase8MapAndUndoTests.cs`):**
  - Tokenizer safely handles quoted paths with spaces, escapes single quotes (`'`), and rejects command substitution inside target paths.
  - Classifies `rm -rf /var/www/old` as `Reversible`, `rm -rf /` / `mkfs` / `dd` / `DROP TABLE` as `NonReversible`, and `ls -la` as `ReadOnly`.
  - Size guard blocks snapshot exceeding 250 MB or insufficient free disk.
  - `chmod` / `chown` / `mv` / `sed -i` generate exact reversible restore scripts.
- **Definition of Done:**
  - [ ] Run `rm -rf /tmp/sp-undo-test` via Command Bar or ConPTY → snapshot created & toast shown → press `Ctrl+Alt+Z` (or `Ctrl+Z` in Command Bar / click Undo) → folder & permissions restored byte-for-byte, `UNDO` logged in Activity Audit History.
  - [ ] Run `vim` in terminal and press `Ctrl+Z` → still suspends `vim` natively (SIGTSTP untouched).
  - [ ] Attempt `rm -rf /` → clearly warned as **Non-Reversible**.

### 8. Microsoft Store Submission Readiness (MSIX / Partner Center)
**Goal:** Produce fully compliant, Partner Center–ready MSIX packages (`x64` + `ARM64`) with verified Store identity metadata and zero Store policy violations.

- **Reserved Partner Center Identity Metadata:**
  | Field | Value |
  |---|---|
  | `Package/Identity/Name` | `BipulJaishwal.SuperPuttyPro` |
  | `Package/Identity/Publisher` | `CN=0EE57830-659C-4E8A-8802-E195E5A0F221` |
  | `Package/Properties/PublisherDisplayName` | `Bipul Jaishwal` |
  | Package Family Name (PFN) | `BipulJaishwal.SuperPuttyPro_bh3pzk47j5sny` |
  | Package SID | `S-1-15-2-2245485367-971986033-2909066906-4194574247-3787736013-2079716462-1626911110` |
  | Store ID | `9NFXVMH6J4D9` |
  | Store Deep Link | *Available after the product is live* (`ms-windows-store://pdp/?ProductId=9NFXVMH6J4D9`) |
  | Web Store URL | *Available after the product is live* (`https://apps.microsoft.com/detail/9NFXVMH6J4D9`) |
- **Submission Checklist:**
  - [x] Confirm GitHub repository secrets match: `MSIX_IDENTITY_NAME=BipulJaishwal.SuperPuttyPro`, `MSIX_PUBLISHER=CN=0EE57830-659C-4E8A-8802-E195E5A0F221`, `MSIX_PUBLISHER_DISPLAY_NAME=Bipul Jaishwal`.
  - [x] Verify generated `AppxManifest.xml` inside both `x64` and `ARM64` `.msix` packages matches the Partner Center identity exactly (and note `runFullTrust` restricted capability justification for Partner Center review — see `docs/MICROSOFT_STORE_SUBMISSION.md`).
  - [x] Verify `AppPackageDetector.IsStorePackaged()` suppresses **GitHub auto-updater**, header update pill, and `Check for Updates...` menu item inside MSIX/Store installs (Microsoft Store manages updates).
  - [x] Confirm MSIX tile/splash PNG dimensions (`StoreLogo 50×50`, `Square44x44 44×44`, `Square150x150 150×150`, `Wide310x150 310×150`, `SplashScreen 620×300`) and prepare `PRIVACY.md` + `docs/MICROSOFT_STORE_SUBMISSION.md` *(local WACK run & Partner Center screenshot upload remain manual portal steps)*.
  - [x] Prepare Store listing copy, `runFullTrust` justification, privacy policy (`PRIVACY.md`), and age rating guide (`docs/MICROSOFT_STORE_SUBMISSION.md`).
  - [ ] Record final live Store deep link & Web Store URL in `README.md` and `docs/USER_GUIDE.md` after Microsoft Store publication.

---

## Execution Protocol & Progress Tracker

We will implement **one phase at a time**, completing tests, setup build, docs/wiki update, release notes, and public GitHub release before moving to the next phase:

- [x] **Phase 1 (`v1.9.0.0`)** — Crash Recovery + Broadcast Bar w/ Per-Tab Toggle + Snippets & 2-Char Autocomplete
- [x] **Phase 2 (`v1.9.5.0`)** — FileZilla-Style SFTP Browser + Secure Vault (`.ppk`/`.pem`, Auto-Unlock & Auto-Lock)
- [x] **Phase 3 (`v2.0.0.0`)** — Sidebar Server Dashboard (Graphs & Health Colors) + Activity Audit History (SQLite FTS5)
- [x] **Phase 4 (`v2.1.0.0`)** — Encrypted Cloud Sync (OneDrive / Google Drive / Local Folder) *(Auto-Doctor skipped per scope selection)*
- [ ] **Phase 5 (`v2.2.0.0`)** — Visual Server Map (Drag-Drop Tunnel Drawing) + Scoped Command Undo (`Ctrl+Alt+Z` / `Ctrl+Z`) + Microsoft Store Submission Readiness (`9NFXVMH6J4D9`)
