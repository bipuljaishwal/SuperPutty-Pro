param(
  [Parameter(Mandatory = $true)][string]$Version,
  [Parameter(Mandatory = $true)][string]$X64Sha256,
  [Parameter(Mandatory = $true)][string]$Arm64Sha256,
  [string]$OutDir = "packaging\winget\manifests"
)

$ErrorActionPreference = "Stop"
$ver = $Version.TrimStart('v', 'V')
$x64Upper = $X64Sha256.Trim().ToUpperInvariant()
$armUpper = $Arm64Sha256.Trim().ToUpperInvariant()
$date = (Get-Date).ToString("yyyy-MM-dd")

if (-not (Test-Path $OutDir)) {
  New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
}

@"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.version.1.6.0.schema.json

PackageIdentifier: BipulJaishwal.SuperPuttyPro
PackageVersion: $ver
DefaultLocale: en-US
ManifestType: version
ManifestVersion: 1.6.0
"@ | Set-Content -Path (Join-Path $OutDir "BipulJaishwal.SuperPuttyPro.yaml") -Encoding utf8

@"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.installer.1.6.0.schema.json

PackageIdentifier: BipulJaishwal.SuperPuttyPro
PackageVersion: $ver
InstallerType: zip
NestedInstallerType: portable
NestedInstallerFiles:
- RelativeFilePath: SuperPuttyPro.exe
  PortableCommandAlias: superputty-pro
ReleaseDate: $date
Installers:
- Architecture: x64
  InstallerUrl: https://github.com/bipuljaishwal/SuperPutty-Pro/releases/download/v$ver/SuperPutty-Pro-v$ver-win-x64-portable.zip
  InstallerSha256: $x64Upper
- Architecture: arm64
  InstallerUrl: https://github.com/bipuljaishwal/SuperPutty-Pro/releases/download/v$ver/SuperPutty-Pro-v$ver-win-arm64-portable.zip
  InstallerSha256: $armUpper
ManifestType: installer
ManifestVersion: 1.6.0
"@ | Set-Content -Path (Join-Path $OutDir "BipulJaishwal.SuperPuttyPro.installer.yaml") -Encoding utf8

@"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.defaultLocale.1.6.0.schema.json

PackageIdentifier: BipulJaishwal.SuperPuttyPro
PackageVersion: $ver
PackageLocale: en-US
Publisher: Bipul Jaishwal
PublisherUrl: https://github.com/bipuljaishwal
PublisherSupportUrl: https://github.com/bipuljaishwal/SuperPutty-Pro/issues
Author: Bipul Jaishwal
PackageName: SuperPutty Pro
PackageUrl: https://github.com/bipuljaishwal/SuperPutty-Pro
License: MIT
LicenseUrl: https://github.com/bipuljaishwal/SuperPutty-Pro/blob/master/License.txt
Copyright: Copyright (c) 2009-2023 Jim Radford; Copyright (c) 2026 Bipul Jaishwal
ShortDescription: Modern tabbed SSH, ConPTY, Telnet, SCP, and RDP terminal manager for Windows.
Description: |-
  SuperPutty Pro is a modernized .NET 10 fork of Jim Radford's SuperPuTTY featuring
  native Windows ConPTY tabs (OpenSSH, PowerShell 7, WSL2, Git Bash), a Command Palette
  (Ctrl+K), AES-256-GCM + Argon2id credential vault with Windows Hello quick-unlock,
  dynamic cloud/container discovery, SSH Tunnel Manager, and strict security defaults.
Moniker: superputty-pro
Tags:
- ssh
- putty
- terminal
- conpty
- scp
- sftp
- rdp
ReleaseNotesUrl: https://github.com/bipuljaishwal/SuperPutty-Pro/releases/tag/v$ver
ManifestType: defaultLocale
ManifestVersion: 1.6.0
"@ | Set-Content -Path (Join-Path $OutDir "BipulJaishwal.SuperPuttyPro.locale.en-US.yaml") -Encoding utf8

Write-Host "Generated Winget manifests for v$ver in $OutDir"
