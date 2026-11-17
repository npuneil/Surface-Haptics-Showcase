<#
.SYNOPSIS
Refreshes docs\screenshots from a real smoke run: every page at 1440x900, halved from the 2x capture so the repo stays small.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\Update-Screenshots.ps1
#>
[CmdletBinding()]
param(
    # The exe to capture; by default the Debug build for this PC's processor.
    [string]$Exe,
    [string[]]$Pages = @('home', 'dj', 'safe', 'fabric', 'radiology', 'trading', 'layout', 'usecases', 'usecases-commercial', 'lab', 'about')
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'Common.ps1')
Add-Type -AssemblyName System.Drawing
if (-not $Exe) { $Exe = Join-Path $root "src\HapticsShowcase\bin\Debug\net10.0-windows10.0.26100.0\$(Get-NativeRuntime)\SurfaceHapticsShowcase.exe" }
if (-not (Test-Path -LiteralPath $Exe)) { throw "$Exe isn't built: run tests\Native-Smoke.ps1 -Quick first, or pass -Exe." }

$shots = Join-Path $root '.runtime\screens\docs'
$report = Join-Path $root '.runtime\smoke-docs.json'
Remove-Item -LiteralPath $shots -Recurse -Force -ErrorAction SilentlyContinue
$code = Invoke-App $Exe @('--smoke', '--width', '1440', '--height', '900', '--screenshots', $shots, '--report', $report) 600
if (-not (Show-SmokeReport 'docs' $report $code)) { throw 'The smoke run failed, so the screenshots were not updated.' }

$docs = Join-Path $root 'docs\screenshots'
New-Item -ItemType Directory -Force $docs | Out-Null
foreach ($page in $Pages) {
    $source = Join-Path $shots "$page.png"
    if (-not (Test-Path -LiteralPath $source)) { Write-Warning "No capture for $page."; continue }
    $image = [Drawing.Image]::FromFile($source)
    try {
        $width = [int][Math]::Round($image.Width / 2)
        $height = [int][Math]::Round($image.Height / 2)
        $half = New-Object Drawing.Bitmap $width, $height
        $g = [Drawing.Graphics]::FromImage($half)
        $g.InterpolationMode = 'HighQualityBicubic'
        $g.PixelOffsetMode = 'HighQuality'
        $g.DrawImage($image, 0, 0, $width, $height)
        $g.Dispose()
        $target = Join-Path $docs "$page.png"
        $half.Save($target, [Drawing.Imaging.ImageFormat]::Png)
        $half.Dispose()
        Write-Host ("{0} ({1}x{2}, {3:N0} KB)" -f $target, $width, $height, ((Get-Item -LiteralPath $target).Length / 1KB))
    }
    finally { $image.Dispose() }
}
