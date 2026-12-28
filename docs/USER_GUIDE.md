# SuperPutty Pro — Complete Documentation & User Guide

Modern tabbed SSH, ConPTY, Telnet, RLogin, Raw, Serial, SCP, SFTP, VNC, and RDP session manager for Windows built on **.NET 10** (`x64` & `ARM64`) with **PerMonitorV2 High-DPI** rendering, strong security defaults, classic SuperPuTTY compatibility, and cloud-native tooling.

> **Installation Location:** `%LOCALAPPDATA%\Programs\SuperPutty Pro\SuperPuttyPro.exe`  
> **CLI Command Alias:** `superputty-pro` (Winget / portable install)  
> **Repository & Releases:** https://github.com/bipuljaishwal/SuperPutty-Pro/releases  
> **Wiki:** https://github.com/bipuljaishwal/SuperPutty-Pro/wiki

---

## Table of Contents

1. [Getting Started & Installation](#1-getting-started--installation)
2. [Side-by-Side with Legacy SuperPuTTY](#2-side-by-side-with-legacy-superputty)
3. [Interface Overview, Docking & Layouts](#3-interface-overview-docking--layouts)
4. [Session Management, Folders & Importing](#4-session-management-folders--importing)
5. [Protocols & External Tool Integration](#5-protocols--external-tool-integration)
6. [Quick Connect & Send Commands Toolbar](#6-quick-connect--send-commands-toolbar)
7. [Command Line Options Reference](#7-command-line-options-reference)
8. [SuperPuTTY Scripting Language (SPSL)](#8-superputty-scripting-language-spsl)
9. [Command Palette (`Ctrl+K`)](#9-command-palette-ctrlk)
10. [Native Windows ConPTY Tabs](#10-native-windows-conpty-tabs)
11. [Credential Vault & Windows Hello](#11-credential-vault--windows-hello)
12. [SSH Tunnel Manager (`-L` / `-R` / `-D`)](#12-ssh-tunnel-manager--l---r---d)
13. [SFTP Browser & Integrity Verification](#13-sftp-browser--integrity-verification)
14. [Tabbed Server Dashboard & Remote Telemetry Bar](#14-tabbed-server-dashboard--remote-telemetry-bar)
15. [Activity Audit History (SQLite FTS5)](#15-activity-audit-history-sqlite-fts5)
16. [Dynamic Cloud & Container Inventory](#16-dynamic-cloud--container-inventory)
17. [OpenSSH Config Sync (`~/.ssh/config`)](#17-openssh-config-sync-sshconfig)
18. [Team Inventory Sync (Git-Friendly JSON)](#18-team-inventory-sync-git-friendly-json)
19. [Encrypted Cloud Sync (OneDrive & Google Drive)](#19-encrypted-cloud-sync-onedrive--google-drive)
20. [Plugins & TOFU SHA-256 Trust](#20-plugins--tofu-sha-256-trust)
21. [Optional AI Helper (Disabled by Default)](#21-optional-ai-helper-disabled-by-default)
22. [Themes, Custom Icon Themes & High-DPI](#22-themes-custom-icon-themes--high-dpi)
23. [Production Safety Guards, Quick Reconnect & Orphan Cleanup](#23-production-safety-guards-quick-reconnect--orphan-cleanup)
24. [Crash Recovery & Session Journal](#24-crash-recovery--session-journal)
25. [Broadcast Command Bar (`Ctrl+Shift+B`)](#25-broadcast-command-bar-ctrlshiftb)
26. [Saved Commands / Snippets & Autocomplete](#26-saved-commands--snippets--autocomplete)
27. [Security Model & Defaults](#27-security-model--defaults)
28. [Keyboard Shortcuts](#28-keyboard-shortcuts)
29. [Logging, Diagnostics & Troubleshooting](#29-logging-diagnostics--troubleshooting)
30. [License & Attribution](#30-license--attribution)

---

## 1. Getting Started & Installation

### System Requirements
- Windows 10 (19041+) or Windows 11 (`x64` or `ARM64`)
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (required for framework-dependent portable ZIPs / MSIX; installer includes runtime check)
- PuTTY (`putty.exe`) installed separately if using PuTTY-hosted sessions

### Installing PuTTY (Bring Your Own PuTTY)
SuperPutty Pro does **not** bundle `putty.exe`. Install PuTTY via:
- **Winget:** `winget install PuTTY.PuTTY`
- **Official website:** https://www.chiark.greenend.org.uk/~sgtatham/putty/latest.html

On first launch, SuperPutty Pro automatically checks `Program Files\PuTTY` and `Program Files (x86)\PuTTY`, or opens **Options** so you can browse to `putty.exe` (and optionally `pscp.exe`, `mintty.exe`, `WinSCP.exe`, `filezilla.exe`, `tvnviewer.exe`, and `mstsc.exe`).

### Installing SuperPutty Pro
- **Standalone Installer:** `SuperPutty-Pro-Setup-v<version>.exe`
- **Portable ZIP:** Extract `SuperPutty-Pro-v<version>-win-x64-portable.zip` or `win-arm64-portable.zip` and run `SuperPuttyPro.exe`
- **MSIX:** Install the `x64` or `arm64` `.msix` package
- **Chocolatey / Winget:** Use the published `.nupkg` or Winget manifest archive

---

## 2. Side-by-Side with Legacy SuperPuTTY

SuperPutty Pro installs cleanly alongside classic SuperPuTTY without overwriting it:

| Item | Legacy SuperPuTTY | SuperPutty Pro |
|---|---|---|
| Install folder | `%LOCALAPPDATA%\Programs\SuperPuTTY` | `%LOCALAPPDATA%\Programs\SuperPutty Pro` |
| Executable | `SuperPutty.exe` | `SuperPuttyPro.exe` |
| Start Menu folder | `SuperPuTTY` | `SuperPutty Pro` |
| Uninstall registry key | `Uninstall\SuperPuTTY` | `Uninstall\SuperPuttyPro` (with size, icon, and working Uninstaller preserving user data) |
| App settings registry key | `HKCU\Software\JimRadford\SuperPuTTY` | `HKCU\Software\BJ\SuperPuttyPro` |
| Command alias | — | `superputty-pro` |
| Single-instance IPC | .NET Remoting | Current-user Named Pipe (`SuperPuttyPro.SingleInstance.*`) |

Existing `Sessions.XML` and layout XML files remain fully compatible.

---

## 3. Interface Overview, Docking & Layouts

- **Single Modern Tab Bar:** Windows Terminal-style tab bar supporting rounded active tabs, hover states, hover tooltips (full tab title and `host:port`, plus `+` and `▾` controls), close buttons, middle-click close, drag-to-reorder, `+` new tab button, quick-launch dropdown menu, and full **right-click tab context menu** (**Close**, **Close Others**, **Close Tabs to the Right**, **Close All**, **Rename Tab...**, **Duplicate Session**, **Open SFTP Browser**, **Reconnect Session / Refresh Window**, **Accept Broadcast Commands**, and **Copy Tab Title**).
- **Menu & Toolbars (Click-Through):** First click on `File`, `View`, `Tools`, `Help`, or toolbar buttons activates immediately even when focus was inside an embedded PuTTY terminal.
- **Dockable Tool Windows:**
  - **Sessions** — Tree view of folders and sessions with instant search filter and folder icons
  - **Layouts** — Save and restore full multi-tab window arrangements
  - **Session Detail** — Inspect/edit properties of the selected session
  - **Log Viewer** — Live `log4net` diagnostics view
  - **Credential Vault**, **SSH Tunnels**, **SFTP**, **Dynamic Inventory**, and **AI Helper** — Dockable Pro panels
- **Auto-Restore Layout (`<Auto Restore>`):** Automatically saves your open tabs and docked panel layout on exit and restores them on startup.
- **Save / Load Custom Layouts:** Use **File → Save Layout** or the **Layouts** panel to create named workspaces (e.g., *Production Ops*, *Dev Environment*) and switch between them quickly.
- **Window Restrictions:** Enable **Restrict Content to Document Tabs** or **Restrict Floating Windows** in **Tools → Options → GUI**.

---

## 4. Session Management, Folders & Importing

### Organizing Sessions
- Organize sessions into nested folders using `/` in the Session ID (e.g., `Prod/Web/web-01`).
- Use the **Session Manager** (`File → Session Manager...` or `Ctrl+Shift+M`) to search, add, edit, duplicate, move, and delete sessions.
- Configure **Tags** (e.g., `prod, db, primary`) to filter sessions in the Command Palette (`#prod`) and enable production safety guards.
- Set **Environment** (`Auto-detect`, `DEV`, `STAGING`, or `PROD`) directly in **Edit Session** for explicit Broadcast filtering and production safety protection.
- Choose **Sort Folders First**, **Expand on Startup**, **Show Search**, **Filter While Typing**, and **Custom Font** in **Tools → Options → GUI**.

### Importing & Exporting Sessions
- **Import from PuTTY:** Use **File → Import from PuTTY...** (or toolbar button) to import saved sessions from `HKCU\Software\SimonTatham\PuTTY\Sessions`.
- **Import from OpenSSH:** Use **Tools → OpenSSH Config (~/.ssh/config) → Import**.
- **Import / Export Team Inventory:** Use **Tools → Team Sync (JSON)** for secret-free JSON sharing.
- **Legacy `Sessions.XML`:** Automatically loaded from your configured **Settings Folder** (default `Documents\SuperPuTTY\Sessions.XML`). Edit directly via **Tools → Edit Sessions in Notepad** if needed.

---

## 5. Protocols & External Tool Integration

Supported protocols and external clients configured in **Tools → Options → General**:

| Protocol / Tool | Executable | Notes |
|---|---|---|
| **SSH / SSH2** | `putty.exe` or ConPTY `ssh.exe` | Supports PuTTY saved session profiles (`-load`), Pageant, OpenSSH Agent, FIDO2 keys |
| **Telnet / RLogin / Raw / Serial** | `putty.exe` | Standard PuTTY flags & custom `ExtraArgs` |
| **SCP / File Transfer** | `pscp.exe`, built-in **SFTP Browser**, `WinSCP.exe`, `filezilla.exe` | Configurable remote home prefix (`/home/`, `/`) |
| **Mintty / Cygterm** | `mintty.exe` | Auto-detected in `C:\cygwin\bin\` or `C:\cygwin64\bin\` |
| **VNC** | `tvnviewer.exe` / `vncviewer.exe` | Embedded with scrollbars enabled |
| **RDP** | `mstsc.exe` / `wfreerdp.exe` | Embedded Remote Desktop sessions |

---

## 6. Quick Connect & Send Commands Toolbar

### Quick Connect Toolbar (`View → Quick Connection`)
- Select protocol (`SSH`, `Telnet`, `RLogin`, `Raw`, `Serial`, `SCP`, `RDP`, `VNC`), enter `Host`, `Login`, optional saved PuTTY session profile, and press `Enter` to open a tab immediately.
- **Quick Connect** (`View → Quick Connection`): select protocol, host, login, and optional saved PuTTY profile.
- **Note:** Plaintext passwords are blocked by default. Legacy users who explicitly require `-pw` can opt in via **Tools → Options → GUI → Security → Allow -pw password arg (insecure — prefer keys)** after confirming the warning dialog (all logs remain redacted).

### Send Commands Toolbar (`View → Send Commands`)
- Broadcast a command to **all open tabs**, **visible tabs only**, or a **selected subset of tabs** via the document selector.
- Includes **2-character snippet autocomplete** (`Ctrl+Space` for full list; `Up`/`Down`, `Tab` insert, `Shift+Enter` run, `Esc` dismiss).
- Command history can optionally persist across restarts (`Persist Command Bar History` and retention days in **Tools → Options**).
- For full multi-server broadcasting with per-tab ON/OFF dots and `DEV`/`STAGING`/`PROD` filters, use the **[Broadcast Command Bar (`Ctrl+Shift+B`)](#23-broadcast-command-bar-ctrlshiftb)**.
- Production-tagged tabs require explicit confirmation before broadcasting multi-line input.

---

## 7. Command Line Options Reference

Launch `SuperPuttyPro.exe` (or `superputty-pro`) with any of these options:

```text
SuperPuttyPro.exe -layout LAYOUT_NAME
SuperPuttyPro.exe -session SESSION_ID
SuperPuttyPro.exe -[PROTOCOL] -P PORT -l USER -load PUTTY_SESSION HOSTNAME
```

| Flag | Description |
|---|---|
| `-layout <name>` | Launch SuperPutty Pro directly into a saved layout |
| `-session <id>` | Open a specific saved session by Session ID |
| `-ssh` / `-ssh2` | Select SSH protocol (default) |
| `-telnet` | Select Telnet protocol |
| `-rlogin` | Select RLogin protocol |
| `-raw` | Select Raw TCP protocol |
| `-serial` | Select Serial protocol |
| `-cygterm` | Select Cygterm protocol |
| `-vnc` | Select VNC protocol |
| `-rdp` | Select RDP protocol |
| `-scp` | Open SCP transfer mode |
| `-P <port>` | Target port (default: `22`) |
| `-l <username>` | Login username |
| `-load <profile>` | Load a saved PuTTY session profile |
| `--recover` | Relaunch triggered by Windows Restart Manager to prompt Crash Recovery |
| `-pw` / `-pwfile` / `--password` | **Blocked/stripped by default** (opt-in legacy `-pw` setting available under **Options → GUI → Security**) |

Browser `ssh://` URLs with percent-encoded arguments are also parsed safely (with password components stripped).

---

## 8. SuperPuTTY Scripting Language (SPSL)

SuperPutty Pro includes **SPSL** to automate repetitive terminal interactions. Lines starting with `#` are comments.

### Available Commands

| Command | Purpose |
|---|---|
| `OPENSESSION <sessionId>` | Open a saved session tab |
| `CLOSESESSION <sessionId>` | Close a session tab |
| `SENDLINE <text>` | Send a line of text followed by Enter |
| `SENDCHAR <char>` | Send a single character |
| `SENDKEY <key>` | Send a special keystroke (e.g., Enter, Ctrl+C) |
| `SLEEP <ms>` | Pause execution for `<ms>` milliseconds |
| `PROMPT <message>` | Show an input prompt dialog and send the entered text |
| `PWDPROMPT <message>` | Show a masked password prompt dialog and send securely (never stored in script) |

### Example Script
```text
# Check disk and uptime on a server
OPENSESSION Prod/Web-01
SLEEP 1500
SENDLINE uptime
SLEEP 500
SENDLINE df -h
```

---

## 9. Command Palette (`Ctrl+K`)

Press **`Ctrl+K`** anywhere (even while an embedded PuTTY terminal has focus) to open the fuzzy-search Command Palette:
- Jump to **open tabs**
- Launch saved **sessions** and filter by **`#tag`** (e.g., `#prod #db app`)
- Execute saved **snippets** (multi-line snippets require confirmation on `PROD` sessions)
- Toggle **Broadcast Command Bar (`Ctrl+Shift+B`)**, open **Manage Snippets...**, or **Snippets Panel**
- Open **PowerShell 7**, **WSL2**, or **Git Bash** ConPTY tabs
- Open **Credential Vault**, **SSH Tunnel Manager**, **SFTP Browser**, **Dynamic Inventory**, **AI Helper**, **Plugins**, **OpenSSH/Team Sync**, **Theme switcher**, and **Options**

Press `Esc` or click outside the palette to close it.

---

## 10. Native Windows ConPTY Tabs

Open native Windows ConPTY tabs directly from `Ctrl+K` (no Win32 `SetParent` reparenting):
- **PowerShell 7 (`pwsh.exe`)**
- **WSL2 (`wsl.exe`)**
- **Git Bash**
- **OpenSSH (`ssh.exe`)** profiles with `ProxyJump` and FIDO2 (`ed25519-sk`) key support

---

## 11. Credential Vault & Windows Hello

Open via **Tools → Credential Vault...** or **`Ctrl+K`**.

- Encrypted locally in `vault.spvault.json` using **AES-256-GCM + Argon2id** (64 MiB memory, 3 iterations, 4 lanes; unique 96-bit nonce and 128-bit auth tag per entry).
- Stores **`Password`**, **`Passphrase`**, **`PrivateKeyPath`**, **`PrivateKeyContent`** (encrypted `.ppk`/`.pem` key blobs), and **`ApiToken`** entries.
- **Drag-and-drop key import/export:** Drag `.ppk` or `.pem` files directly onto the Vault list (or click **Import Key (.ppk/.pem)...**). Encrypted keys authenticate SSH.NET SFTP sessions in memory without writing decrypted keys to disk. Click **Export Key...** when you need to restore a key file.
- **Entry management:** **Save**, **Edit...**, **Copy Ref ID**, **Copy Secret**, **Delete**, and **Lock Vault** (zeroes the master key from memory immediately).
- **Session bindings:** Paste or pick a Reference ID in **Edit Session → Vault Secret** so SFTP, SSH Tunnel Manager, and Telemetry reuse credentials automatically.
- **Vault Settings... (with Lockout Protection):**
  - **Unlock Mode:** *Master Password Only*, *Windows Hello Quick-Unlock (DPAPI + PIN/Biometric)*, or opt-in *Auto-Unlock on Windows Login (DPAPI CurrentUser)*. Switching to *Master Password Only* prompts you to create a Master Password first if no Vault exists yet, and requires verifying your current Master Password before removing DPAPI quick-unlock keys so you can never lock yourself out.
  - **Auto-Lock:** Configurable idle timeout (`1`, `5`, `15`, `30 minutes`, or `Never`), lock immediately on Windows lock (`Win+L`) / logoff, and lock immediately on sleep/suspend.
  - **Key Rotation & Backups:** Rotate your Master Password (`ChangeMasterPassphrase`) and export/restore encrypted vault backups.

---

## 12. SSH Tunnel Manager (`-L` / `-R` / `-D`)

Open via **Tools → SSH Tunnel Manager...** or **`Ctrl+K`**.

1. Host, Port, and Username auto-fill from the active tab when available.
2. Authenticate using an **OpenSSH private key**, **in-memory password/passphrase**, or a **Vault entry**.
3. Click **Connect**.
4. Select **Local (`-L`)**, **Remote (`-R`)**, or **Dynamic (`-D` SOCKS5)**, enter bind/target ports, click **Add**, then **Start** / **Stop** / **Remove**.

All active tunnels close automatically when the panel or application closes.

---

## 13. SFTP Browser & Integrity Verification

Open via **Tools → SFTP Browser...** or **`Ctrl+K`**.

- FileZilla-style dual-pane **local + remote** file browser powered by `SSH.NET` that opens as a **Document Tab** named **`SFTP: <SessionName>`** — open multiple SFTP tabs simultaneously for different servers with session `LocalPath`/`RemotePath` prefill.
- **Responsive layout & smooth transitions:** Automatically switches to side-by-side panes when wide enough (`≥ 760px`) and stacks vertically on narrow windows.
- **Auto-connect from saved sessions:** Right-clicking a session → **File Transfer** or opening **Tools → SFTP Browser** loads the session's `HostName`, `PortNumber`, `UserName`, `PublicKeyFile` (including PuTTY registry profiles), and `VaultReferenceId` automatically, connects when credentials are ready, and collapses the connection bar upon success.
- **Auto-opens your remote home directory** (e.g., `/home/ubuntu`) instead of read-only `/` with **`⌂ Home`** buttons on both Local and Remote panes.
- **Collapsible 2-row connection bar** (`Host | Port | User | Connect` and `Vault | Unlock | Key file | Password`) with a live status dot and **`▴ Hide / ▾ Connection`** toggle so nothing clips even at narrow widths.
- **Crisp folder/file icons & keyboard navigation:** GDI+ icons, responsive column sizing, directory symlink resolution, drag-drop border highlights, `F5` refresh, `F2` rename, `Del` delete, `Backspace` parent, `Enter` open/upload, and **Open in Explorer**.
- **Inline Vault Unlock & smart entry feedback:** When the Vault is locked, an inline amber **`Unlock`** button appears right beside the Vault dropdown so you can unlock without leaving SFTP (refreshing all open SFTP tabs). When unlocked, picking a **`PrivateKeyPath`** fills the key path directly, **`PrivateKeyContent`** shows `(encrypted Vault key: <id>)` for zero-disk in-memory auth, and **`Password`/`Passphrase`/`ApiToken`** shows `••••• (from Vault: <id>)` without ever exposing plaintext secrets in a textbox.
- **Bidirectional drag-and-drop** upload/download and recursive folder transfers.
- **Graphical Live Transfer Queue:** Bounded concurrency, owner-drawn live progress bars (blue active, green completed, red failed), speed, ETA, cancel, retry, header activity counter, and overwrite **Conflict Dialog**.
- **Error-safe operations:** Permission denied, missing path, and SSH errors show clear actionable status messages instead of crashing.
- **Remote file permissions (`chmod`):** Right-click any remote file or directory to inspect and update POSIX octal/rwx permissions.
- **SHA-256 verification:** Automatic integrity check on uploads (up to 64 MB) and checksum reporting on downloads.
- Double-click a remote file (or right-click → **Edit Locally & Auto-Upload**) to edit locally with automatic re-upload on save.

---

## 14. Tabbed Server Dashboard & Remote Telemetry Bar

Toggle the bottom bar via **View → Remote Telemetry Bar** and open the full-page **Server Dashboard** tab via **View → Server Dashboard** (or **`Ctrl+K`**).

- **Full-page Document Tab with modern SVG & HiDPI Canvas visuals:** 100% offline GPU-accelerated observability view powered by `WebView2` (zero external CDNs, zero extra packages) matching your active Dark / Light / Slate Blue theme.
- **Executive KPI strip:** Monitored hosts (accurate `online` / `offline` count + live pulsing indicator), segmented Fleet Health bar, Average CPU & Memory radial gauges (with total GB), and aggregate Network RX/TX KB/s.
- **Smooth radial gauges & interactive area charts:** Animated 270° SVG arc gauges (**CPU**, **Memory**, **Disk `/`**) plus dual-series smooth Bezier area charts (**CPU & Memory %** and **Network RX/TX KB/s**) with Y-axis gridlines, **interactive hover crosshairs**, and floating tooltips showing exact timestamps and values.
- **Controls & quick actions:** Filter by `All` / `Healthy` / `Warning` / `Critical` / `Offline` (with live counts), search hosts/env, sort by Health/Name/CPU/RAM/Disk, **Pause / Resume**, **Refresh**, choose interval (`5s` / `10s` / `30s`), and click per-card **Focus**, **SFTP**, **Tunnels**, or **Reconnect** buttons.
- **Shared polling coordinator:** Uses bounded concurrency (`SemaphoreSlim(4)`), exponential backoff (`5s → 15s → 60s`) for unreachable hosts, full multi-line `plink.exe` error reporting, or `SSH.NET` with Vault secrets (including zero-disk `PrivateKeyContent` keys).

---

## 15. Activity Audit History (SQLite FTS5)

Open via **Tools → Activity Audit History...**, **`Ctrl+Shift+H`**, or **`Ctrl+K`**.

- **Fast local SQLite FTS5 search:** Stored in WAL-mode `%LOCALAPPDATA%\SuperPuttyPro\audit\activity.db` with punctuation-safe full-text search, server/environment/event-category filters, date presets (`All Time`, `Today`, `Yesterday`, `Last 7 Days`, `Last 30 Days`, `Custom`), and query timing readout.
- **What is captured:** Session connect/disconnect (PuTTY & ConPTY), Broadcast commands, Snippets, Send Commands (skipped when masked), ConPTY typed commands (automatically suppressed during detected password/passphrase/sudo prompts), SFTP upload/download/delete/`chmod`/rename/mkdir (with byte counts & integrity verification), SSH Tunnel start/stop, and Vault lock/unlock events. *(Raw keystrokes typed directly inside external `putty.exe` windows are intentionally not hooked.)*
- **Mandatory pre-insert secret redaction:** Every field passes through `CoreSecretRedactor` before storage — scrubbing `-pw`, Bearer tokens, key/value secrets, URI passwords, and PEM/OpenSSH private key blocks (`[REDACTED_PRIVATE_KEY]`).
- **Import, export & retention:** Import sanitized Linux `~/.bash_history` files, inspect/copy full redacted payloads, export **CSV** / **JSON**, prune entries older than `30 / 90 / 365 days`, or clear history.

---

## 16. Dynamic Cloud & Container Inventory

Open via **Tools → Dynamic Inventory...** or **`Ctrl+K`**.

Read-only, refreshable discovery for:
- **Docker** containers (`docker exec`)
- **Kubernetes** pods (`kubectl exec`)
- **Tailscale** MagicDNS nodes
- **AWS SSM** Session Manager instances
- **Azure** VMs

---

## 17. OpenSSH Config Sync (`~/.ssh/config`)

Available under **Tools → OpenSSH Config (~/.ssh/config)** and **`Ctrl+K`**:
- **Import:** Brings host aliases, `HostName`, `Port`, `User`, `IdentityFile`, and `ProxyJump` into your session tree.
- **Export:** Atomically updates `~/.ssh/config` while preserving comments, blank lines, wildcards, and unmanaged directives (creates `.bak` backup).

---

## 18. Team Inventory Sync (Git-Friendly JSON)

Available under **Tools → Team Sync (JSON)** and **`Ctrl+K`**:
- **Export `team-inventory.json`:** Deterministic, indented JSON (`schemaVersion`) for clean Git diffs. Strictly **secret-free** — strips all CLI `-pw` flags.
- **Import `team-inventory.json`:** Safely merges shared sessions (defensively stripping any stray password arguments).
- Trust pins and plugin opt-ins remain strictly in user-local `local-bindings.json`.

---

## 19. Encrypted Cloud Sync (OneDrive & Google Drive)

Open via **Tools → Cloud Sync (OneDrive / Google Drive)...** or **`Ctrl+K`**.

- **Zero-knowledge encryption (`.spbundle.enc`):** Encrypts sessions, folders, delete tombstones, snippets, tunnels, layouts, and optional already-encrypted Vault blobs locally with **AES-256-GCM + Argon2id** (`64 MiB`, `3` iterations, `4` lanes; AAD bound to format + version + KDF). Cloud providers never see hostnames, usernames, or passwords.
- **Supported providers (OneDrive & Google Drive only):**
  - **Local OneDrive / Google Drive Folder (Zero OAuth Setup):** Auto-detects synced OneDrive and Google Drive Desktop folders and writes `sync.spbundle.enc` atomically.
  - **Microsoft OneDrive (`AppFolder` OAuth PKCE):** Public desktop OAuth 2.0 + PKCE (`Files.ReadWrite.AppFolder`, `offline_access`) using your Azure public client ID — zero embedded client secrets.
  - **Google Drive (`drive.appdata` OAuth PKCE):** Public desktop OAuth 2.0 + PKCE scoped strictly to Google Drive's hidden application data folder (cannot read other Drive files).
- **Safe defaults:** Passphrase is kept strictly in memory (never written to disk), plaintext `SessionData.Password` and CLI `-pw` flags are never exported, **`Include Encrypted Vault Keys`** is **OFF** by default, and OAuth refresh tokens are stored with Windows DPAPI (`CurrentUser`).
- **Multi-device merge & 1-click restore:** Uses delete tombstones (`sync-tombstones.json`) so removed sessions do not resurrect, opens a **Conflict Resolution Dialog** (`Keep Local` / `Keep Cloud` / `Keep Both`) for true offline conflicts, supports opt-in **Auto-Sync on Save**, and provides **Restore Everything (New Laptop)** with automatic `.presync.bak` backups.

---

## 20. Plugins & TOFU SHA-256 Trust

Open via **Tools → Plugins (TOFU Trust)...** or **`Ctrl+K`**.

- Place plugins under `<install-dir>\plugins\**\plugin.json`.
- **Disabled by default** until you explicitly click **Trust & Pin Selected**.
- SHA-256 hash pin is stored locally in `local-bindings.json`; any modification on disk blocks loading with `HASH MISMATCH`.

---

## 21. Optional AI Helper (Disabled by Default)

Open via **Tools → AI Helper (Disabled by Default)...** or **`Ctrl+K`**.

- Supports OpenAI-compatible `/v1/chat/completions` endpoints (**Ollama**, **LM Studio**, vLLM, or BYOK with optional Bearer token).
- **Disabled by default** until explicitly turned on.
- Automatically redacts sensitive values before sending prompts.
- Strictly **read-only** until you explicitly click **Insert to Terminal** (with confirmation on `PROD` sessions).

---

## 22. Themes, Custom Icon Themes & High-DPI

- **UI Themes (`View → Theme`):** **System (Windows)**, **Soft Light**, **Modern Dark**, and **Slate Blue** with Windows 11 dark title bars (`DwmSetWindowAttribute`) across main window and dialogs, dark `TabControl` headers, dark scrollbars (`DarkMode_Explorer`), and rounded corners.
- **Terminal Colors (`Tools → Options → Advanced → Terminal Colors`):** Configure background/foreground/cursor colors with a wrapping DPI-safe picker. Clicking **Ok** automatically syncs `Colour0`, `Colour2`, and `Colour3` into saved PuTTY/KiTTY profiles so embedded terminals match your chosen theme seamlessly.
- **Smooth Startup:** Displays a themed splash screen while saved layout tabs restore in the background, preventing flicker on launch.
- **PerMonitorV2 High-DPI:** Crisp rendering on scaled and mixed-DPI multi-monitor setups.
- **Custom Icon Themes:** Icon packs under `<install-dir>\themes\<themeName>\` populate session tree icons and toolbar icon filters.

---

## 23. Production Safety Guards, Quick Reconnect & Orphan Cleanup

- **Production Safety Guards:** Sessions tagged `PROD` (or named `prod`) show a tab accent strip and require explicit confirmation before multi-line paste, multi-line snippets, or AI text insertion.
- **Quick Reconnect:** Press **`Enter`** inside a disconnected tab to reconnect immediately (with optional exponential-backoff auto-reconnect).
- **Orphan Process Cleanup (`Tools → Options → Advanced → Application Behavior`):** Enabled by default via a Win32 Job Object (`JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`) so `putty.exe` child processes cannot remain orphaned holding tunnel ports after a crash or force-close. Uncheck if you want background `putty.exe` tunnels to survive closing SuperPutty Pro.

---

## 24. Crash Recovery & Session Journal

SuperPutty Pro continuously tracks your workspace so crashes, power loss, or Windows Update restarts never wipe your open tabs.

- **Journal location:** `%LOCALAPPDATA%\SuperPuttyPro\recovery\session-journal.json` (contains **Session IDs, custom tab titles, tab order, active tab, backend type, and broadcast toggle states only** — zero passwords or secrets).
- **Debounced atomic snapshots:** Saves automatically 2 seconds after workspace changes plus a configurable periodic heartbeat (default **30 seconds**). Writes to a temporary file and atomically replaces the snapshot to avoid corruption.
- **Windows Restart Manager integration:** Registers with Windows so OS reboots relaunch SuperPutty Pro with `--recover`.
- **Selective recovery prompt:** On next startup after an unclean shutdown, choose **Restore All**, **Choose Tabs...** (check/uncheck individual tabs), or **Discard**. Clean exits never show a false prompt.
- **Configuration:** Toggle or adjust interval under **Tools → Options → Advanced → Crash Recovery**.

---

## 25. Broadcast Command Bar (`Ctrl+Shift+B`)

Toggle via **View → Broadcast Command Bar**, **`Ctrl+Shift+B`**, or **`Ctrl+K`**.

- **Unified PuTTY + ConPTY support:** Broadcast a single command simultaneously across mixed PuTTY and native ConPTY tabs using non-blocking concurrent fan-out (`SemaphoreSlim(10)`).
- **Per-tab ON/OFF toggle dots:** When Broadcast is armed (**Broadcast: ON**), each tab in the tab bar displays a clickable dot (`●` green = ON, `○` gray = OFF) — click directly to toggle a tab without switching away from your active tab.
- **Environment filter (`Filter:`):** Target **All Tabs**, **DEV only**, **STAGING only**, or **PROD only**.
  - Set each server's environment explicitly in **Edit Session → Environment** (`Auto-detect`, `DEV`, `STAGING`, `PROD`).
  - With `Auto-detect`, SuperPutty Pro recognizes environment tokens in tags and session names (e.g., `heavy-prod-Server` → `PROD`, `app-staging-01` → `STAGING`, `sandbox_local_01` → `DEV`).
- **Quick actions & help:** **All ON**, **All OFF**, **Invert**, live target counter (`Target: 3/5`), last batch result summary, and a themed **`?`** Broadcast & Environment Help dialog with card-based visual guide.
- **Smart `PROD` safety gating:** Broadcasting to multiple targets that include `PROD` shows a command preview and lets you opt in with **`"Don't ask again for simple single-line commands while Broadcast stays ON"`** (resets when Broadcast turns OFF or hides). Multi-line payloads and destructive/service-impacting commands (`rm -rf`, `reboot`, `shutdown`, `systemctl stop/restart`, etc.) **always** require confirmation.
- **DPI-safe 2-row layout:** Wraps cleanly at `100%`, `125%`, `150%`, and `200%` display scaling without clipped buttons.

---

## 26. Saved Commands / Snippets & Autocomplete

Save frequently used commands once and run them in seconds across any tab.

- **2-character autocomplete (non-activating dropdown):** Start typing any 2+ characters in the **Broadcast Command Bar** or **Send Commands Toolbar** to pop up a smooth, native `ToolStripDropDown` suggestion list ranked by alias, name, command text, and frecency without stealing focus from your input box. Press **`Ctrl+Space`** anytime to show all snippets.
  - `Up` / `Down`: select suggestion
  - `Tab`: insert into input box
  - `Shift+Enter`: execute immediately
  - `Esc`: dismiss popup
- **Parameterized variables (`{{var}}`):** Define placeholders like `kubectl logs {{pod}} -n {{namespace}}`; SuperPutty Pro prompts a compact variable dialog before running.
- **Manage Snippets (`Tools → Manage Snippets...` or `Ctrl+K`):** Full CRUD editor (`Name`, `Alias`, `Category`, `CommandText`, `Description`, `Tags`, `AppendNewLine`, `IsDangerous`) plus **JSON Import / Export**.
- **Snippets Panel (`View → Snippets Panel` or `Ctrl+K`):** Dockable sidebar grouped by category with search, **Run**, **Broadcast**, and **Copy** buttons.
- **Starter snippets:** New configurations automatically seed helpful DevOps starter snippets without altering legacy `Sessions.XML`.

---

## 27. Security Model & Defaults

- **Zero CLI passwords by default:** `-pw`, `-pwfile`, `--password`, and `user:password@` URIs are stripped/blocked everywhere (legacy opt-in `-pw` toggle defaults to `false` with warning confirmation).
- **DTD / XXE prohibition:** All XML readers enforce `DtdProcessing.Prohibit` and `XmlResolver = null`.
- **Log & error redaction:** Sensitive credentials and tokens are redacted in logs, crash dialogs, and AI prompts.
- **HTTPS SHA-256 updates:** Update checks use HTTPS only (disabled on Microsoft Store/MSIX installs), display live download progress in the menu bar pill, and verify downloaded files against `SHA256SUMS.txt` using constant-time comparison.
- **Safe process launching:** External URLs and docs use `UseShellExecute = true` with graceful error handling (no unhandled `Win32Exception`).

---

## 28. Keyboard Shortcuts

| Shortcut | Action |
|---|---|
| `Ctrl+K` | Open Command Palette |
| `Ctrl+Shift+B` | Toggle Broadcast Command Bar |
| `Ctrl+Shift+H` | Open Activity Audit History (SQLite FTS5) |
| `Ctrl+Space` | Open snippet autocomplete (in Command / Broadcast bar) |
| `Ctrl+Shift+M` | Open Session Manager |
| `Ctrl+Tab` / `Ctrl+Shift+Tab` | Next / Previous tab |
| `F2` | Open Options / Settings |
| `F11` | Toggle Full Screen |
| `Enter` (disconnected tab) | Quick Reconnect |
| `Esc` (Command Palette / About / Popup) | Close overlay / dialog |
| `Win+Arrow` / `Win+Shift+Arrow` | Native Windows Snap & Multi-Monitor move |

Customize additional shortcuts in **Tools → Options → Shortcuts**.

---

## 29. Logging, Diagnostics & Troubleshooting

- **Log file:** `%TEMP%\SuperPuTTY.log` (rotating 1 MB log files, also viewable live via **View → Log Viewer**).
- **Diagnostics:** Open **Help → About → Diagnostics** to see version, active theme, runtime, configured paths, and loaded assemblies.
- **Other apps stay behind SuperPutty Pro:** Uncheck **View → Always On Top**.
- **Tunnel port already in use / black screen:** Enable **Close child processes (putty.exe) when SuperPutty Pro exits or crashes** in **Tools → Options → Advanced**, or clear stale processes via:
  ```powershell
  Get-Process putty -ErrorAction SilentlyContinue | Stop-Process -Force
  ```
- **Local PDF guide:** Save your converted PDF as `docs\SuperPutty-Pro-Guide.pdf` so it ships inside every release and opens automatically from **Help → Documentation**.

---

## 30. License & Attribution

Licensed under the **MIT License** (see `License.txt`).

- Copyright (c) 2009 – 2023 Jim Radford
- Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
