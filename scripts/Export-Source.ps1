[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = Split-Path -Parent $PSScriptRoot
$outDir = Join-Path $root 'outputs'
New-Item -ItemType Directory -Path $outDir -Force | Out-Null
$allowed = @(Get-Content -LiteralPath (Join-Path $root '.gitignore') -Encoding UTF8 |
    Where-Object { $_.StartsWith('!/') -and !$_.EndsWith('/') } |
    ForEach-Object { $_.Substring(2) })
if (!$allowed.Contains('LICENSE') -or !$allowed.Contains('src/Build.ps1')) { throw 'Incomplete public file list' }
$version = [regex]::Match([IO.File]::ReadAllText((Join-Path $root 'src\InkBar.cs')),
    'AssemblyVersion\("(\d+\.\d+)\.0\.0"\)').Groups[1].Value
if (!$version) { throw 'Missing version' }
$name = "mochuan-$version"
$zipPath = Join-Path $outDir "$name-open-source.zip"
$temp = Join-Path $outDir ([guid]::NewGuid().ToString('N') + '.zip')
try {
    $zip = [IO.Compression.ZipFile]::Open($temp, 'Create')
    try {
        foreach ($path in $allowed) {
            if ($path -notmatch '^[\p{L}0-9_./-]+$' -or $path -match '(^|/)\.{0,2}(/|$)' -or
                $path -match '^(archive|work|artifacts|outputs)/|(\.exe|\.json|\.db|\.log|\.bak|\.dat|\.ini|\.zip)$|^src/A-Shares\.tsv$') {
                throw "Unsafe public path: $path"
            }
            $file = $root
            foreach ($part in $path.Split('/')) {
                $file = Join-Path $file $part
                $item = Get-Item -LiteralPath $file -Force
                if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Link: $path" }
            }
            if ($item.PSIsContainer) { throw "Expected file: $path" }
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$file,"$name/$path") | Out-Null
        }
    } finally { $zip.Dispose() }
    Move-Item -LiteralPath $temp -Destination $zipPath -Force
    Get-FileHash -LiteralPath $zipPath -Algorithm SHA256
} finally {
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
}
