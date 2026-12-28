# Run from the SpaceStationVR project root. Unity and the player each get their own working directory.
param(
    [Parameter(Mandatory=$true)][ValidatePattern('^StarPatrol_2[BC]_[a-zA-Z0-9_-]+$')][string]$Slot,
    [string]$Unity='D:\unity\2022.3.62f3\Editor\Unity.exe',
    [ValidatePattern('^[a-zA-Z0-9_-]+$')][string]$Label='player',
    [string]$Pilot='-handsOn -rails -motionProbe -shift2 -dual',
    [switch]$SkipBuild, [switch]$BuildOnly, [switch]$MobileCheck
)
$ErrorActionPreference = 'Stop'
$root = (Get-Location).Path
$dest = Join-Path $root "Builds\$Slot"
$player = Join-Path $dest 'SpaceStationVR.exe'
if (!('OrbitTestAudioMute' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

public static class OrbitTestAudioMute {
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator {}
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator {
        int NotImpl1();
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppDevice);
    }
    [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice {
        [PreserveSig] int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
    }
    [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2 {
        int NotImpl1(); int NotImpl2();
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator SessionEnum);
    }
    [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator {
        [PreserveSig] int GetCount(out int SessionCount);
        [PreserveSig] int GetSession(int SessionCount, out IAudioSessionControl Session);
    }
    [Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl { int NotImpl1(); }
    [Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2 {
        int NotImpl1(); int NotImpl2(); int NotImpl3(); int NotImpl4(); int NotImpl5();
        int NotImpl6(); int NotImpl7(); int NotImpl8(); int NotImpl9(); int NotImpl10();
        int NotImpl11();
        [PreserveSig] int GetProcessId(out uint pRetVal);
    }
    [Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleAudioVolume {
        [PreserveSig] int SetMasterVolume(float fLevel, ref Guid EventContext);
        [PreserveSig] int GetMasterVolume(out float pfLevel);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, ref Guid EventContext);
        [PreserveSig] int GetMute(out bool pbMute);
    }

    public static bool MutePid(int targetPid) {
        try {
            var en = (IMMDeviceEnumerator)(new MMDeviceEnumerator());
            IMMDevice dev;
            if (en.GetDefaultAudioEndpoint(0, 1, out dev) != 0 || dev == null) return false;
            Guid iid = typeof(IAudioSessionManager2).GUID;
            object obj;
            if (dev.Activate(ref iid, 23, IntPtr.Zero, out obj) != 0 || obj == null) return false;
            var mgr = (IAudioSessionManager2)obj;
            IAudioSessionEnumerator se;
            if (mgr.GetSessionEnumerator(out se) != 0 || se == null) return false;
            int count; se.GetCount(out count);
            bool mutedAny = false;
            Guid ctx = Guid.Empty;
            for (int i = 0; i < count; i++) {
                IAudioSessionControl ctl;
                se.GetSession(i, out ctl);
                var ctl2 = ctl as IAudioSessionControl2;
                if (ctl2 == null) continue;
                uint pid;
                if (ctl2.GetProcessId(out pid) == 0 && (int)pid == targetPid) {
                    var vol = ctl as ISimpleAudioVolume;
                    if (vol != null) { vol.SetMute(true, ref ctx); mutedAny = true; }
                }
            }
            return mutedAny;
        } catch { return false; }
    }
}
'@
}
function Invoke-StationProcess([string]$exe,[string]$folder,[string]$flags,[bool]$muteProcess=$false) {
    $psi = [System.Diagnostics.ProcessStartInfo]::new()
    $psi.WorkingDirectory=$folder
    $psi.FileName=$exe
    $psi.Arguments=$flags
    $psi.UseShellExecute=$false
    $psi.CreateNoWindow=$true
    $proc=[System.Diagnostics.Process]::Start($psi)
    try {
        Write-Output "$Slot $Label pid=$($proc.Id) $flags"
        if($muteProcess) {
            $ticks = 0
            while(!$proc.WaitForExit(100)) {
                if($ticks -lt 100 -or ($ticks % 20 -eq 0)) { [void][OrbitTestAudioMute]::MutePid($proc.Id) }
                $ticks++
            }
        } else {
            $proc.WaitForExit()
        }
        if($proc.ExitCode -ne 0) { throw "$exe exited $($proc.ExitCode)" }
    } finally { $proc.Dispose() }
}
if(!(Test-Path -LiteralPath 'Assets\_Project\Scenes\MainStation.unity')){ throw 'Start from SpaceStationVR' }
[void][System.IO.Directory]::CreateDirectory((Join-Path $root 'Logs'))
if(!$SkipBuild) {
    if(Test-Path -LiteralPath $player){ throw 'Select a new output directory' }
    Invoke-StationProcess $Unity $root "-batchmode -nographics -quit -buildTarget Win64 -projectPath . -executeMethod SpaceStationVR.Dawn.EditorTools.OrbitBuild.Windows -orbitOut $Slot -logFile Logs\build_$Slot.log"
    $result=Get-Content -LiteralPath "$dest\build.txt" -Raw
    Write-Output $result
    if($result -notmatch '^Succeeded .+\| 0 errors'){ throw 'Build failed' }
}
if($MobileCheck) {
    $mobileLog = "Logs\mobile_$Slot.log"
    Invoke-StationProcess $Unity $root "-batchmode -nographics -quit -projectPath . -executeMethod SpaceStationVR.Dawn.EditorTools.OrbitMobileCheck.Compile -logFile $mobileLog"
    $mobileSummary = @(Select-String -LiteralPath (Join-Path $root $mobileLog) -Pattern '\[MobileCheck\]')
    $mobileSummary | ForEach-Object { Write-Output $_.Line }
    if(!($mobileSummary | Where-Object { $_.Line -match '18/18 pass/API pairs passed' })) {
        throw "Mobile shader check did not report 18/18 pass in $mobileLog"
    }
}
if($BuildOnly){ return }
$val = Join-Path $dest 'Validation'
[void][System.IO.Directory]::CreateDirectory($val)
if(Test-Path -LiteralPath "$val\$Label.log"){throw 'Select a fresh label'}
$before=@(Get-ChildItem -LiteralPath $val -Directory | Select-Object -ExpandProperty Name)
Invoke-StationProcess $player $dest "-batchmode -orbitPilot $Pilot -screen-width 1600 -screen-height 900 -logFile Validation\$Label.log" $true
$after=@(Get-ChildItem -LiteralPath $val -Directory | Where-Object { $_.Name -notin $before })
if($after.Count -ne 1){throw 'Expected one new validation folder'}
$run=$after[0].FullName
$events=Get-Content -LiteralPath "$run\events.txt" -Encoding UTF8
$pass=@($events | Where-Object {$_ -match ' PASS  '}).Count
$bad=@($events | Where-Object {$_ -match ' FAIL  |END WITH FAILURES'}).Count
$errors=@(Select-String -LiteralPath "$val\$Label.log" -Pattern '(?i)\b\w*Exception\b|\berror\b|assertion failed|shader is not supported|\bassert\b')
Write-Output "$run PASS=$pass FAIL=$bad errors=$($errors.Count)"
$errors | Select-Object -First 5
if($bad -or $errors.Count -or $events[-1] -notmatch ' FINISHED'){ throw 'Check validation log' }
if($Pilot -match '-handsOn' -and $Pilot -match '-rails' -and $Pilot -match '-shift2' -and $Pilot -match '-motionProbe' -and $Pilot -notmatch '-powerOnly|-orbitOnly|-brief|-local' -and $pass -lt 211){ throw 'Full gate needs 211 or more checks' }

# Ordered baseline comparison applies to the canonical third-shift route.
if($Pilot.Trim() -eq '-handsOn -rails -motionProbe -shift2 -dual') {
    & (Join-Path $PSScriptRoot 'compare_phase2b.ps1') -Events (Join-Path $run 'events.txt')
}
