# capture-quest.ps1 - one automated run of the Wizard Quest in the built player on the Kinect laptop.
# Starts WandArena.exe in the desktop session (full screen 1280x720, like the launcher) with the quest's
# autopilot (QuestAutopilot: a stand-in WandBridge inside the game on UDP 5066, so a running WandBridge is not
# heard and does not need to be stopped), lets the game save a screenshot of every beat
# (-quest-autopilot-shots), waits until it quits by itself ("[Quest] AUTOPILOT DONE") and copies Player.log.
# Run it over SSH (it starts the player through C:\kinect\tools\run-in-desktop.ps1 itself), or use the Mac
# wrapper Tools/capture-quest.sh.
# Options:
#   -Tag <name>          output folder name under -OutDir (replaced on every run)
#   -PlayerArgs "..."    the quest switches, default "-quest-autopilot"; e.g.
#                        "-quest-autopilot -quest-autopilot-mistakes" or "-quest-autopilot -arena-volume 0"
#   -NoShots             no screenshots (each one costs a frame: use this for fps measurements)
#   -Windowed            a 1280x720 window instead of full screen
#   -Exe <path>          another player, e.g. a private copy's C:\kinect\unity-scratch\integrator\WandArena\Build\WandArena.exe
# Output: <OutDir>\<Tag>\NN-<beat>.png, <OutDir>\<Tag>\Player.log; prints the [Quest] / [WandArena] lines.
# Exit code 0 = AUTOPILOT DONE and no exception, 1 = otherwise. It never stops a running WandArena.exe: it
# waits up to -WaitSec for it to end and then gives up.
param(
    [string]$Tag = 'quest',
    [string]$PlayerArgs = '-quest-autopilot',
    [switch]$NoShots,
    [switch]$Windowed,
    [int]$TimeoutSec = 300,
    [int]$WaitSec = 120,
    [string]$OutDir = 'C:\kinect\tmp\quest\capture',
    [string]$Exe = 'C:\Users\Magnus\Desktop\wizard_game\builds\WandArena\WandArena.exe'
)
$ErrorActionPreference = 'Continue'
if (-not (Test-Path $Exe)) { "!! no player at $Exe"; exit 1 }

$waited = 0
while (Get-Process WandArena -ErrorAction SilentlyContinue) {
    if ($waited -ge $WaitSec) { "!! a WandArena.exe is running (the game?). Not starting a second one."; exit 1 }
    Start-Sleep -Seconds 5
    $waited += 5
}

# Windows must run the player on the NVIDIA GPU (Optimus would pick the Intel one); the setting is per exe path.
$gpuKey = 'HKCU:\Software\Microsoft\DirectX\UserGpuPreferences'
if (-not (Test-Path $gpuKey)) { New-Item -Path $gpuKey -Force | Out-Null }
Set-ItemProperty -Path $gpuKey -Name $Exe -Value 'GpuPreference=2;'

$dir = Join-Path $OutDir $Tag
if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }
New-Item -ItemType Directory -Force $dir | Out-Null

$screen = if ($Windowed) { '-screen-fullscreen 0' } else { '-screen-fullscreen 1' }
$arguments = "$screen -screen-width 1280 -screen-height 720 -arena-fps-log $PlayerArgs"
if (-not $NoShots) { $arguments += " -quest-autopilot-shots `"$dir`"" }
"== running $Exe $arguments"
$out = & powershell -NoProfile -ExecutionPolicy Bypass -File C:\kinect\tools\run-in-desktop.ps1 -Exe $Exe -Arguments $arguments -TimeoutSec $TimeoutSec
$out | Where-Object { "$_" -match '^exit code|TIMEOUT' } | ForEach-Object { "   $_" }

$log = Join-Path $env:USERPROFILE 'AppData\LocalLow\KinectWand\Wand Arena\Player.log'
if (-not (Test-Path $log)) { "!! no Player.log at $log"; exit 1 }
Copy-Item $log (Join-Path $dir 'Player.log') -Force
$lines = @(Select-String -Path $log -Pattern '^\[WandArena\]', '^\[Quest', '^\[ArduinoLink\]', 'Exception', 'NullReference', 'Shader error' |
           ForEach-Object { $_.Line.Trim() } | Where-Object { $_ -notmatch '^\[Quest\] shot ' })
$lines | ForEach-Object { "   $_" }
$shots = @(Get-ChildItem $dir -Filter *.png -ErrorAction SilentlyContinue)
$problems = @($lines | Where-Object { $_ -match 'Exception|NullReference|Shader error' })
# Did the run leave a system prompt on the screen? In-game screenshots cannot show one (see desktop-check.ps1).
$desktop = & powershell -NoProfile -ExecutionPolicy Bypass -File C:\kinect\tools\run-in-desktop.ps1 -Exe 'C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe' -Arguments "-NoProfile -ExecutionPolicy Bypass -File $PSScriptRoot\desktop-check.ps1" -TimeoutSec 60
$desktop | Where-Object { "$_" -match 'DESKTOP|Windows Security' } | ForEach-Object { "   $_" }
$problems += @($desktop | Where-Object { "$_" -match '^!! DESKTOP' })
$done = @($lines | Where-Object { $_ -match '^\[Quest\] AUTOPILOT DONE' }).Count -gt 0
"== RESULT: {0} | autopilot done: {1} | {2} problem line(s) | {3} screenshot(s) in {4}" -f `
    $(if ($done -and $problems.Count -eq 0) { 'OK' } else { 'FAILED' }), $done, $problems.Count, $shots.Count, $dir
exit $(if ($done -and $problems.Count -eq 0) { 0 } else { 1 })
