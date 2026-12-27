$ErrorActionPreference = 'Stop'

$toolsDir = "$(Split-Path -Parent $MyInvocation.MyCommand.Definition)"
$installDir = Join-Path (Get-ToolsLocation) 'superputty-pro'
$version = '1.7.0.0'

$packageArgs = @{
  packageName    = $env:ChocolateyPackageName
  unzipLocation  = $installDir
  url64bit       = "https://github.com/bipuljaishwal/SuperPutty-Pro/releases/download/v$version/SuperPutty-Pro-v$version-win-x64-portable.zip"
  checksum64     = '5e9b49e9650c09496a2cd517cd59c99fc30502eb8c292eb6072d8d32ef6a40a8'
  checksumType64 = 'sha256'
}

Install-ChocolateyZipPackage @packageArgs

# Prevent Chocolatey from shimming bundled PuTTY binaries onto PATH unexpectedly.
$puttyDir = Join-Path $installDir 'putty'
if (Test-Path $puttyDir) {
  Get-ChildItem -Path $puttyDir -Filter '*.exe' | ForEach-Object {
    New-Item -ItemType File -Path "$($_.FullName).ignore" -Force | Out-Null
  }
}

$exePath = Join-Path $installDir 'SuperPutty.exe'
$programsDir = [Environment]::GetFolderPath('Programs')
$shortcutPath = Join-Path $programsDir 'SuperPutty Pro.lnk'
Install-ChocolateyShortcut -ShortcutFilePath $shortcutPath -TargetPath $exePath -WorkingDirectory $installDir
