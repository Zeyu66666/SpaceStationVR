param(
    [string]$Root = "D:\jianmo\大作业\SpaceStationVR",
    [switch]$SkipSynth
)
$ErrorActionPreference = "Stop"
$raw = Join-Path $Root "Tools\voice\raw"
$out = Join-Path $Root "Assets\_Project\Dawn\Resources\FlightControl"
New-Item -ItemType Directory -Force $raw | Out-Null
$lines = Get-Content (Join-Path $Root "Tools\voice\lines.json") -Raw -Encoding UTF8 | ConvertFrom-Json
if (-not $SkipSynth) {
    Add-Type -AssemblyName System.Speech
    $synth = New-Object System.Speech.Synthesis.SpeechSynthesizer
    foreach ($line in $lines) {
        $path = Join-Path $raw ($line.id + ".wav")
        $synth.SelectVoice($line.voice)
        $synth.Rate = [int]$line.rate
        $synth.SetOutputToWaveFile($path)
        $synth.Speak($line.text)
        $synth.SetOutputToNull()
        Write-Output ("synth {0}" -f $line.id)
    }
    $synth.Dispose()
}
& python (Join-Path $Root "Tools\voice\radio.py") $raw $out
if ($LASTEXITCODE -ne 0) { throw "radio filter failed" }
$manifest = New-Object System.Text.StringBuilder
[void]$manifest.AppendLine("# id|role|text")
foreach ($line in $lines) {
    $role = if ($line.role) { $line.role } else { "北京飞控" }
    [void]$manifest.AppendLine(("{0}|{1}|{2}" -f $line.id, $role, $line.text))
}
[System.IO.File]::WriteAllText((Join-Path $out "manifest.txt"), $manifest.ToString(), (New-Object System.Text.UTF8Encoding($false)))
Write-Output ("voice assets -> {0}" -f $out)
