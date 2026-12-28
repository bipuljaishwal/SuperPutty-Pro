# Privacy Policy — SuperPutty Pro

*Last updated: December 28, 2026*

**SuperPutty Pro** is developed and maintained by Bipul Jaishwal under the MIT License (based on SuperPuTTY by Jim Radford).

This policy is published at https://bipuljaishwal.github.io/SuperPutty-Pro/privacy.html. The canonical editable source is this `PRIVACY.md` file in the public source repository.

The product website has no analytics, advertising, account system or cookies. It uses only static assets; opening download, documentation or support links sends the normal request to the selected external service.

## Data Collection
- **Zero telemetry:** SuperPutty Pro does **not** collect analytics, usage tracking, crash telemetry, advertising identifiers, or personal information.
- **Zero remote servers operated by the developer:** SuperPutty Pro does not transmit your sessions, hostnames, commands, files, keys, or credentials to any developer-controlled server.

## Local Storage
All data you create stays strictly on your own Windows device:
- **Sessions & Layouts:** Stored locally in your configured Settings Folder (`Sessions.XML`, `superputty-pro.config.json`, `layouts\*.xml`).
- **Crash Recovery Journal:** Stored locally in `%LOCALAPPDATA%\SuperPuttyPro\recovery\session-journal.json` (contains session IDs and tab state only — zero passwords or keys).
- **Credential Vault:** Stored locally in `vault.spvault.json` encrypted with **AES-256-GCM + Argon2id**. Optional Windows Hello or DPAPI unlock keys are sealed exclusively to your Windows user profile.
- **Activity Audit History:** Stored locally in `%LOCALAPPDATA%\SuperPuttyPro\audit\activity.db` (SQLite) with automatic secret and private-key redaction before insert.

## Optional User-Initiated Network Features
These features operate **only** when explicitly configured or triggered by you:
- **SSH / SFTP / Tunnels / Telemetry:** Connects directly to the servers you specify.
- **Encrypted Cloud Sync (Microsoft OneDrive / Google Drive):** Disabled until you configure it. Before any file leaves your PC, it is encrypted locally with **AES-256-GCM + Argon2id** (`.spbundle.enc`) using your own passphrase. OAuth scopes are restricted strictly to each provider's isolated app folder (`Files.ReadWrite.AppFolder` for OneDrive; `drive.appdata` for Google Drive).
- **Optional AI Helper:** Disabled by default. When enabled, prompts are redacted before being sent solely to the OpenAI-compatible endpoint you configure (e.g., local Ollama / LM Studio or your own API key).
- **Update Checks (Non-Store Installs Only):** Standalone GitHub builds check `https://api.github.com/repos/bipuljaishwal/SuperPutty-Pro/releases/latest` over HTTPS and verify SHA-256 checksums. Microsoft Store / MSIX builds disable GitHub update checks completely (updates are managed by the Microsoft Store).

## Contact & Source Code
SuperPutty Pro is open-source: https://github.com/bipuljaishwal/SuperPutty-Pro  
For privacy questions or security reports, please open an issue or refer to `SECURITY.md` in the repository.
