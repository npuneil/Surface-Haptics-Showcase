<#
.SYNOPSIS
    Adds a Start menu shortcut (and with -Desktop, a desktop shortcut) for the Surface Haptics Showcase.

.DESCRIPTION
    Finds SurfaceHapticsShowcase.exe next to this script (a published package folder), or takes -Exe. The shortcut carries the
    app's identity, so the running app groups under it on the taskbar, and the app's icon: a vinyl record with haptic ripples on
    an indigo tile.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Install-Shortcut.ps1 -Desktop

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File tools\Install-Shortcut.ps1 -Desktop -Exe dist\SurfaceHapticsShowcase-win-arm64\SurfaceHapticsShowcase.exe
#>
[CmdletBinding()]
param(
    [string]$Exe,
    [switch]$Desktop,
    [switch]$Launch
)

$ErrorActionPreference = 'Stop'
$name = 'Surface Haptics Showcase'
# Must match Program.AppUserModelId in src\HapticsShowcase\Program.cs.
$appId = 'Microsoft.Surface.HapticsShowcase'
$description = 'Surface Haptics Showcase: feel a record scratch, a safe''s tumblers, fabric, a CT finding, a risk limit and a machine''s clearance on the haptic touchpad'

try {
    if (-not $Exe) {
        $Exe = Join-Path $PSScriptRoot 'SurfaceHapticsShowcase.exe'
        if (-not (Test-Path $Exe)) { throw 'SurfaceHapticsShowcase.exe is not next to this script. Run it from a package folder, or pass -Exe.' }
    }
    $Exe = (Resolve-Path $Exe).Path
    if ([IO.Path]::GetFileName($Exe) -ne 'SurfaceHapticsShowcase.exe') { throw "$Exe is not the Surface Haptics Showcase." }
    if (-not ('HapticsShowcaseShortcut' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class HapticsShowcaseShortcut {
    [StructLayout(LayoutKind.Sequential, Pack=4)]
    struct PropertyKey { public Guid fmtid; public uint pid; }
    [StructLayout(LayoutKind.Explicit, Size=24)]
    struct PropVariant {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public IntPtr pointer;
    }
    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    class ShellLink {}
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore {
        void GetCount(out uint count);
        void GetAt(uint index, out PropertyKey key);
        void GetValue(ref PropertyKey key, out PropVariant value);
        void SetValue(ref PropertyKey key, ref PropVariant value);
        void Commit();
    }
    public static void SetAppId(string path, string appId) {
        object link = new ShellLink();
        try {
            var file = (System.Runtime.InteropServices.ComTypes.IPersistFile)link;
            file.Load(path, 2);
            var store = (IPropertyStore)link;
            var key = new PropertyKey { fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), pid = 5 };
            var value = new PropVariant { vt = 31, pointer = Marshal.StringToCoTaskMemUni(appId) };
            try { store.SetValue(ref key, ref value); store.Commit(); file.Save(path, true); }
            finally { Marshal.FreeCoTaskMem(value.pointer); }
        } finally { Marshal.FinalReleaseComObject(link); }
    }
}
'@
    }
    $folders = @(Join-Path ([Environment]::GetFolderPath('StartMenu')) 'Programs')
    if ($Desktop) { $folders += [Environment]::GetFolderPath('Desktop') }
    $shell = New-Object -ComObject WScript.Shell
    # The .ico itself rather than the exe's copy: Explorer may have cached a plain icon for an exe of the same path.
    $icon = Join-Path (Split-Path $Exe -Parent) 'Assets\AppIcon.ico'
    $iconLocation = if (Test-Path $icon) { "$icon,0" } else { "$Exe,0" }
    foreach ($folder in $folders) {
        $path = Join-Path $folder "$name.lnk"
        $shortcut = $shell.CreateShortcut($path)
        $shortcut.TargetPath = $Exe
        $shortcut.WorkingDirectory = Split-Path $Exe -Parent
        $shortcut.IconLocation = $iconLocation
        $shortcut.Description = $description
        $shortcut.Save()
        [HapticsShowcaseShortcut]::SetAppId($path, $appId)
        Write-Host "Shortcut: $path"
    }
    Write-Host "App: $Exe"
    if ($Launch) { Start-Process $Exe | Out-Null; Write-Host "Started $name." }
    exit 0
}
catch {
    Write-Host "Shortcut setup failed: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
