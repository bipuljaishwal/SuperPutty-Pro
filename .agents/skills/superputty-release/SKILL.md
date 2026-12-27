---
name: superputty-release
description: Standard release checklist for SuperPutty Pro — bumps versions, writes curated What's New release notes in .github/release-notes/v<version>.md, verifies tests and installer build, pushes to GitHub, triggers ci-cd.yml, and verifies the published release.
---

# SuperPutty Pro Release Skill

Follow this checklist whenever preparing and publishing a new **SuperPutty Pro** release.

## 1. Security & License Preflight
- Confirm no plaintext passwords, keys, tokens, `.settings`, `Sessions.XML`, or personal IPs are staged in git.
- Confirm Jim Radford's original MIT copyright notice remains intact in `License.txt`, `AboutBox1`, and existing headers.
- Confirm `-pw` remains disabled (`false`) by default and logs stay redacted.

## 2. Bump Version Numbers
Update the version identically in:
- `SuperPutty/Properties/AssemblyInfo.cs` (`AssemblyVersion` and `AssemblyFileVersion`, e.g., `1.8.8.0`)
- `SuperPuttySetup/SuperPuttySetup.csproj` (`<Version>`, e.g., `1.8.8.0`)

## 3. Write "What's New" Release Notes (Required)
Create `.github/release-notes/v<version>.md` (example: `.github/release-notes/v1.8.8.0.md`) with clear, concise, user-facing release notes:

```markdown
### What's New

#### Features
- ...

#### Fixes
- ...

#### Security / Packaging
- ...
```

The CI workflow `.github/workflows/ci-cd.yml` automatically reads `.github/release-notes/v<version>.md` and embeds it into the published GitHub Release body above the Downloads section (and falls back to recent git commit subjects only if the file is missing).

## 4. Local Verification
Run the CI unit & security test filter and verify `SuperPuttySetup` compiles cleanly:

```powershell
dotnet test SuperPuttyUnitTests\SuperPuttyUnitTests.csproj -c Release --filter "FullyQualifiedName~SecurityAndMigrationTests|FullyQualifiedName~Phase1BFeaturesTests|FullyQualifiedName~Phase2ArchitectureTests|FullyQualifiedName~Phase3CloudAndPluginTests|FullyQualifiedName~UpdateVerificationTests|FullyQualifiedName~KeyboardShortcutsTets.KeysToStringTest|FullyQualifiedName~KeyboardShortcutsTets.ToStringTest|FullyQualifiedName~KeyboardShortcutsTets.getcommandTest"
dotnet build SuperPuttySetup\SuperPuttySetup.csproj -c Release
```

## 5. Commit, Push, and Trigger CI/CD
Stage only the intentional source, test, version, and `.github/release-notes/v<version>.md` files (never stage `.idea/` or local user files):

```powershell
git commit -m "chore: release v<version>"
git push origin master
gh workflow run ci-cd.yml --repo bipuljaishwal/SuperPutty-Pro --ref master -f version=<version> -f create_release=true -f prerelease=false
```

## 6. Monitor & Verify Published Release
Watch the workflow to completion and verify all 8 assets plus the **What's New** body:

```powershell
gh run watch <run-id> --repo bipuljaishwal/SuperPutty-Pro --exit-status --interval 15
gh release view v<version> --repo bipuljaishwal/SuperPutty-Pro --json tagName,url,isDraft,isPrerelease,body,assets
```

Confirm:
- `isDraft: false` and `isPrerelease: false`
- `body` includes the `### What's New` section from `.github/release-notes/v<version>.md`
- All 8 assets are uploaded (`Setup.exe`, x64/ARM64 portable `.zip`, x64/ARM64 `.msix`, winget `.zip`, Chocolatey `.nupkg`, `SHA256SUMS.txt`).

## 7. Optional Cleanup of Past Releases & Tags
Only delete past releases/tags when explicitly requested by the user, and always **after** the new release is verified as Latest.
