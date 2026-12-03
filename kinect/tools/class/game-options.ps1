# game-options.ps1 - starts the NEW Wizard Game (builds\WandArena-next) after two questions, and records the play.
# Installed by kinect/tools/class-game.sh into C:\Users\Magnus\Desktop\wizard_game\ next to "Start Wizard Game.cmd"
# (which stays as it is) and started by "Wizard Game (choose).cmd" there. "Calibrate Wand Pointing.cmd" there
# starts it with -Calibrate (the wand pointing calibration only, no game).
#
#   Double-click "Wizard Game (choose).cmd": two questions (Enter = the default), then it starts.
#     Game:          1 = the whole story, short dragon fight (7 spells, default)  -quest-length medium -quest-fight demo
#                    2 = the whole story, classic long fight (16 spells)          -quest-length medium -quest-fight classic
#     Wand tracking: 1 = arm only (default): the arm steers, the tape's tips are recorded (--ir-record)
#                    2 = tip tracking: the tape steers the wand (--ir-tip)
#                    3 = wand pointing: the arm's gestures as in 1 (no --ir-tip), and the pointer goes where the wand
#                        points (--aim pointing --pointing C:\kinect\pointing\pointing.txt; the tips are recorded).
#                        Without that file it says so and offers the calibration first (as -Calibrate), then starts.
#   With words instead (a shortcut, no questions): "Wizard Game (choose).cmd" <short|classic> <arm|tip|point>
#
#   -Calibrate: only the wand pointing calibration: a running game and running bridges are closed first (a running
#     training recording: you are asked), then builds\WandBridge-ir\WandBridge.exe calibrate-pointing
#     --out C:\kinect\pointing\pointing.txt --dir <Root>\pointing-YYYYMMDD runs in this window (its full-screen
#     window shows on the TV). Exit code 0 = a calibration was saved.
#
# The bridge is builds\WandBridge-ir\WandBridge.exe (a copy of the class build) with run --swipe-from-rest. If it
# stops with exit code 4 (no infrared), it is started again without infrared (arm only), also while the game runs.
# Exit code 4 comes only from the bridge's infrared start check (after the microphone check, up to ~20 s after the
# start), before anything is recorded, so the restart is safe at any time. Wand pointing does not stop for a missing
# infrared image (the bridge goes on, the pointer from the forearm); if it stops with exit code 2 (a bridge that does
# not know --aim) it is started again as arm only.
# If builds\WandBridge-ir is missing, the usual builds\WandBridge runs as "Start Wizard Game.cmd" starts it.
# A running game and running bridges are closed first; a running training recording (KinectRecorder) is not:
# you are asked.
# Recording: <Root>\class-YYYYMMDD\games\game-HHmmss.rec (Root default C:\kinect\class\recordings).
# While it records, this window stays open (behind the game) and stops the bridge cleanly when the game closes.
# Testing: -WizardGame <folder> (default: this script's folder), -Root <folder>, -NoStart (print only),
#          -WatchSeconds <n> (how long the start is watched before "== started", default 25), -Yes (answer yes to the
#          KinectRecorder question), -NewBridgeExe <exe> (use this exe as the new bridge), -PointingFile <file>
#          (the calibration file), -SelfTest (checks the choices and the command lines; starts nothing, exit 0 = OK).
# Windows PowerShell 5.1, ASCII only.
[CmdletBinding(PositionalBinding = $false)]
param(
    [string]$WizardGame = '',
    [string]$Root = 'C:\kinect\class\recordings',
    [switch]$NoStart,
    [int]$WatchSeconds = 25,
    [switch]$Yes,
    [string]$NewBridgeExe = '',
    [string]$PointingFile = 'C:\kinect\pointing\pointing.txt',
    [switch]$Calibrate,
    [int]$TvInches = 0,
    [switch]$SelfTest,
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
$session = 'class-' + (Get-Date -Format 'yyyyMMdd')
$recDir = Join-Path (Join-Path $Root $session) 'games'

function Say([string]$text) { Write-Host $text }
function Warn([string]$text) { Write-Host ('  ! ' + $text) -ForegroundColor Yellow }

# ---------------------------------------------------------------------------------------------- helpers
function Quote-Arg([string]$a) {
    if ($a -eq '' -or $a -match '[\s;"]') { return '"' + ($a -replace '"', '\"') + '"' }
    return $a
}
function Join-Args([string[]]$list) { return (($list | ForEach-Object { Quote-Arg $_ }) -join ' ') }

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

# The shortcut words: the game (short | classic), then the tracking (arm | tip | point). Returns Story, Tracking and
# Bad (the words it does not know). The Act I test of 27 Nov is gone: its words (test, act1) are unknown now.
function Read-ChoiceWords([string[]]$words) {
    $r = @{ Story = 'short'; Tracking = 'arm'; Bad = @() }
    foreach ($w in $words) {
        if ($null -eq $w) { continue }
        switch -regex ($w.Trim().ToLowerInvariant()) {
            '^(short|story|demo)$' { $r.Story = 'short'; break }
            '^(classic|long)$' { $r.Story = 'classic'; break }
            '^(arm|arm-only|noir)$' { $r.Tracking = 'arm'; break }
            '^(tip|ir|ir-tip|tape)$' { $r.Tracking = 'tip'; break }
            '^(point|pointing|aim)$' { $r.Tracking = 'point'; break }
            '^$' { break }
            default { $r.Bad += $w }
        }
    }
    return $r
}

# The game's length and fight for a story choice (both are the whole story; only the dragon fight differs).
function Get-StoryArgs([string]$story) {
    if ($story -eq 'classic') { return @{ QuestLength = 'medium'; QuestFight = 'classic'; Text = 'whole story, classic long fight (16 spells)' } }
    return @{ QuestLength = 'medium'; QuestFight = 'demo'; Text = 'whole story, short dragon fight (7 spells)' }
}

# The bridge's arguments: $ir = 'tip' | 'record' | 'point' | 'none'; $file '' = not recorded.
function Get-BridgeArgs([string]$ir, [string]$file, [string]$extraMeta) {
    $list = @('run', '--swipe-from-rest')
    if ($ir -eq 'tip') {
        $list += '--ir-tip'
        # Spell files trained on tip-steered strokes (class retraining), used only when the tip steers the wand.
        $tipDir = Split-Path -Parent $script:newBridge
        $tipTemplates = Join-Path $tipDir 'templates\gestures-tip.txt'
        $tipVeto = Join-Path $tipDir 'models\veto-tip.txt'
        if ((Test-Path -LiteralPath $tipTemplates) -and (Test-Path -LiteralPath $tipVeto)) {
            $list += @('--templates', $tipTemplates, '--model', $tipVeto)
        }
    }
    if ($ir -eq 'record') { $list += '--ir-record' }
    if ($ir -eq 'point') {
        # Wand pointing: the gestures stay the arm's (no --ir-tip, the usual spell files); the bridge detects and
        # records the tape's tips (as --ir-record) and sends the pointer where the wand points (the calibration file).
        # The in-game attunement (title menu, bottom left, or C) saves like -Calibrate: same TV size, same folder.
        $list += @('--aim', 'pointing', '--pointing', $PointingFile, '--screen-inches', [string](Get-TvInches),
                   '--attune-dir', (Join-Path $Root ('pointing-' + (Get-Date -Format 'yyyyMMdd'))))
    }
    if ($file -ne '') {
        $meta = "take=game;length=$($script:length);fight=$($script:fight);tracking=$($script:tracking);session=$($script:session)"
        if ($extraMeta -ne '') { $meta = "$meta;$extraMeta" }
        $list += @('--record', $file, '--meta', $meta)
    }
    return , $list
}

# The wand pointing calibration's arguments (the same for -Calibrate and the chooser's offer).
function Get-CalibrateArgs {
    $dir = Join-Path $Root ('pointing-' + (Get-Date -Format 'yyyyMMdd'))
    return , @('calibrate-pointing', '--out', $PointingFile, '--dir', $dir, '--screen-inches', [string](Get-TvInches), '--auto')
}

# The TV's size (inches, diagonal) for the calibration: -TvInches, else the last one asked (tv-inches.txt next to the
# calibration file), else 65. The calibration file keeps the size, so the game needs nothing else.
function Get-TvInchesFile { return (Join-Path (Split-Path -Parent $PointingFile) 'tv-inches.txt') }
function Get-TvInches {
    if ($TvInches -ge 20 -and $TvInches -le 120) { return $TvInches }
    $f = Get-TvInchesFile
    if (Test-Path -LiteralPath $f) {
        $n = 0
        if ([int]::TryParse(((Get-Content -LiteralPath $f -TotalCount 1) -as [string]).Trim(), [ref]$n) -and $n -ge 20 -and $n -le 120) { return $n }
    }
    return 65
}
# Before a calibration: shows the TV's size and waits a few seconds for a key; only then asks for a new size (and
# remembers it). Without a key it goes on by itself with the last size (nobody has to touch the laptop).
function Read-TvInches {
    if ($Yes -or ($TvInches -ge 20 -and $TvInches -le 120)) { return }
    $now = Get-TvInches
    $pressed = $false
    try {
        while ([Console]::KeyAvailable) { [void][Console]::ReadKey($true) }
        Write-Host "  TV size: $now inches. To change it press a key within 8 s (else it goes on by itself)." -NoNewline
        $until = (Get-Date).AddSeconds(8)
        while ((Get-Date) -lt $until) {
            if ([Console]::KeyAvailable) { [void][Console]::ReadKey($true); $pressed = $true; break }
            Start-Sleep -Milliseconds 100
        }
        Write-Host ''
    } catch { return }   # no console to read keys from: keep the last size
    if (-not $pressed) { return }
    $a = Read-Host "  TV size in inches (the diagonal), Enter = $now"
    $n = 0
    if ($a -and [int]::TryParse($a.Trim(), [ref]$n)) {
        if ($n -ge 20 -and $n -le 120) {
            $d = Split-Path -Parent $PointingFile
            if ($d -and -not (Test-Path -LiteralPath $d)) { New-Item -ItemType Directory -Force -Path $d | Out-Null }
            Set-Content -LiteralPath (Get-TvInchesFile) -Value ([string]$n) -Encoding ASCII
        }
        else { Warn "  $n inches? Keeping $now." }
    }
}

# Close what holds the wand or UDP 5065: a training recording (asked first; Enter = nothing starts), a running game
# and running bridges. $what names what starts next ('game' or 'calibration').
function Close-Running([string]$what) {
    $recorders = @(Get-Process -Name 'KinectRecorder' -ErrorAction SilentlyContinue)
    if ($recorders.Count -gt 0) {
        Warn 'A training recording is running (KinectRecorder.exe, the Wand Training console).'
        Warn "The $what cannot share the wand with it. Stop that recording and start the $what?"
        if ($Yes) { $answer = 'y' } else { $answer = Read-Host "  y = stop it and start the $what, Enter = cancel" }
        if ($null -eq $answer -or $answer.Trim().ToLowerInvariant() -ne 'y') { Say 'Nothing started.'; exit 0 }
        $recorders | Stop-Process -Force -ErrorAction SilentlyContinue
    }
    # Only one program can listen on UDP 5065, and only one should drive the Kinect's infrared.
    $running = @(Get-Process -Name 'WandArena' -ErrorAction SilentlyContinue) + @(Get-Process -Name 'WandBridge' -ErrorAction SilentlyContinue)
    if ($running.Count -gt 0) {
        Say ('   closing: ' + (($running | ForEach-Object { $_.ProcessName + '.exe' }) -join ', '))
        $running | Stop-Process -Force -ErrorAction SilentlyContinue
        foreach ($p in $running) { try { [void]$p.WaitForExit(5000) } catch { } }
        Start-Sleep -Milliseconds 500
    }
}

# The wand pointing calibration (the new bridge's calibrate-pointing: a full-screen window on the TV; its console
# lines show in this window). $true when it saved a calibration: exit code 0 and the file written now.
function Invoke-Calibration {
    if (-not (Test-Path -LiteralPath $script:newBridge)) {
        Warn "The new bridge is not installed ($($script:newBridge)): the calibration needs it (kinect/tools/class-game.sh on the Mac)."
        return $false
    }
    Read-TvInches
    $list = Get-CalibrateArgs
    Close-Running 'calibration'
    foreach ($d in @((Split-Path -Parent $PointingFile), $list[4])) {
        if ($d -and -not (Test-Path -LiteralPath $d)) { New-Item -ItemType Directory -Force -Path $d | Out-Null }
    }
    $before = $null
    if (Test-Path -LiteralPath $PointingFile) { $before = (Get-Item -LiteralPath $PointingFile).LastWriteTimeUtc }
    Say ''
    Say '== WAND POINTING CALIBRATION (a full-screen window on the TV)'
    Say '   Stand about 2 m from the TV, wand in your hand, the tape not covered: it starts by itself when it sees you.'
    Say '   Point at each dot and hold still. A few rounds with different grips; it finishes by itself (ESC = stop).'
    Say ('   ' + (Quote-Arg $script:newBridge) + ' ' + (Join-Args $list))
    $p = Start-Process -FilePath $script:newBridge -ArgumentList (Join-Args $list) -WorkingDirectory (Split-Path -Parent $script:newBridge) -NoNewWindow -PassThru
    $null = $p.Handle   # Windows PowerShell 5.1 gives no ExitCode later without this
    $p.WaitForExit()
    $code = $p.ExitCode
    $saved = Test-Path -LiteralPath $PointingFile
    if ($saved -and $null -ne $before) { $saved = ((Get-Item -LiteralPath $PointingFile).LastWriteTimeUtc -gt $before) }
    if ($code -eq 0 -and $saved) {
        Say "== calibration saved: $PointingFile"
        return $true
    }
    if ($code -eq 2) { Warn 'The calibration did not start (exit code 2): this WandBridge-ir may not know calibrate-pointing yet (an older bridge).' }
    elseif ($code -eq 4) { Warn 'The calibration stopped (exit code 4): the infrared image did not arrive, and it needs the tape. Check the Kinect, then try again.' }
    elseif ($code -eq 0) { Warn "The calibration ended without a new $PointingFile." }
    else { Warn "No calibration was saved (exit code $code)." }
    if ($null -ne $before) { Warn "The earlier calibration stays: $PointingFile" }
    return $false
}

# ---------------------------------------------------------------------------------------------- -SelfTest
if ($SelfTest) {
    $script:failed = 0
    $script:checks = 0
    function Check([bool]$ok, [string]$what) {
        $script:checks++
        if ($ok) { Say "  ok   $what" } else { Say "  FAIL $what"; $script:failed++ }
    }
    function Has([string[]]$list, [string]$item) { return ($list -contains $item) }
    $r = Read-ChoiceWords @()
    Check ($r.Story -eq 'short' -and $r.Tracking -eq 'arm' -and $r.Bad.Count -eq 0) 'no words: the short dragon fight, arm only'
    $r = Read-ChoiceWords @('classic', 'point')
    Check ($r.Story -eq 'classic' -and $r.Tracking -eq 'point' -and $r.Bad.Count -eq 0) 'classic point'
    $r = Read-ChoiceWords @('SHORT', 'Tip')
    Check ($r.Story -eq 'short' -and $r.Tracking -eq 'tip' -and $r.Bad.Count -eq 0) 'SHORT Tip (any case)'
    $r = Read-ChoiceWords @('story', 'arm')
    Check ($r.Story -eq 'short' -and $r.Tracking -eq 'arm') 'story arm (the old word for the short fight)'
    $r = Read-ChoiceWords @('test')
    Check ($r.Bad.Count -eq 1) 'test: unknown (the Act I test is gone)'
    $r = Read-ChoiceWords @('act1', 'point')
    Check ($r.Bad.Count -eq 1 -and $r.Tracking -eq 'point') 'act1 point: act1 unknown'
    $s = Get-StoryArgs 'short'
    Check ($s['QuestLength'] -eq 'medium' -and $s['QuestFight'] -eq 'demo') 'short: -quest-length medium -quest-fight demo'
    $s = Get-StoryArgs 'classic'
    Check ($s['QuestLength'] -eq 'medium' -and $s['QuestFight'] -eq 'classic') 'classic: -quest-length medium -quest-fight classic'
    $script:length = 'medium'; $script:fight = 'demo'; $script:tracking = 'point'
    $b = Get-BridgeArgs 'point' 'C:\x\game-1.rec' ''
    Check ((Has $b '--aim') -and (Has $b 'pointing') -and (Has $b '--pointing') -and (Has $b $PointingFile) -and -not (Has $b '--ir-tip') -and
           -not (Has $b '--ir-record') -and $b[0] -eq 'run' -and (Has $b '--swipe-from-rest') -and (Has $b '--record')) ('point: ' + (Join-Args $b))
    $at = [array]::IndexOf($b, '--pointing')
    $atAim = [array]::IndexOf($b, '--aim')
    $atMeta = [array]::IndexOf($b, '--meta')
    Check ($at -gt 0 -and $b[$at + 1] -eq $PointingFile -and $atAim -gt 0 -and $b[$atAim + 1] -eq 'pointing') 'point: --aim pointing --pointing <file>'
    $m = $b[$atMeta + 1]
    Check ($atMeta -gt 0 -and $m -like '*tracking=point*' -and $m -like '*fight=demo*') "point: the recording's meta ($m)"
    $atIn = [array]::IndexOf($b, '--screen-inches')
    $atDir = [array]::IndexOf($b, '--attune-dir')
    Check ($atIn -gt 0 -and $b[$atIn + 1] -eq [string](Get-TvInches) -and $atDir -gt 0 -and $b[$atDir + 1] -like '*pointing-*') 'point: --screen-inches and --attune-dir for the attunement'
    $b = Get-BridgeArgs 'record' '' ''
    Check ((Has $b '--ir-record') -and -not (Has $b '--aim') -and -not (Has $b '--record')) ('arm: ' + (Join-Args $b))
    $b = Get-BridgeArgs 'tip' '' ''
    Check ((Has $b '--ir-tip') -and -not (Has $b '--aim') -and -not (Has $b '--ir-record')) ('tip: ' + (Join-Args $b))
    $b = Get-BridgeArgs 'none' 'C:\x\game-2.rec' 'ir=failed'
    $atMeta = [array]::IndexOf($b, '--meta')
    Check (-not (Has $b '--aim') -and -not (Has $b '--ir-record') -and -not (Has $b '--ir-tip') -and $atMeta -gt 0 -and ($b[$atMeta + 1] -like '*;ir=failed')) ('no infrared (the exit-4 restart): ' + (Join-Args $b))
    $c = Get-CalibrateArgs
    $wantDir = Join-Path $Root ('pointing-' + (Get-Date -Format 'yyyyMMdd'))
    Check ($c.Count -eq 8 -and $c[0] -eq 'calibrate-pointing' -and $c[1] -eq '--out' -and $c[2] -eq $PointingFile -and $c[3] -eq '--dir' -and $c[4] -eq $wantDir -and $c[5] -eq '--screen-inches' -and [int]$c[6] -ge 20 -and $c[7] -eq '--auto') ('calibration: ' + (Join-Args $c))
    Check ((Join-Args @('a b', 'c')) -eq '"a b" c' -and (Quote-Arg '') -eq '""') 'arguments with spaces are quoted'
    Check ($newBridge -like '*WandBridge-ir*WandBridge.exe' -and $gameExe -like '*WandArena-next*WandArena.exe') "the paths: $newBridge, $gameExe"
    if ($script:failed -eq 0) { Say "SELFTEST=OK $($script:checks) checks (PowerShell $($PSVersionTable.PSVersion))"; exit 0 }
    Say "SELFTEST=FAIL $($script:failed) of $($script:checks) checks (PowerShell $($PSVersionTable.PSVersion))"
    exit 1
}

# ---------------------------------------------------------------------------------------------- -Calibrate
if ($Calibrate) {
    Say ''
    Say '  WAND POINTING CALIBRATION'
    if (-not (Test-Path -LiteralPath $newBridge)) {
        Say "The new bridge is not installed: $newBridge"
        Say 'Nothing started. Install it with kinect/tools/class-game.sh on the Mac.'
        exit 1
    }
    if ($NoStart) {
        Say ('   calibration: ' + (Quote-Arg $newBridge) + ' ' + (Join-Args (Get-CalibrateArgs)))
        Say '== -NoStart: nothing started'
        exit 0
    }
    if (Invoke-Calibration) {
        Say '   Next: "Wizard Game (choose).cmd", wand tracking 3 (wand pointing).'
        Start-Sleep -Seconds 5
        exit 0
    }
    exit 1
}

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
$story = 'short'      # short | classic (the whole story either way: the dragon fight's length)
$tracking = 'arm'     # arm | tip | point (| usual: no new bridge)
$asked = $true
if ($Choices -and $Choices.Count -gt 0) {
    $asked = $false
    $words = Read-ChoiceWords $Choices
    if ($words.Bad.Count -gt 0) {
        Say ('Unknown choice: ' + ($words.Bad -join ' '))
        Say 'Words: short | classic, then arm | tip | point   (e.g.  short point)'
        exit 2
    }
    $story = $words.Story
    $tracking = $words.Tracking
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
    $n = Ask 'GAME' @('1 = the whole story, short dragon fight (7 spells)', '2 = the whole story, classic long fight (16 spells)') 2
    $story = @('short', 'classic')[$n - 1]
    if ($haveNewBridge) {
        $n = Ask 'WAND TRACKING' @('1 = arm only: the arm steers the wand (the tape is recorded)', '2 = tip tracking: the tape at the tip steers the wand',
                                  '3 = wand pointing: the arm casts the spells, the pointer goes where the wand points',
                                  '    (it needs a calibration: "Calibrate Wand Pointing.cmd"; offered here if there is none)') 3
        $tracking = @('arm', 'tip', 'point')[$n - 1]
    }
}

# Wand pointing needs its calibration file: without it, offer the calibration first, then go on.
if ($tracking -eq 'point') {
    if (Test-Path -LiteralPath $PointingFile) {
        $notes += ('wand pointing: ' + $PointingFile + ' (calibrated ' + (Get-Item -LiteralPath $PointingFile).LastWriteTime.ToString('yyyy-MM-dd HH:mm') + ')')
    }
    else {
        Say ''
        Warn "Wand pointing needs a calibration first: $PointingFile is missing."
        if ($NoStart) {
            Say ('   (-NoStart) it would offer: ' + (Quote-Arg $newBridge) + ' ' + (Join-Args (Get-CalibrateArgs)))
        }
        else {
            $n = Ask 'CALIBRATION' @('1 = calibrate now (about 2 minutes, dots on the TV), then play with wand pointing',
                                     '2 = play with arm only (the usual pointer)') 2
            if ($n -eq 1) {
                if (Invoke-Calibration) { Say '   starting the game with wand pointing' }
                else { Warn 'Playing with arm only (the usual pointer).'; $tracking = 'arm' }
            }
            else { Say '   playing with arm only (the usual pointer)'; $tracking = 'arm' }
        }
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
$built = Get-PlayerDate $gameExe
if ($built -and $built -lt $fightSwitchDate) {
    $notes += "this player was built $($built.ToString('yyyy-MM-dd')), before 25 Nov: it ignores -quest-fight and always plays the long fight (16 spells)"
}

# ---------------------------------------------------------------------------------------------- command lines
function New-RecordFile {
    $stamp = Get-Date -Format 'HHmmss'
    $file = Join-Path $recDir "game-$stamp.rec"
    $k = 2
    while (Test-Path -LiteralPath $file) { $file = Join-Path $recDir "game-$stamp-$k.rec"; $k++ }
    return $file
}

$storyArgs = Get-StoryArgs $story
$length = $storyArgs['QuestLength']
$fight = $storyArgs['QuestFight']
$storyText = $storyArgs['Text']
$gameArgs = "$gameBaseArgs -quest-length $length -quest-fight $fight"

if ($tracking -eq 'usual') {
    $bridgeExe = $usualBridge; $irMode = 'none'; $recFile = ''
}
else {
    $bridgeExe = $newBridge
    if ($tracking -eq 'tip') { $irMode = 'tip' } elseif ($tracking -eq 'point') { $irMode = 'point' } else { $irMode = 'record' }
    $recFile = New-RecordFile
}
$bridgeArgs = Get-BridgeArgs $irMode $recFile ''

$trackText = @{ arm = 'arm only (tape recorded)'; tip = 'tip tracking (the tape steers)'; point = 'wand pointing (arm gestures, the pointer follows the wand)'; usual = 'usual bridge (arm only)' }[$tracking]
$recText = 'not recorded'
if ($recFile -ne '') { $recText = "recording $recFile" }
Say ''
Say "== $storyText | $trackText | WandArena-next | $recText"
foreach ($t in $notes) { Warn $t }
Say ('   bridge: ' + (Quote-Arg $bridgeExe) + ' ' + (Join-Args $bridgeArgs))
Say ('   game:   ' + (Quote-Arg $gameExe) + ' ' + $gameArgs)

if ($NoStart) { Say '== -NoStart: nothing started'; exit 0 }

# ---------------------------------------------------------------------------------------------- start
# A training take must not be cut off by accident (asked first); a running game and running bridges are closed.
Close-Running 'game'

function Start-Bridge([string]$exe, [string[]]$list) {
    $argText = Join-Args $list
    $dir = Split-Path -Parent $exe
    if ($onWindows) { $p = Start-Process -FilePath $exe -ArgumentList $argText -WorkingDirectory $dir -WindowStyle Minimized -PassThru }
    else { $p = Start-Process -FilePath $exe -ArgumentList $argText -WorkingDirectory $dir -PassThru }
    $null = $p.Handle   # Windows PowerShell 5.1 gives no ExitCode later without this
    return $p
}

# The bridge stopped. Exit code 4 (no infrared, nothing recorded yet): start it again without infrared, at any time.
# Wand pointing with exit code 2 (a bridge that does not know --aim): start it again as arm only (tape recorded).
# Another code: the usual bridge instead (only while the start is watched). Returns the new bridge process or $null.
function On-BridgeExit($proc) {
    $code = $proc.ExitCode
    if ($code -eq 4 -and $script:irMode -ne 'none') {
        Warn 'NO INFRARED: the bridge stopped with exit code 4 (the infrared image did not arrive).'
        if ($script:irMode -eq 'tip') { Warn 'Tip tracking is OFF: starting it again as ARM ONLY (the arm steers the wand).' }
        elseif ($script:irMode -eq 'point') { Warn 'Wand pointing is OFF: starting it again as ARM ONLY (the usual pointer).' }
        else { Warn 'Starting it again without the infrared (arm only; the tape is not recorded).' }
        $script:irMode = 'none'
        $script:recFile = New-RecordFile
        $list = Get-BridgeArgs 'none' $script:recFile 'ir=failed'
        Say ('   bridge: ' + (Quote-Arg $script:bridgeExe) + ' ' + (Join-Args $list))
        return (Start-Bridge $script:bridgeExe $list)
    }
    if ($code -eq 2 -and $script:irMode -eq 'point') {
        Warn 'The bridge stopped with exit code 2: it does not know wand pointing (--aim pointing; an older WandBridge-ir?).'
        Warn 'Starting it again as ARM ONLY (the usual pointer; the tape is recorded).'
        $script:irMode = 'record'
        $script:recFile = New-RecordFile
        $list = Get-BridgeArgs 'record' $script:recFile 'aim=failed'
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
    elseif ($irMode -eq 'point') { $mode = 'wand pointing, tape recorded' }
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
        elseif ($code -eq 2 -and $irMode -eq 'point') {
            $bridgeProc = On-BridgeExit $bridgeProc
            if ($bridgeProc) { Say "== bridge running again (arm only, tape recorded) | $recFile" }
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
