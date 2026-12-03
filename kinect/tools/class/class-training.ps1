# Wand Training: the guided recording console for the class (Kinect laptop, Windows PowerShell 5.1).
#
# Started by "Wand Training (text).cmd" on the desktop (the text menu), or by the Wand Training window. Classmates (anonymous: p01, p02, ...) record short guided
# takes with the real wand and practise in the game, so the gesture detection can be retrained on many people
# and on the infrared tip. Everything is recorded by the class build of the bridge (KinectRecorder.exe).
#
# Menu: tape check, empty room, next person (7 guided takes), practice in the game, session table, quit.
# Layout (kinect/tools/class + the class contract):
#   <Root>\class-YYYYMMDD\tapecheck-HHmmss.rec, empty-HHmmss.rec
#   <Root>\class-YYYYMMDD\p01\raise.rec thrust-chest.rec ... idle.rec play-HHmmss.rec   (a redo gets -2, -3)
#   <Root>\class-YYYYMMDD\log.tsv            one line per recorder run (columns in $LogColumns)
#   <Root>\class-YYYYMMDD\bridge-output.txt  the recorder's full output, for finding problems afterwards
#
# Started by the Wand Training window (class-gui.ps1) for one job:
#   -Run <items> [-Person new|pNN] -Hand right|left [-Wand tip|none] -Once
#   items (comma list): full spells raise thrust-chest thrust-hip circle zigzag swipe_up idle tapecheck empty
#   practice practice-steer. -Person new = the next free number. The person is written to <session>\last-person.txt.
#   With -Once the console exits after the items (ENTER at the end); without -Run it shows the menu as always.
# Test switches (on the Mac with pwsh and a fake recorder): -Exe -Root -Game -Fast 10 -NoBeep -Strict -FontSize 0.
# Windows PowerShell 5.1 syntax only, ASCII only.

[CmdletBinding()]
param(
    [string]$Exe = 'C:\kinect\class\recorder\KinectRecorder.exe',
    [string]$Root = 'C:\kinect\class\recordings',
    [string]$Game = 'C:\Users\Magnus\Desktop\wizard_game\builds\WandArena-next\WandArena.exe',
    [double]$Fast = 1,           # testing: divide every duration and wait by this
    [switch]$NoBeep,             # testing: no beeps
    [int]$FontSize = 24,         # console font height in pixels (classic console window only); 0 = leave it
    [string]$Session = '',       # testing: session folder name instead of class-YYYYMMDD
    [switch]$Strict,             # testing: Set-StrictMode, so a typo stops the script
    [Alias('Run')][string]$RunItems = '',       # the window: what to record (see the top of this file)
    [Alias('Person')][string]$RunPerson = '',   # the window: new or pNN
    [Alias('Hand')][string]$RunHand = '',       # the window: right or left
    [Alias('Wand')][string]$RunWand = '',       # the window: tip (the wand with the infrared tip) or none (hand only)
    [switch]$Once                               # the window: exit after the -Run items
)

$ErrorActionPreference = 'Continue'
if ($Strict) { Set-StrictMode -Version 2.0 }
if ($Fast -lt 1) { $Fast = 1 }

$OnWindows = ([Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT)
$InputRedirected = $false
try { $InputRedirected = [Console]::IsInputRedirected } catch { }
$OutputRedirected = $false
try { $OutputRedirected = [Console]::IsOutputRedirected } catch { }

if ($Session -ne '') { $SessionName = $Session } else { $SessionName = 'class-' + (Get-Date -Format 'yyyyMMdd') }
$SessionDir = Join-Path $Root $SessionName
$LogPath = Join-Path $SessionDir 'log.tsv'
$OutputLog = Join-Path $SessionDir 'bridge-output.txt'
$LogColumns = @('time', 'person', 'take', 'gesture', 'variant', 'hand', 'ir_mode', 'seconds', 'exit', 'frames',
                'player_frames', 'tape_seen', 'tape_looked', 'spells', 'fizzles', 'file', 'wand')
$Ascii = [System.Text.Encoding]::ASCII
$PracticeMaxSeconds = 1800   # the practice recorder stops by itself after 30 min, in case nobody stops it

$script:IrOff = $false       # true after the infrared failed once (exit code 4): the rest of this run without IR
$script:Current = $null      # the person last recorded: @{ Id = 'p03'; Hand = 'right'; Dir = '...' }
$script:Native = $null       # $true when the Windows console helpers compiled
$script:MySession = $null    # this console's Windows session (its desktop); $null = unknown, then all sessions
$script:Wand = 'tip'         # tip = the wand with the infrared tip; none = hand only (menu W, or -Wand)
$script:InRun = $false       # true while the -Run items run (prompts say "stop" / "go on" instead of "menu")
$script:ExitCode = 0
try { $script:MySession = (Get-Process -Id $PID -ErrorAction Stop).SessionId } catch { }

# The guided takes (the contract's table). Secs are the recording's length.
$Takes = @(
    @{ Take = 'raise'; Gesture = 'raise'; Variant = ''; Secs = 35; Title = 'RAISE'
       Text = 'Wand down by your side. Raise it to the ready position in front of your chest, hold 2 s, lower it again. About 6 times, natural speed.' },
    @{ Take = 'thrust-chest'; Gesture = 'thrust'; Variant = 'chest'; Secs = 35; Title = 'THRUST'
       Text = 'THRUST = Ignira. From the ready position in front of your chest: one quick stab toward the screen. Hold still 2 s. About 6 times.' },
    @{ Take = 'thrust-hip'; Gesture = 'thrust'; Variant = 'hip'; Secs = 35; Title = 'HIP THRUST'
       Text = 'THRUST from the hip: wand down by your side, then one movement up and toward the screen. Lower it again. About 6 times.' },
    @{ Take = 'circle'; Gesture = 'circle'; Variant = ''; Secs = 45; Title = 'CIRCLE'
       Text = 'CIRCLE = Fendoz. One full circle in the air facing the screen, about 40 cm wide. Hold still 2 s. About 6 times, try both directions.' },
    @{ Take = 'zigzag'; Gesture = 'zigzag'; Variant = ''; Secs = 45; Title = 'ZIGZAG'
       Text = 'ZIGZAG = Dissolvo. Left-right-left-right going down, no stops at the corners. Hold still 2 s. About 6 times.' },
    @{ Take = 'swipe_up'; Gesture = 'swipe_up'; Variant = 'mixed'; Secs = 40; Title = 'SWIPE UP'
       Text = 'SWIPE UP = Elevoza. One quick sweep upward, about 40 cm. Some from the chest, some from the wand down by your side. About 6 times.' },
    @{ Take = 'idle'; Gesture = 'idle'; Variant = ''; Secs = 30; Title = 'NO SPELLS'
       Text = 'NO SPELLS: talk, gesture, scratch your head, step a little, lower and raise the wand.' }
)
$SpellGestures = @('thrust', 'circle', 'zigzag', 'swipe_up')
$SpellNames = @{ thrust = 'Ignira'; circle = 'Fendoz'; zigzag = 'Dissolvo'; swipe_up = 'Elevoza' }

# A 5-row block font for the big words (# = filled). Rows are separated by '|'.
$Glyphs = @{
    'A' = ' ### |#   #|#####|#   #|#   #'; 'B' = '#### |#   #|#### |#   #|#### '; 'C' = ' ####|#    |#    |#    | ####'
    'D' = '#### |#   #|#   #|#   #|#### '; 'E' = '#####|#    |#### |#    |#####'; 'F' = '#####|#    |#### |#    |#    '
    'G' = ' ####|#    |#  ##|#   #| ####'; 'H' = '#   #|#   #|#####|#   #|#   #'; 'I' = '###| # | # | # |###'
    'J' = '#####|    #|    #|#   #| ### '; 'K' = '#   #|#  # |###  |#  # |#   #'; 'L' = '#    |#    |#    |#    |#####'
    'M' = '#   #|## ##|# # #|#   #|#   #'; 'N' = '#   #|##  #|# # #|#  ##|#   #'; 'O' = ' ### |#   #|#   #|#   #| ### '
    'P' = '#### |#   #|#### |#    |#    '; 'Q' = ' ### |#   #|# # #|#  # | ## #'; 'R' = '#### |#   #|#### |#  # |#   #'
    'S' = ' ####|#    | ### |    #|#### '; 'T' = '#####|  #  |  #  |  #  |  #  '; 'U' = '#   #|#   #|#   #|#   #| ### '
    'V' = '#   #|#   #|#   #| # # |  #  '; 'W' = '#   #|#   #|# # #|## ##|#   #'; 'X' = '#   #| # # |  #  | # # |#   #'
    'Y' = '#   #| # # |  #  |  #  |  #  '; 'Z' = '#####|   # |  #  | #   |#####'
    '0' = ' ### |#  ##|# # #|##  #| ### '; '1' = ' # |## | # | # |###'; '2' = ' ### |#   #|  ## | #   |#####'
    '3' = '#### |    #| ### |    #|#### '; '4' = '#   #|#   #|#####|    #|    #'; '5' = '#####|#    |#### |    #|#### '
    '6' = ' ### |#    |#### |#   #| ### '; '7' = '#####|    #|   # |  #  |  #  '; '8' = ' ### |#   #| ### |#   #| ### '
    '9' = ' ### |#   #| ####|    #| ### '
    ' ' = '  |  |  |  |  '; '-' = '    |    |####|    |    '; '!' = '#|#|#| |#'; '.' = ' | | | |#'
    '%' = '##  #|## # |  #  | # ##|#  ##'; '?' = ' ### |#   #|  ## |     |  #  '
}

# ------------------------------------------------------------------ screen helpers

function Get-Width {
    $w = 0
    try { $w = $Host.UI.RawUI.WindowSize.Width } catch { $w = 0 }
    if ($w -lt 40) { $w = 100 }
    return $w
}

function Clear-Screen {
    if ($OutputRedirected) {
        Write-Host ''
        Write-Host ('=' * 72) -ForegroundColor DarkGray
    } else {
        Clear-Host
    }
}

function Write-Big([string]$Text, [string]$Color = 'White') {
    $up = $Text.ToUpperInvariant()
    $rows = @('', '', '', '', '')
    foreach ($ch in $up.ToCharArray()) {
        $g = $Glyphs[[string]$ch]
        if ($null -eq $g) { $g = $Glyphs[' '] }
        $parts = $g -split '\|'
        for ($i = 0; $i -lt 5; $i++) { $rows[$i] += $parts[$i] + ' ' }
    }
    Write-Host ''
    if ($rows[0].Length + 3 -gt (Get-Width)) {
        Write-Host ('  ' + $up) -ForegroundColor $Color
    } else {
        $block = [string][char]0x2588
        foreach ($r in $rows) { Write-Host ('  ' + $r.Replace('#', $block).TrimEnd()) -ForegroundColor $Color }
    }
    Write-Host ''
}

function Write-Wrap([string]$Text, [string]$Color = 'Gray', [string]$Indent = '  ') {
    $max = [Math]::Min((Get-Width) - $Indent.Length - 2, 92)
    $line = ''
    foreach ($word in ($Text -split '\s+')) {
        if ($word -eq '') { continue }
        if ($line.Length -gt 0 -and ($line.Length + 1 + $word.Length) -gt $max) {
            Write-Host ($Indent + $line) -ForegroundColor $Color
            $line = $word
        } elseif ($line.Length -gt 0) {
            $line += ' ' + $word
        } else {
            $line = $word
        }
    }
    if ($line.Length -gt 0) { Write-Host ($Indent + $line) -ForegroundColor $Color }
}

function Show-Header([string]$Where) {
    Clear-Screen
    Write-Host ''
    Write-Host '  WAND TRAINING' -ForegroundColor Cyan -NoNewline
    Write-Host ('     session ' + $SessionName + '     ') -ForegroundColor DarkCyan -NoNewline
    if ($script:IrOff) {
        Write-Host ' INFRARED OFF ' -ForegroundColor White -BackgroundColor DarkRed
    } else {
        Write-Host 'infrared tip: recording' -ForegroundColor DarkGreen
    }
    if ($script:Wand -eq 'none') { Write-Host '  NO WAND: hand only' -ForegroundColor Yellow }
    Write-Host ('  ' + ('-' * [Math]::Min((Get-Width) - 4, 76))) -ForegroundColor DarkGray
    if ($Where) { Write-Host ('  ' + $Where) -ForegroundColor White }
}

function Wait-Ms([int]$Ms) {
    $m = [int][Math]::Max(1, [Math]::Round($Ms / $Fast))
    Start-Sleep -Milliseconds $m
}

function Get-ScaledSeconds([double]$Secs) {
    return [int][Math]::Max(1, [Math]::Ceiling($Secs / $Fast))
}

function Invoke-Beep([int]$Freq, [int]$Ms) {
    if ($NoBeep) { return }
    try { [Console]::Beep($Freq, $Ms) } catch { }
}

# ------------------------------------------------------------------ input

function Clear-InputBuffer {
    if ($InputRedirected) { return }
    try { $Host.UI.RawUI.FlushInputBuffer() } catch { }
}

function Read-Answer([string]$Prompt) {
    Clear-InputBuffer      # keys pressed during a take must not start the next one
    if ($InputRedirected) {
        Write-Host ($Prompt + ': ') -NoNewline -ForegroundColor White
        $line = [Console]::In.ReadLine()
        if ($null -eq $line) { throw 'END-OF-INPUT' }
        Write-Host $line
        return $line.Trim()
    }
    $a = Read-Host $Prompt
    if ($null -eq $a) { return '' }
    return $a.Trim()
}

# Reads until the answer is one of $Valid ('' = just ENTER); returns it in lower case (first letter only).
function Read-Choice([string]$Prompt, [string[]]$Valid) {
    while ($true) {
        Write-Host ''
        $a = (Read-Answer $Prompt).ToLowerInvariant()
        if ($a.Length -gt 1) { $a = $a.Substring(0, 1) }
        if ($Valid -contains $a) { return $a }
        $shown = @()
        foreach ($v in $Valid) { if ($v -eq '') { $shown += 'ENTER' } else { $shown += $v } }
        Write-Host ('  Please type one of: ' + ($shown -join ', ')) -ForegroundColor Yellow
    }
}

function Wait-Enter([string]$Prompt = '') {
    if ($Prompt -eq '') {
        if ($script:InRun) { $Prompt = '  Press ENTER to go on' } else { $Prompt = '  Press ENTER to go back to the menu' }
    }
    Write-Host ''
    $null = Read-Answer $Prompt
}

# ------------------------------------------------------------------ Windows console helpers

$NativeCode = @'
using System;
using System.Runtime.InteropServices;
public static class WandTrainingConsole {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FontInfo {
        public int Size; public int Font; public short X; public short Y; public int Family; public int Weight;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Face;
    }
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr GetStdHandle(int which);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool SetCurrentConsoleFontEx(IntPtr handle, bool maximumWindow, ref FontInfo info);
    [DllImport("kernel32.dll")] private static extern IntPtr GetConsoleWindow();
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("kernel32.dll")] private static extern bool GetConsoleMode(IntPtr handle, out uint mode);
    [DllImport("kernel32.dll")] private static extern bool SetConsoleMode(IntPtr handle, uint mode);
    [DllImport("kernel32.dll")] private static extern bool SetConsoleCtrlHandler(IntPtr handler, bool add);

    public static bool BigFont(int height) {
        FontInfo info = new FontInfo();
        info.Size = Marshal.SizeOf(typeof(FontInfo));
        info.Font = 0; info.X = 0; info.Y = (short)height; info.Family = 54; info.Weight = 400; info.Face = "Consolas";
        return SetCurrentConsoleFontEx(GetStdHandle(-11), false, ref info);
    }
    public static bool Maximize() {
        IntPtr window = GetConsoleWindow();
        return window != IntPtr.Zero && ShowWindow(window, 3);
    }
    // A click into the window must not freeze the output (quick edit selects text and stops the program).
    public static bool QuickEditOff() {
        IntPtr input = GetStdHandle(-10);
        uint mode;
        if (!GetConsoleMode(input, out mode)) return false;
        return SetConsoleMode(input, (mode & ~0x0040u) | 0x0080u);
    }
    // While the recorder's own console gets its Ctrl+C: this process ignores Ctrl+C (in case it shares it).
    public static bool IgnoreCtrlC(bool ignore) { return SetConsoleCtrlHandler(IntPtr.Zero, ignore); }
}
'@

function Initialize-Native {
    if ($null -ne $script:Native) { return $script:Native }
    $script:Native = $false
    if (-not $OnWindows) { return $false }
    try {
        Add-Type -TypeDefinition $NativeCode -ErrorAction Stop
        $script:Native = $true
    } catch { }
    return $script:Native
}

function Initialize-Console {
    try { $Host.UI.RawUI.WindowTitle = 'Wand Training' } catch { }
    if (-not (Initialize-Native)) { return }
    try { $null = [WandTrainingConsole]::QuickEditOff() } catch { }
    if ($FontSize -gt 0 -and -not $OutputRedirected) {
        try { $null = [WandTrainingConsole]::BigFont($FontSize) } catch { }
        try { $null = [WandTrainingConsole]::Maximize() } catch { }
    }
}

# During a take nobody may stop the recorder by accident: Ctrl+C becomes an ordinary key in this console.
function Set-CtrlCAsInput([bool]$On) {
    if ($InputRedirected) { return }
    try { [Console]::TreatControlCAsInput = $On } catch { }
}

# Asks a recorder running in its own console window to stop cleanly, as Ctrl+C in that window would.
# A separate hidden powershell attaches to the recorder's console and sends the Ctrl+C there, so this
# console is never detached. On the Mac (tests) it is SIGINT.
function Send-CtrlC([int]$ProcessId) {
    if (-not $OnWindows) {
        try { & kill -s INT $ProcessId 2>$null } catch { }
        return
    }
    $helper = @'
Add-Type -Namespace WandTraining -Name CtrlC -MemberDefinition @"
[DllImport("kernel32.dll")] public static extern bool FreeConsole();
[DllImport("kernel32.dll")] public static extern bool AttachConsole(uint processId);
[DllImport("kernel32.dll")] public static extern bool SetConsoleCtrlHandler(System.IntPtr handler, bool add);
[DllImport("kernel32.dll")] public static extern bool GenerateConsoleCtrlEvent(uint ctrlEvent, uint processGroupId);
"@
[void][WandTraining.CtrlC]::FreeConsole()
if (-not [WandTraining.CtrlC]::AttachConsole(RECORDER_PID)) { exit 1 }
[void][WandTraining.CtrlC]::SetConsoleCtrlHandler([System.IntPtr]::Zero, $true)
if (-not [WandTraining.CtrlC]::GenerateConsoleCtrlEvent(0, 0)) { exit 2 }
exit 0
'@
    $code = $helper.Replace('RECORDER_PID', [string]$ProcessId)
    $encoded = [Convert]::ToBase64String([System.Text.Encoding]::Unicode.GetBytes($code))
    $native = Initialize-Native
    try {
        if ($native) { $null = [WandTrainingConsole]::IgnoreCtrlC($true) }
        $h = Start-Process -FilePath 'powershell.exe' -WindowStyle Hidden -PassThru `
            -ArgumentList ('-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand ' + $encoded)
        $null = $h.Handle
        $null = $h.WaitForExit(20000)
        Start-Sleep -Milliseconds 300
    } catch {
    } finally {
        if ($native) { $null = [WandTrainingConsole]::IgnoreCtrlC($false) }
    }
}

# One command-line string for Start-Process (which joins -ArgumentList without quoting): each argument is
# quoted the way CommandLineToArgvW / .NET read it back, so paths with spaces and the --meta value survive.
function ConvertTo-ArgLine([string[]]$Items) {
    $parts = @()
    foreach ($a in $Items) {
        if ($a -eq '') {
            $parts += '""'
        } elseif ($a -notmatch '[\s";&|<>^,()%!]') {
            $parts += $a
        } else {
            $s = $a -replace '(\\*)"', '$1$1\"'
            $s = $s -replace '(\\+)$', '$1$1'
            $parts += '"' + $s + '"'
        }
    }
    return ($parts -join ' ')
}

# ------------------------------------------------------------------ files, people, log

function Get-FreeFile([string]$Dir, [string]$Base) {
    $path = Join-Path $Dir ($Base + '.rec')
    $n = 2
    while (Test-Path -LiteralPath $path) {
        $path = Join-Path $Dir ('{0}-{1}.rec' -f $Base, $n)
        $n++
    }
    return $path
}

function Get-RelativeFile([string]$Path) {
    if (-not $Path -or -not (Test-Path -LiteralPath $Path)) { return '' }
    $full = [IO.Path]::GetFullPath($Path)
    $base = [IO.Path]::GetFullPath($SessionDir)
    if ($full.StartsWith($base, [StringComparison]::OrdinalIgnoreCase)) {
        return $full.Substring($base.Length).TrimStart([char[]]'\/').Replace('\', '/')
    }
    return $full
}

function Get-PersonNumbers {
    $nums = @()
    if (Test-Path -LiteralPath $SessionDir) {
        foreach ($d in @(Get-ChildItem -LiteralPath $SessionDir -Directory -ErrorAction SilentlyContinue)) {
            if ($d.Name -match '^p(\d+)$') { $nums += [int]$Matches[1] }
        }
    }
    return $nums
}

function Get-NextPersonId {
    $max = 0
    foreach ($n in @(Get-PersonNumbers)) { if ($n -gt $max) { $max = $n } }
    # A person whose folder was removed again (nothing recorded) still has rows in log.tsv: never reuse the number.
    foreach ($r in @(Read-Log)) {
        if ([string]$r.person -match '^p(\d+)$' -and [int]$Matches[1] -gt $max) { $max = [int]$Matches[1] }
    }
    return ('p{0:D2}' -f ($max + 1))
}

function New-PersonObject([string]$Id, [string]$Hand) {
    return @{ Id = $Id; Hand = $Hand; Dir = (Join-Path $SessionDir $Id) }
}

# The guided takes this person has a finished recording of: a log.tsv row with exit code 0 whose file is still
# there. A take cut short (window closed during the take: no row; recorder error: exit code not 0) does not count.
function Get-DoneTakes([hashtable]$P) {
    $done = @()
    foreach ($r in @(Read-Log)) {
        if ($r.person -ne $P.Id -or $r.exit -ne '0' -or -not $r.file) { continue }
        if (-not (Test-Path -LiteralPath (Join-Path $SessionDir $r.file))) { continue }
        if ($done -notcontains $r.take) { $done += $r.take }
    }
    return $done
}

function Get-FirstMissingTake([hashtable]$P) {
    $done = @(Get-DoneTakes $P)
    for ($i = 0; $i -lt $Takes.Count; $i++) {
        if ($done -notcontains $Takes[$i].Take) { return $i }
    }
    return -1
}

function Remove-EmptyPerson([hashtable]$P) {
    if (-not (Test-Path -LiteralPath $P.Dir)) { return }
    if (@(Get-ChildItem -LiteralPath $P.Dir -Force -ErrorAction SilentlyContinue).Count -eq 0) {
        Remove-Item -LiteralPath $P.Dir -Force -ErrorAction SilentlyContinue
        if ($script:Current -and $script:Current.Id -eq $P.Id) { $script:Current = $null }
    }
}

function New-Meta([string]$Person, [string]$Take, [string]$Gesture, [string]$Variant, [string]$Hand, [string]$Wand = '') {
    $pairs = @()
    $values = [ordered]@{ person = $Person; take = $Take; gesture = $Gesture; variant = $Variant; hand = $Hand; session = $SessionName; wand = $Wand }
    foreach ($k in $values.Keys) {
        $v = [string]$values[$k]
        if ($v -ne '') { $pairs += ($k + '=' + $v) }   # empty values are left out
    }
    return ($pairs -join ';')
}

# The columns of an existing log.tsv (a log started by an older console has no "wand" column: rows keep to it).
function Get-LogHeader {
    $first = $null
    try {
        $fs = New-Object System.IO.FileStream($LogPath, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]'ReadWrite, Delete')
        try { $first = (New-Object System.IO.StreamReader($fs)).ReadLine() } finally { $fs.Dispose() }
    } catch { }
    if (-not $first) { return $LogColumns }
    $cols = @($first.Split("`t") | ForEach-Object { $_.Trim() })
    if ($cols.Count -lt 2 -or $cols[0] -ne 'time') { return $LogColumns }
    return $cols
}

function Write-LogRow([hashtable]$Row) {
    $columns = $LogColumns
    if (-not (Test-Path -LiteralPath $LogPath)) {
        [IO.File]::WriteAllText($LogPath, (($LogColumns -join "`t") + "`n"), $Ascii)
    } else {
        $columns = @(Get-LogHeader)
    }
    $vals = @()
    foreach ($c in $columns) {
        $v = ''
        if ($Row.ContainsKey($c) -and $null -ne $Row[$c]) { $v = [string]$Row[$c] }
        $vals += ($v -replace '[\t\r\n]', ' ')
    }
    [IO.File]::AppendAllText($LogPath, (($vals -join "`t") + "`n"), $Ascii)
}

function Read-Log {
    if (-not (Test-Path -LiteralPath $LogPath)) { return @() }
    try { return @(Import-Csv -LiteralPath $LogPath -Delimiter "`t") } catch { return @() }
}

function Get-LoggedHand([string]$Id) {
    $hand = $null
    foreach ($r in @(Read-Log)) { if ($r.person -eq $Id -and $r.hand) { $hand = $r.hand } }
    return $hand
}

function Save-BridgeOutput([string[]]$ArgList, $Lines, $Code) {
    try {
        $sb = New-Object System.Text.StringBuilder
        $null = $sb.Append('==== ' + (Get-Date -Format 's') + '  exit ' + $Code + '  ' + (ConvertTo-ArgLine $ArgList) + "`r`n")
        foreach ($l in $Lines) { $null = $sb.Append([string]$l + "`r`n") }
        [IO.File]::AppendAllText($OutputLog, $sb.ToString(), $Ascii)
    } catch { }
}

# Number in a result: -1 means unknown and is written as an empty field.
function Format-Num($Value) {
    if ($null -eq $Value) { return '' }
    if ([double]$Value -lt 0) { return '' }
    return [string]$Value
}

function Get-Percent($Part, $Whole) {
    if ($null -eq $Part -or $null -eq $Whole) { return -1 }
    if ([double]$Whole -le 0 -or [double]$Part -lt 0) { return -1 }
    return [int][Math]::Round(100.0 * [double]$Part / [double]$Whole)
}

function ConvertTo-Long([string]$Text, [long]$Default) {
    $v = [long]0
    if ([long]::TryParse($Text, [ref]$v)) { return $v }
    return $Default
}

function ConvertTo-Dbl([string]$Text, [double]$Default) {
    $v = [double]0
    if ([double]::TryParse($Text, [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$v)) { return $v }
    return $Default
}

# ------------------------------------------------------------------ the recorder's output

function New-LineState([int]$Secs, [string]$GoText) {
    return @{
        Secs = $Secs; GoText = $GoText; Go = $false; Started = $false; InPlace = $false; Tape = ''; Quiet = ''; T0 = -1.0
        Lines = (New-Object System.Collections.Generic.List[string])
        Errors = (New-Object System.Collections.Generic.List[string])
    }
}

function Clear-StatusLine([hashtable]$State) {
    if ($State.InPlace) {
        Write-Host ("`r" + (' ' * ((Get-Width) - 1)) + "`r") -NoNewline
        $State.InPlace = $false
    }
}

function Get-PrettyGesture([string]$G) {
    $name = $G.Replace('_', ' ').ToUpperInvariant()
    if ($SpellNames.ContainsKey($G)) { return ($name + ' (' + $SpellNames[$G] + ')') }
    return $name
}

# Shows one line of the recorder's output in a friendly way (most lines are only kept for the log).
function Show-BridgeLine([string]$Line, [bool]$IsErr, [hashtable]$State) {
    if ($Line -match '^\[\s*([\d.]+)s\] sensor (\S+)\s+fps\s+[\d.]+\s+(.*?)\s+(wand \S+)') {
        $t = ConvertTo-Dbl $Matches[1] 0
        $sensorOk = ($Matches[2] -eq 'ok' -or $Matches[2] -eq 'replay')
        $seen = ($Matches[3] -ne 'no player')
        $wand = $Matches[4]
        $State.Started = $true
        # The recorder's clock starts with the program; its take starts with its first status line.
        if ($State.T0 -lt 0) { $State.T0 = $t }
        $t = [Math]::Max(0.0, $t - $State.T0)
        if (-not $State.Go -and $State.GoText -and $sensorOk) {   # GO only once the Kinect sends pictures
            $State.Go = $true
            Clear-StatusLine $State
            Write-Big $State.GoText Green
            Invoke-Beep 1200 300
        }
        $secsText = [string][int][Math]::Floor($t)
        if ($State.Secs -gt 0) { $secsText = $secsText + ' / ' + $State.Secs }
        Write-Host ("`r  REC ") -NoNewline -ForegroundColor White -BackgroundColor DarkRed
        Write-Host ('  ' + $secsText.PadRight(9) + ' s   ') -NoNewline -ForegroundColor White
        if (-not $sensorOk) { Write-Host 'NO KINECT PICTURES   ' -NoNewline -ForegroundColor Red }
        elseif ($seen) { Write-Host 'you are seen   ' -NoNewline -ForegroundColor Green }
        else { Write-Host 'NOBODY SEEN    ' -NoNewline -ForegroundColor Red }
        if ($wand -eq 'wand tracked') { Write-Host 'wand ok   ' -NoNewline -ForegroundColor Green }
        else { Write-Host 'wand -    ' -NoNewline -ForegroundColor DarkGray }
        if ($State.Tape -ne '') { Write-Host ('tape ' + $State.Tape + '    ') -NoNewline -ForegroundColor Cyan }
        $State.InPlace = $true
        return
    }
    if ($Line -match '^Recording the raw session') { $State.Started = $true; return }
    if ($Line -match '^ir tip: seen (\d+)% \(') { $State.Tape = $Matches[1] + ' %'; return }
    if ($Line -match '^ir tip: no player') { $State.Tape = '-'; return }
    if ($Line -match '^\[summary\]') { return }
    if ($Line -match '^\[\s*[\d.]+s\] spell \S+ \(([A-Za-z_]+),') {
        Clear-StatusLine $State
        Write-Host ('      heard: ' + (Get-PrettyGesture $Matches[1])) -ForegroundColor Green
        return
    }
    if ($Line -match '^\[\s*[\d.]+s\] cast_fail') {
        Clear-StatusLine $State
        Write-Host '      fizzle (not a clear spell)' -ForegroundColor DarkYellow
        return
    }
    if ($Line -match '^\[\s*[\d.]+s\] player \S+ appeared') {
        Clear-StatusLine $State
        Write-Host '      player seen' -ForegroundColor DarkGreen
        return
    }
    if ($Line -match '^\[\s*[\d.]+s\] player \S+ left') {
        Clear-StatusLine $State
        Write-Host '      player lost: step back in front of the Kinect' -ForegroundColor Yellow
        return
    }
    if ($Line -match '^\[\s*[\d.]+s\] sensor unavailable') {
        Clear-StatusLine $State
        Write-Host '      the Kinect stopped sending pictures' -ForegroundColor Red
        return
    }
    if ($State.Quiet -and $Line -match $State.Quiet) { return }
    if ($IsErr -or $Line -match '^(error|Error|Warning|warning)') {
        $State.Errors.Add($Line)
        Clear-StatusLine $State
        Write-Host ('      ' + $Line) -ForegroundColor Red
    }
}

# Runs the recorder in this console (the guided takes), shows its output live, returns its exit code and lines.
function Invoke-Recorder([string[]]$ArgList, [hashtable]$State) {
    $ErrorActionPreference = 'Continue'    # (local) a line on stderr must not stop the script
    $code = -1
    Set-CtrlCAsInput $true
    try {
        & $Exe @ArgList 2>&1 | ForEach-Object {
            if ($_ -is [System.Management.Automation.ErrorRecord]) {
                $text = [string]$_.Exception.Message
                $err = $true
            } else {
                $text = [string]$_
                $err = $false
            }
            $State.Lines.Add($text)
            Show-BridgeLine $text $err $State
        } | Out-Null
        $code = $LASTEXITCODE
    } catch {
        $State.Lines.Add('error: ' + $_.Exception.Message)
        $State.Errors.Add('error: ' + $_.Exception.Message)
        $code = -1
    } finally {
        Set-CtrlCAsInput $false
    }
    Clear-StatusLine $State
    if ($null -eq $code) { $code = -1 }
    Save-BridgeOutput $ArgList $State.Lines $code
    return [int]$code
}

# Numbers of a finished run: from the bridge's "[summary]" line, else from its ordinary lines.
function Read-Result([hashtable]$State, [int]$Code) {
    $r = @{
        Exit = $Code; Forced = $false; Frames = -1; PlayerFrames = -1; TapeSeen = -1; TapeLooked = -1; WandLength = 0.0
        Spells = -1; Fizzles = -1; Summary = $false; Heard = @{}; Errors = $State.Errors
    }
    $spellLines = 0; $failLines = 0; $saved = -1; $tracked = -1; $nobody = $false; $irSeen = -1; $irLooked = -1; $irLen = 0.0
    foreach ($line in $State.Lines) {
        if ($line -match '^\[summary\]\s*(.*)$') {
            $body = $Matches[1]
            $r.Summary = $true
            $fileAt = $body.IndexOf('file=')
            if ($fileAt -ge 0) { $body = $body.Substring(0, $fileAt) }
            foreach ($kv in ($body -split '\s+')) {
                if ($kv -notmatch '^([a-z_]+)=(.*)$') { continue }
                $k = $Matches[1]; $v = $Matches[2]
                if ($k -eq 'frames') { $r.Frames = ConvertTo-Long $v -1 }
                elseif ($k -eq 'player_frames') { $r.PlayerFrames = ConvertTo-Long $v -1 }
                elseif ($k -eq 'tape_seen') { $r.TapeSeen = ConvertTo-Long $v -1 }
                elseif ($k -eq 'tape_looked') { $r.TapeLooked = ConvertTo-Long $v -1 }
                elseif ($k -eq 'wand_length') { $r.WandLength = ConvertTo-Dbl $v 0 }
                elseif ($k -eq 'spells') { $r.Spells = ConvertTo-Long $v -1 }
                elseif ($k -eq 'fizzles') { $r.Fizzles = ConvertTo-Long $v -1 }
            }
        } elseif ($line -match '^\[\s*[\d.]+s\] spell \S+ \(([A-Za-z_]+),') {
            $g = $Matches[1]
            if ($r.Heard.ContainsKey($g)) { $r.Heard[$g] = $r.Heard[$g] + 1 } else { $r.Heard[$g] = 1 }
            $spellLines++
        } elseif ($line -match '^\[\s*[\d.]+s\] cast_fail') {
            $failLines++
        } elseif ($line -match '^Saved (\d+) frames to ') {
            $saved = ConvertTo-Long $Matches[1] -1
        } elseif ($line -match '^A player was tracked in (\d+) of (\d+) frames') {
            $tracked = ConvertTo-Long $Matches[1] -1
        } elseif ($line -match 'nobody was tracked in any frame') {
            $nobody = $true
        } elseif ($line -match "^ir tip: seen in \d+% of the player's frames \((\d+) of (\d+)\)") {
            $irSeen = ConvertTo-Long $Matches[1] -1
            $irLooked = ConvertTo-Long $Matches[2] -1
            if ($line -match 'wand length ([\d.]+) m') { $irLen = ConvertTo-Dbl $Matches[1] 0 }
        }
    }
    if (-not $r.Summary) {
        $r.Frames = $saved
        if ($tracked -ge 0) { $r.PlayerFrames = $tracked } elseif ($nobody) { $r.PlayerFrames = 0 }
        $r.TapeSeen = $irSeen
        $r.TapeLooked = $irLooked
        $r.WandLength = $irLen
    }
    if ($r.Spells -lt 0) { $r.Spells = $spellLines }
    if ($r.Fizzles -lt 0) { $r.Fizzles = $failLines }
    return $r
}

# Frames, frames with a body and the tip records, counted in the recording itself: for a recorder that printed
# no [summary] (stopped the hard way).
function Measure-RecFile([string]$Path, [hashtable]$Res) {
    if (-not $Path -or -not (Test-Path -LiteralPath $Path)) { return }
    $frames = 0; $bodies = 0; $looked = 0; $seen = 0; $irOn = $false
    try {
        foreach ($l in [IO.File]::ReadLines($Path)) {
            if ($l.Length -eq 0) { continue }
            if ($l[0] -eq '#') {
                if ($l.StartsWith('#ir ')) {
                    $looked++
                    $t = $l.Split(' ')
                    if ($t.Count -gt 2 -and $t[2] -eq '1') { $seen++ }
                } elseif ($l.StartsWith('# ir_tip=on')) {
                    $irOn = $true
                }
                continue
            }
            $frames++
            $t = $l.Split(' ')
            if ($t.Count -gt 2 -and $t[2] -ne '0') { $bodies++ }
        }
    } catch {
        return
    }
    $Res.Frames = $frames
    $Res.PlayerFrames = $bodies
    if ($irOn) { $Res.TapeSeen = $seen; $Res.TapeLooked = $looked } else { $Res.TapeSeen = 0; $Res.TapeLooked = 0 }
}

# A take in which the Kinect stalled: frames for less than 60 % of its length (the Kinect sends 30 a second).
function Test-Stalled([hashtable]$Res) {
    if ($Res.Exit -ne 0 -or -not $Res.ContainsKey('Secs')) { return $false }
    if ($Res.Secs -le 0 -or $Res.Frames -lt 0) { return $false }
    return ($Res.Frames -lt 18 * $Res.Secs)
}

function Show-StallWarning([hashtable]$Res) {
    if (-not (Test-Stalled $Res)) { return $false }
    Write-Host ('  The Kinect sent pictures for only about ' + [int][Math]::Round($Res.Frames / 30.0) + ' of ' + $Res.Secs + ' s (it stalled). Record it again: r (recommended).') -ForegroundColor Red
    return $true
}

function Get-HeardText([hashtable]$Res) {
    $parts = @()
    foreach ($g in $SpellGestures) {
        if ($Res.Heard.ContainsKey($g)) { $parts += ('{0} x{1}' -f $g, $Res.Heard[$g]) }
    }
    foreach ($g in @($Res.Heard.Keys | Sort-Object)) {
        if ($SpellGestures -notcontains $g) { $parts += ('{0} x{1}' -f $g, $Res.Heard[$g]) }
    }
    if ($Res.Fizzles -gt 0) { $parts += ('fizzle x{0}' -f $Res.Fizzles) }
    if ($parts.Count -eq 0) { return 'nothing' }
    return ($parts -join ', ')
}

function Show-RecorderError([hashtable]$Res) {
    Write-Host ('  The recorder stopped with an error (code ' + $Res.Exit + ').') -ForegroundColor Red
    $shown = 0
    foreach ($e in $Res.Errors) {
        if ($shown -ge 4) { break }
        Write-Wrap $e Red '    '
        $shown++
    }
    $all = ($Res.Errors -join ' ')
    if ($all -match 'No frames were recorded' -or $Res.Exit -eq 1) {
        Write-Wrap 'Is the Kinect plugged in (USB and power) with its light on? Then try again.' Yellow
    } elseif ($Res.Exit -eq 2) {
        Write-Wrap 'The recorder did not accept its command line: a setup problem (an old recorder?). The details are in bridge-output.txt in the session folder.' Yellow
    }
}

# One line about a finished take: seen %, tape %, what the recognizer heard; returns $true if seen < 50 %.
function Show-ResultLine([string]$Label, [hashtable]$Res, [string]$IrMode) {
    if ($Res.Exit -ne 0 -and -not $Res.Forced) {
        Write-Host ('  ' + $Label + ': not recorded.') -ForegroundColor Red
        Show-RecorderError $Res
        return $false
    }
    $seen = Get-Percent $Res.PlayerFrames $Res.Frames
    $tape = Get-Percent $Res.TapeSeen $Res.TapeLooked
    Write-Host ('  ' + $Label + ':  ') -NoNewline -ForegroundColor White
    if ($seen -lt 0) { Write-Host 'seen ?   ' -NoNewline -ForegroundColor DarkGray }
    elseif ($seen -lt 50) { Write-Host ('seen ' + $seen + ' %   ') -NoNewline -ForegroundColor Red }
    else { Write-Host ('seen ' + $seen + ' %   ') -NoNewline -ForegroundColor Green }
    if ($IrMode -ne 'off' -and [string]$Res['Wand'] -ne 'none') {
        if ($tape -ge 0) { Write-Host ('tape ' + $tape + ' %   ') -NoNewline -ForegroundColor Cyan }
        elseif ($Res.TapeLooked -eq 0 -and $Res.PlayerFrames -gt 30) { Write-Host 'tape: NO INFRARED PICTURES   ' -NoNewline -ForegroundColor Yellow }
        else { Write-Host 'tape -   ' -NoNewline -ForegroundColor DarkGray }
    }
    Write-Host ('heard: ' + (Get-HeardText $Res)) -ForegroundColor White
    return ($seen -ge 0 -and $seen -lt 50)
}

# ------------------------------------------------------------------ one recording (takes, tape check, empty room)

function Show-Countdown([hashtable]$Spec, [int]$From) {
    for ($n = $From; $n -ge 1; $n--) {
        Show-TakeTop $Spec
        if ($Spec.Delay -gt 0) { Write-Host '  WALK OUT OF VIEW NOW' -ForegroundColor Yellow }
        Write-Big ([string]$n) Yellow
        if ($n -le 3) {
            Invoke-Beep 800 150
            Wait-Ms 850
        } else {
            Wait-Ms 1000
        }
    }
}

function Show-TakeTop([hashtable]$Spec) {
    Show-Header $Spec.Where
    Write-Big $Spec.Title Yellow
    Write-Wrap $Spec.Text White
}

function Set-IrOff {
    $script:IrOff = $true
    # the window starts a new console for each run: ir-off.txt keeps "infrared off" for its next runs
    # (reopening the window deletes it; the text menu keeps it in memory only and tries again when reopened)
    try { [IO.File]::WriteAllText((Join-Path $SessionDir 'ir-off.txt'), (Get-Date -Format s), $Ascii) } catch { }
}

# The infrared did not start (exit code 4): say so clearly. Returns $true to record the take again.
function Show-IrOffMessage([hashtable]$Res, [string]$Then, [bool]$Ask) {
    Show-Header ''
    Write-Big 'NO INFRARED' Red
    Write-Wrap "The Kinect's infrared picture did not start, so the tip of the wand cannot be recorded." White
    foreach ($e in $Res.Errors) { Write-Wrap $e DarkGray '    ' }
    Write-Host ''
    Write-Wrap $Then Yellow
    Write-Wrap 'Everything else in this session is recorded WITHOUT infrared too (the top line shows INFRARED OFF). To try the infrared again later, close this window and open Wand Training again.' Gray
    if (-not $Ask) { return $false }
    $a = Read-Choice '  ENTER = record it again now, without infrared    q = back' @('', 'q')
    return ($a -eq '')
}

# Records one take with the recorder's "record" command; repeats it without infrared after exit code 4.
# $Spec: Take Gesture Variant Secs Title Text Person Hand Dir FileBase Delay Where GoText
function Invoke-Take([hashtable]$Spec) {
    $from = 3
    if ($Spec.Delay -gt 0) { $from = $Spec.Delay }
    while ($true) {
        if ($script:IrOff) { $ir = 'off' } else { $ir = 'record' }
        if (-not (Test-Path -LiteralPath $Exe)) {
            $state = New-LineState 0 ''
            $state.Errors.Add('The recorder is missing: ' + $Exe)
            return (Read-Result $state -1)
        }
        $secs = Get-ScaledSeconds $Spec.Secs
        $base = $Spec.FileBase
        if ($base -eq '') { $base = $Spec.Take + '-' + (Get-Date -Format 'HHmmss') }
        $file = Get-FreeFile $Spec.Dir $base
        $meta = New-Meta $Spec.Person $Spec.Take $Spec.Gesture $Spec.Variant $Spec.Hand ([string]$Spec['Wand'])
        $argList = @('record', $file, '--label', $Spec.Gesture, '--seconds', [string]$secs, '--skip-mic-check', '--swipe-from-rest', '--meta', $meta)
        if ($ir -eq 'record') { $argList += '--ir-record' }
        if ($Spec.Hand -eq 'left') { $argList += '--left-handed' }

        Show-Countdown $Spec $from
        Show-TakeTop $Spec
        Write-Host '  Starting the Kinect ...' -ForegroundColor DarkGray
        $state = New-LineState $secs $Spec.GoText
        if ($Spec.Gesture -eq 'empty') { $state.Quiet = 'nobody was tracked|^Stand 1-3' }   # wanted in an empty room
        $code = Invoke-Recorder $argList $state
        Invoke-Beep 600 400
        $res = Read-Result $state $code
        if (-not $res.Summary -and ($res.Frames -lt 0 -or $res.PlayerFrames -lt 0)) { Measure-RecFile $file $res }
        $res.Ir = $ir
        $res.File = $file
        $res.Secs = $secs
        $res.Wand = [string]$Spec['Wand']
        Write-LogRow @{
            time = (Get-Date -Format 's'); person = $Spec.Person; take = $Spec.Take; gesture = $Spec.Gesture
            variant = $Spec.Variant; hand = $Spec.Hand; ir_mode = $ir; seconds = $secs; exit = $code
            frames = (Format-Num $res.Frames); player_frames = (Format-Num $res.PlayerFrames)
            tape_seen = (Format-Num $res.TapeSeen); tape_looked = (Format-Num $res.TapeLooked)
            spells = (Format-Num $res.Spells); fizzles = (Format-Num $res.Fizzles); file = (Get-RelativeFile $file)
            wand = [string]$Spec['Wand']
        }
        if ($code -eq 4 -and $ir -ne 'off') {
            Set-IrOff
            if ($Spec.Gesture -eq 'tapecheck') {
                $null = Show-IrOffMessage $res 'Without infrared the tape cannot be checked, so the tape check is not repeated.' $false
                Wait-Enter
                return $res
            }
            $again = Show-IrOffMessage $res 'This take is recorded again WITHOUT the tip.' $true
            if (-not $again) { return $res }
            continue
        }
        return $res
    }
}

# ------------------------------------------------------------------ leftovers

# Processes with these names on this console's own desktop (Windows session). Programs started over ssh, such as
# class-eval.sh's "KinectRecorder eval" or the ML export's "segments", run in session 0 and are left alone.
function Get-OwnProcesses([string[]]$Names) {
    $own = @()
    foreach ($p in @(Get-Process -Name $Names -ErrorAction SilentlyContinue)) {
        $sid = $null
        try { $sid = $p.SessionId } catch { }
        if ($null -eq $script:MySession -or $null -eq $sid -or $sid -eq $script:MySession) { $own += $p }
    }
    return $own
}

function Stop-Leftovers {
    $names = [ordered]@{ KinectRecorder = 'a recorder left running'; WandBridge = 'the game''s Kinect bridge'; WandArena = 'the game' }
    $stopped = $false
    foreach ($n in $names.Keys) {
        $procs = @(Get-OwnProcesses @($n))
        if ($procs.Count -gt 0) {
            Write-Host ('  Stopping ' + $names[$n] + ' (' + $n + '), it was still running ...') -ForegroundColor Yellow
            foreach ($p in $procs) { try { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue } catch { } }
            $stopped = $true
        }
    }
    if ($stopped) {
        for ($i = 0; $i -lt 20; $i++) {
            $left = @(Get-OwnProcesses @($names.Keys))
            if ($left.Count -eq 0) { break }
            Start-Sleep -Milliseconds 250
        }
        Wait-Ms 1200
    }
}

# ------------------------------------------------------------------ menu actions

function Read-Hand {
    Write-Host ''
    Write-Host '  Which hand holds the wand?' -ForegroundColor White
    $a = Read-Choice '  R = right    L = left    (ENTER = right)    q = back' @('', 'r', 'l', 'q')
    if ($a -eq 'q') { return $null }
    if ($a -eq 'l') { return 'left' }
    return 'right'
}

function Start-TapeCheck([string]$PresetHand = '') {
    $text = 'The person with the wand stands about 2 m in front of the Kinect, holds the wand at the end WITHOUT tape, and casts a few spells: thrust, circle, zigzag, swipe up.'
    while ($true) {
        Show-Header 'Tape check (start of the session)'
        Write-Big 'TAPE CHECK' Cyan
        Write-Wrap 'Is the tape on the wand seen by the Kinect?' White
        Write-Wrap $text White
        Write-Host ('  {0} seconds.' -f (Get-ScaledSeconds 30)) -ForegroundColor DarkGray
        if ($script:IrOff) {
            Write-Host ''
            Write-Wrap 'The infrared is OFF in this session, so the tape cannot be seen. Close and reopen Wand Training to try the infrared again.' Red
        }
        if ($PresetHand -ne '') {
            $a = Read-Choice ('  ENTER = start (' + $PresetHand + ' hand)    q = stop') @('', 'q')
            if ($a -eq 'q') { return 'quit' }
            $hand = $PresetHand
        } else {
            $a = Read-Choice '  ENTER = start (right hand)    l = start, left hand    q = menu' @('', 'l', 'q')
            if ($a -eq 'q') { return }
            $hand = 'right'
            if ($a -eq 'l') { $hand = 'left' }
        }
        Stop-Leftovers
        $spec = @{
            Take = 'tapecheck'; Gesture = 'tapecheck'; Variant = ''; Secs = 30; Title = 'TAPE CHECK'; Text = $text
            Person = ''; Hand = $hand; Dir = $SessionDir; FileBase = ''; Delay = 0; Where = 'Tape check'; GoText = 'GO!'; Wand = 'tip'
        }
        $res = Invoke-Take $spec

        Show-Header 'Tape check: result'
        if ($res.Exit -ne 0) {
            Write-Host ''
            if ($res.Exit -ne 4) { Show-RecorderError $res }
            else { Write-Wrap 'No infrared in this session, so the tape cannot be checked.' Red }
        } else {
            $seen = Get-Percent $res.PlayerFrames $res.Frames
            $tape = Get-Percent $res.TapeSeen $res.TapeLooked
            if ($res.Ir -eq 'off') {
                Write-Host ''
                Write-Wrap 'No infrared in this session, so the tape cannot be checked.' Red
            } elseif ($tape -lt 0 -and $res.PlayerFrames -gt 0) {
                Write-Host ''
                Write-Wrap 'The person was seen, but the Kinect sent no infrared pictures of the wand hand, so the tape could not be looked for. Check again; if it stays like this, the infrared is not working today.' Yellow
            } elseif ($tape -lt 0) {
                Write-Host ''
                Write-Wrap 'Nobody was seen, so the tape could not be checked. Stand about 2 m in front of the Kinect, facing it.' Red
            } else {
                $color = 'Green'
                if ($tape -lt 40) { $color = 'Red' } elseif ($tape -lt 70) { $color = 'Yellow' }
                Write-Big ('TAPE ' + $tape + '%') $color
                if ($tape -ge 70) {
                    Write-Wrap 'Good: the tape is seen well.' Green
                } elseif ($tape -ge 40) {
                    Write-Wrap 'The tape is seen only part of the time. Point the taped end toward the Kinect more, keep your fingers off the tape, and check that the tape is clean and wrapped all round.' Yellow
                } else {
                    Write-Wrap 'The tape is hardly seen. Check that the tape is clean and wrapped all round the last 5-10 cm with the cap on the end, keep your fingers off it, and point the taped end toward the Kinect.' Red
                }
                if ($res.WandLength -gt 0) {
                    Write-Host ('  Wand length (hand to tape): {0} m' -f $res.WandLength.ToString('0.00', [Globalization.CultureInfo]::InvariantCulture)) -ForegroundColor White
                }
            }
            if ($seen -ge 0) { Write-Host ('  The person was seen in ' + $seen + ' % of the frames.') -ForegroundColor Gray }
            Write-Host ('  The recognizer heard: ' + (Get-HeardText $res)) -ForegroundColor Gray
            $null = Show-StallWarning $res
        }
        if ($script:InRun) { $a = Read-Choice '  ENTER = go on    r = check again' @('', 'r') }
        else { $a = Read-Choice '  ENTER = back to the menu    r = check again' @('', 'r') }
        if ($a -ne 'r') { return }
    }
}

function Start-EmptyRoom {
    $text = 'Nobody in front of the Kinect: it records what the empty room looks like. After ENTER you have 8 seconds to walk out of view (also from the sides). Stay out until the low beep at the end.'
    while ($true) {
        Show-Header 'Empty room (start of the session)'
        Write-Big 'EMPTY ROOM' Cyan
        Write-Wrap $text White
        Write-Host ('  {0} seconds of recording.' -f (Get-ScaledSeconds 15)) -ForegroundColor DarkGray
        if ($script:InRun) {
            $a = Read-Choice '  ENTER = start    q = stop' @('', 'q')
            if ($a -eq 'q') { return 'quit' }
        } else {
            $a = Read-Choice '  ENTER = start    q = menu' @('', 'q')
            if ($a -eq 'q') { return }
        }
        Stop-Leftovers
        $spec = @{
            Take = 'empty'; Gesture = 'empty'; Variant = ''; Secs = 15; Title = 'EMPTY ROOM'; Text = $text
            Person = ''; Hand = 'right'; Dir = $SessionDir; FileBase = ''; Delay = 8; Where = 'Empty room'; GoText = 'RECORDING'; Wand = ''
        }
        $res = Invoke-Take $spec
        Show-Header 'Empty room: result'
        Write-Host ''
        if ($res.Exit -ne 0) {
            Show-RecorderError $res
        } else {
            $seen = Get-Percent $res.PlayerFrames $res.Frames
            if ($seen -lt 0) {
                Write-Host '  Recorded.' -ForegroundColor Green
            } elseif ($seen -le 10) {
                Write-Big 'GOOD' Green
                Write-Host ('  Nobody was seen (' + $seen + ' % of the frames). The empty room is recorded.') -ForegroundColor Green
            } else {
                Write-Host ('  Somebody was seen in ' + $seen + ' % of the frames, but the room should be empty.') -ForegroundColor Yellow
                Write-Host '  Record it again (r), with everybody out of view.' -ForegroundColor Yellow
            }
            $null = Show-StallWarning $res
        }
        if ($script:InRun) { $a = Read-Choice '  ENTER = go on    r = record again' @('', 'r') }
        else { $a = Read-Choice '  ENTER = back to the menu    r = record again' @('', 'r') }
        if ($a -ne 'r') { return }
    }
}

function Show-LastBox($Last) {
    if ($null -eq $Last) { return }
    Write-Host ''
    if ($Last.Skipped) {
        Write-Host ('  Last take (' + $Last.Take + '): skipped') -ForegroundColor DarkGray
        return
    }
    $low = Show-ResultLine ('Last take (' + $Last.Take + ')') $Last.Res $Last.Res.Ir
    if ($low) {
        Write-Host '  You were seen in less than half of the frames. Stand about 2 m in front of the Kinect,' -ForegroundColor Red
        Write-Host '  facing it, and record it again: r (recommended).' -ForegroundColor Red
    } elseif ($Last.Res.Exit -ne 0 -and $Last.Res.Exit -ne 4) {
        Write-Host '  Try it again with ENTER, or skip it with s.' -ForegroundColor Yellow
    }
    $null = Show-StallWarning $Last.Res
}

function Show-TakeScreen([hashtable]$P, [hashtable]$T, [int]$Index, $Last, [int]$Count = 0) {
    if ($Count -le 0) { $Count = $Takes.Count }
    $spec = @{ Where = ('Person {0} ({1} hand)     take {2} of {3}' -f $P.Id, $P.Hand, ($Index + 1), $Count); Title = $T.Title; Text = $T.Text }
    Show-TakeTop $spec
    if ($script:Wand -eq 'none') { Write-Wrap 'No wand: do the same movements with your empty hand, as if you were holding the wand.' Yellow }
    Write-Host ''
    Write-Host ('  {0} seconds.  Stand about 2 m in front of the Kinect, facing it, and keep still until GO.' -f (Get-ScaledSeconds $T.Secs)) -ForegroundColor DarkGray
    Show-LastBox $Last
}

# The guided takes of one person (all of them, or the list $List), from take $Start.
# Returns 'menu' (done), 'quit' (q) or 'practice'.
function Invoke-PersonTakes([hashtable]$P, [int]$Start, $List = $null) {
    $Takes = $List
    if ($null -eq $Takes) { $Takes = $script:Takes }
    $menuWord = 'menu'
    if ($script:InRun) { $menuWord = 'stop' }
    $i = $Start
    $last = $null
    while ($true) {
        if ($i -ge $Takes.Count) {
            Show-Header ('Person {0} ({1} hand)' -f $P.Id, $P.Hand)
            Write-Big 'THANK YOU!' Green
            Write-Host ('  Person ' + $P.Id + ' is done. What was recorded:') -ForegroundColor White
            Write-Host ''
            foreach ($t in $Takes) {
                $row = $null
                foreach ($r in @(Read-Log)) { if ($r.person -eq $P.Id -and $r.take -eq $t.Take -and $r.exit -eq '0' -and $r.file) { $row = $r } }
                if ($null -eq $row) {
                    Write-Host ('    {0,-13} -' -f $t.Take) -ForegroundColor DarkGray
                } else {
                    $seen = Get-Percent (ConvertTo-Long $row.player_frames -1) (ConvertTo-Long $row.frames -1)
                    $seenText = '?'
                    if ($seen -ge 0) { $seenText = [string]$seen + ' %' }
                    Write-Host ('    {0,-13} seen {1,-6} spells {2}, fizzles {3}   {4}' -f $t.Take, $seenText, $row.spells, $row.fizzles, $row.file) -ForegroundColor Gray
                }
            }
            Show-LastBox $last
            $lastTake = $Takes[$Takes.Count - 1].Take
            $endWord = 'back to the menu'
            if ($script:InRun) { $endWord = 'go on' }
            $a = Read-Choice ('  ENTER = ' + $endWord + '    r = redo the last take (' + $lastTake + ')    p = practice in the game now') @('', 'r', 'p')
            if ($a -eq 'r') { $i = $Takes.Count - 1; continue }
            if ($a -eq 'p') { return 'practice' }
            return 'menu'
        }
        $t = $Takes[$i]
        Show-TakeScreen $P $t $i $last $Takes.Count
        $prev = ''
        if ($i -gt 0) { $prev = '    r = redo the previous take (' + $Takes[$i - 1].Take + ')' }
        $a = Read-Choice ('  ENTER = start    s = skip' + $prev + '    q = ' + $menuWord) @('', 's', 'r', 'q')
        if ($a -eq 'q') { return 'quit' }
        if ($a -eq 's') {
            $last = @{ Take = $t.Take; Skipped = $true }
            $i++
            continue
        }
        if ($a -eq 'r') {
            if ($i -eq 0) {
                Write-Host '  There is no previous take yet.' -ForegroundColor Yellow
                Wait-Ms 1200
            } else {
                $i--
                $last = $null
            }
            continue
        }
        if (-not (Test-Path -LiteralPath $P.Dir)) { New-Item -ItemType Directory -Path $P.Dir -Force | Out-Null }
        $spec = @{
            Take = $t.Take; Gesture = $t.Gesture; Variant = $t.Variant; Secs = $t.Secs; Title = $t.Title; Text = $t.Text
            Person = $P.Id; Hand = $P.Hand; Dir = $P.Dir; FileBase = $t.Take; Delay = 0; GoText = 'GO!'; Wand = $script:Wand
            Where = ('Person {0} ({1} hand)     take {2} of {3}' -f $P.Id, $P.Hand, ($i + 1), $Takes.Count)
        }
        $res = Invoke-Take $spec
        $last = @{ Take = $t.Take; Skipped = $false; Res = $res }
        if ($res.Exit -eq 0) { $i++ }
    }
}

function Start-Person {
    $id = Get-NextPersonId
    $num = [int]$id.Substring(1)
    Show-Header ('New person: ' + $id)
    Write-Big ('PERSON ' + $num) Cyan
    Write-Wrap ('Welcome! No names here: you are person ' + $num + ' (' + $id + '). You will record 7 short takes, about 6-7 minutes in total.') White
    Write-Host ''
    Write-Wrap 'Stand about 2 m in front of the Kinect, facing it. Hold the wand at the end WITHOUT tape. Before each take: read the text, get into position, and press ENTER (or a friend presses it). Three beeps, then GO.' Gray
    Write-Host ''
    Write-Host '  Which hand holds the wand?' -ForegroundColor White
    Write-Host '  (To finish an earlier person instead, type their number: 3 = p03.)' -ForegroundColor DarkGray
    $hand = $null
    while ($null -eq $hand) {
        Write-Host ''
        $a = (Read-Answer '  R = right    L = left    (ENTER = right)    q = back').ToLowerInvariant()
        if ($a -eq 'q') { return }
        if ($a -eq '' -or $a -eq 'r') { $hand = 'right' }
        elseif ($a -eq 'l') { $hand = 'left' }
        elseif ($a -match '^p?\d{1,3}$') {
            $earlier = Resolve-EarlierPerson $a
            if ($earlier) { Resume-Person $earlier; return }
        } else {
            Write-Host '  Please type r, l, q or a number.' -ForegroundColor Yellow
        }
    }
    $P = New-PersonObject $id $hand
    Stop-Leftovers
    New-Item -ItemType Directory -Path $P.Dir -Force | Out-Null
    $script:Current = $P
    $next = Invoke-PersonTakes $P 0
    Remove-EmptyPerson $P
    if ($next -eq 'practice') { Start-Practice $P }
}

# 'p03' or '3' -> that person of this session (hand from log.tsv, else asked), or $null.
function Resolve-EarlierPerson([string]$Text) {
    if ($Text -notmatch '^p?(\d{1,3})$') { return $null }
    $id = 'p{0:D2}' -f [int]$Matches[1]
    $P = New-PersonObject $id 'right'
    if (-not (Test-Path -LiteralPath $P.Dir)) {
        Write-Host ('  There is no ' + $id + ' in this session yet.') -ForegroundColor Yellow
        return $null
    }
    $hand = Get-LoggedHand $id
    if (-not $hand) { $hand = Read-Hand; if ($null -eq $hand) { return $null } }
    $P.Hand = $hand
    return $P
}

# Menu C: the person of this run if their takes are not complete, else asks for a number.
function Select-ResumePerson {
    if ($script:Current -and (Get-FirstMissingTake $script:Current) -ge 0 -and (Test-Path -LiteralPath $script:Current.Dir)) {
        return $script:Current
    }
    Show-Header 'Continue an earlier person'
    Write-Host ''
    Write-Wrap 'Finish the guided takes of a person recorded earlier today (for example after Wand Training was closed).' White
    while ($true) {
        Write-Host ''
        $a = (Read-Answer '  Their number (3 = p03), or q = menu').ToLowerInvariant()
        if ($a -eq 'q' -or $a -eq '') { return $null }
        $P = Resolve-EarlierPerson $a
        if ($P) { return $P }
    }
}

function Resume-Person([hashtable]$P) {
    if ($null -eq $P) { return }
    $start = Get-FirstMissingTake $P
    if ($start -lt 0) {
        Show-Header ('Person ' + $P.Id)
        Write-Host ''
        Write-Host ('  ' + $P.Id + ' already has all ' + $Takes.Count + ' takes. Use 3 for the next person, or 4 to practise.') -ForegroundColor Green
        Wait-Enter
        return
    }
    $script:Current = $P
    Stop-Leftovers
    New-Item -ItemType Directory -Path $P.Dir -Force | Out-Null
    $next = Invoke-PersonTakes $P $start
    Remove-EmptyPerson $P
    if ($next -eq 'practice') { Start-Practice $P }
}

# ------------------------------------------------------------------ practice in the game

function Select-PracticePerson([string]$Where = 'Practice in the game', [string]$Big = 'PRACTICE',
                               [string]$Intro = 'The game opens in the practice arena: cast as many spells as you like. It is recorded, like the takes.',
                               [string]$Who = 'Who plays?') {
    Show-Header $Where
    Write-Big $Big Cyan
    Write-Wrap $Intro White
    $next = Get-NextPersonId
    Write-Host ''
    Write-Host ('  ' + $Who) -ForegroundColor White
    if ($script:Current) {
        Write-Host ('    ENTER    ' + $script:Current.Id + ' (' + $script:Current.Hand + ' hand), who was just recorded') -ForegroundColor White
        Write-Host ('    n        a new person (' + $next + ')') -ForegroundColor White
    } else {
        Write-Host ('    ENTER    a new person (' + $next + ')') -ForegroundColor White
    }
    Write-Host '    2        an earlier person by number (2 = p02)' -ForegroundColor White
    Write-Host '    q        back to the menu' -ForegroundColor White
    while ($true) {
        Write-Host ''
        $a = (Read-Answer '  Your choice').ToLowerInvariant()
        if ($a -eq 'q') { return $null }
        if ($a -eq '' -and $script:Current) { return $script:Current }
        if ($a -eq '' -or $a -eq 'n') {
            $hand = Read-Hand
            if ($null -eq $hand) { return $null }
            return (New-PersonObject $next $hand)
        }
        if ($a -match '^p?\d{1,3}$') {
            $P = Resolve-EarlierPerson $a
            if ($P) { return $P }
            continue
        }
        Write-Host '  Please type ENTER, n, q or a number.' -ForegroundColor Yellow
    }
}

function New-Tail([string[]]$Paths) {
    return @{ Paths = $Paths; Readers = @{}; Buffers = @{} }
}

# New complete lines from the redirected output files: a list of @(text, isErr).
function Read-Tail([hashtable]$Tail, [bool]$Final) {
    $out = New-Object System.Collections.ArrayList
    for ($k = 0; $k -lt $Tail.Paths.Count; $k++) {
        $path = $Tail.Paths[$k]
        if (-not $Tail.Readers.ContainsKey($path)) {
            try {
                $fs = New-Object System.IO.FileStream($path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]'ReadWrite, Delete')
                $Tail.Readers[$path] = New-Object System.IO.StreamReader($fs)
                $Tail.Buffers[$path] = ''
            } catch {
                continue
            }
        }
        $text = ''
        try { $text = $Tail.Readers[$path].ReadToEnd() } catch { $text = '' }
        $buf = $Tail.Buffers[$path] + $text
        $parts = $buf -split '\r?\n'
        $keep = $parts[$parts.Count - 1]
        for ($i = 0; $i -lt $parts.Count - 1; $i++) { $null = $out.Add(@($parts[$i], ($k -eq 1))) }
        if ($Final -and $keep -ne '') { $null = $out.Add(@($keep, ($k -eq 1))); $keep = '' }
        $Tail.Buffers[$path] = $keep
    }
    return ,$out
}

function Close-Tail([hashtable]$Tail) {
    foreach ($r in $Tail.Readers.Values) { try { $r.Dispose() } catch { } }
    $Tail.Readers = @{}
}

function Update-Tail([hashtable]$Tail, [hashtable]$State, [bool]$Final) {
    foreach ($item in (Read-Tail $Tail $Final)) {
        $State.Lines.Add([string]$item[0])
        if ($Final -and -not $item[1]) { continue }   # at the end only error lines are shown; all go to the log
        Show-BridgeLine ([string]$item[0]) ([bool]$item[1]) $State
    }
}

# Starts "run --record" in its own minimized window, its output going to temporary files.
function Start-PracticeRecorder([hashtable]$P, [string]$File, [string]$IrMode) {
    $meta = New-Meta $P.Id 'play' 'play' '' $P.Hand $script:Wand
    $argList = @('run', '--record', $File, '--seconds', [string]$PracticeMaxSeconds, '--skip-mic-check', '--swipe-from-rest', '--meta', $meta)
    if ($IrMode -eq 'record') { $argList += '--ir-record' } elseif ($IrMode -eq 'steer') { $argList += '--ir-tip' }
    if ($P.Hand -eq 'left') { $argList += '--left-handed' }
    $stamp = [string]$PID + '-' + (Get-Date -Format 'HHmmssfff')
    $tmp = [IO.Path]::GetTempPath()
    $outFile = Join-Path $tmp ('wand-training-' + $stamp + '-out.txt')
    $errFile = Join-Path $tmp ('wand-training-' + $stamp + '-err.txt')
    $sp = @{
        FilePath = $Exe; ArgumentList = (ConvertTo-ArgLine $argList); PassThru = $true
        RedirectStandardOutput = $outFile; RedirectStandardError = $errFile
        WorkingDirectory = (Split-Path -Parent $Exe)
    }
    if ($OnWindows) { $sp.WindowStyle = 'Minimized' }
    $rec = @{ Process = $null; Out = $outFile; Err = $errFile; Args = $argList; File = $File; Ir = $IrMode; Forced = $false
              State = (New-LineState 0 ''); Tail = (New-Tail @($outFile, $errFile)); Exit = $null; Start = (Get-Date) }
    Write-Host '  Starting the Kinect recorder (in its own small window) ...' -ForegroundColor DarkGray
    try {
        $rec.Process = Start-Process @sp
        $null = $rec.Process.Handle      # keeps the exit code readable later (Windows PowerShell)
    } catch {
        $rec.State.Errors.Add('error: could not start ' + $Exe + ': ' + $_.Exception.Message)
        $rec.Exit = -1
        return $rec
    }
    $deadline = (Get-Date).AddSeconds(20)
    while ((Get-Date) -lt $deadline) {
        Update-Tail $rec.Tail $rec.State $false
        if ($rec.State.Started) { break }
        if ($rec.Process.HasExited) { break }
        Start-Sleep -Milliseconds 200
    }
    if ($rec.Process.HasExited) {
        $null = $rec.Process.WaitForExit(5000)
        Start-Sleep -Milliseconds 200
        Update-Tail $rec.Tail $rec.State $true
        $rec.Exit = $rec.Process.ExitCode
        if ($null -eq $rec.Exit) { $rec.Exit = -1 }
    }
    Clear-StatusLine $rec.State
    return $rec
}

function Stop-PracticeRecorder([hashtable]$Rec) {
    $p = $Rec.Process
    if ($null -eq $p) { return }
    if (-not $p.HasExited) {
        Write-Host '  Stopping the recorder ...' -ForegroundColor DarkGray
        Send-CtrlC $p.Id
        if (-not $p.WaitForExit(15000)) {
            Write-Host '  The recorder did not stop by itself, so it is stopped the hard way (the recording is kept).' -ForegroundColor Yellow
            try { $p.Kill() } catch { }
            $null = $p.WaitForExit(5000)
            $Rec.Forced = $true
        }
    }
    Start-Sleep -Milliseconds 300
    Update-Tail $Rec.Tail $Rec.State $true
    Clear-StatusLine $Rec.State
    Close-Tail $Rec.Tail
    $Rec.Exit = $p.ExitCode
    if ($null -eq $Rec.Exit) { $Rec.Exit = -1 }
}

function Remove-TailFiles([hashtable]$Rec) {
    Close-Tail $Rec.Tail
    foreach ($f in @($Rec.Out, $Rec.Err)) { Remove-Item -LiteralPath $f -Force -ErrorAction SilentlyContinue }
}

function Write-PracticeLog([hashtable]$P, [hashtable]$Rec, [hashtable]$Res, [int]$Seconds) {
    Write-LogRow @{
        time = (Get-Date -Format 's'); person = $P.Id; take = 'play'; gesture = 'play'; variant = ''; hand = $P.Hand
        ir_mode = $Rec.Ir; seconds = $Seconds; exit = $Rec.Exit
        frames = (Format-Num $Res.Frames); player_frames = (Format-Num $Res.PlayerFrames)
        tape_seen = (Format-Num $Res.TapeSeen); tape_looked = (Format-Num $Res.TapeLooked)
        spells = (Format-Num $Res.Spells); fizzles = (Format-Num $Res.Fizzles); file = (Get-RelativeFile $Rec.File)
        wand = $script:Wand
    }
}

function Test-ArenaLoaded([string]$LogFile) {
    try {
        $fs = New-Object System.IO.FileStream($LogFile, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]'ReadWrite, Delete')
        try {
            $sr = New-Object System.IO.StreamReader($fs)
            $text = $sr.ReadToEnd()
        } finally {
            $fs.Dispose()
        }
        return ($text.IndexOf('loading the practice arena') -ge 0)
    } catch {
        return $false
    }
}

# The game starts at its title screen; F2 switches to the practice arena (no command-line switch for it).
function Enter-PracticeArena($GameProcess, [string]$GameLog) {
    if (-not $OnWindows) {
        Write-Host '  (not Windows: F2 is not sent to the game)' -ForegroundColor DarkGray
        return
    }
    Write-Host '  Waiting for the game window ...' -ForegroundColor DarkGray
    $deadline = (Get-Date).AddSeconds(60)
    $window = $false
    while ((Get-Date) -lt $deadline -and -not $GameProcess.HasExited) {
        $gp = Get-Process -Id $GameProcess.Id -ErrorAction SilentlyContinue
        if ($gp -and $gp.MainWindowHandle -ne [IntPtr]::Zero) { $window = $true; break }
        Start-Sleep -Milliseconds 500
    }
    if (-not $window) {
        Write-Wrap 'The game window did not appear. If the game shows its title screen, click on the game and press F2.' Yellow
        return
    }
    Write-Host '  The game is starting; it switches to the practice arena in a moment ...' -ForegroundColor DarkGray
    Wait-Ms 10000
    try {
        $shell = New-Object -ComObject WScript.Shell
        for ($try = 1; $try -le 2; $try++) {
            if ($GameProcess.HasExited) { return }
            $null = $shell.AppActivate($GameProcess.Id)
            Start-Sleep -Milliseconds 400
            $shell.SendKeys('{F2}')
            $until = (Get-Date).AddSeconds(6)
            while ((Get-Date) -lt $until) {
                if (Test-ArenaLoaded $GameLog) {
                    Write-Host '  The game is in the practice arena.' -ForegroundColor Green
                    return
                }
                Start-Sleep -Milliseconds 300
            }
            if (-not (Test-Path -LiteralPath $GameLog)) { break }   # no log to check: never press F2 twice
        }
    } catch { }
    Write-Wrap 'Could not confirm the practice arena. If the game still shows its title screen: click on the game and press F2.' Yellow
}

function Test-EnterPressed {
    if ($InputRedirected) { return $false }
    try {
        while ([Console]::KeyAvailable) {
            $k = [Console]::ReadKey($true)
            if ($k.Key -eq [ConsoleKey]::Enter -or $k.Key -eq [ConsoleKey]::Q) { return $true }
        }
    } catch { }
    return $false
}

function Start-Practice($Preset, [string]$PresetMode = '') {
    $P = $Preset
    if ($null -eq $P) {
        $P = Select-PracticePerson
        if ($null -eq $P) { return }
    }
    $irMode = 'off'
    if ($PresetMode -ne '') {
        # the window chose: practice (only record the tip) or practice-steer (the tip steers); never steer without a wand
        if (-not $script:IrOff) {
            $irMode = $PresetMode
            if ($script:Wand -eq 'none') { $irMode = 'record' }
        }
    } elseif (-not $script:IrOff -and $script:Wand -eq 'none') {
        $irMode = 'record'      # no wand: only record, never let a bare hand's false tape detections steer
    } elseif (-not $script:IrOff) {
        Show-Header ('Practice in the game: ' + $P.Id + ' (' + $P.Hand + ' hand)')
        Write-Big 'PRACTICE' Cyan
        Write-Wrap 'The tip of the wand is recorded. Normally it does not steer the wand in the game (the game behaves as always).' White
        $a = Read-Choice '  ENTER = normal, only record the tip    y = let the tip steer the wand    q = menu' @('', 'y', 'q')
        if ($a -eq 'q') { return }
        $irMode = 'record'
        if ($a -eq 'y') { $irMode = 'steer' }
    }
    Show-Header ('Practice in the game: ' + $P.Id + ' (' + $P.Hand + ' hand)')
    Write-Big 'PRACTICE' Cyan
    if (-not (Test-Path -LiteralPath $Game)) {
        Write-Wrap ('The game is missing: ' + $Game) Red
        Wait-Enter
        return
    }
    if (-not (Test-Path -LiteralPath $Exe)) {
        Write-Wrap ('The recorder is missing: ' + $Exe) Red
        Wait-Enter
        return
    }
    Stop-Leftovers
    if (-not (Test-Path -LiteralPath $P.Dir)) { New-Item -ItemType Directory -Path $P.Dir -Force | Out-Null }
    $script:Current = $P

    # 1. the recorder (again without infrared if the infrared does not start)
    $recording = $true
    while ($true) {
        $file = Get-FreeFile $P.Dir ('play-' + (Get-Date -Format 'HHmmss'))
        $rec = Start-PracticeRecorder $P $file $irMode
        if ($null -eq $rec.Exit) { break }      # running
        $res = Read-Result $rec.State ([int]$rec.Exit)
        Write-PracticeLog $P $rec $res 0
        Save-BridgeOutput $rec.Args $rec.State.Lines $rec.Exit
        Remove-TailFiles $rec
        if ($rec.Exit -eq 4 -and $irMode -ne 'off') {
            Set-IrOff
            $irMode = 'off'
            $go = Show-IrOffMessage $res 'The practice is recorded WITHOUT the tip.' $true
            if (-not $go) { Remove-EmptyPerson $P; return }
            Show-Header ('Practice in the game: ' + $P.Id + ' (' + $P.Hand + ' hand)')
            continue
        }
        Write-Host ''
        Show-RecorderError $res
        $a = Read-Choice '  y = start the game anyway, NOT recorded    ENTER = back to the menu' @('', 'y')
        if ($a -ne 'y') { Remove-EmptyPerson $P; return }
        $recording = $false
        break
    }

    # 2. the game, in the practice arena
    $gameLog = Join-Path ([IO.Path]::GetTempPath()) ('wand-training-game-' + $PID + '.log')
    Remove-Item -LiteralPath $gameLog -Force -ErrorAction SilentlyContinue
    $gameArgs = @('-screen-fullscreen', '1', '-screen-width', '1280', '-screen-height', '720', '-logFile', $gameLog)
    if ($P.Hand -eq 'left') { $gameArgs += '-arena-lefthanded' }
    Write-Host '  Starting the game ...' -ForegroundColor DarkGray
    $gameProc = $null
    try {
        $gameProc = Start-Process -FilePath $Game -ArgumentList (ConvertTo-ArgLine $gameArgs) -WorkingDirectory (Split-Path -Parent $Game) -PassThru
        $null = $gameProc.Handle
    } catch {
        Write-Wrap ('The game did not start: ' + $_.Exception.Message) Red
    }
    if ($gameProc) { Enter-PracticeArena $gameProc $gameLog }

    # 3. play until the game closes or ENTER here
    Write-Host ''
    Write-Big 'PLAY!' Green
    Write-Wrap 'To stop: hold Esc in the game (it closes), or click on this window and press ENTER.' White
    if (-not $recording) { Write-Host '  (NOT recorded)' -ForegroundColor Red }
    Clear-InputBuffer      # an ENTER pressed while the recorder and the game started must not end the play at once
    $recDied = $false
    while ($true) {
        if ($recording) { Update-Tail $rec.Tail $rec.State $false }
        if ($null -eq $gameProc -or $gameProc.HasExited) { break }
        if ($recording -and -not $recDied -and $rec.Process.HasExited) {
            $recDied = $true
            Clear-StatusLine $rec.State
            Write-Wrap ('The recorder stopped by itself (code ' + $rec.Process.ExitCode + '): the game goes on, but is no longer recorded.') Red
        }
        if (Test-EnterPressed) { break }
        Start-Sleep -Milliseconds 250
    }
    if ($recording) { Clear-StatusLine $rec.State }
    Write-Host ''
    if ($gameProc -and -not $gameProc.HasExited) {
        Write-Host '  Closing the game ...' -ForegroundColor DarkGray
        try { $null = $gameProc.CloseMainWindow() } catch { }
        if (-not $gameProc.WaitForExit(6000)) {
            try { $gameProc.Kill() } catch { }
            $null = $gameProc.WaitForExit(3000)
        }
    }
    Remove-Item -LiteralPath $gameLog -Force -ErrorAction SilentlyContinue
    if (-not $recording) { Wait-Enter; return }

    # 4. stop the recorder, log, show what was recorded
    Stop-PracticeRecorder $rec
    $seconds = [int][Math]::Round(((Get-Date) - $rec.Start).TotalSeconds)
    $res = Read-Result $rec.State ([int]$rec.Exit)
    $res.Forced = ($rec.Forced -and (Test-Path -LiteralPath $rec.File))
    if (-not $res.Summary -and ($res.Frames -lt 0 -or $res.PlayerFrames -lt 0)) { Measure-RecFile $rec.File $res }
    Write-PracticeLog $P $rec $res $seconds
    Save-BridgeOutput $rec.Args $rec.State.Lines $rec.Exit
    Remove-TailFiles $rec
    Show-Header ('Practice in the game: ' + $P.Id + ' (' + $P.Hand + ' hand)')
    Write-Big 'WELL PLAYED' Green
    $rel = Get-RelativeFile $rec.File
    if ($rel) {
        Write-Host ('  Recorded {0} min {1} s into {2}' -f [int][Math]::Floor($seconds / 60), ($seconds % 60), $rel) -ForegroundColor White
        $res.Wand = $script:Wand
        $null = Show-ResultLine 'Practice' $res $rec.Ir
    } else {
        Write-Host '  Nothing was recorded.' -ForegroundColor Red
        Show-RecorderError $res
    }
    Wait-Enter
}

# ------------------------------------------------------------------ one take, wand toggle (menu 6, W)

function Start-SingleTake {
    $P = Select-PracticePerson 'One take' 'ONE TAKE' 'Record one of the guided takes (again), for example a spell that went wrong.' 'Who records?'
    if ($null -eq $P) { return }
    $done = @(Get-DoneTakes $P)
    Show-Header ('One take: ' + $P.Id + ' (' + $P.Hand + ' hand)')
    Write-Host ''
    $valid = @('q')
    for ($i = 0; $i -lt $Takes.Count; $i++) {
        $mark = '   '
        if ($done -contains $Takes[$i].Take) { $mark = 'ok ' }
        Write-Host ('   {0}   {1} {2,-13} {3}' -f ($i + 1), $mark, $Takes[$i].Take, $Takes[$i].Title) -ForegroundColor White
        $valid += [string]($i + 1)
    }
    $a = Read-Choice ('  Which take? 1-' + $Takes.Count + '    q = menu') $valid
    if ($a -eq 'q') { return }
    $list = @($Takes[[int]$a - 1])
    Stop-Leftovers
    if (-not (Test-Path -LiteralPath $P.Dir)) { New-Item -ItemType Directory -Path $P.Dir -Force | Out-Null }
    $script:Current = $P
    $next = Invoke-PersonTakes $P 0 $list
    Remove-EmptyPerson $P
    if ($next -eq 'practice') { Start-Practice $P }
}

function Switch-Wand {
    if ($script:Wand -eq 'tip') { $script:Wand = 'none' } else { $script:Wand = 'tip' }
}

# ------------------------------------------------------------------ the window's entry: -Run <items> -Once

function Show-RunError([string]$Text) {
    Show-Header ''
    Write-Host ''
    Write-Wrap $Text Red
    Write-Wrap 'This is a setup problem: the Wand Training window and this console do not match. Use the text version of Wand Training instead.' Yellow
    Wait-Enter '  Press ENTER to close'
    $script:ExitCode = 2
}

# The person of the run: -Person new = the next free number, pNN = that person. Written to last-person.txt at once.
function Resolve-RunPerson {
    if ($RunPerson -eq '' -or $RunPerson -eq 'new') {
        $id = Get-NextPersonId
    } else {
        $null = $RunPerson -match '^p?(\d{1,3})$'
        $id = 'p{0:D2}' -f [int]$Matches[1]
    }
    $hand = $RunHand
    if ($hand -eq '') { $hand = Get-LoggedHand $id }
    if (-not $hand) { $hand = 'right' }
    $P = New-PersonObject $id $hand
    if (-not (Test-Path -LiteralPath $P.Dir)) { New-Item -ItemType Directory -Path $P.Dir -Force | Out-Null }
    $script:Current = $P
    try { [IO.File]::WriteAllText((Join-Path $SessionDir 'last-person.txt'), ($id + "`r`n"), $Ascii) } catch { }
    return $P
}

# Runs the -Run items in order. Consecutive guided takes form one series (take i of n, redo offers as always).
function Invoke-RunItems {
    $names = @($RunItems.ToLowerInvariant() -split '[,\s]+' | Where-Object { $_ -ne '' })
    $known = @('full', 'spells', 'tapecheck', 'empty', 'practice', 'practice-steer')
    foreach ($t in $Takes) { $known += $t.Take }
    $bad = @($names | Where-Object { $known -notcontains $_ })
    if ($names.Count -eq 0 -or $bad.Count -gt 0) { Show-RunError ('Unknown -Run item: ' + ($bad -join ', ') + ' (from "' + $RunItems + '")'); return }
    if ($RunHand -ne '' -and @('right', 'left') -notcontains $RunHand.ToLowerInvariant()) { Show-RunError ('-Hand must be right or left, not ' + $RunHand); return }
    if ($RunWand -ne '' -and @('tip', 'none') -notcontains $RunWand.ToLowerInvariant()) { Show-RunError ('-Wand must be tip or none, not ' + $RunWand); return }
    if ($RunPerson -ne '' -and $RunPerson -ne 'new' -and $RunPerson -notmatch '^p?\d{1,3}$') { Show-RunError ('-Person must be new or a number like p03, not ' + $RunPerson); return }
    $script:RunHand = $RunHand.ToLowerInvariant()
    if ($RunWand -ne '') { $script:Wand = $RunWand.ToLowerInvariant() }
    $script:InRun = $true

    # the series: a list of guided takes, or one session item
    $steps = New-Object System.Collections.ArrayList
    $series = $null
    foreach ($n in $names) {
        $add = @()
        if ($n -eq 'full') { $add = @($Takes) }
        elseif ($n -eq 'spells') { $add = @($Takes | Where-Object { $SpellGestures -contains $_.Gesture }) }
        else { $add = @($Takes | Where-Object { $_.Take -eq $n }) }
        if ($add.Count -gt 0) {
            if ($null -eq $series) { $series = New-Object System.Collections.ArrayList; $null = $steps.Add(@{ Kind = 'takes'; List = $series }) }
            foreach ($t in $add) { $null = $series.Add($t) }
        } else {
            $series = $null
            $null = $steps.Add(@{ Kind = $n; List = $null })
        }
    }
    $P = $null
    foreach ($step in $steps) {
        $r = $null
        if ($step.Kind -eq 'takes') {
            if ($null -eq $P) { $P = Resolve-RunPerson }
            Stop-Leftovers
            $r = Invoke-PersonTakes $P 0 @($step.List)
            if ($r -eq 'practice') { Start-Practice $P 'record'; $r = $null }
        } elseif ($step.Kind -eq 'tapecheck') {
            $h = $script:RunHand
            if ($h -eq '') { $h = 'right' }
            $r = Start-TapeCheck $h
        } elseif ($step.Kind -eq 'empty') {
            $r = Start-EmptyRoom
        } elseif ($step.Kind -eq 'practice' -or $step.Kind -eq 'practice-steer') {
            if ($null -eq $P) { $P = Resolve-RunPerson }
            $mode = 'record'
            if ($step.Kind -eq 'practice-steer') { $mode = 'steer' }
            Start-Practice $P $mode
        }
        if ($r -eq 'quit') { break }
    }
    if ($null -ne $P) { Remove-EmptyPerson $P }
    $script:InRun = $false
    Show-Header ''
    Write-Big 'DONE' Green
    if ($null -ne $P -and (Test-Path -LiteralPath $P.Dir)) {
        $done = @(Get-DoneTakes $P)
        Write-Host ('  Person ' + $P.Id + ' (' + $P.Hand + ' hand) has ' + $done.Count + ' of the ' + $Takes.Count + ' takes.') -ForegroundColor White
    }
    Write-Host ('  The recordings are in ' + $SessionDir) -ForegroundColor Gray
    Wait-Enter '  Press ENTER to go back to the window'
}

# ------------------------------------------------------------------ session table

function Show-Table {
    Show-Header 'Session table'
    $rows = @(Read-Log)
    if ($rows.Count -eq 0) {
        Write-Host ''
        Write-Host '  Nothing recorded yet.' -ForegroundColor Gray
        Wait-Enter
        return
    }
    Write-Host ''
    Write-Host ('  {0,-8} {1,-6} {2,-13} {3,-7} {4,5} {5,5} {6,-14} {7}' -f 'TIME', 'WHO', 'TAKE', 'IR', 'SEEN', 'TAPE', 'SPELLS/FIZZ', 'FILE') -ForegroundColor Cyan
    $first = [Math]::Max(0, $rows.Count - 18)
    if ($first -gt 0) { Write-Host ('  ... ' + $first + ' earlier lines (all of them are in log.tsv)') -ForegroundColor DarkGray }
    for ($i = $first; $i -lt $rows.Count; $i++) {
        $r = $rows[$i]
        $time = [string]$r.time
        if ($time.Length -ge 19) { $time = $time.Substring(11, 8) }
        $seen = Get-Percent (ConvertTo-Long $r.player_frames -1) (ConvertTo-Long $r.frames -1)
        $tape = Get-Percent (ConvertTo-Long $r.tape_seen -1) (ConvertTo-Long $r.tape_looked -1)
        $seenText = '-'; if ($seen -ge 0) { $seenText = [string]$seen + '%' }
        $tapeText = '-'; if ($tape -ge 0) { $tapeText = [string]$tape + '%' }
        $who = [string]$r.person; if ($who -eq '') { $who = '-' }
        $color = 'Gray'
        $sf = ([string]$r.spells + '/' + [string]$r.fizzles)
        if ($r.exit -ne '0' -and -not $r.file) { $color = 'Red'; $sf = 'ERROR ' + $r.exit }
        elseif ($r.exit -ne '0') { $color = 'Yellow'; $sf = $sf + ' exit ' + $r.exit }
        elseif ($seen -ge 0 -and $seen -lt 50 -and $r.gesture -ne 'empty') { $color = 'Yellow' }
        elseif ($r.take -ne 'play' -and (ConvertTo-Long $r.frames -1) -ge 0 -and (ConvertTo-Long $r.seconds 0) -gt 0 -and
                (ConvertTo-Long $r.frames -1) -lt 18 * (ConvertTo-Long $r.seconds 0)) { $color = 'Yellow'; $sf = $sf + ' STALL' }
        Write-Host ('  {0,-8} {1,-6} {2,-13} {3,-7} {4,5} {5,5} {6,-14} {7}' -f $time, $who, $r.take, $r.ir_mode, $seenText, $tapeText, $sf, $r.file) -ForegroundColor $color
    }
    Write-Host ''
    Write-Host '  People:' -ForegroundColor Cyan
    $people = @($rows | Where-Object { $_.person -ne '' } | ForEach-Object { $_.person } | Sort-Object -Unique)
    foreach ($id in $people) {
        $done = @()
        $plays = 0
        $hand = ''
        foreach ($r in $rows) {
            if ($r.person -ne $id) { continue }
            if ($r.hand) { $hand = $r.hand }
            if (-not $r.file) { continue }
            if ($r.take -eq 'play') { $plays++; continue }
            if ($r.exit -ne '0') { continue }
            elseif ($done -notcontains $r.take) { $done += $r.take }
        }
        Write-Host ('    {0}  {1,-5}  {2} of {3} takes   practice {4}x' -f $id, $hand, $done.Count, $Takes.Count, $plays) -ForegroundColor Gray
    }
    $ok = @($rows | Where-Object { $_.file })
    $secs = 0
    foreach ($r in $ok) { $secs += (ConvertTo-Long $r.seconds 0) }
    Write-Host ''
    Write-Host ('  {0} recordings, {1} min in all.   Folder: {2}' -f $ok.Count, [int][Math]::Round($secs / 60), $SessionDir) -ForegroundColor White
    Wait-Enter
}

# ------------------------------------------------------------------ menu

function Show-Menu {
    Show-Header ''
    $nums = @(Get-PersonNumbers)
    Write-Host ''
    $peopleText = '  People so far: ' + $nums.Count
    if ($script:Current) { $peopleText += ('      now: ' + $script:Current.Id + ' (' + $script:Current.Hand + ' hand)') }
    Write-Host $peopleText -ForegroundColor Gray
    Write-Host ''
    Write-Host '   1   Tape check             30 s: is the tape on the wand seen?' -ForegroundColor White
    Write-Host '   2   Empty room             15 s with nobody in view' -ForegroundColor White
    Write-Host '   3   Next person            7 guided takes, about 7 minutes' -ForegroundColor Yellow
    $valid = @('1', '2', '3', '4', '5', '6', 'w', 'q', 't', 'e', 'n', 'p', 's')
    $shownC = $false
    if ($script:Current) {
        $missing = Get-FirstMissingTake $script:Current
        if ($missing -ge 0 -and (Test-Path -LiteralPath $script:Current.Dir)) {
            $doneNow = @(Get-DoneTakes $script:Current)
            $left = 0
            foreach ($t in $Takes) { if ($doneNow -notcontains $t.Take) { $left++ } }
            Write-Host ('   C   Continue ' + $script:Current.Id + '           ' + $left + ' takes not recorded yet') -ForegroundColor Yellow
            $shownC = $true
        }
    }
    if (-not $shownC -and $nums.Count -gt 0) {
        Write-Host '   C   Continue a person      finish an earlier person''s takes' -ForegroundColor White
    }
    if ($nums.Count -gt 0) { $valid += 'c' }
    Write-Host '   4   Practice in the game   the practice arena, recorded' -ForegroundColor White
    Write-Host '   5   Session table          what has been recorded today' -ForegroundColor White
    Write-Host '   6   One take               record one guided take (again) for a person' -ForegroundColor White
    if ($script:Wand -eq 'tip') { Write-Host '   W   Wand: with the tip     W = switch to NO WAND (hand only)' -ForegroundColor White }
    else { Write-Host '   W   Wand: NO WAND          W = switch back to the wand with the tip' -ForegroundColor Yellow }
    Write-Host '   Q   Quit' -ForegroundColor White
    if ($script:IrOff) {
        Write-Host ''
        Write-Wrap 'INFRARED OFF: the infrared did not start, so this session records without the tip. Close and reopen Wand Training to try it again.' Red
    }
    return (Read-Choice '  Your choice' $valid)
}

function Invoke-Main {
    Initialize-Console
    if (-not (Test-Path -LiteralPath $SessionDir)) { New-Item -ItemType Directory -Path $SessionDir -Force | Out-Null }
    if (-not (Test-Path -LiteralPath $Exe)) {
        Show-Header ''
        Write-Host ''
        Write-Wrap ('The recorder is missing: ' + $Exe) Red
        Write-Wrap 'Wand Training has not been set up on this computer yet (the class setup installs it).' Yellow
        Wait-Enter '  Press ENTER to close'
        $script:ExitCode = 1
        return
    }
    if ($RunItems -ne '') {
        if (Test-Path -LiteralPath (Join-Path $SessionDir 'ir-off.txt')) { $script:IrOff = $true }
        Invoke-RunItems
        if ($Once -or $script:ExitCode -ne 0) { return }
    }
    while ($true) {
        $c = Show-Menu
        if ($c -eq '1' -or $c -eq 't') { Start-TapeCheck }
        elseif ($c -eq '2' -or $c -eq 'e') { Start-EmptyRoom }
        elseif ($c -eq '3' -or $c -eq 'n') { Start-Person }
        elseif ($c -eq 'c') { Resume-Person (Select-ResumePerson) }
        elseif ($c -eq '4' -or $c -eq 'p') { Start-Practice $null }
        elseif ($c -eq '5' -or $c -eq 's') { Show-Table }
        elseif ($c -eq '6') { Start-SingleTake }
        elseif ($c -eq 'w') { Switch-Wand }
        elseif ($c -eq 'q') {
            Show-Header ''
            Write-Host ''
            Write-Host '  Thank you! The recordings are in:' -ForegroundColor Green
            Write-Host ('  ' + $SessionDir) -ForegroundColor White
            Write-Host ''
            Wait-Ms 1500
            return
        }
    }
}

try {
    Invoke-Main
} catch {
    if ([string]$_.Exception.Message -eq 'END-OF-INPUT') {
        Write-Host ''
        Write-Host '(end of test input)'
        exit 3
    }
    Write-Host ''
    Write-Host '  Something went wrong in Wand Training:' -ForegroundColor Red
    Write-Host ('  ' + $_.Exception.Message) -ForegroundColor Red
    Write-Host ('  ' + $_.InvocationInfo.PositionMessage) -ForegroundColor DarkGray
    Write-Host '  The recordings so far are kept. Open Wand Training again to go on (the numbering continues).' -ForegroundColor Yellow
    try { Wait-Enter '  Press ENTER to close' } catch { }
    exit 1
}
exit $script:ExitCode
