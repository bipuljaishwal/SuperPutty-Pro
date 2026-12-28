# SuperPutty Pro — Microsoft Store Listing (`en-US`)

Copy-paste values for **Partner Center → SuperPutty Pro → Store listing - English (United States)**.
For the full end-to-end submission checklist (Pricing, Properties, Age Ratings, Packages, Screenshots, and Certification Notes), see [docs/MICROSOFT_STORE_SUBMISSION.md](docs/MICROSOFT_STORE_SUBMISSION.md).

> **Store ID:** `9NFXVMH6J4D9`
> **Release Version:** `2.1.7.0` (self-contained `.NET 10` MSIX for `x64` & `ARM64`)
> **Website:** `https://bipuljaishwal.github.io/SuperPutty-Pro/`
> **Privacy Policy:** `https://bipuljaishwal.github.io/SuperPutty-Pro/privacy.html`
> **Support:** `https://github.com/bipuljaishwal/SuperPutty-Pro/issues`

---

## Product name *

```text
SuperPutty Pro
```

## Description *

```text
SuperPutty Pro is a modern, high-DPI terminal and server-management workspace for Windows 10 and Windows 11. Based on the classic open-source SuperPuTTY project, it preserves familiar session workflows while adding secure credentials, reliable file transfer, native shells, automation and infrastructure visibility.

Connect and work

• Manage SSH, PuTTY, Telnet, RDP and SCP sessions in one clean tabbed workspace.
• Open native Windows ConPTY sessions for OpenSSH, PowerShell 7, WSL2 and Git Bash.
• Find sessions, open tabs, snippets and tools instantly with the Command Palette (Ctrl+K).
• Choose System, Soft Light, Modern Dark or Slate Blue themes with PerMonitorV2 high-DPI rendering.
• Restore open workspaces after an unexpected exit with crash recovery and Windows Restart Manager integration.

Transfer files securely

• Browse remote and local files side by side in a multi-tab SFTP workspace.
• Transfer with live queue progress, drag and drop, conflict handling, chmod and remote edit.
• Follow symlinks and verify file integrity with SHA-256 checks.

Operate safely at scale

• Broadcast a command across selected tabs with per-session ON/OFF controls.
• Filter by DEV, STAGING or PROD and require confirmation for production or high-risk commands.
• Save command snippets with aliases, variables, categories and keyboard-first autocomplete.
• Monitor live server CPU, memory, disk, load and network telemetry via persistent, tunnel-safe SSH connections — with automatic background pause and per-session exclusion for jump/tunnel hosts.
• Manage SSH tunnels and import infrastructure inventories from supported providers.

Protect your credentials

• Store passwords and private keys in an AES-256-GCM vault protected by Argon2id.
• Optionally use Windows Hello for quick unlock.
• Keep optional OneDrive or Google Drive backups encrypted before they leave the PC.
• Record local activity history with automatic secret and private-key redaction.

Standards and delivery

• Full-trust desktop packaging for Windows 10 version 2004 or later and Windows 11.
• x64 and ARM64 MSIX packages.
• MIT-licensed open-source project with a public source repository.
• Standalone builds verify GitHub release downloads against SHA-256 checksums. Microsoft Store builds use Microsoft Store update delivery and disable the standalone updater.

PuTTY, remote servers, cloud providers and optional AI endpoints are not bundled. Configure only services you own or are authorized to access.
```

## What's new in this version

> **First submission:** Leave blank (per Microsoft Partner Center guidance).

**For `v2.1.5.0` update submissions (optional copy):**

```text
• Replaced repeated Plink polling with a single persistent, tunnel-safe SSH telemetry session per host to prevent reconnect storms and tunnel drops.
• Added automatic polling pause when leaving the Server Dashboard tab, gentler 15s default interval (5s–60s), retry backoff, and high-load throttling.
• Added "Exclude from Server Dashboard" in Edit Session for jump and tunnel hosts.
• Fixed snippet autocomplete popup dismissing immediately when switching apps, clicking outside, sending, or pressing Escape.
• Published standalone Privacy Policy page and strengthened MSIX Store compliance validation in CI.
```

## Product features *(add each line separately — 13 of 20 max)*

1. `Tabbed SSH, PuTTY, RDP, Telnet and native Windows ConPTY sessions`
2. `OpenSSH, PowerShell 7, WSL2 and Git Bash terminal workspaces`
3. `Modern Light, Dark, Slate Blue and System themes with high-DPI support`
4. `Multi-tab SFTP browser with transfer queue, drag and drop, chmod and remote edit`
5. `Encrypted Credential Vault with AES-256-GCM, Argon2id and Windows Hello`
6. `Broadcast Command Bar with DEV, STAGING and PROD safety guards`
7. `Saved command snippets, variables and keyboard-first autocomplete`
8. `Server Dashboard with persistent tunnel-safe SSH telemetry and per-session exclusion`
9. `SSH Tunnel Manager, dynamic inventory and searchable activity audit history`
10. `Crash recovery and Windows Restart Manager workspace protection`
11. `Optional encrypted OneDrive and Google Drive sync`
12. `SHA-256 verification for downloads and standalone HTTPS update installers`
13. `x64 and ARM64 packages for Windows 10 and Windows 11`

---

## Supplemental fields

| Field | Value | Notes |
|---|---|---|
| **Short title** | *(leave blank)* | Optional Xbox One field; unnecessary for desktop-only apps. |
| **Voice title** | *(leave blank)* | Optional Xbox Kinect/headset field; unnecessary for desktop-only apps. |
| **Short description** | *(paste below — 170 / 270 chars)* | Shown at the top of the Store listing. |

```text
Modern tabbed SSH, ConPTY, SFTP and RDP workspace for Windows with live server dashboards, encrypted credential storage, safe multi-server commands and secure cloud sync.
```

---

## Additional information

### Keywords *(press Enter after each — 7 / 7 max, 7 / 21 words max)*

```text
ssh
terminal
sftp
putty
conpty
devops
sysadmin
```

### Copyright and trademark info

```text
Copyright © 2009-2023 Jim Radford; © 2026 Bipul Jaishwal. SuperPutty Pro is distributed under the MIT License.
```

### Additional license terms

> **Recommended:** Leave blank to use Microsoft's Standard Application License Terms (the MIT License notices remain included in `License.txt`, the About dialog, and the public repository).

### Developed by

```text
Bipul Jaishwal
```

---

## Submission options — Notes for certification *(1,546 chars LF / 1,565 chars CRLF — limit: 2,000)*

```text
SuperPutty Pro is a full-trust Win32/.NET 10 desktop SSH, ConPTY, SFTP, Telnet and RDP session manager (MIT-licensed fork of SuperPuTTY by Jim Radford).

Test steps (no credentials required):
1. Open File -> Session Manager to create, edit, search and delete local test sessions offline.
2. Open a ConPTY tab to test a local PowerShell or OpenSSH shell if installed.
3. Inspect View -> Broadcast Command Bar, View -> Server Dashboard, Tools -> Manage Snippets, SSH Tunnel Manager, SFTP Browser and Credential Vault.
4. Remote SSH/SFTP, inventory, OneDrive/Google Drive sync and optional AI Helper require user-owned endpoints/accounts; core UI works locally without them.
5. PuTTY is not bundled; putty.exe/plink.exe are used only if installed by the user.
6. Store/MSIX builds disable the standalone GitHub updater (standalone releases verify SHA-256SUMS.txt).

Why runFullTrust is required:
- Launch local process trees for ConPTY (OpenSSH, PowerShell, WSL2, Git Bash) and optional user-installed putty.exe/plink.exe.
- Read user-selected SSH config/key files and use Windows DPAPI/Windows Hello for the encrypted local Credential Vault.
- Briefly bind 127.0.0.1 for OAuth 2.0 PKCE loopback only when the user enables OneDrive or Google Drive sync.
- Connect only to user-configured remote servers/services.

No developer telemetry, ads or hosted accounts are used.
Site: https://bipuljaishwal.github.io/SuperPutty-Pro/
Privacy: https://bipuljaishwal.github.io/SuperPutty-Pro/privacy.html
Source: https://github.com/bipuljaishwal/SuperPutty-Pro
```

## Restricted capability: `runFullTrust` *(423 / 500 chars — Partner Center hard cap!)*

```text
Win32/.NET 10 desktop SSH, ConPTY, SFTP & RDP manager. runFullTrust is needed to host local ConPTY shells (OpenSSH, PowerShell, WSL2, Git Bash) and optional user-installed PuTTY/Plink, read user-selected SSH config/keys, protect the local vault via DPAPI/Windows Hello, and bind 127.0.0.1 briefly for user-initiated OneDrive/Google Drive OAuth PKCE. No PuTTY bundle, no telemetry, no dev backend; Store updater is disabled.
```

---

## Promotional Assets & Trailer Upload Checklist

Source folder: `C:\Users\bipul\Downloads\SuperPutty-Pro-Store-Promotional`

| Store Field | File | Caption / Title |
|---|---|---|
| **Desktop Screenshot 1** | `01-Windows\01-Dashboard-1917x1020.png` | `Compare CPU, memory, disk space and network activity across servers.` |
| **Desktop Screenshot 2** | `01-Windows\02-SSH-1917x1020.png` | `Open an SSH session and view system information in the terminal.` |
| **Desktop Screenshot 3** | `01-Windows\03-SFTP-1917x1020.png` | `Browse local and remote folders and check completed SFTP transfers.` |
| **Desktop Screenshot 4** | `01-Windows\04-Vault-1917x981.png` | `Manage saved credentials and import keys in the vault.` |
| **1:1 Store Logo (`300×300`)** | `03-Tiles\Tile-300x300.png` | *(App tile icon)* |
| **16:9 Super hero art** | `04-Hero\Super-Hero-3840x2160.png` *(or `1920x1080`)* | *(Text-free hero)* |
| **Box / Poster art (optional)** | `02-Store\Box-2160x2160.png`, `Poster-1440x2160.png` | *(Optional Store artwork)* |
| **Trailer (MP4 + thumbnail)** | `06-Trailer\SuperPutty-Pro-Trailer.mp4` + `Trailer-Thumbnail-1920x1080.png` | `SuperPutty Pro \| SSH sessions, server monitoring and SFTP` |
