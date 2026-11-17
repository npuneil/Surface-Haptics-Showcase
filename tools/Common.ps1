# Helpers shared by tools\Build-Package.ps1, tools\Update-Screenshots.ps1 and tests\Native-Smoke.ps1. Dot-source it.

$HapticsRepo = Split-Path $PSScriptRoot -Parent

# A dotnet.exe with a .NET 10 SDK: -Dotnet, then $env:HAPTICS_SHOWCASE_DOTNET, then a portable SDK in a sibling
# asu-agentic-showcase\.tools\dotnet folder, then dotnet on PATH, then the usual install folders. A dotnet with runtimes only
# (no SDK) is skipped.
function Find-Dotnet([string]$Dotnet) {
    $onPath = Get-Command dotnet.exe -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty Source
    $candidates = @(
        $Dotnet,
        $env:HAPTICS_SHOWCASE_DOTNET,
        (Join-Path (Split-Path $HapticsRepo -Parent) 'asu-agentic-showcase\.tools\dotnet\dotnet.exe'),
        $onPath,
        (Join-Path $env:ProgramFiles 'dotnet\dotnet.exe'),
        (Join-Path $env:USERPROFILE '.dotnet\dotnet.exe')
    ) | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -Unique
    foreach ($candidate in $candidates) {
        $sdks = & $candidate --list-sdks 2>$null
        if (@($sdks) -match '^10\.') { return (Resolve-Path -LiteralPath $candidate).Path }
    }
    throw 'No .NET 10 SDK found. Install it from https://dot.net, or pass -Dotnet (or set HAPTICS_SHOWCASE_DOTNET) to its dotnet.exe.'
}

# win-arm64 or win-x64 for this PC's own processor, read from the registry so an emulated PowerShell doesn't mislead it.
function Get-NativeRuntime {
    $arch = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Environment').PROCESSOR_ARCHITECTURE
    if ($arch -eq 'ARM64') { 'win-arm64' } else { 'win-x64' }
}

# Runs the app with a time limit and returns its exit code. Arguments with spaces are quoted: Start-Process doesn't.
function Invoke-App([string]$Exe, [string[]]$Arguments, [int]$TimeoutSeconds = 600) {
    $quoted = @($Arguments | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } })
    $process = Start-Process -FilePath $Exe -ArgumentList $quoted -WorkingDirectory (Split-Path $Exe -Parent) -PassThru
    $null = $process.Handle  # Windows PowerShell only keeps the exit code if the handle was opened while the process ran.
    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
        Stop-Process -Id $process.Id -Force
        throw "Timed out after $TimeoutSeconds s: $(Split-Path $Exe -Leaf) $($Arguments -join ' ')"
    }
    $process.WaitForExit()
    $process.ExitCode
}

# One line per smoke report: checks, time, frame budget and pulses; then any failed check.
function Show-SmokeReport([string]$Label, [string]$Report, [int]$Code) {
    if (-not (Test-Path -LiteralPath $Report)) {
        Write-Host ("UI smoke {0}: no report (exit {1})" -f $Label, $Code) -ForegroundColor Red
        return $false
    }
    $r = Get-Content -LiteralPath $Report -Raw | ConvertFrom-Json
    $ok = $Code -eq 0 -and $r.passed
    $total = $r.checksPassed + $r.checksFailed
    Write-Host ("UI smoke {0}: {1}/{2} checks passed in {3} s; frames mean {4} ms, max {5} ms of work; {6:N0} pulses sent (exit {7})" -f
        $Label, $r.checksPassed, $total, $r.seconds, $r.frames.meanWorkMs, $r.frames.maxWorkMs, $r.bus.sent, $Code) -ForegroundColor $(if ($ok) { 'Green' } else { 'Red' })
    $r.checks | Where-Object { -not $_.passed } | ForEach-Object { Write-Host "  FAIL [$($_.page)] $($_.name): $($_.detail)" -ForegroundColor Red }
    return [bool]$ok
}

# The self-test's required checks, and its notes (no device, no audio) as information.
function Show-SelfTestReport([string]$Report, [int]$Code) {
    if (-not (Test-Path -LiteralPath $Report)) {
        Write-Host "Self-test: no report (exit $Code)" -ForegroundColor Red
        return $false
    }
    $r = Get-Content -LiteralPath $Report -Raw | ConvertFrom-Json
    $required = @($r.checks | Where-Object required)
    $passed = @($required | Where-Object passed).Count
    $ok = $Code -eq 0 -and $r.passed
    Write-Host ("Self-test: {0}/{1} required checks passed on {2} ({3}) (exit {4})" -f $passed, $required.Count, $r.device, $r.architecture, $Code) -ForegroundColor $(if ($ok) { 'Green' } else { 'Red' })
    $r.checks | Where-Object { $_.required -and -not $_.passed } | ForEach-Object { Write-Host "  FAIL $($_.name): $($_.detail)" -ForegroundColor Red }
    $r.checks | Where-Object { -not $_.required } | ForEach-Object { Write-Host "  note $($_.name): $($_.detail)" }
    return [bool]$ok
}
