# Microsoft Store Submission Guide — SuperPutty Pro

Use this file as the field-by-field handoff for the **SuperPutty Pro** MSIX submission in Microsoft Partner Center.

> **Product:** SuperPutty Pro
> **Store ID:** `9NFXVMH6J4D9`
> **Portal path:** `Partner Center → Apps and games → SuperPutty Pro → Product release → Start submission`
> **Listing language:** English (`en-US`)
> **Last verified:** December 28, 2026

Partner Center labels can change slightly. Complete the six sections shown below in the order that the portal presents them:

1. Pricing and availability
2. Properties
3. Age ratings
4. Packages
5. Store listings
6. Submission options

Do not submit until the overview page shows every required section as complete.

## 1. Values that must match the existing Partner Center identity

These values are case-sensitive. They are already used by `packaging/msix/build-msix.ps1` and must not be improvised.

| Partner Center / package field | Exact value |
|---|---|
| Product name | `SuperPutty Pro` |
| Package identity name | `BipulJaishwal.SuperPuttyPro` |
| Publisher | `CN=0EE57830-659C-4E8A-8802-E195E5A0F221` |
| Publisher display name | `Bipul Jaishwal` |
| Package family name | `BipulJaishwal.SuperPuttyPro_bh3pzk47j5sny` |
| Package SID | `S-1-15-2-2245485367-971986033-2909066906-4194574247-3787736013-2079716462-1626911110` |
| Store ID | `9NFXVMH6J4D9` |
| Store deep link after publication | `ms-windows-store://pdp/?ProductId=9NFXVMH6J4D9` |
| Web Store URL after publication | `https://apps.microsoft.com/detail/9NFXVMH6J4D9` |
| Primary package language | `en-US` |
| Target device family | `Windows.Desktop` |
| Minimum Windows version | `10.0.19041.0` |
| Architectures | `x64`, `ARM64` |

The GitHub Actions secrets must remain:

```text
MSIX_IDENTITY_NAME=BipulJaishwal.SuperPuttyPro
MSIX_PUBLISHER=CN=0EE57830-659C-4E8A-8802-E195E5A0F221
MSIX_PUBLISHER_DISPLAY_NAME=Bipul Jaishwal
```

## 2. Before opening the submission

1. Download the release MSIX packages:
   - `SuperPutty-Pro-v<version>-x64.msix`
   - `SuperPutty-Pro-v<version>-arm64.msix`
2. Confirm both packages use the same four-part version and that the fourth part is `0` for a Windows 10/11 Store package.
3. Inspect `AppxManifest.xml` in each package and verify all identity fields in Section 1.
4. Confirm the package contains:
   - `internetClient`
   - `runFullTrust`
   - `SuperPuttyPro.exe`
   - all five files below under `Assets\`

| Package asset | Required size |
|---|---:|
| `StoreLogo.png` | `50 × 50` |
| `Square44x44Logo.png` | `44 × 44` |
| `Square150x150Logo.png` | `150 × 150` |
| `Wide310x150Logo.png` | `310 × 150` |
| `SplashScreen.png` | `620 × 300` |

5. Run WACK on both architectures when the Windows SDK is installed:

```powershell
appcert test -appxpackagepath .\SuperPutty-Pro-v<version>-x64.msix -reportoutputpath .\wack-x64.xml
appcert test -appxpackagepath .\SuperPutty-Pro-v<version>-arm64.msix -reportoutputpath .\wack-arm64.xml
```

6. Resolve blocking package errors before upload. Warnings should also be reviewed rather than ignored.
7. Confirm Store packages suppress standalone update checks. `AppPackageDetector.IsStorePackaged()` must hide **Check for Updates** and the header update pill.

## 3. Pricing and availability

Open **Pricing and availability** from the submission overview.

| Portal field / option | What to select or enter for SuperPutty Pro |
|---|---|
| **Markets** | Keep **All possible markets** unless a legal or distribution restriction is introduced. |
| **Audience** | Select **Public audience**. |
| **Discoverability** | Select **Make this product available and discoverable in the Microsoft Store**. Do not use the direct-link-only or hidden options. |
| **Schedule → Release** | Select **As soon as possible** for an ordinary release. If launch timing must be coordinated, select the corresponding scheduled date in this section. |
| **Schedule → Stop acquisition** | Keep **Never**. |
| **Base price** | Select **Free**. |
| **Free trial** | Select **No free trial**. The whole application is free, so a Store trial is not applicable. |
| **Sale pricing** | Leave empty. A free product has no sale price to configure. |
| **Organizational licensing** | Leave the Partner Center defaults for a free public product unless the account owner has a specific enterprise distribution policy. |

### Pricing notes

- Do not declare an in-app purchase, subscription, or add-on unless one is actually added to the product.
- Pricing does not change the MIT license.
- A scheduled date here controls availability. It is separate from the publishing hold in **Submission options**.

## 4. Properties

Open **Properties** from the submission overview.

### Category and support

| Portal field | Exact value / action |
|---|---|
| **Category** | `Developer tools` |
| **Subcategory** | `Networking` |
| **Secondary category** | Leave blank. |
| **Privacy policy question** | Select the truthful option indicating that the app accesses or transmits user-provided information. SuperPutty Pro handles connection details, credentials and user-selected remote services, even though it collects no developer telemetry. |
| **Privacy policy URL** | `https://bipuljaishwal.github.io/SuperPutty-Pro/privacy.html` |
| **Website** | `https://bipuljaishwal.github.io/SuperPutty-Pro/` |
| **Support contact / support URL** | `https://github.com/bipuljaishwal/SuperPutty-Pro/issues` |
| **Contact details** | Use the legal/company contact already registered on the Partner Center account. Do not invent this in the repository. |
| **Game settings** | Not shown for this category; leave unavailable. |

### Display mode

Leave the optional display-mode checkboxes blank. SuperPutty Pro is a desktop productivity utility and the package does not declare a special game display mode.

### Product declarations

Review every declaration on every submission; do not accept a checked box blindly.

| Product declaration | Selection |
|---|---|
| Purchases outside the Microsoft Store commerce system | **Unchecked**. The app has no purchase flow. |
| Tested to meet accessibility guidelines | **Unchecked until a formal accessibility test pass is recorded.** A dark theme and keyboard shortcuts alone are not sufficient for this declaration. |
| Install to alternate drives or removable storage | **Checked**, retaining the Partner Center default. |
| Windows automatic backups to OneDrive | **Checked**, retaining the Partner Center default. Users explicitly control any separate encrypted cloud sync. |
| Windows 10/11 game recording and broadcast | **Unchecked**. SuperPutty Pro is not a game. |
| Pen and ink input | **Unchecked**. |
| Incorporates generative AI features | **Checked.** The optional AI Helper can send a user-approved prompt to a user-configured OpenAI-compatible endpoint and generate text/code. The feature is disabled by default. |

### System requirements

The MSIX manifest already declares the supported Windows version. Use the optional hardware fields only to communicate real requirements.

| System requirement | Selection |
|---|---|
| Keyboard | Mark as **Minimum**, if Partner Center exposes this device input. |
| Mouse | Mark as **Minimum**, if Partner Center exposes this device input. |
| Camera | Leave blank. |
| Microphone | Leave blank. |
| Touch screen | Leave blank. |
| Bluetooth / NFC / telephony | Leave blank. |
| Memory, processor, GPU, DirectX, video memory | Leave blank unless the measured support policy changes. Do not add an unverified memory or CPU threshold. |

Additional requirements belong in the listing's **Additional system requirements** field:

```text
Windows 10 version 2004 (build 19041) or Windows 11. An active network connection and a user-configured remote server are required only for remote connection features.
```

PuTTY is optional and is not a package requirement.

## 5. Age ratings

Open **Age ratings** and complete the IARC questionnaire. Do not manually promise or override the generated regional ratings.

Choose the category closest to a **utility / reference / productivity application**, then answer according to the current product:

| Questionnaire topic | Correct current answer |
|---|---|
| Violence | None / No |
| Fear or horror | None / No |
| Sexual content or nudity | None / No |
| Profanity | None supplied by SuperPutty Pro / No |
| Drugs, alcohol, tobacco | None / No |
| Gambling or wagering | No |
| Real-money purchases | No |
| User-generated content hosted or shared by SuperPutty Pro | No |
| Social communication or public chat built into the app | No |
| Location sharing | No |
| Advertising | No |
| Generative AI | Yes, optional AI Helper; disabled until the user enables and configures it |
| Online access | Yes, only to user-selected SSH/SFTP/AI/cloud endpoints and GitHub for non-Store updates |

Important details for the certification tester:

- The app is a client terminal. Remote servers can display user-controlled content, but SuperPutty Pro does not host a public content community.
- Optional cloud sync writes encrypted data to the user's own OneDrive/Google Drive app area.
- Store/MSIX builds do not perform GitHub self-update checks.

Click **Save and generate**, verify the generated certificate, and copy the resulting rating into the release record. A low rating may be generated, but the IARC result—not an estimated `Everyone` or `3+` value—is authoritative.

## 6. Packages

Open **Packages** and upload:

```text
SuperPutty-Pro-v<version>-x64.msix
SuperPutty-Pro-v<version>-arm64.msix
```

### Package options

| Portal field / option | What to select |
|---|---|
| **App package** | Both validated MSIX files above. |
| **Windows 10/11 Desktop** | Checked automatically after the desktop packages validate. Keep checked. |
| **Other device families** | Leave unchecked; the manifest targets `Windows.Desktop`. |
| **Allow future Windows device families** | Keep only if Partner Center derives them from the supported `Windows.Desktop` target. Never enable Xbox, HoloLens or mobile delivery for this app. |
| **Gradual package rollout** | Initial submission: not applicable. Later updates: optional; use a gradual rollout only if analytics monitoring is planned. |
| **Make update mandatory** | Unchecked. Store updates do not need app-controlled mandatory installation. |

After upload, expand **Show details** for both packages and verify:

- Identity and publisher match Section 1.
- Architecture is `x64` or `arm64` as expected.
- Version is the release version.
- Language includes `en-US`.
- `internetClient` and `runFullTrust` are listed.
- Package status is **Validated** and the section itself is complete.

## 7. Store listings — English

Select **English (United States)** under Store listings. Complete these values for `en-US`.

### Listing text fields

| Portal field | Value |
|---|---|
| **Product name** | `SuperPutty Pro` |
| **Short title** | Leave blank. This is primarily useful for shorter Xbox naming and is unnecessary for this desktop-only product. |
| **Sort title** | Leave blank unless additional reserved names are created. |
| **Voice title** | Leave blank. |
| **Description** | Paste the full description in Section 9. |
| **Short description** | Paste the short description in Section 8. |
| **What's new in this version** | First publication: leave blank. Updates: paste 3–6 concise bullets from the matching `.github/release-notes/v<version>.md`. |
| **Developed by** | `Bipul Jaishwal` |
| **Copyright and trademark info** | `Copyright © 2009-2023 Jim Radford; © 2026 Bipul Jaishwal. SuperPutty Pro is distributed under the MIT License.` |
| **Additional license terms** | Leave blank to use the Store's standard application license terms. The package/repository retains the MIT notices. |
| **Additional system requirements** | Paste the requirement text from Section 4. |

### Product features

Add these as separate entries, without leading bullets:

1. `Tabbed SSH, PuTTY, RDP, Telnet and native Windows ConPTY sessions`
2. `OpenSSH, PowerShell 7, WSL2 and Git Bash terminal workspaces`
3. `Modern Light, Dark, Slate Blue and System themes with high-DPI support`
4. `Multi-tab SFTP browser with transfer queue, drag and drop, chmod and remote edit`
5. `Encrypted Credential Vault with AES-256-GCM, Argon2id and Windows Hello`
6. `Broadcast Command Bar with DEV, STAGING and PROD safety guards`
7. `Saved command snippets, variables and keyboard-first autocomplete`
8. `Server dashboard, SSH tunnels, dynamic inventory and activity audit history`
9. `Crash recovery and Windows Restart Manager workspace protection`
10. `Optional encrypted OneDrive and Google Drive sync`
11. `SHA-256 verification for downloads and standalone HTTPS update installers`
12. `x64 and ARM64 packages for Windows 10 and Windows 11`

Each feature is under the 200-character Partner Center limit.

### Keywords

Enter these seven individual keywords/search terms:

```text
ssh
terminal
sftp
putty
conpty
devops
sysadmin
```

Partner Center currently permits up to seven keywords, 40 characters per keyword and 21 words across all keywords.

### Screenshots

Upload at least six **Desktop** screenshots in this order:

1. Main tabbed terminal in Modern Dark theme.
2. Modern Light or Slate Blue workspace plus Command Palette.
3. Server Dashboard with gauges and telemetry charts.
4. Multi-tab SFTP Browser with transfer queue and connection status.
5. Broadcast Bar showing target count, environment guard and snippet autocomplete.
6. Credential Vault or encrypted Cloud Sync, with no real hostname, username or secret visible.

Screenshot requirements:

- Format: PNG.
- Desktop size: `1366 × 768` or larger; use `1920 × 1080` for consistency.
- Maximum file size: `50 MB`.
- Maximum desktop screenshots: 10.
- Keep important UI in the top two-thirds.
- Do not reveal real server names, IP addresses, credentials, private keys, API keys or personal file paths.
- Do not add a second app logo or marketing slogan to the raw screenshot.
- Provide a concise caption for each image, localized into `en-US`.

Suggested captions:

```text
1. Tabbed SSH and ConPTY workspaces in one secure Windows terminal manager
2. Command Palette and modern high-DPI themes
3. Live server CPU, memory, disk and network telemetry
4. Fast multi-tab SFTP transfers with queue and integrity status
5. Safe multi-server command broadcast with snippet autocomplete
6. Encrypted credential and cloud-sync workflows
```

### Store logos and promotional assets

Package assets are not a substitute for every listing image.

| Listing asset | Action |
|---|---|
| **1:1 app tile icon — 300 × 300 PNG** | Strongly recommended. Create a clean high-resolution version of the terminal logo with no tiny text. Upload it in **Store logos**. |
| **16:9 Super hero art — 1920 × 1080 or 3840 × 2160 PNG** | Recommended for a premium listing and Store promotional layouts. Do not include the product title or UI in this image. |
| **Trailer** | Optional. Leave empty for the first submission unless an approved 1920 × 1080 MP4/MOV, thumbnail and Super hero image are ready. |
| **Xbox / Holographic images** | Do not upload; the app is not offered to those device families. |

The Microsoft Store may use package logos when a listing-specific 300 × 300 icon is not supplied, but upload the listing icon for a controlled premium presentation.

## 8. Short description — paste exactly

```text
Modern tabbed SSH, ConPTY, SFTP and RDP workspace for Windows with live server dashboards, encrypted credential storage, safe multi-server commands and secure cloud sync.
```

## 9. Full description — paste exactly

```text
SuperPutty Pro is a modern, high-DPI terminal and server-management workspace for Windows 10 and Windows 11. Based on the classic open-source SuperPuTTY project, it preserves familiar session workflows while adding secure credentials, reliable file transfer, native shells, automation and infrastructure visibility.

Connect and work

• Manage SSH, PuTTY, Telnet, RDP and SCP sessions in one clean tabbed workspace.
• Open native Windows ConPTY sessions for OpenSSH, PowerShell 7, WSL2 and Git Bash.
• Find sessions, open tabs, snippets and tools instantly with the Command Palette.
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
• View live server CPU, memory, disk, load and network telemetry.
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

## 10. Submission options

Open **Submission options** from the submission overview.

### Publishing hold

For the first public release, select **Don't publish this submission until I select Publish now** if you want a final opportunity to inspect the certified listing.

After certification:

1. Review the exact Store page preview.
2. Confirm the listing images contain no private data.
3. Click **Publish now**.

If no manual gate is needed, use the default **Publish as soon as it passes certification** option.

### Submission notification audience

Keep the Partner Center account owner and add the project maintainer/developer who should receive certification and publishing notifications. The account owner cannot be removed.

### Notes for certification

Paste the following into **Notes for certification**:

```text
SuperPutty Pro is a full-trust Win32/.NET 10 desktop SSH, ConPTY, SFTP, Telnet, RDP and remote-session manager for IT administrators and developers. It is an open-source MIT-licensed fork based on SuperPuTTY by Jim Radford.

Test guidance:

1. Launch SuperPutty Pro and open File → Session Manager. Creating, editing, searching and deleting a local test session does not require network access.
2. Use File → Session Manager or the plus tab to create a ConPTY session and run a local PowerShell or OpenSSH command if those Windows features are installed.
3. Review View → Broadcast Command Bar, Tools → Manage Snippets, Tools → SSH Tunnel Manager, Tools → SFTP Browser, Tools → Credential Vault and View → Server Dashboard.
4. Remote SSH/SFTP, inventory, cloud sync and optional AI features require a user-owned endpoint or account. No shared production server credentials are needed for certification because the core UI, dialogs, themes, local session management and verification flows can be exercised locally.
5. PuTTY is not bundled. The app uses the user's installed putty.exe/plink.exe only when that connection backend is selected.
6. Microsoft Store/MSIX builds disable the standalone GitHub updater. Standalone releases perform HTTPS downloads and verify SHA-256SUMS.txt before launching an installer.

The package declares runFullTrust because it must:

• Launch and manage local native terminal processes and optional user-installed SSH clients through Windows ConPTY, including OpenSSH, PowerShell, WSL2, Git Bash, putty.exe and plink.exe.
• Read user-selected SSH configuration and private-key files, and use Windows DPAPI/Windows Hello for the local encrypted Credential Vault.
• Listen briefly on 127.0.0.1 for OAuth 2.0 PKCE callbacks only when the user explicitly enables OneDrive or Google Drive sync.
• Connect directly to remote servers and services explicitly entered by the user for SSH, SFTP, inventory, AI and encrypted sync operations.

No developer-operated telemetry, advertising, hosted account or developer-controlled data collection service is used. Source, privacy policy and support information:
https://bipuljaishwal.github.io/SuperPutty-Pro/
https://bipuljaishwal.github.io/SuperPutty-Pro/privacy.html
https://github.com/bipuljaishwal/SuperPutty-Pro
```

### Restricted capability: `runFullTrust`

When Partner Center asks separately for a reason for `runFullTrust`, paste:

```text
SuperPutty Pro is a Win32/.NET 10 desktop terminal and session manager. runFullTrust is required to create and manage native local process trees for Windows ConPTY/OpenSSH/PowerShell/WSL/Git Bash and optional user-installed PuTTY, to read user-selected SSH configuration/private-key files, to use Windows DPAPI/Windows Hello for an encrypted local Credential Vault, and to run a local 127.0.0.1 OAuth PKCE loopback only during user-initiated OneDrive or Google Drive setup. The app does not bundle PuTTY and does not use a developer-controlled backend. It connects only to services explicitly configured by the user. GitHub self-update UI is suppressed inside Microsoft Store/MSIX packages.
```

## 11. Final Partner Center checklist

- [ ] App name matches `SuperPutty Pro`.
- [ ] Identity, publisher and package family name match Section 1 exactly.
- [ ] x64 and ARM64 packages both validate.
- [ ] WACK completed for x64 and ARM64.
- [ ] Version fourth segment is `0`.
- [ ] Markets, public audience and discoverability are correct.
- [ ] Price is **Free** and free trial is **No free trial**.
- [ ] Category is **Developer tools / Networking**.
- [ ] Privacy URL and support URL are reachable.
- [ ] Product declarations, including the optional generative AI feature, are reviewed.
- [ ] IARC questionnaire is completed and its generated rating is saved.
- [ ] English description, short description and 12 feature entries are entered.
- [ ] At least six 1920 × 1080 screenshots are uploaded in the planned order.
- [ ] Screenshot images contain no credentials, private hosts, API keys or personal paths.
- [ ] 300 × 300 listing tile icon is uploaded.
- [ ] No unsupported Xbox, HoloLens or mobile assets are included.
- [ ] Notes for certification and `runFullTrust` justification are pasted.
- [ ] Manual publishing hold is selected if a final certified preview review is desired.
- [ ] All six overview sections show complete.
- [ ] Submission notification email address is verified in Partner Center Action Center.
- [ ] **Submit for certification** is clicked.

## 12. After certification and publication

1. If a publishing hold was selected, review the certified preview and click **Publish now**.
2. Open `ms-windows-store://pdp/?ProductId=9NFXVMH6J4D9` on Windows and verify installation.
3. Confirm the Store-installed app:
   - has no **Check for Updates** menu item;
   - has no GitHub update pill;
   - can open and close a local ConPTY/Session Manager workflow;
   - preserves the correct version and package identity.
4. Replace the roadmap's pending Store URL item with the live listing.
5. Record the live web URL in `README.md` and `docs/USER_GUIDE.md`.
6. Archive the WACK reports, final MSIX files, screenshot set and generated age rating certificate with the release.

## 13. Official Microsoft references

- [Create an MSIX app submission](https://learn.microsoft.com/windows/apps/publish/publish-your-app/msix/create-app-submission)
- [Pricing and availability](https://learn.microsoft.com/windows/apps/publish/publish-your-app/msix/price-and-availability)
- [App properties](https://learn.microsoft.com/windows/apps/publish/publish-your-app/msix/enter-app-properties)
- [Categories and subcategories](https://learn.microsoft.com/windows/apps/publish/publish-your-app/msix/categories-and-subcategories)
- [Product declarations](https://learn.microsoft.com/windows/apps/publish/publish-your-app/msix/product-declarations)
- [Age ratings](https://learn.microsoft.com/windows/apps/publish/publish-your-app/msix/age-ratings)
- [Upload MSIX packages](https://learn.microsoft.com/windows/apps/publish/publish-your-app/msix/upload-app-packages)
- [App package requirements](https://learn.microsoft.com/windows/apps/publish/publish-your-app/msix/app-package-requirements)
- [Store listing fields](https://learn.microsoft.com/windows/apps/publish/publish-your-app/msix/add-and-edit-store-listing-info)
- [Screenshots, logos and trailers](https://learn.microsoft.com/windows/apps/publish/publish-your-app/msix/screenshots-and-images)
- [Submission options and restricted capabilities](https://learn.microsoft.com/windows/apps/publish/publish-your-app/msix/manage-submission-options)
