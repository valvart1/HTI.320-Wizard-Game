# Runs the Unity editor in batch mode on the WandArena project, inside the desktop session (the Unity license
# belongs to the logged-in user), and prints the interesting lines of its log.
# Usage: arena-unity.ps1 [-Method Class.Method] -Log C:\kinect\tmp\arena\x.log [-Graphics] [-TimeoutSec 3600]
param([string]$Method = '', [Parameter(Mandatory = $true)][string]$Log, [int]$TimeoutSec = 3600, [switch]$Graphics,
      [string]$Unity = 'C:\Program Files\Unity\Hub\Editor\6000.3.28f1\Editor\Unity.exe',
      [string]$Project = 'C:\Users\Magnus\Desktop\wizard_game\kinect\unity\WandArena')
$ErrorActionPreference = 'Stop'
if (Test-Path $Log) { Remove-Item $Log -Force }
$arguments = "-batchmode -quit -projectPath $Project -logFile $Log"
if (-not $Graphics) { $arguments += ' -nographics' }
if ($Method) { $arguments += " -executeMethod $Method" }

# One Unity editor at a time on this laptop (8 GB of RAM): take the same lock as Tools/quest-check.ps1 (an
# exclusively opened file, released by Windows when this script ends) and wait until no other editor runs.
$lockFolder = 'C:\kinect\unity-scratch'
New-Item -ItemType Directory -Force $lockFolder | Out-Null
$lock = $null
$waited = 0
while ($null -eq $lock) {
    try { $lock = [IO.File]::Open("$lockFolder\unity.lock", [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::Read) }
    catch {
        if ($waited % 30 -eq 0) { "  waiting for the Unity lock ($waited s): a quest-check or another build is running" }
        Start-Sleep -Seconds 3
        $waited += 3
    }
}
$holder = [Text.Encoding]::UTF8.GetBytes("arena-unity $Method (pid $PID, since $(Get-Date -Format 'HH:mm:ss'))")
$lock.SetLength(0)
$lock.Write($holder, 0, $holder.Length)
$lock.Flush()
$waited = 0
# (Unity Hub's helper is also called unity.exe: only the editor counts.)
while (@(Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" | Where-Object { $_.ExecutablePath -like '*\Editor\Unity.exe' }).Count -gt 0) {
    if ($waited % 30 -eq 0) { "  waiting for a running Unity editor to exit ($waited s)" }
    Start-Sleep -Seconds 5
    $waited += 5
}

"  unity $arguments"
try {
    $out = & powershell -NoProfile -ExecutionPolicy Bypass -File C:\kinect\tools\run-in-desktop.ps1 -Exe $Unity -Arguments $arguments -TimeoutSec $TimeoutSec
} finally {
    $lock.Close()
}
$code = 1
foreach ($line in $out) {
    if ($line -match '^exit code: (-?\d+)') { $code = [int]$Matches[1] }
    elseif ($line -match 'TIMEOUT') { "  $line" }
}
if (Test-Path $Log) {
    Select-String -Path $Log -Pattern 'error CS\d+', 'Scripts have compiler errors', 'Exception', '^\[Arena',
        'executeMethod', 'another Unity instance', 'Aborting batchmode', 'Build completed with a result',
        'Error building Player', 'Shader error', 'Shader warning', 'error:' |
        ForEach-Object { '  ' + $_.Line.Trim() } | Select-Object -Unique -First 120
} else { "  no log file was written: $Log" }
"  unity exit code: $code (log: $Log)"
exit $code
