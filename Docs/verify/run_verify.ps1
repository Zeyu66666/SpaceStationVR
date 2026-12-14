param(
    [string[]]$Steps = @("main-static","main-play","eva-static","eva-play","dawn","phase-static","phase"),
    [string]$Tag = "baseline"
)
$ErrorActionPreference = "Continue"
$unity = "D:\unity\2022.3.62f3\Editor\Unity.exe"
$project = "D:\jianmo\大作业\SpaceStationVR"
$logDir = Join-Path $project "Logs"
$results = @()

$map = @{
    "main-static" = @{ Method = "SpaceStationVR.Integration.EditorTools.MainStationVerify.BatchVerifyStatic"; Log = "verify_${Tag}_main_static.log" }
    "main-play"   = @{ Method = "SpaceStationVR.Integration.EditorTools.MainStationVerify.BatchPlayModeSmoke"; Log = "verify_${Tag}_main_play.log" }
    "main-shots"  = @{ Method = "SpaceStationVR.Integration.EditorTools.MainStationVerify.BatchRenderVerifyScreenshots"; Log = "verify_${Tag}_main_shots.log" }
    "eva-static"  = @{ Method = "SpaceStationVR.EVA.EditorTools.EVASpacewalkVerify.BatchVerifyEVAStatic"; Log = "verify_${Tag}_eva_static.log" }
    "eva-play"    = @{ Method = "SpaceStationVR.EVA.EditorTools.EVASpacewalkVerify.BatchPlayModeEVASmoke"; Log = "verify_${Tag}_eva_play.log" }
    "eva-shots"   = @{ Method = "SpaceStationVR.EVA.EditorTools.EVASpacewalkVerify.BatchRenderEVAScreenshots"; Log = "verify_${Tag}_eva_shots.log" }
    "dawn"        = @{ Method = "DawnPlayTest.Run"; Log = "verify_${Tag}_dawn.log" }
    "phase-static"= @{ Method = "SpaceStationVR.Dawn.EditorTools.DawnPhaseVerify.BatchVerifyStatic"; Log = "verify_${Tag}_phase_static.log" }
    "phase"       = @{ Method = "SpaceStationVR.Dawn.EditorTools.DawnPhaseVerify.BatchRun"; Log = "verify_${Tag}_phase.log" }
    "stage4-quick"= @{ Method = "SpaceStationVR.EVA.EditorTools.Stage4QuickVerify.BatchRun"; Log = "verify_${Tag}_stage4_quick.log" }
}

foreach ($step in ($Steps -split ',')) {
    if (-not $map.ContainsKey($step)) { Write-Output "SKIP unknown step $step"; continue }
    $entry = $map[$step]
    $log = Join-Path $logDir ($entry.Log -replace '\$\{Tag\}', $Tag)
    Write-Output "=== RUN $step -> $log"
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $proc = Start-Process -FilePath $unity -ArgumentList @("-batchmode","-projectPath",$project,"-executeMethod",$entry.Method,"-logFile",$log) -PassThru -Wait
    $code = $proc.ExitCode
    $sw.Stop()
    Write-Output "=== DONE $step exit=$code secs=$([math]::Round($sw.Elapsed.TotalSeconds,1))"
    $results += [pscustomobject]@{ Step = $step; Exit = $code; Seconds = [math]::Round($sw.Elapsed.TotalSeconds,1); Log = $log }
}

Write-Output "===== SUMMARY ====="
$results | ForEach-Object { "{0,-12} exit={1} secs={2}" -f $_.Step, $_.Exit, $_.Seconds }
$results | ConvertTo-Json | Set-Content (Join-Path $logDir "verify_${Tag}_summary.json") -Encoding UTF8
$fail = ($results | Where-Object { $_.Exit -ne 0 }).Count
Write-Output "FAILURES=$fail"
exit $fail
