param(
  [string]$OutputDir = "_site"
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version 2

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$websiteRoot = Join-Path $repoRoot "website"
$privacyPath = Join-Path $repoRoot "PRIVACY.md"
$assemblyInfoPath = Join-Path $repoRoot "SuperPutty\Properties\AssemblyInfo.cs"
$templatePath = Join-Path $websiteRoot "index.html"
$privacyTemplatePath = Join-Path $websiteRoot "privacy.html"

function Convert-InlineMarkdown {
  param([Parameter(Mandatory = $true)][string]$Text)

  $value = [System.Net.WebUtility]::HtmlEncode($Text)
  $value = [regex]::Replace($value, '`([^`]+)`', '<code>$1</code>')
  $value = [regex]::Replace($value, '\*\*(.+?)\*\*', '<strong>$1</strong>')
  $value = [regex]::Replace(
    $value,
    '\[([^\]]+)\]\(([^)]+)\)',
    '<a href="$2" target="_blank" rel="noreferrer">$1</a>')
  return $value
}

function Flush-Paragraph {
  param(
    [Parameter(Mandatory = $true)][System.Text.StringBuilder]$Builder,
    [Parameter(Mandatory = $true)][AllowEmptyCollection()][System.Collections.Generic.List[string]]$Lines,
    [bool]$IsUpdated = $false
  )

  if ($Lines.Count -eq 0) {
    return
  }

  $class = if ($IsUpdated) { ' class="policy-updated"' } else { "" }
  $content = ($Lines | ForEach-Object { Convert-InlineMarkdown $_ }) -join " "
  [void]$Builder.AppendLine("<p$class>$content</p>")
  $Lines.Clear()
}

function Convert-MarkdownToHtml {
  param([Parameter(Mandatory = $true)][string]$Markdown)

  $builder = [System.Text.StringBuilder]::new()
  $paragraph = [System.Collections.Generic.List[string]]::new()
  $inList = $false
  $paragraphIsUpdated = $false
  $normalized = $Markdown.Replace("`r`n", "`n").Replace("`r", "`n")

  foreach ($rawLine in $normalized.Split("`n")) {
    $line = $rawLine.Trim()
    if ([string]::IsNullOrWhiteSpace($line)) {
      if ($inList) {
        [void]$builder.AppendLine("</ul>")
        $inList = $false
      }
      Flush-Paragraph -Builder $builder -Lines $paragraph -IsUpdated $paragraphIsUpdated
      $paragraphIsUpdated = $false
      continue
    }

    $heading = [regex]::Match($line, '^(#{1,6})\s+(.+)$')
    if ($heading.Success) {
      if ($inList) {
        [void]$builder.AppendLine("</ul>")
        $inList = $false
      }
      Flush-Paragraph -Builder $builder -Lines $paragraph -IsUpdated $paragraphIsUpdated
      $paragraphIsUpdated = $false
      $level = $heading.Groups[1].Value.Length
      $title = Convert-InlineMarkdown $heading.Groups[2].Value
      [void]$builder.AppendLine("<h$level>$title</h$level>")
      continue
    }

    $listItem = [regex]::Match($line, '^[-*]\s+(.+)$')
    if ($listItem.Success) {
      Flush-Paragraph -Builder $builder -Lines $paragraph -IsUpdated $paragraphIsUpdated
      $paragraphIsUpdated = $false
      if (-not $inList) {
        [void]$builder.AppendLine("<ul>")
        $inList = $true
      }
      $item = Convert-InlineMarkdown $listItem.Groups[1].Value
      [void]$builder.AppendLine("  <li>$item</li>")
      continue
    }

    if ($inList) {
      [void]$builder.AppendLine("</ul>")
      $inList = $false
    }

    if ($line -match '^\*(.+)\*$' -and $paragraph.Count -eq 0) {
      $paragraph.Add($Matches[1])
      $paragraphIsUpdated = $line -like "*Last updated:*"
      continue
    }

    $paragraph.Add($line.TrimEnd())
  }

  if ($inList) {
    [void]$builder.AppendLine("</ul>")
  }
  Flush-Paragraph -Builder $builder -Lines $paragraph -IsUpdated $paragraphIsUpdated
  return $builder.ToString().Trim()
}

if (-not (Test-Path -LiteralPath $templatePath)) {
  throw "Website template not found: $templatePath"
}
if (-not (Test-Path -LiteralPath $privacyTemplatePath)) {
  throw "Privacy page template not found: $privacyTemplatePath"
}
if (-not (Test-Path -LiteralPath $privacyPath)) {
  throw "Privacy policy not found: $privacyPath"
}

$template = Get-Content -LiteralPath $templatePath -Raw -Encoding UTF8
$privacyTemplate = Get-Content -LiteralPath $privacyTemplatePath -Raw -Encoding UTF8
$privacyMarkdown = Get-Content -LiteralPath $privacyPath -Raw -Encoding UTF8
$assemblyInfo = Get-Content -LiteralPath $assemblyInfoPath -Raw -Encoding UTF8
$versionMatch = [regex]::Match(
  $assemblyInfo,
  '(?m)^\s*\[assembly:\s*AssemblyVersion\("([^"]+)"\)\]')
if (-not $versionMatch.Success) {
  throw "Could not resolve AssemblyVersion from $assemblyInfoPath"
}

$version = $versionMatch.Groups[1].Value
$privacyHtml = Convert-MarkdownToHtml -Markdown $privacyMarkdown
if ([string]::IsNullOrWhiteSpace($privacyHtml)) {
  throw "Privacy policy conversion produced empty output."
}

if (-not $template.Contains("__APP_VERSION__")) {
  throw "Website index template is missing the __APP_VERSION__ token."
}
if (-not $privacyTemplate.Contains("__PRIVACY_POLICY_HTML__")) {
  throw "Privacy page template is missing the __PRIVACY_POLICY_HTML__ token."
}
if (-not $privacyTemplate.Contains("__APP_VERSION__")) {
  throw "Privacy page template is missing the __APP_VERSION__ token."
}

$rendered = $template.Replace("__APP_VERSION__", $version)
$renderedPrivacy = $privacyTemplate.
  Replace("__APP_VERSION__", $version).
  Replace("__PRIVACY_POLICY_HTML__", $privacyHtml)

if ($rendered.Contains("__APP_VERSION__") -or $rendered.Contains("__PRIVACY_POLICY_HTML__")) {
  throw "Website index still contains unresolved build tokens."
}
if ($renderedPrivacy.Contains("__APP_VERSION__") -or $renderedPrivacy.Contains("__PRIVACY_POLICY_HTML__")) {
  throw "Privacy page still contains unresolved build tokens."
}

$resolvedOutput = if ([System.IO.Path]::IsPathRooted($OutputDir)) {
  [System.IO.Path]::GetFullPath($OutputDir)
} else {
  [System.IO.Path]::GetFullPath((Join-Path $repoRoot $OutputDir))
}

$repoBoundary = $repoRoot.TrimEnd('\', '/') + [System.IO.Path]::DirectorySeparatorChar
if (-not $resolvedOutput.StartsWith(
    $repoBoundary,
    [System.StringComparison]::OrdinalIgnoreCase)) {
  throw "OutputDir must resolve to a child of the repository: $resolvedOutput"
}
if ($resolvedOutput.Equals($websiteRoot, [System.StringComparison]::OrdinalIgnoreCase) -or
    $resolvedOutput.Equals($repoRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
  throw "Refusing to replace a source directory: $resolvedOutput"
}
if (-not [System.IO.Path]::GetFileName($resolvedOutput).Equals(
    "_site",
    [System.StringComparison]::OrdinalIgnoreCase)) {
  throw "Output directory must be named _site to prevent replacing repository source."
}

if (Test-Path -LiteralPath $resolvedOutput) {
  Remove-Item -LiteralPath $resolvedOutput -Recurse -Force
}
New-Item -ItemType Directory -Path $resolvedOutput -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $websiteRoot "assets") -Destination $resolvedOutput -Recurse -Force
Copy-Item -LiteralPath (Join-Path $websiteRoot "robots.txt") -Destination $resolvedOutput -Force
Copy-Item -LiteralPath (Join-Path $websiteRoot "sitemap.txt") -Destination $resolvedOutput -Force
Set-Content -LiteralPath (Join-Path $resolvedOutput "index.html") -Value $rendered -Encoding UTF8
Set-Content -LiteralPath (Join-Path $resolvedOutput "privacy.html") -Value $renderedPrivacy -Encoding UTF8
Set-Content -LiteralPath (Join-Path $resolvedOutput ".nojekyll") -Value "" -Encoding ASCII
Set-Content -LiteralPath (Join-Path $resolvedOutput "version.txt") -Value $version -Encoding ASCII

Write-Host "Built SuperPutty Pro website v$version at $resolvedOutput"
