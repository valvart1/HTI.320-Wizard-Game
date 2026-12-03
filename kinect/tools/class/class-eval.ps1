# Runs the class recorder's offline eval over one day's guided takes on the Kinect laptop, once without and once
# with the infrared tip (--ir-tip), for kinect/tools/class-eval.sh (which parses and compares the output).
# eval needs no Kinect, so this runs fine over ssh. It runs at below-normal priority so that a take being
# recorded at the same time keeps the CPU it needs, and from a copy named KinectEval.exe (next to the recorder, so
# templates\ and models\ are found), so that the class console, which stops leftover "KinectRecorder" processes
# before each person, cannot cut it short. A take still being recorded is skipped (the previous one is used).
# Per person (p01, p02, ...): the latest file of each guided take (raise, thrust-chest, thrust-hip, circle,
# zigzag, swipe_up, idle; a redo "thrust-hip-2.rec" replaces "thrust-hip.rec"), with --left-handed when the
# files say "# hand=left". With -Person all, also the session's empty-*.rec takes (as person "session").
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File class-eval.ps1 -Session C:\kinect\class\recordings\class-YYYYMMDD
#            [-Person pNN|all] [-Exe C:\kinect\class\recorder\KinectRecorder.exe] [-NoSwipeFromRest]
# --swipe-from-rest is on by default, as in the game's launcher.
# Output, per person and mode (plain = without the tip, tip = with --ir-tip):
#   CLASSEVAL begin person=p01 hand=right mode=plain exit=3 files=raise.rec,thrust-chest.rec,...
#   ...the eval's own output (stderr lines prefixed "stderr: ")...
#   CLASSEVAL end
# plus "CLASSEVAL progress ..." lines while it works and "CLASSEVAL error ..." for problems. Exit code 0, or 1
# if nothing could be evaluated.
param(
    [Parameter(Mandatory = $true)][string]$Session,
    [string]$Person = 'all',
    [string]$Exe = 'C:\kinect\class\recorder\KinectRecorder.exe',
    [switch]$NoSwipeFromRest
)
$ErrorActionPreference = 'Stop'
$takes = @('raise', 'thrust-chest', 'thrust-hip', 'circle', 'zigzag', 'swipe_up', 'idle')

if (-not (Test-Path -LiteralPath $Exe)) { Write-Output "CLASSEVAL error the recorder is not installed: $Exe"; exit 1 }

# Run eval from KinectEval.exe, a copy in the same folder (the console stops processes named KinectRecorder).
$evalExe = Join-Path (Split-Path -Parent $Exe) 'KinectEval.exe'
if ([System.IO.Path]::GetFileName($Exe) -ne 'KinectEval.exe') {
    try {
        Copy-Item -LiteralPath $Exe -Destination $evalExe -Force -ErrorAction Stop
        if (Test-Path -LiteralPath ($Exe + '.config')) { Copy-Item -LiteralPath ($Exe + '.config') -Destination ($evalExe + '.config') -Force -ErrorAction Stop }
        $Exe = $evalExe
    }
    catch {
        # Another eval may be running from the copy right now: use it if it is the same build.
        $same = $false
        try { $same = (Test-Path -LiteralPath $evalExe) -and ((Get-FileHash -LiteralPath $evalExe).Hash -eq (Get-FileHash -LiteralPath $Exe).Hash) } catch { }
        if ($same) { $Exe = $evalExe }
        else { Write-Output "CLASSEVAL progress note: could not make $evalExe ($($_.Exception.Message)), using $Exe" }
    }
}
if (-not (Test-Path -LiteralPath $Session -PathType Container)) {
    Write-Output "CLASSEVAL error no session folder $Session"
    $parent = Split-Path -Parent $Session
    if (Test-Path -LiteralPath $parent) {
        $days = @(Get-ChildItem -LiteralPath $parent -Directory -Filter 'class-*' | ForEach-Object { $_.Name })
        Write-Output "CLASSEVAL error sessions there: $(if ($days.Count) { $days -join ', ' } else { 'none' })"
    }
    exit 1
}
Write-Output "CLASSEVAL session $Session"

# True while the recorder still writes the file (a take in progress): Windows refuses to share it for reading then.
function Test-BeingWritten([string]$file) {
    try {
        $s = [System.IO.File]::Open($file, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::Read)
        $s.Dispose()
        return $false
    }
    catch {
        return $true
    }
}

# The latest file of a take in a folder: take.rec, take-2.rec, take-3.rec ... -> the highest number, leaving out
# a file that is still being recorded (a redo in progress: the finished earlier take is used).
function Get-LatestTake([string]$folder, [string]$take) {
    $best = $null
    $bestN = 0
    foreach ($f in Get-ChildItem -LiteralPath $folder -Filter '*.rec' -File) {
        $base = [System.IO.Path]::GetFileNameWithoutExtension($f.Name)
        $n = 0
        if ($base -eq $take) { $n = 1 }
        elseif ($base -match ('^' + [regex]::Escape($take) + '-(\d+)$')) { $n = [int]$Matches[1] }
        if ($n -le $bestN) { continue }
        if (Test-BeingWritten $f.FullName) {
            $script:InProgress += (Split-Path -Leaf $folder) + '/' + $f.Name   # (printed by the caller: output here would be returned)
            continue
        }
        $best = $f.FullName; $bestN = $n
    }
    return $best
}

# "left" if the first lines of the file say "# hand=left", else "right".
function Get-Hand([string]$file) {
    foreach ($line in (Get-Content -LiteralPath $file -TotalCount 40)) {
        if ($line -match '^# hand=\s*left\s*$') { return 'left' }
    }
    return 'right'
}

# 'none' when the files say "# wand=none" (hand only, no wand): then there is no tip to evaluate.
function Get-Wand([string]$file) {
    foreach ($line in (Get-Content -LiteralPath $file -TotalCount 40)) {
        if ($line -match '^# wand=\s*none\s*$') { return 'none' }
    }
    return 'tip'
}

# Runs "KinectRecorder.exe eval ..." at below-normal priority and prints its output between begin/end lines.
function Invoke-Eval([string]$who, [string]$hand, [string]$mode, [string[]]$files) {
    $argList = New-Object System.Collections.Generic.List[string]
    $argList.Add('eval')
    foreach ($f in $files) { $argList.Add('"' + $f + '"') }
    if (-not $NoSwipeFromRest) { $argList.Add('--swipe-from-rest') }
    if ($mode -eq 'tip') { $argList.Add('--ir-tip') }
    if ($hand -eq 'left') { $argList.Add('--left-handed') }
    $id = [guid]::NewGuid().ToString('N').Substring(0, 8)
    $out = Join-Path $env:TEMP "class-eval-$id.out"
    $err = Join-Path $env:TEMP "class-eval-$id.err"
    Write-Output "CLASSEVAL progress $who $(if ($mode -eq 'tip') { 'with the tip' } else { 'without the tip' }) ($($files.Count) files)"
    $code = $null
    try {
        $p = Start-Process -FilePath $Exe -ArgumentList $argList.ToArray() -NoNewWindow -PassThru `
            -RedirectStandardOutput $out -RedirectStandardError $err -WorkingDirectory (Split-Path -Parent $Exe)
        $null = $p.Handle   # keeps the handle, so that ExitCode is still there after the process ended
        try { $p.PriorityClass = [System.Diagnostics.ProcessPriorityClass]::BelowNormal } catch { }
        $p.WaitForExit()
        $code = $p.ExitCode
    }
    catch {
        Write-Output "CLASSEVAL error $who ${mode}: $($_.Exception.Message)"
    }
    $names = ($files | ForEach-Object { Split-Path -Leaf $_ }) -join ','
    Write-Output "CLASSEVAL begin person=$who hand=$hand mode=$mode exit=$code files=$names"
    if (Test-Path -LiteralPath $out) { Get-Content -LiteralPath $out; Remove-Item -LiteralPath $out -Force -ErrorAction SilentlyContinue }
    if (Test-Path -LiteralPath $err) {
        Get-Content -LiteralPath $err | Where-Object { $_.Trim() } | ForEach-Object { "stderr: $_" }
        Remove-Item -LiteralPath $err -Force -ErrorAction SilentlyContinue
    }
    Write-Output 'CLASSEVAL end'
}

$folders = @()
if ($Person -eq 'all') {
    $folders = @(Get-ChildItem -LiteralPath $Session -Directory | Where-Object { $_.Name -match '^p\d+$' } | Sort-Object Name)
}
else {
    $one = Join-Path $Session $Person
    if (-not (Test-Path -LiteralPath $one -PathType Container)) {
        $known = @(Get-ChildItem -LiteralPath $Session -Directory | Where-Object { $_.Name -match '^p\d+$' } | ForEach-Object { $_.Name })
        Write-Output "CLASSEVAL error no folder $Person in $Session (people: $(if ($known.Count) { $known -join ', ' } else { 'none yet' }))"
        exit 1
    }
    $folders = @(Get-Item -LiteralPath $one)
}

$ran = 0
$script:InProgress = @()
foreach ($folder in $folders) {
    $files = @()
    foreach ($take in $takes) {
        $latest = Get-LatestTake $folder.FullName $take
        if ($latest) { $files += $latest }
    }
    foreach ($name in $script:InProgress) { Write-Output "CLASSEVAL progress $name is still being recorded, left out" }
    $script:InProgress = @()
    if ($files.Count -eq 0) { Write-Output "CLASSEVAL progress $($folder.Name): no guided takes yet"; continue }
    $hand = Get-Hand $files[0]
    $modes = @('plain', 'tip')
    if ((Get-Wand $files[0]) -eq 'none') {
        $modes = @('plain')
        Write-Output "CLASSEVAL progress $($folder.Name): no wand (hand only), so only without the tip"
    }
    foreach ($mode in $modes) { Invoke-Eval $folder.Name $hand $mode $files }
    $ran++
}

if ($Person -eq 'all') {
    $empty = @(Get-ChildItem -LiteralPath $Session -Filter 'empty-*.rec' -File | Sort-Object Name | ForEach-Object { $_.FullName } |
               Where-Object { -not (Test-BeingWritten $_) })
    if ($empty.Count -gt 0) {
        foreach ($mode in 'plain', 'tip') { Invoke-Eval 'session' 'right' $mode $empty }
        $ran++
    }
}

if ($ran -eq 0) { Write-Output 'CLASSEVAL error nothing to evaluate yet'; exit 1 }
exit 0
