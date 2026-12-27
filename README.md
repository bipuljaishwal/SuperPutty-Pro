# SuperPutty Pro

**SuperPutty Pro** is a modern Windows application for managing tabbed PuTTY SSH, Telnet, SCP, and RDP terminals, featuring a built-in scripting language and a sleek, dynamic **NVIDIA-style WPF installer** (`SuperPuttySetup`).

> **Attribution:** Based on SuperPuTTY by **Jim Radford** under the MIT License (`https://github.com/jimradford/superputty`). Modified, rebranded, and modernized on .NET 10 by **Bipul Jaishwal (2026)**.

---

## Features

- **Tabbed Terminal Workspace** — Organize SSH, Telnet, SCP, and RDP sessions in dockable tabs
- **Built-In Scripting** — Run automated commands across multiple open sessions
- **Dynamic Modern Installer (`SuperPuttySetup`)** — Dark-themed, NVIDIA-style frameless WPF installer with:
  - System compatibility check (OS, disk space, package detection)
  - MIT License agreement viewer
  - Express & Custom install options (custom directory, Desktop/Start Menu shortcuts, optional themes)
  - Animated progress bar, rotating feature highlights, and live installation log
  - Clean registry registration (`HKCU\Software\BJ\SuperPuTTY`)
- **Automated CI/CD** — Manual GitHub Actions pipeline (`Test → Build → Release`) runnable on any branch

---

## Downloads & Releases

Latest releases are published via GitHub Actions on the [Releases page](https://github.com/bipuljaishwal/SuperPutty-Pro/releases):

- `SuperPutty-Pro-Setup-v<version>.exe` — Standalone modern installer (with embedded payload)
- `SuperPutty-Pro-v<version>-portable.zip` — Portable archive

---

## Project Structure

| Path | Description |
|------|-------------|
| `SuperPutty/` | Main SuperPutty Pro application (.NET 10 WinForms, x64 + ARM64) |
| `SuperPuttySetup/` | Modern NVIDIA-style WPF installer (.NET 10) |
| `SuperPuttyInstaller/` | Legacy WiX v3 MSI installer definition |
| `SuperPuttyUnitTests/` | Automated NUnit tests (.NET 10) |
| `.github/workflows/ci-cd.yml` | Manual GitHub Actions workflow (`Test → Build → Release`) |

---

## Registry Location

Settings and session metadata use:

```text
HKCU\Software\BJ\SuperPuTTY
```

---

## Building Locally

### Modern Installer (`SuperPuttySetup`)
```powershell
dotnet build SuperPuttySetup\SuperPuttySetup.csproj -c Release
```
To embed the compiled app inside the installer, zip the contents of `bin\Release\` to `SuperPuttySetup\payload.zip` and rebuild.

### Main Application (`SuperPutty`) & Tests
Build and test using the **.NET 10 SDK**:
```powershell
dotnet build SuperPutty\SuperPutty.csproj -c Release
dotnet test SuperPuttyUnitTests\SuperPuttyUnitTests.csproj -c Release
```
Publish self-contained or framework-dependent binaries for Windows x64 / ARM64:
```powershell
dotnet publish SuperPutty\SuperPutty.csproj -c Release -r win-x64
dotnet publish SuperPutty\SuperPutty.csproj -c Release -r win-arm64
```

---

## Running CI/CD on GitHub

1. Open **Actions → SuperPutty Pro CI/CD**.
2. Click **Run workflow**.
3. Select **any branch**, optionally enter a version, and choose whether to publish a GitHub Release.
4. The workflow runs strictly in order: **1. Test → 2. Build → 3. Release** (stops immediately if any stage fails).

---

## License

Licensed under the **MIT License**. See [License.txt](License.txt) for full terms.

- Copyright (c) 2009 – 2023 Jim Radford
- Copyright (c) 2026 Bipul Jaishwal (modifications and modern installer)
