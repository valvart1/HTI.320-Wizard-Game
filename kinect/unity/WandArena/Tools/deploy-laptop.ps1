# The laptop's half of Tools/deploy-laptop.sh (INTEGRATOR): unpacks a Windows player built on the Mac into
# <Root>\builds\<Target>, keeping the old folder as <Target>.bak. Copied to C:\kinect\tmp\deploy and run there by
# deploy-laptop.sh over ssh (powershell -File: multi-line scripts on ssh's stdin print nothing on this laptop).
# Usage: deploy-laptop.ps1 -Archive C:\kinect\tmp\deploy\player.tgz -Root C:\Users\...\wizard_game
#                          [-Target WandArena-next] [-Live] [-Start]
#   -Target WandArena (the launcher's folder) is refused unless -Live is given too.
#   -Start  afterwards: -next runs its start-next.cmd, -Live the launcher (Start Wizard Game.cmd), in the desktop
#           session through C:\kinect\tools\run-in-desktop.ps1 (the Kinect only works there).
param(
    [Parameter(Mandatory = $true)][string]$Archive,
    [Parameter(Mandatory = $true)][string]$Root,
    [string]$Target = 'WandArena-next',
    [switch]$Live,
    [switch]$Start
)
$ErrorActionPreference = 'Stop'
function Fail([string]$why) { "!! $why"; exit 1 }

$builds = Join-Path $Root 'builds'
if (-not (Test-Path $builds)) { Fail "no folder $builds" }
if (-not (Test-Path $Archive)) { Fail "no archive $Archive" }
if ($Target -ieq 'WandArena' -and -not $Live) { Fail "builds\WandArena is the launcher's game: deploy there only with --live" }
if ($Target -notmatch '^[A-Za-z0-9._-]+$') { Fail "bad target name $Target" }
$dest = Join-Path $builds $Target
$bak = "$dest.bak"
$staging = "$dest.new"

# A running player keeps its files open: never pull the folder from under it.
$running = @(Get-CimInstance Win32_Process -Filter "Name='WandArena.exe'" |
    Where-Object { $_.ExecutablePath -and $_.ExecutablePath.StartsWith($dest + '\', [StringComparison]::OrdinalIgnoreCase) })
if ($running.Count -gt 0) { Fail "$dest\WandArena.exe is running (pid $($running[0].ProcessId)): close the game first" }

# Unpack next to the target first, so a broken archive changes nothing.
if (Test-Path $staging) { Remove-Item -Recurse -Force $staging }
New-Item -ItemType Directory -Path $staging | Out-Null
& tar -xzf $Archive -C $staging
if ($LASTEXITCODE -ne 0) { Remove-Item -Recurse -Force $staging; Fail "tar could not unpack $Archive" }
foreach ($part in 'WandArena.exe', 'WandArena_Data', 'UnityPlayer.dll', 'MonoBleedingEdge') {
    if (-not (Test-Path (Join-Path $staging $part))) { Remove-Item -Recurse -Force $staging; Fail "the archive has no $part" }
}

# Swap: target -> .bak (the older .bak goes), staging -> target. If the second step fails, put the old one back.
if (Test-Path $dest) {
    if (Test-Path $bak) { Remove-Item -Recurse -Force $bak }
    try { Rename-Item -Path $dest -NewName (Split-Path $bak -Leaf) }
    catch { Remove-Item -Recurse -Force $staging; Fail "could not move $dest aside (a file in it is open?): $($_.Exception.Message)" }
}
try { Rename-Item -Path $staging -NewName (Split-Path $dest -Leaf) }
catch {
    if ((Test-Path $bak) -and -not (Test-Path $dest)) { Rename-Item -Path $bak -NewName (Split-Path $dest -Leaf) }
    Fail "could not put the new player in place: $($_.Exception.Message)"
}
Remove-Item -Force $Archive
$size = [math]::Round(((Get-ChildItem -Recurse -File $dest | Measure-Object -Sum Length).Sum) / 1MB, 1)
"deployed $dest ($size MB)$(if (Test-Path $bak) { "; the previous one is $bak" })"
Get-Content (Join-Path $dest 'DEPLOYED.txt') | ForEach-Object { "   $_" }

if ($Start) {
    $runner = 'C:\kinect\tools\run-in-desktop.ps1'
    if (-not (Test-Path $runner)) { Fail "no ${runner}: start it by hand" }
    $cmd = if ($Live) { Join-Path $Root 'Start Wizard Game.cmd' } else { Join-Path $dest 'start-next.cmd' }
    "starting $cmd in the desktop session"
    & powershell -NoProfile -ExecutionPolicy Bypass -File $runner -Exe $cmd -TimeoutSec 30
}
exit 0
