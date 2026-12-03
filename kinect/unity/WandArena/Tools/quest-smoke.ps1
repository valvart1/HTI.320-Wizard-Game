# The laptop half of Tools/quest-smoke.sh: runs the player that a builder built in its private copy
# (C:\kinect\unity-scratch\<builder>\WandArena\Build\WandArena.exe, made by quest-check.sh --method QuestBuild.Scene)
# for a few seconds in a small window inside the desktop session and prints what Player.log says.
# It never stops anything: if a WandArena.exe is already running (the real game, or another builder's smoke
# run) it waits up to -WaitSec seconds for it to end and then gives up.
# Usage: quest-smoke.ps1 -Builder gameplay [-Seconds 20] [-PlayerArgs '-quest-autopilot'] [-WaitSec 120]
param(
    [Parameter(Mandatory = $true)][string]$Builder,
    [int]$Seconds = 20,
    [string]$PlayerArgs = '',
    [int]$WaitSec = 120,
    [string]$ScratchRoot = 'C:\kinect\unity-scratch'
)
$ErrorActionPreference = 'Continue'
$exe = Join-Path $ScratchRoot "$Builder\WandArena\Build\WandArena.exe"
if (-not (Test-Path $exe)) { "!! no player at ${exe}. Build it first with  Tools/quest-check.sh $Builder --method QuestBuild.Scene"; exit 1 }
$waited = 0
while (Get-Process WandArena -ErrorAction SilentlyContinue) {
    if ($waited -ge $WaitSec) { "!! a WandArena.exe is running (the game, or someone's smoke run). Not starting a second one."; exit 1 }
    if ($waited % 20 -eq 0) { "   waiting for the running WandArena.exe to end ($waited s)" }
    Start-Sleep -Seconds 5
    $waited += 5
}
$log = "$env:USERPROFILE\AppData\LocalLow\KinectWand\Wand Arena\Player.log"
# A small window, no sound, fps log on, and it quits by itself.
# -quest-loopback: this private copy of the player is an exe Windows Firewall has never seen; listening on
# 127.0.0.1 only keeps its "allow access?" prompt away (nobody is at the laptop to answer it).
$arguments = "-screen-fullscreen 0 -screen-width 640 -screen-height 360 -arena-mute -arena-fps-log -quest-loopback -arena-quit-after $Seconds $PlayerArgs"
"== running $exe $arguments"
$out = & powershell -NoProfile -ExecutionPolicy Bypass -File C:\kinect\tools\run-in-desktop.ps1 -Exe $exe -Arguments $arguments -TimeoutSec ($Seconds + 60)
$out | Where-Object { "$_" -match '^exit code|TIMEOUT' } | ForEach-Object { "   $_" }
if (-not (Test-Path $log)) { "!! no Player.log at $log"; exit 1 }
$lines = @(Select-String -Path $log -Pattern '^\[WandArena\]', '^\[Quest', '^\[WandInput\]', '^\[ArduinoLink\]', 'Exception', 'NullReference', 'Shader', 'ERROR', 'Could not' |
           ForEach-Object { $_.Line.Trim() } | Select-Object -First 200)
$lines | ForEach-Object { "   $_" }
$problems = @($lines | Where-Object { $_ -match 'Exception|NullReference|Shader error' })
# Did the run leave a system prompt on the screen? (desktop-check.ps1 lies next to this script; no spaces in its path.)
$desktop = & powershell -NoProfile -ExecutionPolicy Bypass -File C:\kinect\tools\run-in-desktop.ps1 -Exe 'C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe' -Arguments "-NoProfile -ExecutionPolicy Bypass -File $PSScriptRoot\desktop-check.ps1" -TimeoutSec 60
$desktop | Where-Object { "$_" -match 'DESKTOP|Windows Security' } | ForEach-Object { "   $_" }
$problems += @($desktop | Where-Object { "$_" -match '^!! DESKTOP' })
$ready = @($lines | Where-Object { $_ -match '^\[WandArena\] Ready' }).Count -gt 0
"== RESULT: {0} | ready: {1} | {2} problem line(s) | log: {3}" -f $(if ($ready -and $problems.Count -eq 0) { 'OK' } else { 'FAILED' }), $ready, $problems.Count, $log
exit $(if ($ready -and $problems.Count -eq 0) { 0 } else { 1 })
