# Match baseline 211 checks in execution order, preserving repetitions and device identities.
# Also verifies Phase 2B non-invasive baseline invariants without breaking canonical order.
param(
    [Parameter(Mandatory=$true)][string]$Events,
    [string]$Reference='Builds/StarPatrol_1216Look_HUD_ArmFix_08/Validation/1216_150719/events.txt'
)
$ErrorActionPreference='Stop'
function Read-StationChecks([string]$Path) {
    $log = Get-Content -LiteralPath $Path -Encoding UTF8
    if($log[-1] -notmatch ' FINISHED$' -or ($log -match ' FAIL  |END WITH FAILURES')) {throw "Incomplete run in $Path"}
    foreach($line in $log) {
        if($line -match ' PASS  (.+)$') { $Matches[1] }
    }
}
function Get-StationCheckName([string]$Check) {
    # The same shoulder/elbow operations use the side-mounted RMS controls (Phase 2A),
    # the thermal enclosure board was renamed to CoolPanel, and B4-04 expands F-04 review
    # from 2-option (Answer0/1) to 4-option (Answer0..3) live diagnostics.
    $name=$Check.Replace('in view Joint1 (','in view RMS_Key1 (').Replace('in view Joint3 (','in view RMS_Key3 (')
    $name=$name.Replace('BlanketBoard glove clearance','CoolPanel glove clearance')
    $name=$name -replace 'in view Answer[0-3] \(','in view Answer<choice> ('
    $name=$name -replace '\([-+\d.]+, [-+\d.]+, [-+\d.]+\)','(xyz)'
    return ($name -replace '[-+]?\d+\.\d+','<value>')
}
$old=@(Read-StationChecks $Reference)
$new=@(Read-StationChecks $Events)
if($old.Count -ne 211){throw "Expected 211 baseline checks, got $($old.Count)"}
$cursor=0
$map=foreach($i in 0..($old.Count-1)) {
    $needle=Get-StationCheckName $old[$i]
    while($cursor -lt $new.Count -and (Get-StationCheckName $new[$cursor]) -cne $needle){$cursor++}
    if($cursor -ge $new.Count){throw "Missing or reordered baseline check $($i+1)  $($old[$i])"}
    [PSCustomObject]@{BaselineNo=$i+1; Baseline=$old[$i]; CurrentNo=$cursor+1; Current=$new[$cursor]}
    $cursor++
}
$report=Join-Path (Split-Path -Parent $Events) 'baseline-coverage.csv'
$map | Export-Csv -LiteralPath $report -Encoding UTF8
Write-Output "Baseline coverage $($map.Count)/211 in order, $($new.Count) passed (+$($new.Count-$map.Count) Phase 2A/2B checks). $report"
