param(
  [Parameter(Mandatory = $true)][string]$Version,
  [Parameter(Mandatory = $true)][string]$X64Sha256,
  [string]$OutDir = "artifacts"
)

$ErrorActionPreference = "Stop"
$ver = $Version.TrimStart('v', 'V')
$sha = $X64Sha256.Trim().ToLowerInvariant()
$chocoDir = Split-Path -Parent $MyInvocation.MyCommand.Path

# Update version and SHA-256 in nuspec, install script, and VERIFICATION.txt
$nuspecPath = Join-Path $chocoDir "superputty-pro.nuspec"
$nuspec = Get-Content $nuspecPath -Raw
$nuspec = [regex]::Replace($nuspec, '<version>[^<]+</version>', "<version>$ver</version>")
$nuspec = [regex]::Replace($nuspec, 'releases/tag/v[^<]+', "releases/tag/v$ver")
Set-Content -Path $nuspecPath -Value $nuspec -Encoding utf8

$installPath = Join-Path $chocoDir "tools\chocolateyInstall.ps1"
$install = Get-Content $installPath -Raw
$install = [regex]::Replace($install, "\`$version = '[^']+'", "`$version = '$ver'")
$install = [regex]::Replace($install, "checksum64\s*=\s*'[^']+'", "checksum64     = '$sha'")
Set-Content -Path $installPath -Value $install -Encoding utf8

@"
VERIFICATION
Verification is intended to assist the Chocolatey moderators and community in verifying that this package's contents are trustworthy.

1. Download the official archive from GitHub Releases:
   https://github.com/bipuljaishwal/SuperPutty-Pro/releases/download/v$ver/SuperPutty-Pro-v$ver-win-x64-portable.zip
2. Compare against the published SHA256SUMS.txt asset:
   https://github.com/bipuljaishwal/SuperPutty-Pro/releases/download/v$ver/SHA256SUMS.txt
3. Expected SHA-256 (win-x64 portable ZIP):
   $sha
"@ | Set-Content -Path (Join-Path $chocoDir "tools\VERIFICATION.txt") -Encoding utf8

if (-not (Test-Path $OutDir)) {
  New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
}

$chocoExe = Get-Command choco.exe -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -First 1
if ($chocoExe) {
  & $chocoExe pack $nuspecPath --outputdirectory $OutDir
  if ($LASTEXITCODE -ne 0) {
    throw "choco pack failed with exit code $LASTEXITCODE"
  }
  Write-Host "Packed Chocolatey package into $OutDir"
} else {
  Write-Warning "choco.exe not found; updated nuspec and tools scripts only."
}
