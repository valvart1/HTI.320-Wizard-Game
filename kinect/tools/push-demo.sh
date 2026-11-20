#!/bin/bash
# Copies the Unity demo to the Kinect laptop's Unity project
# C:\Users\Magnus\Desktop\wizard_game\kinect\unity\WandDemo:
#   kinect/unity/KinectWand                  -> Assets/KinectWand      (the receiver scripts, always the latest)
#   kinect/unity/WandDemo/Assets/Demo        -> Assets/Demo
#   kinect/unity/WandDemo/ProjectSettings    -> ProjectSettings        (if the mirror has them)
#   kinect/unity/WandDemo/Packages/manifest.json -> Packages/manifest.json
# and the test tools kinect/tools/send-test-messages.ps1 + test-demo.ps1 -> C:\kinect\tools\ (see the demo README).
# Files deleted on the Mac are deleted on the laptop too; .meta files that Unity generated there for
# assets that still exist are kept (tools/pull-demo.sh brings them back to the Mac).
#
# Usage: kinect/tools/push-demo.sh [--setup] [--build]
#   --setup   afterwards run DemoSetup.CreateScene in Unity batch mode (scene, player and graphics settings)
#   --build   afterwards run DemoBuild.BuildWindows in Unity batch mode, which writes
#             C:\Users\Magnus\Desktop\wizard_game\builds\WandDemo\WandDemo.exe
# Unity runs inside the laptop's desktop session (C:\kinect\tools\run-in-desktop.ps1), because the Unity
# license belongs to the logged-in user. The Unity editor must not have the project open meanwhile.
# Exit code: non-zero if copying, compiling or building failed. Unity logs: C:\kinect\tmp\wd-*.log
set -euo pipefail

setup=0
build=0
for arg in "$@"; do
    case "$arg" in
        --setup) setup=1 ;;
        --build) build=1 ;;
        -h|--help) sed -n '2,18p' "$0"; exit 0 ;;
        *) echo "unknown argument: $arg" >&2; exit 2 ;;
    esac
done

kinect_dir="$(cd "$(dirname "$0")/.." && pwd)"
mirror="$kinect_dir/unity/WandDemo"
wand="$kinect_dir/unity/KinectWand"
host="kinect-laptop"
project="C:/Users/Magnus/Desktop/wizard_game/kinect/unity/WandDemo"
stage="C:/kinect/tmp/wd-stage"
ssh_opts=(-o BatchMode=yes)

[ -d "$wand/Scripts" ] || { echo "missing $wand/Scripts" >&2; exit 1; }
[ -d "$mirror/Assets/Demo" ] || { echo "missing $mirror/Assets/Demo" >&2; exit 1; }

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

# --- helper: mirror a folder (copy changed files, delete stale ones, keep .meta of existing assets)
cat > "$tmp/wd-sync.ps1" <<'PS1'
param([Parameter(Mandatory = $true)][string]$Src, [Parameter(Mandatory = $true)][string]$Dst, [switch]$NoPurge)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $Dst | Out-Null
$srcRoot = (Resolve-Path -LiteralPath $Src).Path.TrimEnd('\')
$dstRoot = (Resolve-Path -LiteralPath $Dst).Path.TrimEnd('\')
robocopy $srcRoot $dstRoot /E /XF .DS_Store /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
if ($LASTEXITCODE -ge 8) { throw "robocopy $srcRoot -> $dstRoot failed with exit code $LASTEXITCODE" }
$removed = 0
if (-not $NoPurge) {
    Get-ChildItem -LiteralPath $dstRoot -Recurse -Force | Sort-Object { $_.FullName.Length } -Descending | ForEach-Object {
        if (-not (Test-Path -LiteralPath $_.FullName)) { return }
        $rel = $_.FullName.Substring($dstRoot.Length)
        if (Test-Path -LiteralPath ($srcRoot + $rel)) { return }
        if ($_.Name.EndsWith('.meta') -and (Test-Path -LiteralPath ($srcRoot + $rel.Substring(0, $rel.Length - 5)))) { return }
        Remove-Item -LiteralPath $_.FullName -Recurse -Force
        $script:removed++
    }
}
"  synced $srcRoot -> $dstRoot (removed $removed stale item(s))"
exit 0
PS1

# --- helper: run Unity in batch mode in the desktop session and summarize its log
cat > "$tmp/wd-unity.ps1" <<'PS1'
param([string]$Method = '', [Parameter(Mandatory = $true)][string]$Log, [int]$TimeoutSec = 1200,
      [string]$Unity = 'C:\Program Files\Unity\Hub\Editor\6000.3.28f1\Editor\Unity.exe',
      [string]$Project = 'C:\Users\Magnus\Desktop\wizard_game\kinect\unity\WandDemo')
$ErrorActionPreference = 'Stop'
$lock = Join-Path $Project 'Temp\UnityLockfile'
if ((Test-Path $lock) -and (Get-Process -Name Unity -ErrorAction SilentlyContinue)) {
    "WARNING: a Unity editor is running and $lock exists; if it has this project open, batch mode will fail."
}
if (Test-Path $Log) { Remove-Item $Log -Force }
$arguments = "-batchmode -quit -nographics -projectPath $Project -logFile $Log"
if ($Method) { $arguments += " -executeMethod $Method" }
"  unity $arguments"
$out = & powershell -NoProfile -ExecutionPolicy Bypass -File C:\kinect\tools\run-in-desktop.ps1 -Exe $Unity -Arguments $arguments -TimeoutSec $TimeoutSec
$code = 1
foreach ($line in $out) {
    if ($line -match '^exit code: (-?\d+)') { $code = [int]$Matches[1] }
    elseif ($line -match 'TIMEOUT') { "  $line" }
}
if (Test-Path $Log) {
    Select-String -Path $Log -Pattern 'error CS\d+', 'warning CS\d+', 'Scripts have compiler errors', 'Exception',
        '\[DemoSetup\]', '\[DemoBuild\]', 'executeMethod', 'another Unity instance', 'Aborting batchmode',
        'Build completed with a result', 'Error building Player', 'Shader error' |
        ForEach-Object { '  ' + $_.Line.Trim() } | Select-Object -Unique -First 80
} else { "  no log file was written: $Log" }
"  unity exit code: $code (log: $Log)"
exit $code
PS1

ssh "${ssh_opts[@]}" "$host" "if (-not (Test-Path '$project')) { exit 1 }" || { echo "missing $project on $host" >&2; exit 1; }

echo "== staging files on $host"
ssh "${ssh_opts[@]}" "$host" "if (Test-Path '$stage') { Remove-Item -Recurse -Force '$stage' }; New-Item -ItemType Directory -Force '$stage' | Out-Null" >/dev/null
scp -q -p "${ssh_opts[@]}" "$tmp/wd-sync.ps1" "$tmp/wd-unity.ps1" "$host:C:/kinect/tmp/"
scp -q -p "${ssh_opts[@]}" "$kinect_dir/tools/send-test-messages.ps1" "$kinect_dir/tools/test-demo.ps1" "$host:C:/kinect/tools/"
scp -q -p -r "${ssh_opts[@]}" "$wand" "$host:$stage/KinectWand"
scp -q -p -r "${ssh_opts[@]}" "$mirror/Assets/Demo" "$host:$stage/Demo"
if [ -d "$mirror/ProjectSettings" ] && [ -n "$(ls -A "$mirror/ProjectSettings")" ]; then
    scp -q -p -r "${ssh_opts[@]}" "$mirror/ProjectSettings" "$host:$stage/ProjectSettings"
fi
if [ -f "$mirror/Packages/manifest.json" ]; then
    scp -q -p "${ssh_opts[@]}" "$mirror/Packages/manifest.json" "$host:$stage/manifest.json"
fi

echo "== syncing into $project"
sync_dir() { ssh "${ssh_opts[@]}" "$host" "powershell -NoProfile -ExecutionPolicy Bypass -File C:\\kinect\\tmp\\wd-sync.ps1 $*" | tr -d '\r'; }
sync_dir "-Src $stage/KinectWand -Dst $project/Assets/KinectWand"
sync_dir "-Src $stage/Demo -Dst $project/Assets/Demo"
ssh "${ssh_opts[@]}" "$host" "if (Test-Path '$stage/ProjectSettings') { powershell -NoProfile -ExecutionPolicy Bypass -File C:\\kinect\\tmp\\wd-sync.ps1 -Src $stage/ProjectSettings -Dst $project/ProjectSettings -NoPurge }; if (Test-Path '$stage/manifest.json') { Copy-Item -Force '$stage/manifest.json' '$project/Packages/manifest.json'; '  copied Packages/manifest.json' }" | tr -d '\r'

run_unity() {
    local method="$1" log="$2"
    echo "== Unity: $method"
    set +e
    ssh "${ssh_opts[@]}" "$host" "powershell -NoProfile -ExecutionPolicy Bypass -File C:\\kinect\\tmp\\wd-unity.ps1 -Method $method -Log $log" | tr -d '\r'
    local code="${PIPESTATUS[0]}"
    set -e
    if [ "$code" != "0" ]; then
        echo "!! $method failed (exit code $code). Full log: $log on $host" >&2
        exit "$code"
    fi
}
[ "$setup" = 1 ] && run_unity DemoSetup.CreateScene 'C:\kinect\tmp\wd-setup.log'
[ "$build" = 1 ] && run_unity DemoBuild.BuildWindows 'C:\kinect\tmp\wd-build.log'
echo "== done"
