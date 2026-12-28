# Run from the project root. Unity and the player each get their own working directory.
param(
    [Parameter(Mandatory=$true)][ValidatePattern('^StarPatrol_2A_[a-zA-Z0-9_-]+$')][string]$Slot,
    [string]$Unity='D:\unity\2022.3.62f3\Editor\Unity.exe',
    [ValidatePattern('^[a-zA-Z0-9_-]+$')][string]$Label='player',
    [string]$Pilot='-handsOn -rails -motionProbe -shift2 -dual',
    [switch]$SkipBuild, [switch]$BuildOnly
)
$ErrorActionPreference = 'Stop'
$root = (Get-Location).Path
$dest = Join-Path $root "Builds\$Slot"
$player = Join-Path $dest 'SpaceStationVR.exe'
function Invoke-StationProcess([string]$exe,[string]$folder,[string]$flags) {
    $psi = [System.Diagnostics.ProcessStartInfo]::new()
    $psi.WorkingDirectory=$folder
    $psi.FileName=$exe
    $psi.Arguments=$flags
    $psi.UseShellExecute=$false
    $psi.CreateNoWindow=$true
    $proc=[System.Diagnostics.Process]::Start($psi)
    try {
        Write-Output "$Slot $Label pid=$($proc.Id) $flags"
        $proc.WaitForExit()
        if($proc.ExitCode -ne 0) { throw "$exe exited $($proc.ExitCode)" }
    } finally { $proc.Dispose() }
}
if(!(Test-Path -LiteralPath 'Assets\_Project\Scenes\MainStation.unity')){ throw 'Start from SpaceStationVR' }
if(!$SkipBuild) {
    if(Test-Path -LiteralPath $player){ throw 'Select a new output directory' }
    Invoke-StationProcess $Unity $root "-batchmode -nographics -quit -projectPath . -executeMethod SpaceStationVR.Dawn.EditorTools.OrbitBuild.Windows -orbitOut $Slot -logFile Logs\build_$Slot.log"
    $result=Get-Content -LiteralPath "$dest\build.txt" -Raw
    Write-Output $result
    if($result -notmatch '^Succeeded .+\| 0 errors'){ throw 'Build failed' }
}
if($BuildOnly){ return }
$val = Join-Path $dest 'Validation'
[void][System.IO.Directory]::CreateDirectory($val)
if(Test-Path -LiteralPath "$val\$Label.log"){throw 'Select a fresh label'}
$before=@(Get-ChildItem -LiteralPath $val -Directory | Select-Object -ExpandProperty Name)
Invoke-StationProcess $player $dest "-batchmode -orbitPilot $Pilot -screen-width 1600 -screen-height 900 -logFile Validation\$Label.log"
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

# This ordered comparison applies to the canonical third-shift route. Optional
# detours (e.g. guide, tether, early return) deliberately have different events.
if($Pilot.Trim() -eq '-handsOn -rails -motionProbe -shift2 -dual') {
    & (Join-Path $PSScriptRoot 'compare_phase2a.ps1') -Events (Join-Path $run 'events.txt')
}
