[CmdletBinding()]
param(
    [ValidateSet('App','Test','LiveTest','ExportCatalog')]
    [string] $Target = 'App',
    [switch] $ExampleCatalog
)
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (!(Test-Path -LiteralPath $compiler)) { throw 'Install .NET Framework 4.8 on Windows.' }
$units = @(
    'InkBar','Local','Quotes','Sheet','Draw','Market','Panel','Chart','History',
    'Series','Intraday','Live','Sources','Rapid','Auction','Online','Flow','Navigation',
    'TongHua','LocalSources','Manual','ManualEditor','QuickAdd','Depth','Trades','StockSpelling'
)
$files = @($units | ForEach-Object { "$_.cs" })
$offline = @('FlowTest','MiniRegression','ManualTest','DisplayTest','QuickAddTest')
$live = @('DepthTest','TradesTest','HistoryTest','NavigationTest','RankTest')
Push-Location -LiteralPath $PSScriptRoot
try {
    $catalog = 'A-Shares.tsv'
    if ($ExampleCatalog -or !(Test-Path -LiteralPath $catalog -PathType Leaf)) {
        $catalog = 'Example-Shares.tsv'
    }
    Write-Host "Embedded catalog: $catalog"
    $flags = @('/nologo','/unsafe','/optimize+','/platform:anycpu','/r:System.Security.dll',
               '/r:System.Web.Extensions.dll',"/resource:$catalog,InkBar.AShares")
    if ($Target -eq 'App') {
        & $compiler @flags /target:winexe /win32icon:InkBar.ico /out:InkBar410.exe @files
        if ($LASTEXITCODE) { throw 'App compilation failed' }
        return
    }
    $folder = Join-Path (Split-Path -Parent $PSScriptRoot) "artifacts\$Target"
    New-Item -ItemType Directory -Path $folder -Force | Out-Null
    $suites = switch ($Target) {
        'Test' { $offline }
        'LiveTest' { $live }
        'ExportCatalog' { 'ExportCatalog' }
    }
    foreach ($name in $suites) {
        $exe = Join-Path $folder "$name.exe"
        & $compiler @flags /target:exe "/main:$name" "/out:$exe" @files "$name.cs"
        if ($LASTEXITCODE) { throw "Compilation failed for $name" }
        Push-Location -LiteralPath $folder
        try {
            & $exe
            if ($LASTEXITCODE) { throw "$name failed" }
            if ($name -eq 'ExportCatalog') {
                Write-Host "Catalog written to $folder\A-Shares.tsv. Review before copying it into src."
            }
        } finally { Pop-Location }
    }
} finally { Pop-Location }
