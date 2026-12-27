# Security Policy

## Supported Versions

Only the latest public release of **SuperPutty Pro** receives security updates.

| Version | Supported |
|---|---|
| Latest (`v1.8.x`) | Yes |
| Older releases | No |

## Security Design Defaults

- **No CLI password arguments:** `-pw`, `-pwfile`, `--password`, and `user:password@` URI credentials are stripped/blocked.
- **XXE / DTD prohibition:** All XML readers enforce `DtdProcessing.Prohibit` and `XmlResolver = null`.
- **Log & prompt redaction:** Secrets and password flags are redacted in logs, error dialogs, and optional AI prompts.
- **Encrypted local vault:** AES-256-GCM + Argon2id with optional Windows Hello + DPAPI quick-unlock.
- **SHA-256 verified updates:** HTTPS-only update checks with constant-time `SHA256SUMS.txt` verification.
- **Plugin isolation & TOFU pinning:** Plugins under `/plugins` are disabled by default with opt-in SHA-256 pinning stored only in user-local `local-bindings.json`.

## Reporting a Vulnerability

Please **do not** open a public GitHub issue for security vulnerabilities.

Instead, report vulnerabilities privately using **GitHub Security Advisories** on this repository (`Security → Advisories → Report a vulnerability`), including:
- Affected version
- Steps to reproduce
- Impact assessment
- Any suggested mitigation
