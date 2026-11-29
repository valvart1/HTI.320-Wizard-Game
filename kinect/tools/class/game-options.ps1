# game-options.ps1 - starts the NEW Wizard Game (builds\WandArena-next) after two questions, and records the play.
# Installed by kinect/tools/class-game.sh into C:\Users\Magnus\Desktop\wizard_game\ next to "Start Wizard Game.cmd"
# (which stays as it is) and started by "Wizard Game (choose).cmd" there.
#
#   Double-click "Wizard Game (choose).cmd": two questions (Enter = the default), then it starts.
#     Game:          1 = the whole story, short dragon fight (default)  -quest-length medium -quest-fight demo
#                    2 = the whole story, classic long fight            -quest-length medium -quest-fight classic
#                    3 = short test: Act I only                         -quest-length short
#     Wand tracking: 1 = arm only (default): the arm steers, the tape's tips are recorded (--ir-record)
#                    2 = tip tracking: the tape steers the wand (--ir-tip)
#   With words instead (a shortcut, no questions): "Wizard Game (choose).cmd" <story|classic|short> <arm|tip>
#
# The bridge is builds\WandBridge-ir\WandBridge.exe (a copy of the class build) with run --swipe-from-rest. If it
# stops with exit code 4 (no infrared), it is started again without infrared (arm only), also while the game runs.
# Exit code 4 comes only from the bridge's infrared start check (after the microphone check, up to ~20 s after the
# start), before anything is recorded, so the restart is safe at any time.
# If builds\WandBridge-ir is missing, the usual builds\WandBridge runs as "Start Wizard Game.cmd" starts it.
# A running game and running bridges are closed first; a running training recording (KinectRecorder) is not:
# you are asked.
# Recording: <Root>\class-YYYYMMDD\games\game-HHmmss.rec (Root default C:\kinect\class\recordings).
# While it records, this window stays open (behind the game) and stops the bridge cleanly when the game closes.
# Testing: -WizardGame <folder> (default: this script's folder), -Root <folder>, -NoStart (print only),
#          -WatchSeconds <n> (how long the start is watched before "== started", default 25), -Yes (answer yes to the
#          KinectRecorder question), -NewBridgeExe <exe> (use this exe as the new bridge).
# Windows PowerShell 5.1, ASCII only.
[CmdletBinding(PositionalBinding = $false)]
param(
    [string]$WizardGame = '',
    [string]$Root = 'C:\kinect\class\recordings',
    [switch]$NoStart,
    [int]$WatchSeconds = 25,
    [switch]$Yes,
    [string]$NewBridgeExe = '',
    [Parameter(ValueFromRemainingArguments = $true)][string[]]$Choices
)
$ErrorActionPreference = 'Stop'
$onWindows = ([System.Environment]::OSVersion.Platform -eq [System.PlatformID]::Win32NT)

if ($WizardGame -eq '') {
    $WizardGame = $PSScriptRoot
    if (-not (Test-Path -LiteralPath (Join-Path $WizardGame 'builds'))) { $WizardGame = 'C:\Users\Magnus\Desktop\wizard_game' }
}
$builds = Join-Path $WizardGame 'builds'
$usualBridge = Join-Path (Join-Path $builds 'WandBridge') 'WandBridge.exe'
$newBridge = Join-Path (Join-Path $builds 'WandBridge-ir') 'WandBridge.exe'
if ($NewBridgeExe -ne '') { $newBridge = $NewBridgeExe }
$gameExe = Join-Path (Join-Path $builds 'WandArena-next') 'WandArena.exe'
# The launcher's display and box arguments ("Start Wizard Game.cmd").
$gameBaseArgs = '-screen-fullscreen 1 -screen-width 1280 -screen-height 720 -quest-box wizard -quest-keypad on -quest-box-health'
$fightSwitchDate = [datetime]'2026-11-25'

function Say([string]$text) { Write-Host $text }
function Warn([string]$text) { Write-Host ('  ! ' + $text) -ForegroundColor Yellow }

# ---------------------------------------------------------------------------------------------- checks first
if (-not (Test-Path -LiteralPath $gameExe)) {
    Say ''
    Say "The new game is not installed: $gameExe"
    Say 'Nothing started. Use "Start Wizard Game.cmd" for the usual game, or install the new one'
    Say '(kinect/tools/class-game.sh --player on the Mac).'
    exit 1
}
$haveNewBridge = Test-Path -LiteralPath $newBridge
if (-not $haveNewBridge -and -not (Test-Path -LiteralPath $usualBridge)) {
    Say "No bridge found: neither $newBridge nor $usualBridge"
    exit 1
}

# ---------------------------------------------------------------------------------------------- the choices
$story = 'story'      # story | classic | short
$tracking = 'arm'     # arm | tip
$asked = $true
$bad = @()
if ($Choices -and $Choices.Count -gt 0) {
    $asked = $false
    foreach ($w in $Choices) {
        switch -regex ($w.Trim().ToLowerInvariant()) {
            '^(story|demo|whole|1)$' { $story = 'story'; break }
            '^(classic|long)$' { $story = 'classic'; break }
            '^(short|test|act1)$' { $story = 'short'; break }
            '^(arm|arm-only|noir)$' { $tracking = 'arm'; break }
            '^(tip|ir|ir-tip|tape)$' { $tracking = 'tip'; break }
            '^$' { break }
            default { $bad += $w }
        }
    }
    if ($bad.Count -gt 0) {
        Say ('Unknown choice: ' + ($bad -join ' '))
        Say 'Words: story | classic | short, then arm | tip   (e.g.  story tip)'
        exit 2
    }
}

function Ask([string]$title, [string[]]$lines, [int]$count) {
    Say ''
    Say "  $title"
    foreach ($l in $lines) { Say "    $l" }
    while ($true) {
        $a = Read-Host '  Number, Enter = 1'
        if ($null -eq $a) { return 1 }
        $a = $a.Trim()
        if ($a -eq '') { return 1 }
        $n = 0
        if ([int]::TryParse($a, [ref]$n) -and $n -ge 1 -and $n -le $count) { return $n }
        Warn "type 1-$count or press Enter"
    }
}

$notes = @()
if (-not $haveNewBridge) {
    Warn "The new bridge is not installed ($newBridge)."
    Warn 'Using the usual bridge (builds\WandBridge) as "Start Wizard Game.cmd" does: arm only, not recorded.'
    $tracking = 'usual'
}

if ($asked) {
    Say ''
    Say '  WIZARD GAME (the new game)'
    $n = Ask 'GAME' @('1 = the whole story, short dragon fight (10 spells)', '2 = the whole story, classic long fight (16 spells)', '3 = short test: Act I only') 3
    $story = @('story', 'classic', 'short')[$n - 1]
    if ($haveNewBridge) {
        $n = Ask 'WAND TRACKING' @('1 = arm only: the arm steers the wand (the tape is recorded)', '2 = tip tracking: the tape at the tip steers the wand') 2
        $tracking = @('arm', 'tip')[$n - 1]
    }
}


# When was the player built? DEPLOYED.txt (deploy-laptop.sh) first, then the build's own files.
function Get-PlayerDate([string]$exe) {
    $dir = Split-Path -Parent $exe
    $deployed = Join-Path $dir 'DEPLOYED.txt'
    if (Test-Path -LiteralPath $deployed) {
        $text = (Get-Content -LiteralPath $deployed -ErrorAction SilentlyContinue) -join "`n"
        $m = [regex]::Match($text, 'Player built (\d{4}-\d{2}-\d{2})')
        if (-not $m.Success) { $m = [regex]::Match($text, 'Deployed (\d{4}-\d{2}-\d{2})') }
        if ($m.Success) { return [datetime]::ParseExact($m.Groups[1].Value, 'yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture) }
    }
    foreach ($rel in @('WandArena_Data\Managed\Assembly-CSharp.dll', 'WandArena_Data\globalgamemanagers')) {
        $f = Join-Path $dir $rel
        if (Test-Path -LiteralPath $f) { return (Get-Item -LiteralPath $f).LastWriteTime.Date }
    }
    return $null
}
if ($story -ne 'short') {
    $built = Get-PlayerDate $gameExe
    if ($built -and $built -lt $fightSwitchDate) {
        $notes += "this player was built $($built.ToString('yyyy-MM-dd')), before 25 Nov: it ignores -quest-fight and always plays the long fight (16 spells)"
    }
}

# ---------------------------------------------------------------------------------------------- command lines
function Quote-Arg([string]$a) {
    if ($a -eq '' -or $a -match '[\s;"]') { return '"' + ($a -replace '"', '\"') + '"' }
    return $a
}
function Join-Args([string[]]$list) { return (($list | ForEach-Object { Quote-Arg $_ }) -join ' ') }

$session = 'class-' + (Get-Date -Format 'yyyyMMdd')
$recDir = Join-Path (Join-Path $Root $session) 'games'
function New-RecordFile {
    $stamp = Get-Date -Format 'HHmmss'
    $file = Join-Path $recDir "game-$stamp.rec"
    $k = 2
    while (Test-Path -LiteralPath $file) { $file = Join-Path $recDir "game-$stamp-$k.rec"; $k++ }
    return $file
}

switch ($story) {
    'story' { $length = 'medium'; $fight = 'demo'; $storyText = 'whole story, short dragon fight' }
    'classic' { $length = 'medium'; $fight = 'classic'; $storyText = 'whole story, classic long fight' }
    default { $length = 'short'; $fight = 'none'; $storyText = 'short test (Act I only)' }
}
$gameArgs = "$gameBaseArgs -quest-length $length"
if ($fight -ne 'none') { $gameArgs += " -quest-fight $fight" }

# The bridge's arguments: $ir = 'tip' | 'record' | 'none'; $file '' = not recorded.
function Get-BridgeArgs([string]$ir, [string]$file, [string]$extraMeta) {
    $list = @('run', '--swipe-from-rest')
    if ($ir -eq 'tip') {
        $list += '--ir-tip'
        # Spell files trained on tip-steered strokes (class retraining), used only when the tip steers the wand.
        $tipDir = Split-Path -Parent $newBridge
        $tipTemplates = Join-Path $tipDir 'templates\gestures-tip.txt'
        $tipVeto = Join-Path $tipDir 'models\veto-tip.txt'
        if ((Test-Path -LiteralPath $tipTemplates) -and (Test-Path -LiteralPath $tipVeto)) {
            $list += @('--templates', $tipTemplates, '--model', $tipVeto)
        }
    }
    if ($ir -eq 'record') { $list += '--ir-record' }
    if ($file -ne '') {
        $meta = "take=game;length=$length;fight=$fight;tracking=$($script:tracking);session=$session"
        if ($extraMeta -ne '') { $meta = "$meta;$extraMeta" }
        $list += @('--record', $file, '--meta', $meta)
    }
    return , $list
}

if ($tracking -eq 'usual') {
    $bridgeExe = $usualBridge; $irMode = 'none'; $recFile = ''
}
else {
    $bridgeExe = $newBridge
    if ($tracking -eq 'tip') { $irMode = 'tip' } else { $irMode = 'record' }
    $recFile = New-RecordFile
}
$bridgeArgs = Get-BridgeArgs $irMode $recFile ''

$trackText = @{ arm = 'arm only (tape recorded)'; tip = 'tip tracking (the tape steers)'; usual = 'usual bridge (arm only)' }[$tracking]
$recText = 'not recorded'
if ($recFile -ne '') { $recText = "recording $recFile" }
Say ''
Say "== $storyText | $trackText | WandArena-next | $recText"
foreach ($t in $notes) { Warn $t }
Say ('   bridge: ' + (Quote-Arg $bridgeExe) + ' ' + (Join-Args $bridgeArgs))
Say ('   game:   ' + (Quote-Arg $gameExe) + ' ' + $gameArgs)

if ($NoStart) { Say '== -NoStart: nothing started'; exit 0 }

# ---------------------------------------------------------------------------------------------- start
# A training take must not be cut off by accident.
$recorders = @(Get-Process -Name 'KinectRecorder' -ErrorAction SilentlyContinue)
if ($recorders.Count -gt 0) {
    Warn 'A training recording is running (KinectRecorder.exe, the Wand Training console).'
    Warn 'The game cannot share the wand with it. Stop that recording and start the game?'
    if ($Yes) { $answer = 'y' } else { $answer = Read-Host '  y = stop it and start the game, Enter = cancel' }
    if ($null -eq $answer -or $answer.Trim().ToLowerInvariant() -ne 'y') { Say 'Nothing started.'; exit 0 }
    $recorders | Stop-Process -Force -ErrorAction SilentlyContinue
}

# Close a running game and running bridges (only one program can listen on UDP 5065).
$running = @(Get-Process -Name 'WandArena' -ErrorAction SilentlyContinue) + @(Get-Process -Name 'WandBridge' -ErrorAction SilentlyContinue)
if ($running.Count -gt 0) {
    Say ('   closing: ' + (($running | ForEach-Object { $_.ProcessName + '.exe' }) -join ', '))
    $running | Stop-Process -Force -ErrorAction SilentlyContinue
    foreach ($p in $running) { try { [void]$p.WaitForExit(5000) } catch { } }
    Start-Sleep -Milliseconds 500
}

function Start-Bridge([string]$exe, [string[]]$list) {
    $argText = Join-Args $list
    $dir = Split-Path -Parent $exe
    if ($onWindows) { $p = Start-Process -FilePath $exe -ArgumentList $argText -WorkingDirectory $dir -WindowStyle Minimized -PassThru }
    else { $p = Start-Process -FilePath $exe -ArgumentList $argText -WorkingDirectory $dir -PassThru }
    $null = $p.Handle   # Windows PowerShell 5.1 gives no ExitCode later without this
    return $p
}

# The bridge stopped. Exit code 4 (no infrared, nothing recorded yet): start it again without infrared, at any time.
# Another code: the usual bridge instead (only while the start is watched). Returns the new bridge process or $null.
function On-BridgeExit($proc) {
    $code = $proc.ExitCode
    if ($code -eq 4 -and $script:irMode -ne 'none') {
        Warn 'NO INFRARED: the bridge stopped with exit code 4 (the infrared image did not arrive).'
        if ($script:irMode -eq 'tip') { Warn 'Tip tracking is OFF: starting it again as ARM ONLY (the arm steers the wand).' }
        else { Warn 'Starting it again without the infrared (arm only; the tape is not recorded).' }
        $script:irMode = 'none'
        $script:recFile = New-RecordFile
        $list = Get-BridgeArgs 'none' $script:recFile 'ir=failed'
        Say ('   bridge: ' + (Quote-Arg $script:bridgeExe) + ' ' + (Join-Args $list))
        return (Start-Bridge $script:bridgeExe $list)
    }
    if ($script:bridgeExe -ne $script:usualBridge -and (Test-Path -LiteralPath $script:usualBridge)) {
        Warn "The new bridge stopped with exit code $code (1 = error, 2 = an option it does not know)."
        Warn 'Starting the usual bridge instead (builds\WandBridge, arm only, not recorded).'
        $script:bridgeExe = $script:usualBridge
        $script:irMode = 'none'
        $script:recFile = ''
        $list = @('run', '--swipe-from-rest')
        Say ('   bridge: ' + (Quote-Arg $script:usualBridge) + ' ' + (Join-Args $list))
        return (Start-Bridge $script:usualBridge $list)
    }
    Warn "The bridge stopped with exit code $code. The game runs without the Kinect (mouse and keys 1-4)."
    return $null
}

if ($recFile -ne '') { New-Item -ItemType Directory -Force -Path $recDir | Out-Null }
$bridgeStarted = Get-Date
$bridgeProc = Start-Bridge $bridgeExe $bridgeArgs
Say "   bridge started (process $($bridgeProc.Id), minimized window)"

# Wait ~2 s like the launcher (an early exit 4 is handled before the game opens).
$deadline = $bridgeStarted.AddSeconds(2)
while ((Get-Date) -lt $deadline -and -not $bridgeProc.HasExited) { Start-Sleep -Milliseconds 200 }
if ($bridgeProc.HasExited) {
    $bridgeProc = On-BridgeExit $bridgeProc
    $bridgeStarted = Get-Date
    Start-Sleep -Seconds 2
}

$gameProc = Start-Process -FilePath $gameExe -ArgumentList $gameArgs -WorkingDirectory (Split-Path -Parent $gameExe) -PassThru
Say "   game started (process $($gameProc.Id))"

# Watch the bridge for the rest of the first ~25 s: exit code 4 = no infrared. The mic check (up to 5 s) and the
# infrared start check (up to 10 s) can take ~17 s with the load time; a later exit 4 is handled in the game loop.
$restarts = 0
$deadline = $bridgeStarted.AddSeconds($WatchSeconds)
if ($bridgeProc -and $irMode -ne 'none') { Say "   watching the bridge for $WatchSeconds s (infrared check) ..." }
while ($bridgeProc -and (Get-Date) -lt $deadline) {
    if ($bridgeProc.HasExited) {
        $restarts++
        if ($restarts -gt 2) { Warn 'The bridge keeps stopping: giving up. Check the Kinect, then start again.'; $bridgeProc = $null; break }
        $bridgeProc = On-BridgeExit $bridgeProc
        $deadline = (Get-Date).AddSeconds(4)
        continue
    }
    Start-Sleep -Milliseconds 250
}

if ($bridgeProc) {
    $mode = 'arm only, no infrared'
    if ($irMode -eq 'tip') { $mode = 'tip tracking' }
    elseif ($irMode -eq 'record') { $mode = 'arm only, tape recorded' }
    elseif ($bridgeExe -eq $usualBridge) { $mode = 'usual bridge' }
    $final = "== started | bridge running ($mode)"
    if ($recFile -ne '') { $final += " | $recFile" }
}
else { $final = '== started | bridge NOT running' }
Say $final
if (-not $bridgeProc) { Start-Sleep -Seconds 6; exit 1 }
if ($recFile -eq '') {
    # The usual bridge stays running after the game, as with "Start Wizard Game.cmd".
    Say '   Quit the game: hold Esc. This window closes by itself.'
    Start-Sleep -Seconds 6
    exit 0
}

# Recording: the bridge is stopped (cleanly, as Ctrl+C in its window) when the game ends, so the recording ends too.
function Send-CtrlC([int]$ProcessId) {
    if (-not $onWindows) { try { & kill -s INT $ProcessId 2>$null } catch { }; return }
    $helper = @'
Add-Type -Namespace WandGame -Name CtrlC -MemberDefinition @"
[DllImport("kernel32.dll")] public static extern bool FreeConsole();
[DllImport("kernel32.dll")] public static extern bool AttachConsole(uint processId);
[DllImport("kernel32.dll")] public static extern bool SetConsoleCtrlHandler(System.IntPtr handler, bool add);
[DllImport("kernel32.dll")] public static extern bool GenerateConsoleCtrlEvent(uint ctrlEvent, uint processGroupId);
"@
[void][WandGame.CtrlC]::FreeConsole()
if (-not [WandGame.CtrlC]::AttachConsole(BRIDGE_PID)) { exit 1 }
[void][WandGame.CtrlC]::SetConsoleCtrlHandler([System.IntPtr]::Zero, $true)
if (-not [WandGame.CtrlC]::GenerateConsoleCtrlEvent(0, 0)) { exit 2 }
exit 0
'@
    $code = $helper.Replace('BRIDGE_PID', [string]$ProcessId)
    $encoded = [Convert]::ToBase64String([System.Text.Encoding]::Unicode.GetBytes($code))
    try {
        $h = Start-Process -FilePath 'powershell.exe' -WindowStyle Hidden -PassThru `
            -ArgumentList ('-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand ' + $encoded)
        $null = $h.Handle
        $null = $h.WaitForExit(20000)
    } catch { }
}

Say '   Quit the game: hold Esc. Keep this window open: it ends the recording when the game closes.'
while (-not $gameProc.HasExited) {
    if ($bridgeProc -and $bridgeProc.HasExited) {
        $code = $bridgeProc.ExitCode
        if ($code -eq 4 -and $irMode -ne 'none') {
            # Late exit 4 (the infrared start check failed after the watch): nothing was recorded, so start it
            # again without infrared now; a new file is recorded from here on.
            $bridgeProc = On-BridgeExit $bridgeProc
            if ($bridgeProc) { Say "== bridge running again (arm only, no infrared) | $recFile" }
        }
        else {
            Warn "The bridge stopped (exit code $code) while the game runs: the rest is not recorded."
            $bridgeProc = $null
        }
    }
    Start-Sleep -Seconds 1
}
Say '   The game was closed.'
if ($bridgeProc -and -not $bridgeProc.HasExited) {
    Say '   Stopping the bridge (the recording is saved) ...'
    Send-CtrlC $bridgeProc.Id
    if (-not $bridgeProc.WaitForExit(15000)) {
        Warn 'The bridge did not stop by itself: stopped the hard way (the recording is kept).'
        try { $bridgeProc.Kill() } catch { }
        $null = $bridgeProc.WaitForExit(5000)
    }
}
if (Test-Path -LiteralPath $recFile) {
    $kb = [math]::Round((Get-Item -LiteralPath $recFile).Length / 1KB)
    Say "== recording saved: $recFile ($kb KB)"
}
else { Warn "no recording was written ($recFile)" }
Start-Sleep -Seconds 4
exit 0
