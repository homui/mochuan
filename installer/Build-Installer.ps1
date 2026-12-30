[CmdletBinding()]
param([string]$Compiler)
if (!$Compiler) {
    $localCompiler=Join-Path $PSScriptRoot '..\work\setup43\nsis-3.11\makensis.exe'
    if (Test-Path -LiteralPath $localCompiler) { $Compiler=$localCompiler }
    else { $Compiler=(Get-Command 'makensis.exe' -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source }
}
if (!$Compiler) { throw 'Use -Compiler with the full path to makensis.exe' }
$Compiler=(Resolve-Path -LiteralPath $Compiler -ErrorAction Stop).Path
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    if(!(Test-Path -LiteralPath $Compiler)){throw 'Provide NSIS 3.11 makensis.exe using -Compiler'}
    $program=Get-Item -LiteralPath '..\outputs\InkBar410.exe'
    if($program.VersionInfo.FileVersion -ne '4.10.0.0' -or $program.VersionInfo.FileDescription -ne '墨窗'){throw 'Unexpected app version'}
    Add-Type -AssemblyName System.Drawing
    $panel=[Drawing.Bitmap]::new(164,314,[Drawing.Imaging.PixelFormat]::Format24bppRgb)
    $g=[Drawing.Graphics]::FromImage($panel)
    $navy=[Drawing.ColorTranslator]::FromHtml('#233B51')
    $grid=[Drawing.Pen]::new([Drawing.ColorTranslator]::FromHtml('#364F65'))
    $blue=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#B8D0E0'))
    $ink=[Drawing.SolidBrush]::new($navy)
    $heading=[Drawing.Font]::new('Microsoft YaHei UI',24,[Drawing.FontStyle]::Bold,[Drawing.GraphicsUnit]::Pixel)
    $small=[Drawing.Font]::new('Segoe UI',11,[Drawing.FontStyle]::Regular,[Drawing.GraphicsUnit]::Pixel)
    try {
        $g.Clear($navy)
        $g.TextRenderingHint=[Drawing.Text.TextRenderingHint]::AntiAliasGridFit
        for($x=18;$x -le 164;$x+=24){$g.DrawLine($grid,$x,177,$x,313)}
        for($y=177;$y -le 314;$y+=20){$g.DrawLine($grid,0,$y,163,$y)}
        $g.FillRectangle([Drawing.Brushes]::White,22,31,40,36)
        $g.FillRectangle($ink,25,42,34,22)
        $g.FillRectangle([Drawing.Brushes]::White,35,42,2,22)
        $g.FillRectangle([Drawing.Brushes]::White,25,52,34,2)
        $g.DrawString('墨窗',$heading,[Drawing.Brushes]::White,18,78)
        $g.DrawString('I N K B A R     /     4 . 1 0',$small,$blue,21,117)
        $g.FillRectangle($blue,42,217,48,20)
        $g.FillRectangle([Drawing.Brushes]::White,90,237,48,20)
        $g.FillRectangle($blue,66,257,24,20)
        $panel.Save((Join-Path $PSScriptRoot 'sidebar.bmp'),[Drawing.Imaging.ImageFormat]::Bmp)
    } finally {
        foreach($item in @($small,$heading,$ink,$blue,$grid,$g,$panel)){$item.Dispose()}
    }
    & $Compiler /V3 /INPUTCHARSET UTF8 '.\InkBar.nsi'
    if($LASTEXITCODE){throw 'NSIS build failed'}
    Get-FileHash -Algorithm SHA256 -LiteralPath '..\outputs\墨窗-4.10-安装包.exe' | Format-List Path,Hash
} finally {Pop-Location}
