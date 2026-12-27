# SuperPutty Pro — User Guide

Modern tabbed SSH, ConPTY, Telnet, SCP, SFTP, and RDP session manager for Windows built on **.NET 10** (`x64` & `ARM64`) with **PerMonitorV2 High-DPI** rendering, strong security defaults, and cloud-native tooling.

> **Installation Location:** `%LOCALAPPDATA%\Programs\SuperPutty Pro\SuperPuttyPro.exe`  
> **CLI Command Alias:** `superputty-pro` (via Winget / portable install)  
> **Repository & Wiki:** https://github.com/bipuljaishwal/SuperPutty-Pro/wiki

---

## Table of Contents

1. [Quick Start](#1-quick-start)
2. [Side-by-Side with Legacy SuperPuTTY](#2-side-by-side-with-legacy-superputty)
3. [Command Palette (`Ctrl+K`)](#3-command-palette-ctrlk)
4. [Native Windows ConPTY Tabs](#4-native-windows-conpty-tabs)
5. [Credential Vault & Windows Hello](#5-credential-vault--windows-hello)
6. [SSH Tunnel Manager (`-L` / `-R` / `-D`)](#6-ssh-tunnel-manager--l---r---d)
7. [SFTP Browser & Integrity Verification](#7-sftp-browser--integrity-verification)
8. [Remote Telemetry Bar](#8-remote-telemetry-bar)
9. [Dynamic Cloud & Container Inventory](#9-dynamic-cloud--container-inventory)
10. [OpenSSH Config Sync (`~/.ssh/config`)](#10-openssh-config-sync-sshconfig)
11. [Team Inventory Sync (Git-Friendly JSON)](#11-team-inventory-sync-git-friendly-json)
12. [Plugins & TOFU SHA-256 Trust](#12-plugins--tofu-sha-256-trust)
13. [Optional AI Helper (Disabled by Default)](#13-optional-ai-helper-disabled-by-default)
14. [Themes, Safety Guards & Quick Reconnect](#14-themes-safety-guards--quick-reconnect)
15. [Orphan Process Cleanup (Win32 Job Object)](#15-orphan-process-cleanup-win32-job-object)
16. [Security Defaults](#16-security-defaults)
17. [Keyboard Shortcuts](#17-keyboard-shortcuts)
18. [Troubleshooting & FAQ](#18-troubleshooting--faq)
19. [License & Attribution](#19-license--attribution)

---

## 1. Quick Start

### Install PuTTY (Required for PuTTY-hosted tabs)
SuperPutty Pro does **not** bundle `putty.exe`. Install PuTTY separately using either:
- **Winget:** `winget install PuTTY.PuTTY`
- **Official site:** https://www.chiark.greenend.org.uk/~sgtatham/putty/latest.html

On first launch, SuperPutty Pro automatically detects PuTTY in `Program Files\PuTTY` or `Program Files (x86)\PuTTY`, or prompts you to select `putty.exe` via **Tools → Options**.

### Install SuperPutty Pro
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
| Command alias | — | `superputty-pro` |
| Single-instance IPC | .NET Remoting | Current-user Named Pipe (`SuperPuttyPro.SingleInstance.*`) |

Existing `Sessions.XML` and layout files continue to load seamlessly with backward compatibility.

---

## 3. Command Palette (`Ctrl+K`)

Press **`Ctrl+K`** anywhere (even while an embedded PuTTY terminal has focus) to open the fast, fuzzy-search Command Palette:

- Jump to any **open tab**
- Launch saved **sessions** and filter by **`#tag`** (e.g., `#prod #db app`)
- Execute saved **snippets** (multi-line snippets require confirmation on `PROD` sessions)
- Open **PowerShell 7**, **WSL2**, or **Git Bash** ConPTY tabs
- Open **Credential Vault**, **SSH Tunnel Manager**, **SFTP Browser**, **Dynamic Inventory**, **AI Helper**, **Plugins**, **OpenSSH/Team Sync**, **Theme switcher**, and **Options**

Press `Esc` or click outside the palette to close it immediately.

---

## 4. Native Windows ConPTY Tabs

Open native Windows ConPTY tabs directly from `Ctrl+K` (no Win32 `SetParent` reparenting):
- **PowerShell 7 (`pwsh.exe`)**
- **WSL2 (`wsl.exe`)**
- **Git Bash**
- **OpenSSH (`ssh.exe`)** profiles with `ProxyJump` and FIDO2 (`ed25519-sk`) support

---

## 5. Credential Vault & Windows Hello

Open via **Tools → Credential Vault...** or **`Ctrl+K`**.

- Encrypted locally in `vault.spvault.json` using **AES-256-GCM + Argon2id** (64 MiB memory, 3 iterations, 4 lanes; unique 96-bit nonce and 128-bit tag per entry).
- Optional **Windows Hello quick-unlock** seals the master key with Windows **DPAPI** (`vault.hello.dpapi`).
- Supports storing `Password`, `Passphrase`, `PrivateKeyPath`, and `ApiToken` entries.
- Click **Copy Secret** to copy temporarily, **Delete** to remove, or **Lock Vault** to wipe the master key from memory immediately.
- Once unlocked, saved entries automatically populate the **Vault dropdown** inside **SSH Tunnel Manager** and **SFTP Browser** — secrets stay strictly in memory and are **never** passed on the command line.

---

## 6. SSH Tunnel Manager (`-L` / `-R` / `-D`)

Open via **Tools → SSH Tunnel Manager...** or **`Ctrl+K`**.

1. Host, Port, and Username are pre-filled automatically from your active tab when available.
2. Authenticate using an **OpenSSH private key file**, an **in-memory password/passphrase**, or a **Vault entry** from the dropdown.
3. Click **Connect**.
4. Choose a direction:
   - **Local (`-L`)** — forward a local port to a remote host/port
   - **Remote (`-R`)** — expose a remote port back to a local host/port
   - **Dynamic (`-D`)** — start a local SOCKS5 proxy
5. Click **Add**, select the row, and click **Start**, **Stop**, or **Remove**.

All active tunnels close automatically when the panel or app closes.

---

## 7. SFTP Browser & Integrity Verification

Open via **Tools → SFTP Browser...** or **`Ctrl+K`**.

- Dual-pane **local + remote** file browser powered by `SSH.NET`.
- Supports **key file**, **password**, or **Vault entry** authentication.
- **Drag-and-drop** files from the local pane (or Windows Explorer) onto the remote pane to upload.
- Automatic **SHA-256 verification** after uploads (up to 64 MB) and checksum reporting on downloads.
- Double-click a remote file (or right-click → **Edit Locally & Auto-Upload**) to edit in your default editor with a `FileSystemWatcher` that re-uploads automatically on save.

---

## 8. Remote Telemetry Bar

Toggle via **View → Remote Telemetry Bar** or **`Ctrl+K`**.

- Displays lightweight remote **CPU/Load**, **RAM**, **Disk (`/`)**, and **Uptime** metrics every 5 seconds.
- Automatically polls the active tab's host when the **Credential Vault** is unlocked and contains an entry matching the session's **ID** or **Session Name**.

---

## 9. Dynamic Cloud & Container Inventory

Open via **Tools → Dynamic Inventory...** or **`Ctrl+K`**.

Read-only, refreshable discovery of targets from:
- **Docker** containers (`docker exec`)
- **Kubernetes** pods (`kubectl exec` across contexts/namespaces)
- **Tailscale** MagicDNS nodes
- **AWS SSM** Session Manager instances
- **Azure** VMs

Double-click any discovered item to open a tab directly.

---

## 10. OpenSSH Config Sync (`~/.ssh/config`)

Available under **Tools → OpenSSH Config (~/.ssh/config)** and **`Ctrl+K`**:
- **Import from `~/.ssh/config`:** Imports host aliases, `HostName`, `Port`, `User`, `IdentityFile`, and `ProxyJump` into your session tree.
- **Export SSH Sessions to `~/.ssh/config`:** Atomically updates `~/.ssh/config` while preserving comments, blank lines, wildcards, and unmanaged directives (saving a `.bak` backup).

---

## 11. Team Inventory Sync (Git-Friendly JSON)

Available under **Tools → Team Sync (JSON)** and **`Ctrl+K`**:
- **Export `team-inventory.json`:** Produces deterministic, indented JSON (`schemaVersion`) for clean Git diffs. Strictly **secret-free** — all CLI `-pw` flags are stripped automatically.
- **Import `team-inventory.json`:** Imports shared sessions safely, defensively stripping any stray password arguments.
- Vault trust pins and plugin opt-ins remain strictly in user-local `local-bindings.json` and are **never** exported.

---

## 12. Plugins & TOFU SHA-256 Trust

Open via **Tools → Plugins (TOFU Trust)...** or **`Ctrl+K`**.

- Plugins placed under `<install-dir>\plugins\**\plugin.json` are **disabled by default**.
- Click **Trust & Pin Selected** to opt in using **Trust-On-First-Use (TOFU)** SHA-256 pinning stored exclusively in `local-bindings.json`.
- If a plugin DLL changes on disk and its SHA-256 no longer matches the pinned hash, loading is **blocked** with a `HASH MISMATCH` status.

---

## 13. Optional AI Helper (Disabled by Default)

Open via **Tools → AI Helper (Disabled by Default)...** or **`Ctrl+K`**.

- Supports any **OpenAI-compatible `/v1/chat/completions`** endpoint (e.g., local **Ollama**, **LM Studio**, vLLM, or BYOK API with optional Bearer token).
- **Disabled by default** until explicitly enabled by the user.
- Automatically redacts sensitive patterns before sending prompts.
- Strictly **read-only** — output is only inserted into a terminal when you explicitly click **Insert to Terminal** (with confirmation on `PROD` sessions).

---

## 14. Themes, Safety Guards & Quick Reconnect

- **Themes (`View → Theme`):** **System (Windows)**, **Soft Light**, **Modern Dark**, and **Slate Blue** with Windows 11 dark title bars (`DwmSetWindowAttribute`) and rounded corners.
- **Single Tab Bar:** Modern Windows Terminal-style tab strip with middle-click close, drag-to-reorder, `+` new tab button, and dropdown menu.
- **Production Safety Guards:** Sessions tagged `PROD` (or named `prod`) display an accent indicator and require explicit confirmation before multi-line pastes, multi-line snippets, or AI text insertion.
- **Quick Reconnect:** Press **`Enter`** inside a disconnected session tab to reconnect immediately (with optional exponential-backoff auto-reconnect).

---

## 15. Orphan Process Cleanup (Win32 Job Object)

**Tools → Options → Advanced → Application Behavior → Close child processes (putty.exe) when SuperPutty Pro exits or crashes** (enabled by default).

- Uses a Win32 Job Object (`JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`) so embedded `putty.exe` child processes cannot remain orphaned in the background holding local tunnel ports if SuperPutty Pro is force-closed or crashes.
- Uncheck this option if you intentionally want background `putty.exe` tunnels to keep running after closing SuperPutty Pro. Takes effect immediately.

---

## 16. Security Defaults

- **No CLI passwords:** `-pw` and `user:password@` arguments are blocked/stripped everywhere.
- **DTD / XXE protection:** All XML readers enforce `DtdProcessing.Prohibit` and `XmlResolver = null`.
- **Log redaction:** Sensitive tokens, credentials, and password flags are automatically redacted across logs, error dialogs, and AI prompts.
- **HTTPS SHA-256 updates:** Update checks use HTTPS only and verify downloaded assets against `SHA256SUMS.txt` using constant-time comparison.
- **Safe process launching:** External URLs and local docs open via `UseShellExecute = true` with graceful error handling.

---

## 17. Keyboard Shortcuts

| Shortcut | Action |
|---|---|
| `Ctrl+K` | Open Command Palette |
| `Ctrl+Shift+M` | Open Session Manager |
| `Ctrl+Tab` / `Ctrl+Shift+Tab` | Next / Previous tab |
| `F2` | Open Options / Settings |
| `F11` | Toggle Full Screen |
| `Enter` (on disconnected tab) | Quick Reconnect |
| `Esc` (on Command Palette / About) | Close overlay / dialog |

---

## 18. Troubleshooting & FAQ

- **Other apps appear behind SuperPutty Pro:** Check **View → Always On Top** — if checked, uncheck it.
- **Tunnel port (e.g., `2223`) fails to bind or hangs on a black screen:** An old `putty.exe` process may still be holding that port. Enable **Close child processes (putty.exe) when SuperPutty Pro exits or crashes** in **Tools → Options → Advanced**, or run in PowerShell:
  ```powershell
  Get-Process putty -ErrorAction SilentlyContinue | Stop-Process -Force
  ```
- **Warning about `-pw` stripped in logs:** Remove legacy `-pw ...` from `Sessions.XML` `ExtraArgs` and switch to SSH keys / Pageant or the **Credential Vault**.
- **Where to place the PDF version of this guide:** Save your converted PDF to:
  ```text
  docs\SuperPutty-Pro-Guide.pdf
  ```
  **Help → Documentation** automatically opens `docs\SuperPutty-Pro-Guide.pdf` if present, falls back to `docs\USER_GUIDE.md`, and otherwise offers to open the GitHub Wiki.

---

## 19. License & Attribution

Licensed under the **MIT License** (see `License.txt`).

- Copyright (c) 2009 – 2023 Jim Radford
- Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
