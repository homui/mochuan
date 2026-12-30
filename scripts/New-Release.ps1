[CmdletBinding()]
param([switch]$Installer,[string]$Compiler)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
& (Join-Path $PSScriptRoot 'Export-Source.ps1')
$sourceZip = Join-Path $root 'outputs\mochuan-4.10-open-source.zip'
$stage = Join-Path $root ('artifacts\release-' + [guid]::NewGuid().ToString('N'))
Expand-Archive -LiteralPath $sourceZip -DestinationPath $stage
$clean = Join-Path $stage 'mochuan-4.10'
$out = Join-Path $root 'outputs\public'
if ($Installer -and !$Compiler) {
    $localCompiler = Join-Path $root 'work\setup43\nsis-3.11\makensis.exe'
    if (Test-Path -LiteralPath $localCompiler) { $Compiler=$localCompiler }
}
New-Item -ItemType Directory -Path $out -Force | Out-Null
# Public builds must never silently embed a private local catalog.
& (Join-Path $clean 'src\Build.ps1') -ExampleCatalog
$src = Join-Path $clean 'src\InkBar410.exe'
$stageOut = Join-Path $clean 'outputs'
New-Item -ItemType Directory -Path $stageOut -Force | Out-Null
$exe = Join-Path $stageOut 'InkBar410.exe'
Copy-Item -LiteralPath $src -Destination $exe -Force
$files = @($exe,(Join-Path $clean 'LICENSE'),(Join-Path $clean 'THIRD_PARTY_NOTICES.md'),
           (Join-Path $clean 'PRIVACY.md'),(Join-Path $clean 'installer\快速指南.txt'))
$portable = Join-Path $out 'mochuan-4.10-portable.zip'
Compress-Archive -LiteralPath $files -DestinationPath $portable -Force
$published = @($portable)
if ($Installer) {
    & (Join-Path $clean 'installer\Build-Installer.ps1') -Compiler $Compiler
    Copy-Item -LiteralPath (Join-Path $stageOut '墨窗-4.10-安装包.exe') -Destination $out -Force
    $published += Join-Path $out '墨窗-4.10-安装包.exe'
}
Copy-Item -LiteralPath $sourceZip -Destination $out -Force
$published += Join-Path $out 'mochuan-4.10-open-source.zip'
$published | ForEach-Object {
    (Get-FileHash -LiteralPath $_ -Algorithm SHA256).Hash + '  ' + (Split-Path -Leaf $_)
} | Set-Content -LiteralPath (Join-Path $out 'SHA256SUMS.txt') -Encoding UTF8
