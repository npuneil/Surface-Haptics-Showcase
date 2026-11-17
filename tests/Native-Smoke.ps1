<#
.SYNOPSIS
Runs every test the showcase has: the unit tests, the app's --self-test, and the UI smoke at the default and the minimum window
size, then once more as a PC with no haptic device.

.DESCRIPTION
The smoke drives the real WinUI window through UI Automation (Invoke, Toggle, Select, SetValue) and the pages' own handlers: no
injected keystrokes or mouse input, so it never types into whatever else is open, and the window opens without taking focus. It
checks what every prototype pulsed against what it claims to use, the frame budget, and that nothing threw.

Reports go to .runtime\ (one JSON per run); -Screenshots also saves every page as PNG under .runtime\screens\<run>.
Takes about five minutes; -Quick runs only the default size (about two).

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File tests\Native-Smoke.ps1
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File tests\Native-Smoke.ps1 -Quick -Screenshots
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File tests\Native-Smoke.ps1 -Exe dist\SurfaceHapticsShowcase-win-arm64\SurfaceHapticsShowcase.exe
#>
[CmdletBinding()]
param(
    [string]$Dotnet,
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug',
    # Test this exe (a published package, say) instead of building; the unit tests are skipped.
    [string]$Exe,
    [switch]$NoBuild,
    [switch]$Quick,
    [switch]$Screenshots,
    [ValidateRange(60, 3600)][int]$TimeoutSeconds = 600
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $root 'tools\Common.ps1')
$runtime = Join-Path $root '.runtime'
New-Item -ItemType Directory -Force $runtime | Out-Null
$failed = $false
$watch = [Diagnostics.Stopwatch]::StartNew()

if ($Exe) {
    $Exe = (Resolve-Path $Exe).Path
}
else {
    $rid = Get-NativeRuntime
    $Exe = Join-Path $root "src\HapticsShowcase\bin\$Configuration\net10.0-windows10.0.26100.0\$rid\SurfaceHapticsShowcase.exe"
    $tests = Join-Path $root "tests\HapticsShowcase.Tests\bin\$Configuration\net10.0\HapticsShowcase.Tests.exe"
    if (-not $NoBuild) {
        $sdk = Find-Dotnet $Dotnet
        & $sdk build (Join-Path $root 'tests\HapticsShowcase.Tests\HapticsShowcase.Tests.csproj') -c $Configuration --nologo -v q -clp:NoSummary
        if ($LASTEXITCODE -ne 0) { throw "Building the tests failed ($LASTEXITCODE)." }
        & $sdk build (Join-Path $root 'src\HapticsShowcase\HapticsShowcase.csproj') -c $Configuration -r $rid --nologo -v q -clp:NoSummary
        if ($LASTEXITCODE -ne 0) { throw "Building the app failed ($LASTEXITCODE)." }
    }
    if (-not (Test-Path -LiteralPath $Exe)) { throw "$Exe isn't built. Run without -NoBuild." }

    # Unit tests: the haptic bus, the waveforms, every prototype's model and the use-case catalog, with no Windows dependency.
    $output = & $tests 2>&1
    $code = $LASTEXITCODE
    $summary = @($output | Where-Object { $_ -match '^\d+ passed, \d+ failed' }) | Select-Object -Last 1
    Write-Host ("Unit tests: {0} (exit {1})" -f $summary, $code) -ForegroundColor $(if ($code -eq 0) { 'Green' } else { 'Red' })
    if ($code -ne 0) {
        $output | Where-Object { $_ -match 'FAIL' } | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
        $failed = $true
    }
}
Write-Host "App: $Exe"

# Self-test: headless, a few seconds.
$report = Join-Path $runtime 'self-test.json'
Remove-Item -LiteralPath $report -ErrorAction SilentlyContinue
$code = Invoke-App $Exe @('--self-test', '--report', $report) 120
if (-not (Show-SelfTestReport $report $code)) { $failed = $true }

# UI smoke: every page, through its own handlers.
$runs = [ordered]@{ '1440x900' = @('--width', '1440', '--height', '900') }
if (-not $Quick) {
    $runs['1100x700'] = @('--width', '1100', '--height', '700')
    $runs['no-device'] = @('--width', '1440', '--height', '900', '--simulate-no-device')
}
foreach ($label in $runs.Keys) {
    $report = Join-Path $runtime "smoke-$label.json"
    Remove-Item -LiteralPath $report -ErrorAction SilentlyContinue
    $arguments = @('--smoke', '--report', $report) + $runs[$label]
    if ($Screenshots) {
        $shots = Join-Path $runtime "screens\$label"
        Remove-Item -LiteralPath $shots -Recurse -Force -ErrorAction SilentlyContinue
        $arguments += @('--screenshots', $shots)
    }
    $code = Invoke-App $Exe $arguments $TimeoutSeconds
    if (-not (Show-SmokeReport $label $report $code)) { $failed = $true }
}
if ($Screenshots) { Write-Host "Screenshots: $(Join-Path $runtime 'screens')" }

Write-Host ("{0} in {1:0} s. Reports: {2}" -f $(if ($failed) { 'FAILED' } else { 'ALL PASSED' }), $watch.Elapsed.TotalSeconds, $runtime) -ForegroundColor $(if ($failed) { 'Red' } else { 'Green' })
if ($failed) { exit 1 }
exit 0
