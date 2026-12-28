# Microsoft Store Submission Kit — SuperPutty Pro (`9NFXVMH6J4D9`)

This document contains the exact Partner Center metadata, verified MSIX configuration, certification notes, and submission checklist for publishing **SuperPutty Pro** to the Microsoft Store.

---

## 1. Reserved Partner Center Identity (Verified in CI/CD MSIX)

| Field | Value |
|---|---|
| `Package/Identity/Name` | `BipulJaishwal.SuperPuttyPro` |
| `Package/Identity/Publisher` | `CN=0EE57830-659C-4E8A-8802-E195E5A0F221` |
| `Package/Properties/PublisherDisplayName` | `Bipul Jaishwal` |
| Package Family Name (PFN) | `BipulJaishwal.SuperPuttyPro_bh3pzk47j5sny` |
| Package SID | `S-1-15-2-2245485367-971986033-2909066906-4194574247-3787736013-2079716462-1626911110` |
| Store ID | `9NFXVMH6J4D9` |
| Store Deep Link *(after live)* | `ms-windows-store://pdp/?ProductId=9NFXVMH6J4D9` |
| Web Store URL *(after live)* | `https://apps.microsoft.com/detail/9NFXVMH6J4D9` |
| Privacy Policy URL | `https://github.com/bipuljaishwal/SuperPutty-Pro/blob/master/PRIVACY.md` |
| Support / Website URL | `https://github.com/bipuljaishwal/SuperPutty-Pro` |

### Verified CI/CD Repository Secrets
- `MSIX_IDENTITY_NAME` ✅ (`BipulJaishwal.SuperPuttyPro`)
- `MSIX_PUBLISHER` ✅ (`CN=0EE57830-659C-4E8A-8802-E195E5A0F221`)
- `MSIX_PUBLISHER_DISPLAY_NAME` ✅ (`Bipul Jaishwal`)

### Verified MSIX Package Assets (`packaging/msix/Assets/`)
| Asset | Verified Dimensions |
|---|---|
| `StoreLogo.png` | `50 × 50` ✅ |
| `Square44x44Logo.png` | `44 × 44` ✅ |
| `Square150x150Logo.png` | `150 × 150` ✅ |
| `Wide310x150Logo.png` | `310 × 150` ✅ |
| `SplashScreen.png` | `620 × 300` ✅ |

### Verified Store Runtime Behavior
- `AppPackageDetector.IsStorePackaged()` automatically detects MSIX/Store packaging via `GetCurrentPackageFullName`.
- When running as a Store package, **Check for Updates** menu item, silent GitHub HTTPS update checks, and the header update pill are completely suppressed so updates are managed exclusively by the Microsoft Store.
- Note: Microsoft Store automatically signs uploaded `.msix` packages with your Partner Center certificate upon certification.

---

## 2. Restricted Capability Justification (`runFullTrust`)

Paste into **Partner Center → Submission → Notes for certification**:

> SuperPutty Pro is a Win32/.NET 10 desktop SSH, ConPTY, SFTP, and remote session manager for IT administrators and developers (an open-source MIT fork based on SuperPuTTY by Jim Radford). It requires the `runFullTrust` restricted capability to:
> 1. Spawn and manage local native terminal shells and SSH clients via Windows ConPTY (`ssh.exe`, PowerShell, WSL2, Git Bash) and optionally user-installed PuTTY (`putty.exe`, `plink.exe`).
> 2. Read user-selected local SSH keys/configurations (`~/.ssh/config`) and Windows DPAPI / Windows Hello APIs for the local encrypted Credential Vault.
> 3. Run local loopback OAuth 2.0 PKCE (`127.0.0.1`) strictly when the user opts into OneDrive or Google Drive encrypted session sync.
>
> Note: `putty.exe` is NOT bundled; users install PuTTY separately if desired. All GitHub self-update UI is automatically disabled inside the MSIX/Store package (`AppPackageDetector.IsStorePackaged()`).

---

## 3. Store Listing Copy

- **App Name:** `SuperPutty Pro`
- **Category:** Developer tools → Utilities / Networking
- **Short Description:**
  > Modern tabbed SSH, ConPTY, SFTP, and terminal session manager for Windows with live server dashboards, encrypted vault, and zero-knowledge cloud sync.
- **Full Description:**
  > SuperPutty Pro is a modern, fast, High-DPI tabbed SSH and terminal manager for Windows built on .NET 10 (x64 & ARM64). Based on the classic SuperPuTTY (MIT License), it preserves full `Sessions.XML` compatibility while delivering modern reliability, security, and productivity workflows:
  >
  > • Modern Tabbed Experience — Single clean tab bar, Soft Light / Modern Dark / Slate Blue / System themes, smooth fade-ins, and PerMonitorV2 High-DPI rendering.
  > • Native ConPTY & PuTTY Tabs — Host OpenSSH, PowerShell 7, WSL2, Git Bash, or user-installed PuTTY side-by-side.
  > • Graphical Server Dashboard — Full-page tabbed dashboard with animated CPU/RAM/Disk radial gauges, smooth CPU/Memory & Network RX/TX area charts, hover crosshairs, and health filtering.
  > • Multi-Tab SFTP Browser — Dual-pane FileZilla-style transfers with drag-drop, live progress queue, chmod, symlink support, and SHA-256 verification.
  > • Zero-Trust Credential Vault — AES-256-GCM + Argon2id encrypted passwords & `.ppk`/`.pem` keys with optional Windows Hello quick-unlock and idle/lock/sleep auto-lock.
  > • Broadcast Bar & Snippets — Send commands simultaneously across targeted tabs with per-tab ON/OFF toggles, DEV/STAGING/PROD safety guards, and 2-char snippet autocomplete.
  > • Activity Audit History — Fast searchable local SQLite FTS5 audit log with automatic secret & private-key redaction.
  > • Encrypted Cloud Sync — Zero-knowledge AES-256-GCM sync via Microsoft OneDrive (`AppFolder`) or Google Drive (`drive.appdata`).
  > • Crash Recovery — Atomic workspace journal and Windows Restart Manager integration.
- **Keywords:** `ssh`, `terminal`, `sftp`, `putty`, `conpty`, `devops`, `sysadmin`

---

## 4. Partner Center Submission Steps (Manual Portal Actions)

1. Download both packages from the latest GitHub Release:
   - `SuperPutty-Pro-v<version>-x64.msix`
   - `SuperPutty-Pro-v<version>-arm64.msix`
2. *(Recommended)* Run **Windows App Certification Kit (WACK)** locally:
   ```powershell
   appcert test -appxpackagepath .\SuperPutty-Pro-v<version>-x64.msix -reportoutputpath .\wack-x64.xml
   ```
3. In **Microsoft Partner Center → SuperPutty Pro (`9NFXVMH6J4D9`) → Start submission**:
   - **Packages:** Upload both `x64.msix` and `arm64.msix`.
   - **Properties:** Category `Developer tools`, Privacy Policy URL `https://github.com/bipuljaishwal/SuperPutty-Pro/blob/master/PRIVACY.md`.
   - **Age Ratings:** Complete IARC questionnaire (no violence, no user-generated public content, no ads, no purchases → typically **Everyone / 3+**).
   - **Store Listings (English):** Paste listing copy above and upload at least 4–6 screenshots (`1920×1080` recommended):
     1. Main tabbed terminal (Dark Mode)
     2. Server Dashboard tab with live radial gauges & charts
     3. Multi-tab SFTP Browser with transfer queue
     4. Broadcast Command Bar + Snippet Autocomplete
     5. Credential Vault & Vault Settings
     6. Activity Audit History / Cloud Sync dialog
   - **Notes for certification:** Paste the `runFullTrust` justification from Section 2 above.
4. Click **Submit to the Store**. Once live, record the live Store deep link and Web Store URL in `README.md` and `docs/USER_GUIDE.md`.
