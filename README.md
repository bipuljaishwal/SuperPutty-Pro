# SuperPutty Pro

<p align="center">
  <img src="website/assets/og-hero.jpg" alt="SuperPutty Pro — SSH sessions, server monitoring and SFTP" width="840" />
</p>

**SuperPutty Pro** is a modern, security-hardened **.NET 10** (`x64` & `ARM64`) tabbed SSH, ConPTY, Telnet, SCP, SFTP, and RDP session manager for Windows with **PerMonitorV2 High-DPI** rendering, a modern WPF installer (`SuperPuttySetup`), and cloud-native workflows.

**Official website:** [bipuljaishwal.github.io/SuperPutty-Pro](https://bipuljaishwal.github.io/SuperPutty-Pro/) · **Microsoft Store:** [Store listing](https://apps.microsoft.com/detail/9NFXVMH6J4D9) · **Privacy policy:** [Privacy Policy](https://bipuljaishwal.github.io/SuperPutty-Pro/privacy.html)

> **License & Attribution:** Licensed under the **MIT License** (see [License.txt](License.txt)). Based on SuperPuTTY by **Jim Radford** (`https://github.com/jimradford/superputty`). Modernized and maintained by **Bipul Jaishwal (2026)**.

---

## Highlights

- **Side-by-Side Install** — Installs to `%LOCALAPPDATA%\Programs\SuperPutty Pro\SuperPuttyPro.exe` (CLI alias `superputty-pro`) without overwriting legacy SuperPuTTY
- **Command Palette (`Ctrl+K`)** — Fuzzy-search open tabs, sessions, `#tags`, snippets, ConPTY profiles, and Pro tools
- **Native Windows ConPTY Tabs** — Open **PowerShell 7**, **WSL2**, **Git Bash**, and **OpenSSH** directly in tabs
- **Credential Vault & Windows Hello** — Local **AES-256-GCM + Argon2id** vault (`vault.spvault.json`) with optional DPAPI + Windows Hello quick-unlock, integrated into **SSH Tunnel Manager** and **SFTP Browser**
- **SSH Tunnel Manager (`-L` / `-R` / `-D`)** — Visual tunnel configuration, live status, and automatic cleanup powered by `SSH.NET`
- **Dual-Pane SFTP Browser** — Drag-and-drop upload/download, SHA-256 integrity verification, and temp-file edit-and-save
- **Remote Telemetry Bar** — Optional toggleable bottom bar showing CPU/load, RAM, disk, and uptime
- **Dynamic Inventory** — Read-only discovery for **Docker**, **Kubernetes**, **Tailscale**, **AWS SSM**, and **Azure VMs**
- **OpenSSH & Team Sync** — Lossless `~/.ssh/config` import/export and deterministic, secret-free `team-inventory.json` sync
- **Plugins & Opt-In AI Helper** — Disabled-by-default plugins with TOFU SHA-256 pinning, plus read-only OpenAI-compatible AI helper (Ollama / LM Studio / BYOK)
- **Built-In Scripting (SPSL)** — Automate repetitive terminal tasks across tabs
- **Security by Default** — No CLI `-pw` flags, DTD/XXE prohibition, redacted logging, Win32 Job Object orphan cleanup, and SHA-256 verified HTTPS updates
- **Themes** — **System (Windows)**, **Soft Light**, **Modern Dark**, and **Slate Blue**

---

## Documentation

Read the full user guide in **[docs/USER_GUIDE.md](docs/USER_GUIDE.md)** (also bundled in `docs\` inside every release).

- To include a PDF in releases, place it at `docs\SuperPutty-Pro-Guide.pdf` (**Help → Documentation** opens the PDF automatically when present).

---

## Downloads & Releases

Latest public releases are available on the [Releases page](https://github.com/bipuljaishwal/SuperPutty-Pro/releases):

- `SuperPutty-Pro-Setup-v<version>.exe` — Standalone modern installer (`win-x64`)
- `SuperPutty-Pro-v<version>-win-x64-portable.zip` & `win-arm64-portable.zip` — Portable archives
- `SuperPutty-Pro-v<version>-x64.msix` & `arm64.msix` — MSIX packages
- `SuperPutty-Pro-v<version>-winget-manifests.zip` — Validated Winget multi-file manifests
- `superputty-pro.<version>.nupkg` — Chocolatey package
- `SHA256SUMS.txt` — Release checksums

For the enterprise product overview, screenshots and download choices, visit the [SuperPutty Pro website](https://bipuljaishwal.github.io/SuperPutty-Pro/).

> **Note:** PuTTY (`putty.exe`) is **not** bundled. Install PuTTY separately (`winget install PuTTY.PuTTY` or from https://www.chiark.greenend.org.uk/~sgtatham/putty/latest.html) and select its path on first launch or in **Tools → Options**.

---

## Project Structure

| Path | Description |
|---|---|
| `SuperPutty/` | Main WinForms application (`SuperPuttyPro.exe`, `.NET 10`, `x64` + `ARM64`) |
| `src/SuperPutty.Core/` | Platform-agnostic abstractions, models, sync, redaction, and storage |
| `src/SuperPutty.Security/` | AES-256-GCM + Argon2id vault and external CLI credential providers |
| `src/SuperPutty.Windows/` | ConPTY, Windows Hello, SSH.NET, Dynamic Inventory, Plugins, AI client, updater |
| `src/SuperPutty.PluginSdk/` | Lightweight plugin SDK contracts |
| `SuperPuttySetup/` | Modern dark-themed WPF installer (`.NET 10`) |
| `packaging/` | MSIX, Winget, and Chocolatey packaging definitions |
| `website/` | Public one-page product website and editable site source |
| `docs/` | User guide (`USER_GUIDE.md`) and optional PDF documentation |
| `SuperPuttyUnitTests/` | Automated NUnit tests (`.NET 10`) |

---

## Building Locally

```powershell
dotnet build SuperPutty\SuperPutty.csproj -c Release
dotnet test SuperPuttyUnitTests\SuperPuttyUnitTests.csproj -c Release
dotnet publish SuperPutty\SuperPutty.csproj -c Release -r win-x64
dotnet publish SuperPutty\SuperPutty.csproj -c Release -r win-arm64
```

---

## Security & License

See [SECURITY.md](SECURITY.md) for reporting vulnerabilities and [License.txt](License.txt) for full MIT terms.

- Copyright (c) 2009 – 2023 Jim Radford
- Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
