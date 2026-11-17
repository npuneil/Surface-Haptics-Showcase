<#
.SYNOPSIS
Publishes the showcase as a self-contained folder (with -Zip, also a zip) that runs on any Windows 11 PC of that processor with
nothing to install, then tests the package itself.

.DESCRIPTION
1. Builds and runs the unit tests (skip with -SkipTests).
2. Publishes src\HapticsShowcase in Release, self-contained, to dist\SurfaceHapticsShowcase-<runtime>\, with Install-Shortcut.ps1
   and a double-click Install-Shortcut.cmd beside the exe.
3. Runs the published exe's --self-test and a short UI smoke (Home, DJ Scratch, Haptics lab, About): an unpackaged publish that
   lost its XAML resources fails here, not in front of a customer.
4. -Zip writes dist\SurfaceHapticsShowcase-<runtime>.zip; -Shortcut adds Start menu and desktop shortcuts to the published exe.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\Build-Package.ps1 -Zip -Shortcut
#>
[CmdletBinding()]
param(
    [string]$Dotnet,
    [ValidateSet('win-arm64', 'win-x64')][string]$Runtime,
    [switch]$Zip,
    [switch]$Shortcut,
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'Common.ps1')
if (-not $Runtime) { $Runtime = Get-NativeRuntime }
$sdk = Find-Dotnet $Dotnet
$name = "SurfaceHapticsShowcase-$Runtime"
$dist = Join-Path $root 'dist'
$out = Join-Path $dist $name
$watch = [Diagnostics.Stopwatch]::StartNew()
Write-Host "SDK: $sdk"

$running = @(Get-Process SurfaceHapticsShowcase -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($out, [StringComparison]::OrdinalIgnoreCase) })
if ($running.Count -gt 0) { throw "Close the showcase running from $out first (PID $($running.Id -join ', '))." }

if (-not $SkipTests) {
    & $sdk build (Join-Path $root 'tests\HapticsShowcase.Tests\HapticsShowcase.Tests.csproj') -c Release --nologo -v q -clp:NoSummary
    if ($LASTEXITCODE -ne 0) { throw "Building the tests failed ($LASTEXITCODE)." }
    $output = & (Join-Path $root 'tests\HapticsShowcase.Tests\bin\Release\net10.0\HapticsShowcase.Tests.exe') 2>&1
    $summary = @($output | Where-Object { $_ -match '^\d+ passed, \d+ failed' }) | Select-Object -Last 1
    if ($LASTEXITCODE -ne 0) {
        $output | Where-Object { $_ -match 'FAIL' } | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
        throw "Unit tests failed: $summary"
    }
    Write-Host "Unit tests: $summary" -ForegroundColor Green
}

if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Recurse -Force }
& $sdk publish (Join-Path $root 'src\HapticsShowcase\HapticsShowcase.csproj') -c Release -r $Runtime --self-contained -o $out --nologo -v q -clp:NoSummary
if ($LASTEXITCODE -ne 0) { throw "Publish failed ($LASTEXITCODE)." }
$exe = Join-Path $out 'SurfaceHapticsShowcase.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw "Publish left no $exe." }
Copy-Item (Join-Path $PSScriptRoot 'Install-Shortcut.ps1') $out
Set-Content -LiteralPath (Join-Path $out 'Install-Shortcut.cmd') -Encoding Ascii -Value @(
    '@echo off',
    'rem Adds Start menu and desktop shortcuts for the Surface Haptics Showcase in this folder.',
    'powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-Shortcut.ps1" -Desktop',
    'pause')
$files = Get-ChildItem -LiteralPath $out -Recurse -File
Write-Host ("Published: {0} ({1:N0} files, {2:N0} MB)" -f $out, $files.Count, (($files | Measure-Object Length -Sum).Sum / 1MB)) -ForegroundColor Green

# The package's own tests, from the published folder.
$checks = Join-Path $root '.runtime\package'
New-Item -ItemType Directory -Force $checks | Out-Null
$report = Join-Path $checks 'self-test.json'
Remove-Item -LiteralPath $report -ErrorAction SilentlyContinue
$ok = Show-SelfTestReport $report (Invoke-App $exe @('--self-test', '--report', $report) 120)
$report = Join-Path $checks 'smoke.json'
Remove-Item -LiteralPath $report -ErrorAction SilentlyContinue
$code = Invoke-App $exe @('--smoke', '--smoke-pages', 'home,dj,lab,about', '--width', '1440', '--height', '900', '--report', $report) 300
$ok = (Show-SmokeReport 'package' $report $code) -and $ok
if (-not $ok) { throw 'The published package failed its own tests; see above.' }

if ($Zip) {
    $archive = Join-Path $dist "$name.zip"
    Remove-Item -LiteralPath $archive -ErrorAction SilentlyContinue
    Compress-Archive -Path (Join-Path $out '*') -DestinationPath $archive -CompressionLevel Optimal
    Write-Host ("Zip: {0} ({1:N0} MB)" -f $archive, ((Get-Item -LiteralPath $archive).Length / 1MB)) -ForegroundColor Green
}
if ($Shortcut) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $out 'Install-Shortcut.ps1') -Desktop -Exe $exe
    if ($LASTEXITCODE -ne 0) { throw 'Adding the shortcuts failed.' }
}
Write-Host ("BUILD OK in {0:0} s: {1}" -f $watch.Elapsed.TotalSeconds, $exe) -ForegroundColor Green
