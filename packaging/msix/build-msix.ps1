param(
  [Parameter(Mandatory = $true)][string]$Version,
  [Parameter(Mandatory = $true)][ValidateSet("x64", "arm64")][string]$Architecture,
  [Parameter(Mandatory = $true)][string]$PayloadDir,
  [Parameter(Mandatory = $true)][string]$OutputFile,
  [string]$IdentityName = "BipulJaishwal.SuperPuttyPro",
  [string]$Publisher = "CN=0EE57830-659C-4E8A-8802-E195E5A0F221",
  [string]$PublisherDisplayName = "Bipul Jaishwal"
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path "$PayloadDir\SuperPuttyPro.exe")) {
  throw "SuperPuttyPro.exe not found in PayloadDir: $PayloadDir"
}

# Normalize to 4-part MSIX version (Major.Minor.Build.Revision)
$parts = $Version.TrimStart('v', 'V').Split('.')
while ($parts.Count -lt 4) { $parts += "0" }
$msixVersion = ($parts[0..3] -join '.')

# Locate MakeAppx.exe in Windows SDK
$makeAppx = Get-Command makeappx.exe -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -First 1
if (-not $makeAppx) {
  $kitRoot = "C:\Program Files (x86)\Windows Kits\10\bin"
  $found = Get-ChildItem -Path $kitRoot -Filter "makeappx.exe" -Recurse -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match '\\x64\\makeappx\.exe$' } |
    Sort-Object FullName -Descending |
    Select-Object -First 1
  if (-not $found) {
    throw "makeappx.exe not found. Ensure the Windows 10/11 SDK is installed."
  }
  $makeAppx = $found.FullName
}

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$stageDir = Join-Path ([System.IO.Path]::GetTempPath()) ("sp_msix_" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force -Path $stageDir | Out-Null

try {
  Copy-Item -Path "$PayloadDir\*" -Destination $stageDir -Recurse -Force
  Copy-Item -Path (Join-Path $scriptDir "Assets") -Destination (Join-Path $stageDir "Assets") -Recurse -Force

  $template = Get-Content (Join-Path $scriptDir "Package.appxmanifest.template") -Raw
  $manifest = $template `
    -replace "__IDENTITY_NAME__", $IdentityName `
    -replace "__PUBLISHER__", $Publisher `
    -replace "__PUBLISHER_DISPLAY_NAME__", $PublisherDisplayName `
    -replace "__VERSION__", $msixVersion `
    -replace "__ARCH__", $Architecture

  $manifestPath = Join-Path $stageDir "AppxManifest.xml"
  Set-Content -Path $manifestPath -Value $manifest -Encoding utf8

  $outDir = Split-Path -Parent $OutputFile
  if ($outDir -and -not (Test-Path $outDir)) {
    New-Item -ItemType Directory -Force -Path $outDir | Out-Null
  }

  Write-Host "Packing MSIX ($Architecture, v$msixVersion) via $makeAppx ..."
  & $makeAppx pack /o /d $stageDir /p $OutputFile
  if ($LASTEXITCODE -ne 0) {
    throw "makeappx failed with exit code $LASTEXITCODE"
  }

  # Optional signing when PFX env vars are provided (not printed/logged).
  if (-not [string]::IsNullOrWhiteSpace($env:MSIX_PFX_BASE64) -and -not [string]::IsNullOrWhiteSpace($env:MSIX_PFX_PASSWORD)) {
    $signTool = Get-Command signtool.exe -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -First 1
    if (-not $signTool) {
      $foundSign = Get-ChildItem -Path "C:\Program Files (x86)\Windows Kits\10\bin" -Filter "signtool.exe" -Recurse -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -match '\\x64\\signtool\.exe$' } |
        Sort-Object FullName -Descending |
        Select-Object -First 1
      $signTool = $foundSign.FullName
    }
    if ($signTool) {
      $pfxPath = Join-Path $stageDir "codesign.pfx"
      [System.IO.File]::WriteAllBytes($pfxPath, [System.Convert]::FromBase64String($env:MSIX_PFX_BASE64))
      & $signTool sign /fd SHA256 /f $pfxPath /p $env:MSIX_PFX_PASSWORD /tr http://timestamp.digicert.com /td SHA256 $OutputFile
      if ($LASTEXITCODE -ne 0) {
        throw "signtool failed with exit code $LASTEXITCODE"
      }
      Write-Host "Signed MSIX package: $OutputFile"
    }
  } else {
    Write-Host "Created unsigned Store-ready MSIX: $OutputFile"
  }
} finally {
  if (Test-Path $stageDir) {
    Remove-Item -Recurse -Force $stageDir -ErrorAction SilentlyContinue
  }
}
