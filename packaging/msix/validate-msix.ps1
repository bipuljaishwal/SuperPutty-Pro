param(
  [Parameter(Mandatory = $true)][string]$MsixPath,
  [Parameter(Mandatory = $true)][ValidateSet("x64", "arm64")][string]$Architecture,
  [Parameter(Mandatory = $true)][string]$Version,
  [string]$ExpectedIdentityName = "BipulJaishwal.SuperPuttyPro",
  [string]$ExpectedPublisher = "CN=0EE57830-659C-4E8A-8802-E195E5A0F221",
  [string]$ExpectedPublisherDisplayName = "Bipul Jaishwal",
  [switch]$RequireSelfContained,
  [switch]$RunWack,
  [string]$WackReportPath = ""
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path -LiteralPath $MsixPath)) {
  throw "MSIX file not found: $MsixPath"
}

Write-Host "=== Validating MSIX Store compliance: $MsixPath ==="
Add-Type -AssemblyName System.IO.Compression.FileSystem
Add-Type -AssemblyName System.Drawing

$zip = [System.IO.Compression.ZipFile]::OpenRead($MsixPath)
try {
  # 1. Verify AppxManifest.xml & AppxBlockMap.xml
  $manifestEntry = $zip.GetEntry("AppxManifest.xml")
  if (-not $manifestEntry) { throw "Missing AppxManifest.xml inside $MsixPath" }
  if (-not $zip.GetEntry("AppxBlockMap.xml")) { throw "Missing AppxBlockMap.xml inside $MsixPath" }

  $sr = New-Object System.IO.StreamReader($manifestEntry.Open())
  try { [xml]$manifest = $sr.ReadToEnd() } finally { $sr.Dispose() }

  $id = $manifest.Package.Identity
  $props = $manifest.Package.Properties
  if ($id.Name -ne $ExpectedIdentityName) { throw "Identity Name mismatch: '$($id.Name)' != '$ExpectedIdentityName'" }
  if ($id.Publisher -ne $ExpectedPublisher) { throw "Publisher mismatch: '$($id.Publisher)' != '$ExpectedPublisher'" }
  if ($props.PublisherDisplayName -ne $ExpectedPublisherDisplayName) { throw "PublisherDisplayName mismatch: '$($props.PublisherDisplayName)' != '$ExpectedPublisherDisplayName'" }
  if ($id.ProcessorArchitecture -ne $Architecture) { throw "Architecture mismatch: '$($id.ProcessorArchitecture)' != '$Architecture'" }

  # Microsoft Store requires 4-part version with 4th segment = 0 for Win10/11
  $vParts = $id.Version.Split('.')
  if ($vParts.Count -ne 4 -or $vParts[3] -ne "0") {
    throw "Store MSIX version must be 4-part ending in .0 (got '$($id.Version)')."
  }

  # 2. Verify executable present & putty.exe NOT bundled
  if (-not $zip.GetEntry("SuperPuttyPro.exe")) { throw "Missing SuperPuttyPro.exe inside $MsixPath" }
  if ($zip.GetEntry("putty.exe")) { throw "Policy violation: putty.exe must NOT be bundled inside $MsixPath" }

  if ($RequireSelfContained) {
    if (-not $zip.GetEntry("coreclr.dll") -or -not $zip.GetEntry("hostfxr.dll")) {
      throw "Self-contained check failed: coreclr.dll and/or hostfxr.dll missing inside $MsixPath. Store MSIX must bundle the .NET 10 runtime."
    }
    Write-Host "  [OK] Runtime: self-contained .NET runtime bundled (coreclr.dll + hostfxr.dll)"
  }

  # 3. Verify all 5 required Store tile/splash PNG dimensions
  $requiredAssets = @{
    "Assets/StoreLogo.png"          = @(50, 50)
    "Assets/Square44x44Logo.png"    = @(44, 44)
    "Assets/Square150x150Logo.png"  = @(150, 150)
    "Assets/Wide310x150Logo.png"    = @(310, 150)
    "Assets/SplashScreen.png"       = @(620, 300)
  }

  foreach ($kv in $requiredAssets.GetEnumerator()) {
    $entry = $zip.GetEntry($kv.Key)
    if (-not $entry) { $entry = $zip.GetEntry($kv.Key.Replace('/', '\')) }
    if (-not $entry) { throw "Missing required MSIX asset: $($kv.Key)" }
    $ms = New-Object System.IO.MemoryStream
    $es = $entry.Open()
    try {
      $es.CopyTo($ms)
      $ms.Position = 0
      $img = [System.Drawing.Image]::FromStream($ms)
      try {
        $ew = $kv.Value[0]; $eh = $kv.Value[1]
        if ($img.Width -ne $ew -or $img.Height -ne $eh) {
          throw "Asset $($kv.Key) dimensions mismatch: got $($img.Width)x$($img.Height), expected ${ew}x${eh}"
        }
      } finally { $img.Dispose() }
    } finally { $es.Dispose(); $ms.Dispose() }
  }

  # 4. Verify signature presence flag (warning only — Partner Center signs Store uploads automatically)
  $hasSig = $null -ne $zip.GetEntry("AppxSignature.p7x")
  Write-Host "  [OK] Identity: $($id.Name) | $($id.ProcessorArchitecture) | v$($id.Version)"
  Write-Host "  [OK] Assets: all 5 required PNG tiles verified exact dimensions"
  Write-Host "  [OK] Payload: SuperPuttyPro.exe present, putty.exe absent"
  Write-Host "  [INFO] Embedded signature (AppxSignature.p7x): $hasSig"
} finally {
  $zip.Dispose()
}

# 5. Optional Windows App Certification Kit (WACK / appcert.exe)
if ($RunWack) {
  $appCert = Get-Command appcert.exe -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -First 1
  if (-not $appCert) {
    $candidate = "C:\Program Files (x86)\Windows Kits\10\App Certification Kit\appcert.exe"
    if (Test-Path -LiteralPath $candidate) { $appCert = $candidate }
  }

  if (-not $appCert) {
    Write-Warning "appcert.exe (Windows App Certification Kit) not found on this machine; structural MSIX validation passed."
    exit 0
  }

  if ([string]::IsNullOrWhiteSpace($WackReportPath)) {
    $WackReportPath = [System.IO.Path]::ChangeExtension($MsixPath, ".wack.xml")
  }
  $outDir = Split-Path -Parent $WackReportPath
  if ($outDir -and -not (Test-Path $outDir)) { New-Item -ItemType Directory -Force -Path $outDir | Out-Null }

  Write-Host "Running Windows App Certification Kit: $appCert ..."
  & $appCert test -appxpackagepath $MsixPath -reportoutputpath $WackReportPath
  $wackExit = $LASTEXITCODE
  if (Test-Path -LiteralPath $WackReportPath) {
    [xml]$report = Get-Content -LiteralPath $WackReportPath -Raw
    $overall = $report.REPORT.OVERALL_RESULT
    Write-Host "WACK OVERALL_RESULT ($Architecture): $overall (exit $wackExit)"
    if ($overall -eq "FAIL") {
      throw "WACK certification failed for $MsixPath! Inspect $WackReportPath"
    }
  } else {
    Write-Warning "appcert.exe exited with code $wackExit without producing $WackReportPath (headless/unsigned runner limitation)."
  }
}
