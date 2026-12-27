$ErrorActionPreference = 'Stop'

$installDir = Join-Path (Get-ToolsLocation) 'superputty-pro'
$programsDir = [Environment]::GetFolderPath('Programs')
$shortcutPath = Join-Path $programsDir 'SuperPutty Pro.lnk'

if (Test-Path $shortcutPath) {
  Remove-Item -Path $shortcutPath -Force
}

if (Test-Path $installDir) {
  Remove-Item -Path $installDir -Recurse -Force
}
