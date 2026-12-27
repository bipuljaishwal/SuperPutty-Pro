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

$exePath = Join-Path $installDir 'SuperPuttyPro.exe'
$programsDir = [Environment]::GetFolderPath('Programs')
$shortcutPath = Join-Path $programsDir 'SuperPutty Pro.lnk'
Install-ChocolateyShortcut -ShortcutFilePath $shortcutPath -TargetPath $exePath -WorkingDirectory $installDir
