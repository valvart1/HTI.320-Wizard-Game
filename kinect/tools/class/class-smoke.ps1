# Smoke test of the class recorder on the Kinect laptop (run by kinect/tools/class-deploy.sh over ssh):
# records a few seconds with the infrared tip recorded (--ir-record) in the logged-in desktop session (the
# Kinect is not visible to programs started over ssh), reports what came out and deletes the file again.
# Before that it says who is logged in, whether Windows sees the Kinect, and whether Windows' audio
# enhancements are off on the Kinect microphone (when they are on, the Kinect stalls every 10-15 s; the class
# console records with --skip-mic-check, so this is the only place that checks it). If they are on, it switches
# them off with C:\kinect\tools\kinect-mic-enhancements.ps1 and waits 40 s for the Kinect (unless -NoMicFix).
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File class-smoke.ps1 [-Seconds 5] [-NoMicFix]
#            [-Exe C:\kinect\class\recorder\KinectRecorder.exe] [-RunInDesktop C:\kinect\tools\run-in-desktop.ps1]
# Ends with machine-readable lines SMOKE_EXIT=, SMOKE_FRAMES=, SMOKE_PLAYER_FRAMES=, SMOKE_IR_RECORDS=,
# SMOKE_TAPE=<seen>/<looked>, SMOKE_SUMMARY=<the recorder's [summary] line> and last
# SMOKE_RESULT=OK|FAIL <what it means>. Exit code 0 for OK, 1 for FAIL.
param(
    [string]$Exe = 'C:\kinect\class\recorder\KinectRecorder.exe',
    [int]$Seconds = 5,
    [string]$RunInDesktop = 'C:\kinect\tools\run-in-desktop.ps1',
    [string]$MicScript = 'C:\kinect\tools\kinect-mic-enhancements.ps1',
    [string]$OutDir = '',
    [switch]$NoMicFix
)
$ErrorActionPreference = 'Stop'
if ($OutDir -eq '') { $OutDir = $PSScriptRoot }
if (-not (Test-Path -LiteralPath $RunInDesktop)) {
    $staged = Join-Path $PSScriptRoot 'run-in-desktop.ps1'
    if (Test-Path -LiteralPath $staged) { Write-Output "  note: $RunInDesktop is missing, using $staged"; $RunInDesktop = $staged }
}
$notes = New-Object System.Collections.Generic.List[string]

function Finish([string]$verdict, [string]$meaning) {
    Write-Output "SMOKE_RESULT=$verdict $meaning"
    if ($verdict -eq 'OK') { exit 0 } else { exit 1 }
}

# Runs a script or program in this process's error mode 'Continue' and returns its output as strings.
function Invoke-Quiet([scriptblock]$block) {
    $old = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { return @(& $block 2>&1 | ForEach-Object { "$_" }) }
    finally { $ErrorActionPreference = $old }
}

if (-not (Test-Path -LiteralPath $Exe)) { Finish 'FAIL' "the recorder is not installed ($Exe missing)" }
if (-not (Test-Path -LiteralPath $RunInDesktop)) { Finish 'FAIL' "run-in-desktop.ps1 is missing ($RunInDesktop)" }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

# --- 1. who is at the screen, and does Windows see the Kinect?
$consoleUser = ''
try { $consoleUser = [string](Get-CimInstance Win32_ComputerSystem).UserName } catch { }
if ($consoleUser) { Write-Output "  logged in at the screen: $consoleUser" }
else { Write-Output '  logged in at the screen: NOBODY (the recorder and the Wand Training icon need someone logged in)' }

$kinectDevices = @()
try {
    $kinectDevices = @(Get-PnpDevice -PresentOnly -ErrorAction SilentlyContinue |
        Where-Object { $_.FriendlyName -match 'Kinect|Xbox NUI' } | ForEach-Object { $_.FriendlyName } | Sort-Object -Unique)
} catch { }
if ($kinectDevices.Count -gt 0) { Write-Output "  Kinect devices: $($kinectDevices -join '; ')" }
else { Write-Output '  Kinect devices: NONE found (USB 3 cable plugged in? power adapter plugged in, its light on?)' }
$service = [bool](Get-Process -Name 'KinectService' -ErrorAction SilentlyContinue)
Write-Output "  KinectService running: $(if ($service) { 'yes' } else { 'no' })"

# --- 2. Windows audio enhancements on the Kinect microphone
# The script prints "before: hr=0x00000000 vt=19 value=1": vt=19 value=1 means enhancements off (good),
# vt=0 (not set: Windows' default) or value=0 means on.
function Read-MicState([string[]]$lines, [string]$prefix) {
    foreach ($line in $lines) {
        if ($line -match "^$prefix\s*hr=0x([0-9A-Fa-f]+) vt=(\d+) value=(\d+)") {
            if ($Matches[1] -ne '00000000') { return 'unknown' }
            if ($Matches[2] -eq '19' -and $Matches[3] -eq '1') { return 'off' }
            return 'on'
        }
    }
    return 'unknown'
}
if (Test-Path -LiteralPath $MicScript) {
  try {
    $mic = Invoke-Quiet { & powershell -NoProfile -ExecutionPolicy Bypass -File $MicScript -ReadOnly }
    $state = Read-MicState $mic 'before:'
    if ($state -eq 'off') { Write-Output '  microphone enhancements: off (good)' }
    elseif ($state -eq 'unknown') {
        Write-Output '  microphone enhancements: could not be read:'
        $mic | Select-Object -First 5 | ForEach-Object { Write-Output "    $_" }
    }
    elseif ($NoMicFix) {
        Write-Output '  microphone enhancements: ON - the Kinect will stall every 10-15 s (not fixed: -NoMicFix)'
        $notes.Add('microphone enhancements are ON (Kinect stalls every 10-15 s)')
    }
    else {
        Write-Output '  microphone enhancements: ON - switching them off (the Kinect stalls every 10-15 s with them)'
        $fix = Invoke-Quiet { & powershell -NoProfile -ExecutionPolicy Bypass -File $MicScript }
        $fix | ForEach-Object { Write-Output "    $_" }
        if ((Read-MicState $fix 'after:') -eq 'off') {
            Write-Output '  switched off; waiting 40 s for the Kinect to come back'
            Start-Sleep -Seconds 40
        }
        else {
            Write-Output '  could not switch them off (run C:\kinect\tools\kinect-mic-enhancements.ps1 in an admin PowerShell)'
            $notes.Add('microphone enhancements are ON and could not be switched off')
        }
    }
  }
  catch {
    Write-Output "  microphone enhancements: the check failed: $($_.Exception.Message)"
  }
}
else {
    Write-Output "  microphone enhancements: not checked ($MicScript missing)"
}

# --- 3. the smoke recording, in the desktop session
# Runs the recorder once; returns a summary object. The file is deleted afterwards.
function Invoke-Smoke([string[]]$extra) {
    $file = Join-Path $OutDir ('smoke-' + (Get-Date -Format 'HHmmss') + '.rec')
    if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -Force }
    $arguments = ("record `"$file`" --seconds $Seconds --skip-mic-check --meta `"take=smoke`" " + ($extra -join ' ')).Trim()
    Write-Output "  running in the desktop session: KinectRecorder.exe $arguments"
    $lines = Invoke-Quiet { & $RunInDesktop -Exe $Exe -Arguments $arguments -TimeoutSec ($Seconds + 75) }
    $lines | Where-Object { $_.Trim() } | ForEach-Object { Write-Output "    | $_" }

    $r = [ordered]@{ Code = $null; Timeout = $false; Summary = ''; Frames = 0; PlayerFrames = 0; TapeSeen = 0; TapeLooked = 0
                     IrRecords = 0; IrFound = 0; FileFrames = 0; Meta = ''; NoFrames = $false; Text = ($lines -join "`n") }
    foreach ($line in $lines) {
        if ($line -match '^exit code: (-?\d+)') { $r.Code = [long]$Matches[1] }
        if ($line -match '^TIMEOUT') { $r.Timeout = $true }
        if ($line -match 'No frames were recorded') { $r.NoFrames = $true }
        if ($line -match '\[summary\]') {
            $r.Summary = $line.Substring($line.IndexOf('[summary]')).Trim()
            foreach ($m in [regex]::Matches($r.Summary, '(\w+)=(\S+)')) {
                [long]$v = 0
                [void][long]::TryParse($m.Groups[2].Value, [ref]$v)
                switch ($m.Groups[1].Value) {
                    'frames' { $r.Frames = $v }
                    'player_frames' { $r.PlayerFrames = $v }
                    'tape_seen' { $r.TapeSeen = $v }
                    'tape_looked' { $r.TapeLooked = $v }
                }
            }
        }
    }
    if (Test-Path -LiteralPath $file) {
        $meta = New-Object System.Collections.Generic.List[string]
        foreach ($line in [System.IO.File]::ReadLines($file)) {
            if ($line.StartsWith('#ir ')) {
                $r.IrRecords++
                $f = $line.Split(' ')
                if ($f.Length -gt 2 -and $f[2] -eq '1') { $r.IrFound++ }
            }
            elseif ($line -match '^# (ir_tip|ir_mode|take)=(.*)$') { $meta.Add("$($Matches[1])=$($Matches[2])") }
            elseif ($line.Length -gt 0 -and -not $line.StartsWith('#')) { $r.FileFrames++ }
        }
        $r.Meta = $meta -join ' '
        Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue
        Write-Output "  file: $($r.FileFrames) frames, $($r.IrRecords) #ir records ($($r.IrFound) with the tape), metadata: $(if ($r.Meta) { $r.Meta } else { 'none of ir_tip/ir_mode/take' }); deleted"
    }
    if ($r.Frames -eq 0 -and $r.FileFrames -gt 0) { $r.Frames = $r.FileFrames }
    return (New-Object PSObject -Property $r)
}

# Task Scheduler codes run-in-desktop.ps1 can end with instead of the recorder's own exit code.
$notRun = @(267011, 267009, 267014)   # 0x41303 never ran, 0x41301 still running, 0x41306 terminated
$smoke = $null
$attempt = 0
while ($true) {
    $attempt++
    $out = @(Invoke-Smoke @('--ir-record'))
    $smoke = $out[-1]
    $out[0..($out.Count - 2)] | ForEach-Object { Write-Output $_ }
    # A Kinect that was just plugged in or woke up may need some seconds before frames arrive: try once more.
    if ($attempt -eq 1 -and $smoke.Code -eq 1 -and $smoke.Frames -eq 0 -and $smoke.NoFrames) {
        Write-Output '  no frames: waiting 15 s and trying once more (the Kinect may still have been starting)'
        Start-Sleep -Seconds 15
        continue
    }
    break
}

$tape = if ($smoke.TapeLooked -gt 0) { "$($smoke.TapeSeen)/$($smoke.TapeLooked)" } else { '0/0' }
Write-Output "SMOKE_EXIT=$($smoke.Code)"
Write-Output "SMOKE_FRAMES=$($smoke.Frames)"
Write-Output "SMOKE_PLAYER_FRAMES=$($smoke.PlayerFrames)"
Write-Output "SMOKE_IR_RECORDS=$($smoke.IrRecords)"
Write-Output "SMOKE_TAPE=$tape"
Write-Output "SMOKE_SUMMARY=$($smoke.Summary)"

$code = $smoke.Code
$extraNote = if ($notes.Count -gt 0) { '; ' + ($notes -join '; ') } else { '' }
if ($smoke.Timeout -or $null -eq $code -or $notRun -contains $code) {
    if (-not $consoleUser -or $code -eq 267011) {
        Finish 'FAIL' "the recorder never started: nobody is logged in at the laptop's screen. Log in, then run class-deploy.sh --smoke-only$extraNote"
    }
    Finish 'FAIL' "the recorder did not finish in time (exit code $code): is the Kinect stuck? Unplug its USB cable for 10 s, then run class-deploy.sh --smoke-only$extraNote"
}
if ($code -eq 4) {
    Write-Output '  exit code 4: the infrared source could not be opened; checking the Kinect without the infrared tip:'
    $out = @(Invoke-Smoke @())
    $plain = $out[-1]
    $out[0..($out.Count - 2)] | ForEach-Object { Write-Output $_ }
    if ($plain.Code -eq 0 -and $plain.Frames -gt 0) {
        Finish 'FAIL' "the infrared source does not open (exit 4), the Kinect itself works ($($plain.Frames) frames without the tip): the console records without the tip (it falls back by itself), so the session can go on$extraNote"
    }
    Finish 'FAIL' "the infrared source does not open (exit 4) and the plain Kinect test failed too (exit code $($plain.Code)): check the Kinect cable and power$extraNote"
}
if ($code -eq 2) {
    Finish 'FAIL' "the recorder refused the command line (exit 2): this build does not know --ir-record or --meta (is the new bridge code in kinect/src?)$extraNote"
}
if ($code -eq 1) {
    if ($smoke.NoFrames -or $smoke.Frames -eq 0) {
        Finish 'FAIL' "the Kinect delivered no frames in $Seconds s (exit 1): check the USB 3 cable and the power adapter (light on), that KinectService runs, then run class-deploy.sh --smoke-only$extraNote"
    }
    Finish 'FAIL' "the recorder stopped with an error (exit 1, $($smoke.Frames) frames): see its output above$extraNote"
}
if ($code -ne 0) {
    $hex = '0x{0:X8}' -f ([long]$code -band [long]4294967295)
    Finish 'FAIL' "the recorder ended with exit code $code ($hex): it probably crashed, see its output above$extraNote"
}
if ($smoke.Frames -eq 0) { Finish 'FAIL' "exit code 0 but no frames were recorded$extraNote" }

$parts = New-Object System.Collections.Generic.List[string]
$parts.Add("$($smoke.Frames) frames in $Seconds s")
if ($smoke.PlayerFrames -eq 0) { $parts.Add('nobody in view (fine for this test; no tip to look for)') }
else {
    $parts.Add("player in $($smoke.PlayerFrames) frames")
    if ($smoke.TapeLooked -gt 0) { $parts.Add("tape seen in $([math]::Round(100.0 * $smoke.TapeSeen / $smoke.TapeLooked))% of them") }
    if ($smoke.IrRecords -eq 0) { $parts.Add('WARNING: a player was tracked but no #ir records were written') }
}
if ($smoke.Meta -and $smoke.Meta -notmatch 'ir_mode=record') { $parts.Add("WARNING: the file does not say ir_mode=record ($($smoke.Meta))") }
if ($notes.Count -gt 0) {
    Finish 'FAIL' (($parts -join ', ') + $extraNote)
}
Finish 'OK' ($parts -join ', ')
