# Wand Training window: a simple GUI for the class wand-training session (Kinect laptop, Windows PowerShell 5.1).
#
# Started by "Wand Training.cmd" on the desktop ("Wand Training (text).cmd" is the text menu alone). Choose the person ("New person" or someone recorded earlier
# today), the hand, and whether the person uses the wand with the tip or only the hand; then press a training
# button. The guided console (class-training.ps1) opens in its own console window and runs just that
# (-Run <items> -Person <new|pNN> -Hand <right|left> -Wand <tip|none> -Once). This window waits without
# freezing, then shows the new state of today's session (log.tsv and the person folders) and selects the person
# the console wrote to <session>\last-person.txt.
#
# Layout read here (the class contract): <Root>\class-YYYYMMDD\log.tsv, p01\ p02\ ... with raise.rec,
# thrust-chest.rec, ..., zigzag-2.rec (a redo), play-HHmmss.rec. A "wand" value comes from a log.tsv column of
# that name if there is one, else from the "# wand=" line at the top of each recording.
#
# Test on any computer with PowerShell, no window needed:  class-gui.ps1 -SelfTest   (exit 0 = all checks passed)
# Windows PowerShell 5.1 syntax only, ASCII only.

[CmdletBinding()]
param(
    [string]$Console = 'C:\kinect\class\class-training.ps1',   # the guided console this window starts
    [string]$Root = 'C:\kinect\class\recordings',              # the session folders
    [string]$Exe = '',          # passed on to the console (its recorder), only when given
    [string]$Game = '',         # passed on to the console (its game), only when given
    [string]$Session = '',      # session folder name instead of class-YYYYMMDD (passed on when given)
    [double]$Fast = 1,          # testing: passed on to the console, only when given
    [switch]$NoBeep,            # testing: passed on to the console
    [switch]$SelfTest           # run the built-in checks (no window) and exit: 0 = all passed
)

$ErrorActionPreference = 'Continue'
$OnWindows = ([Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT)
$DefaultExe = 'C:\kinect\class\recorder\KinectRecorder.exe'   # the console's default recorder (only checked here)

# The guided takes, in the console's order, and the sets the big buttons record.
$TakeNames = @('raise', 'thrust-chest', 'thrust-hip', 'circle', 'zigzag', 'swipe_up', 'idle')
$SpellTakes = @('thrust-chest', 'thrust-hip', 'circle', 'zigzag', 'swipe_up')
$TakeHeaders = @{ 'raise' = 'Raise'; 'thrust-chest' = 'Chest'; 'thrust-hip' = 'Hip'; 'circle' = 'Circle'; 'zigzag' = 'Zigzag'; 'swipe_up' = 'Swipe up'; 'idle' = 'Idle' }
$SessionItems = @('tapecheck', 'empty')     # session-level: no person, no wand
$ItemNames = @('full', 'spells') + $TakeNames + @('tapecheck', 'empty', 'practice', 'practice-steer')
$GridColumns = @('Person', 'Hand', 'Wand', 'Takes') + @($TakeNames | ForEach-Object { $TakeHeaders[$_] }) + @('Practice', 'Tracked', 'Tape seen', 'Spells', 'Fizzles', 'Last')

# ------------------------------------------------------------------ small helpers (no window needed)

function ConvertTo-Long([string]$Text, [long]$Default) {
    $v = [long]0
    if ([long]::TryParse($Text, [ref]$v)) { return $v }
    return $Default
}

# Percent of Part in Whole, -1 when it cannot be known.
function Get-Percent($Part, $Whole) {
    if ($null -eq $Part -or $null -eq $Whole) { return -1 }
    if ([double]$Whole -le 0 -or [double]$Part -lt 0) { return -1 }
    return [int][Math]::Round(100.0 * [double]$Part / [double]$Whole)
}

function Get-Field($Row, [string]$Name) {
    $v = $Row[$Name]
    if ($null -eq $v) { return '' }
    return [string]$v
}

# A path for the console's command line: no trailing backslash (it would escape the closing quote).
function Format-PathArg([string]$Path) {
    $p = $Path.Trim()
    while ($p.Length -gt 3 -and ($p.EndsWith('\') -or $p.EndsWith('/'))) { $p = $p.Substring(0, $p.Length - 1) }
    return $p
}

# One command-line string for Start-Process: each argument quoted the way CommandLineToArgvW / .NET read it
# back (the same rules as ConvertTo-ArgLine in class-training.ps1), so paths with spaces survive.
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

function Get-SessionName([string]$Override, [datetime]$Now) {
    if ($Override -ne '') { return $Override }
    return ('class-' + $Now.ToString('yyyyMMdd', [Globalization.CultureInfo]::InvariantCulture))
}

function Get-SessionDir {
    return (Join-Path $script:RootDir (Get-SessionName $script:SessionOverride (Get-Date)))
}

# Reads a whole text file even while the console or the recorder is writing it.
function Read-TextShared([string]$Path) {
    $fs = New-Object System.IO.FileStream($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]'ReadWrite, Delete')
    try {
        $sr = New-Object System.IO.StreamReader($fs)
        return $sr.ReadToEnd()
    } finally {
        $fs.Dispose()
    }
}

# log.tsv as a list of hashtables keyed by the header's column names (so an added column is found by name).
# Short lines get '' for the missing fields; a repeated header line is skipped.
function Read-LogTable([string]$Path) {
    $rows = New-Object System.Collections.ArrayList
    if (-not (Test-Path -LiteralPath $Path)) { return ,$rows }
    $text = ''
    try { $text = Read-TextShared $Path } catch { return ,$rows }
    $lines = @($text -split '\r?\n')
    if ($lines.Count -lt 1 -or $lines[0].Trim() -eq '') { return ,$rows }
    $header = @($lines[0] -split "`t" | ForEach-Object { $_.Trim().ToLowerInvariant() })
    for ($i = 1; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if ($line.Trim() -eq '') { continue }
        $cells = @($line -split "`t")
        if ($cells[0].Trim().ToLowerInvariant() -eq 'time') { continue }
        $r = @{}
        for ($k = 0; $k -lt $header.Count; $k++) {
            $v = ''
            if ($k -lt $cells.Count) { $v = $cells[$k].Trim() }
            if ($header[$k] -ne '') { $r[$header[$k]] = $v }
        }
        $null = $rows.Add($r)
    }
    return ,$rows
}

# The "# key=value" lines at the top of a recording. '_complete' is set when the first data line was reached.
function Read-RecMeta([string]$Path) {
    $meta = @{}
    $fs = $null
    try {
        $fs = New-Object System.IO.FileStream($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]'ReadWrite, Delete')
        $sr = New-Object System.IO.StreamReader($fs)
        for ($n = 0; $n -lt 100; $n++) {
            $line = $sr.ReadLine()
            if ($null -eq $line) { break }
            if (-not $line.StartsWith('#', [StringComparison]::Ordinal)) { $meta['_complete'] = '1'; break }
            if ($line -match '^#\s*([A-Za-z_]+)=(.*)$') { $meta[$Matches[1].ToLowerInvariant()] = $Matches[2].Trim() }
        }
    } catch {
    } finally {
        if ($null -ne $fs) { $fs.Dispose() }
    }
    return $meta
}

# Recording headers never change once written, so they are read once.
function Get-RecMeta([string]$Path) {
    if ($script:MetaCache.ContainsKey($Path)) { return $script:MetaCache[$Path] }
    $meta = Read-RecMeta $Path
    if ($meta.ContainsKey('_complete')) { $script:MetaCache[$Path] = $meta }
    return $meta
}

# tip / none / '' for one log row: the log's own "wand" column, else the recording's "# wand=" line.
function Get-RowWand($Row, [string]$SessionDir) {
    $w = Get-Field $Row 'wand'
    if ($w -ne '') { return $w }
    $file = Get-Field $Row 'file'
    if ($file -eq '') { return '' }
    $path = $file
    if (-not [IO.Path]::IsPathRooted($path)) { $path = Join-Path $SessionDir $file }
    $m = Get-RecMeta $path
    return (Get-Field $m 'wand')
}

function Format-WandSet($Wands) {
    $has = @{}
    foreach ($w in $Wands) { $has[[string]$w] = $true }
    if ($has.ContainsKey('tip') -and $has.ContainsKey('none')) { return 'tip+none' }
    if ($has.ContainsKey('tip')) { return 'tip' }
    if ($has.ContainsKey('none')) { return 'none' }
    if ($Wands.Count -gt 0) { return [string]$Wands[0] }
    return ''
}

# ------------------------------------------------------------------ today's session: people and table rows

function New-PersonRow([string]$Id, [int]$Num, [string]$Dir) {
    $counts = @{}
    foreach ($t in $TakeNames) { $counts[$t] = 0 }
    return @{
        Id = $Id; Num = $Num; Dir = $Dir; Hand = ''; Wand = ''; Wands = (New-Object System.Collections.ArrayList)
        Counts = $counts; Done = 0; Plays = 0; Frames = 0; PlayerFrames = 0; TapeSeen = 0; TapeLooked = 0
        Spells = 0; Fizzles = 0; Last = ''; LastFile = ''; Files = (New-Object System.Collections.ArrayList)
    }
}

# The person's recordings on disk (for hand / wand from their headers when log.tsv has none) and the newest time.
function Add-PersonFiles([hashtable]$P) {
    foreach ($f in @(Get-ChildItem -LiteralPath $P.Dir -File -ErrorAction SilentlyContinue)) {
        if ($f.Name -notmatch '\.rec$') { continue }
        $null = $P.Files.Add($f.FullName)
        $stamp = $f.LastWriteTime.ToString('yyyy-MM-ddTHH:mm:ss', [Globalization.CultureInfo]::InvariantCulture)
        if ([string]::CompareOrdinal($stamp, $P.LastFile) -gt 0) { $P.LastFile = $stamp }
    }
}

# Adds one log.tsv row of this person: hand, last activity and, for rows with a recording, the numbers.
# A take counts as done like in the console (Get-DoneTakes): a row with exit 0 whose file still exists; each such
# row counts once (a redo makes 2x). A practice counts when its file exists (a stopped practice keeps its file).
function Add-LogRow([hashtable]$P, $Row, [string]$SessionDir) {
    $hand = Get-Field $Row 'hand'
    if ($hand -ne '') { $P.Hand = $hand }
    $time = Get-Field $Row 'time'
    if ([string]::CompareOrdinal($time, $P.Last) -gt 0) { $P.Last = $time }
    $file = Get-Field $Row 'file'
    if ($file -eq '') { return }     # a failed run (exit 4 and the like): nothing recorded
    $path = $file
    if (-not [IO.Path]::IsPathRooted($path)) { $path = Join-Path $SessionDir $file }
    if (Test-Path -LiteralPath $path) {
        $take = Get-Field $Row 'take'
        if ($take -eq 'play') {
            $P.Plays = $P.Plays + 1
        } elseif ((Get-Field $Row 'exit') -eq '0' -and $P.Counts.ContainsKey($take)) {
            $P.Counts[$take] = $P.Counts[$take] + 1
        }
    }
    $wand = Get-RowWand $Row $SessionDir
    if ($wand -ne '' -and $P.Wands -notcontains $wand) { $null = $P.Wands.Add($wand) }
    $frames = ConvertTo-Long (Get-Field $Row 'frames') -1
    $player = ConvertTo-Long (Get-Field $Row 'player_frames') -1
    if ($frames -gt 0 -and $player -ge 0) {
        $P.Frames = $P.Frames + $frames
        $P.PlayerFrames = $P.PlayerFrames + $player
    }
    if ((Get-Field $Row 'ir_mode') -ne 'off' -and $wand -ne 'none') {
        $seen = ConvertTo-Long (Get-Field $Row 'tape_seen') -1
        $looked = ConvertTo-Long (Get-Field $Row 'tape_looked') -1
        if ($looked -gt 0 -and $seen -ge 0) {
            $P.TapeSeen = $P.TapeSeen + $seen
            $P.TapeLooked = $P.TapeLooked + $looked
        }
    }
    $spells = ConvertTo-Long (Get-Field $Row 'spells') -1
    if ($spells -gt 0) { $P.Spells = $P.Spells + $spells }
    $fizzles = ConvertTo-Long (Get-Field $Row 'fizzles') -1
    if ($fizzles -gt 0) { $P.Fizzles = $P.Fizzles + $fizzles }
}

function Complete-PersonRow([hashtable]$P) {
    if ($P.Hand -eq '' -or $P.Wands.Count -eq 0) {
        foreach ($f in $P.Files) {
            $m = Get-RecMeta $f
            $h = Get-Field $m 'hand'
            $w = Get-Field $m 'wand'
            if ($P.Hand -eq '' -and $h -ne '') { $P.Hand = $h }
            if ($w -ne '' -and $P.Wands -notcontains $w) { $null = $P.Wands.Add($w) }
        }
    }
    $done = 0
    foreach ($t in $TakeNames) { if ($P.Counts[$t] -gt 0) { $done++ } }
    $P.Done = $done
    $P.Wand = Format-WandSet $P.Wands
    if ([string]::CompareOrdinal($P.LastFile, $P.Last) -gt 0) { $P.Last = $P.LastFile }
}

# The people of a session: one row per pNN folder (like the console), numbers from log.tsv.
function Get-PeopleRows([string]$SessionDir, $Log) {
    $byId = @{}
    $list = New-Object System.Collections.ArrayList
    if (Test-Path -LiteralPath $SessionDir) {
        foreach ($d in @(Get-ChildItem -LiteralPath $SessionDir -Directory -ErrorAction SilentlyContinue)) {
            if ($d.Name -notmatch '^p(\d+)$') { continue }
            $p = New-PersonRow $d.Name ([int]$Matches[1]) $d.FullName
            Add-PersonFiles $p
            $byId[$p.Id] = $p
            $null = $list.Add($p)
        }
    }
    foreach ($r in $Log) {
        $id = Get-Field $r 'person'
        if ($id -eq '' -or -not $byId.ContainsKey($id)) { continue }
        Add-LogRow $byId[$id] $r $SessionDir
    }
    foreach ($p in $list) { Complete-PersonRow $p }
    $sorted = @($list | Sort-Object { $_.Num })
    return ,$sorted
}

function Format-Clock([string]$Iso) {
    if ($Iso.Length -ge 16) { return $Iso.Substring(11, 5) }
    return ''
}

# Totals for the top line: recordings, minutes, the last tape check, empty-room takes.
function Get-SessionSummary($Log, [int]$People) {
    $recs = 0; $secs = 0; $empties = 0; $tape = ''
    foreach ($r in $Log) {
        if ((Get-Field $r 'file') -eq '') {
            if ((Get-Field $r 'take') -eq 'tapecheck') {
                $clock = Format-Clock (Get-Field $r 'time')
                if ((Get-Field $r 'exit') -eq '4') { $tape = ('NO INFRARED at ' + $clock) } else { $tape = ('failed at ' + $clock) }
            }
            continue
        }
        $recs++
        $secs += (ConvertTo-Long (Get-Field $r 'seconds') 0)
        $take = Get-Field $r 'take'
        if ($take -eq 'empty') { $empties++ }
        if ($take -eq 'tapecheck') {
            $pct = Get-Percent (ConvertTo-Long (Get-Field $r 'tape_seen') -1) (ConvertTo-Long (Get-Field $r 'tape_looked') -1)
            $clock = Format-Clock (Get-Field $r 'time')
            if ($pct -ge 0) { $tape = ('{0} % at {1}' -f $pct, $clock) } else { $tape = ('not measured at ' + $clock) }
        }
    }
    return @{ People = $People; Recordings = $recs; Minutes = [int][Math]::Round($secs / 60.0); Tape = $tape; Empty = $empties }
}

function Get-SessionData([string]$SessionDir) {
    $log = Read-LogTable (Join-Path $SessionDir 'log.tsv')
    $people = Get-PeopleRows $SessionDir $log
    # the console's Get-NextPersonId: the highest number of a folder or of a person in log.tsv, plus 1
    $max = 0
    foreach ($p in $people) { if ($p.Num -gt $max) { $max = $p.Num } }
    foreach ($r in $log) {
        if ((Get-Field $r 'person') -match '^p(\d+)$' -and [int]$Matches[1] -gt $max) { $max = [int]$Matches[1] }
    }
    return @{
        SessionDir = $SessionDir; SessionName = (Split-Path -Leaf $SessionDir); Log = $log; People = $people
        Summary = (Get-SessionSummary $log $people.Count); NextId = ('p{0:D2}' -f ($max + 1))
    }
}

function Find-PersonRow($Data, [string]$Id) {
    if ($null -eq $Data) { return $null }
    foreach ($p in $Data.People) { if ($p.Id -eq $Id) { return $p } }
    return $null
}

function Format-HeaderText($Data) {
    $s = $Data.Summary
    $tape = $s.Tape
    if ($tape -eq '') { $tape = 'not done yet' }
    $people = 'people'
    if ($s.People -eq 1) { $people = 'person' }
    return ('{0}     {1} {2}, {3} recordings ({4} min)     tape check: {5}     empty room: {6}x' -f
        $Data.SessionName, $s.People, $people, $s.Recordings, $s.Minutes, $tape, $s.Empty)
}

function Format-Wand([string]$Wand) {
    if ($Wand -eq 'tip') { return 'with tip' }
    if ($Wand -eq 'none') { return 'no wand' }
    if ($Wand -eq 'tip+none') { return 'both' }
    if ($Wand -eq '') { return '?' }
    return $Wand
}

function Format-Count([int]$N) {
    if ($N -le 0) { return '' }
    if ($N -eq 1) { return 'ok' }
    return ([string]$N + 'x')
}

function Format-Pct([int]$N) {
    if ($N -lt 0) { return '-' }
    return ([string]$N + ' %')
}

# One table row (the columns of $GridColumns) for a person.
function ConvertTo-GridValues([hashtable]$P) {
    $v = New-Object System.Collections.Generic.List[string]
    $hand = $P.Hand
    if ($hand -eq '') { $hand = '?' }
    $v.Add($P.Id); $v.Add($hand); $v.Add((Format-Wand $P.Wand)); $v.Add(('{0}/{1}' -f $P.Done, $TakeNames.Count))
    foreach ($t in $TakeNames) { $v.Add((Format-Count $P.Counts[$t])) }
    $plays = ''
    if ($P.Plays -gt 0) { $plays = [string]$P.Plays + 'x' }
    $v.Add($plays)
    $v.Add((Format-Pct (Get-Percent $P.PlayerFrames $P.Frames)))
    $v.Add((Format-Pct (Get-Percent $P.TapeSeen $P.TapeLooked)))
    $v.Add([string]$P.Spells)
    $v.Add([string]$P.Fizzles)
    $v.Add((Format-Clock $P.Last))
    return ,($v.ToArray())
}

# The text of a person in the "Person" list.
function Format-PersonChoice([hashtable]$P) {
    $hand = $P.Hand
    if ($hand -eq '') { $hand = '?' }
    $text = '{0}    {1} hand    {2}    {3}/{4} takes' -f $P.Id, $hand, (Format-Wand $P.Wand), $P.Done, $TakeNames.Count
    if ($P.Plays -gt 0) { $text += ('    practice ' + $P.Plays + 'x') }
    return $text
}

# ------------------------------------------------------------------ what to run, and the console's command line

function Split-Items([string]$Items) {
    $out = @()
    foreach ($i in ($Items -split '[,\s]+')) { if ($i -ne '') { $out += $i.ToLowerInvariant() } }
    return ,$out
}

function Test-ItemList([string]$Items) {
    $all = Split-Items $Items
    if ($all.Count -eq 0) { return $false }
    foreach ($i in $all) { if ($ItemNames -notcontains $i) { return $false } }
    return $true
}

# True when the items need a person (anything but the tape check and the empty room).
function Test-PersonItems([string]$Items) {
    foreach ($i in (Split-Items $Items)) { if ($SessionItems -notcontains $i) { return $true } }
    return $false
}

function Get-SetTakes([string]$Kind) {
    if ($Kind -eq 'full') { return ,$TakeNames }
    if ($Kind -eq 'spells') { return ,$SpellTakes }
    return ,@()
}

# The takes of a set ('full' or 'spells') that this person has no recording of yet.
function Get-MissingTakes([string]$Kind, $Counts) {
    $missing = @()
    foreach ($t in (Get-SetTakes $Kind)) {
        $n = 0
        if ($null -ne $Counts -and $null -ne $Counts[$t]) { $n = [int]$Counts[$t] }
        if ($n -lt 1) { $missing += $t }
    }
    return ,$missing
}

# The parameters this window got that are passed on to the console (only those that were given).
function Get-PassThrough($Bound) {
    $p = [ordered]@{}
    foreach ($k in @('Exe', 'Root', 'Game', 'Session')) {
        if ($Bound.ContainsKey($k)) {
            $v = [string]$Bound[$k]
            if ($k -ne 'Session') { $v = Format-PathArg $v }
            if ($v -ne '') { $p[$k] = $v }
        }
    }
    if ($Bound.ContainsKey('Fast')) { $p['Fast'] = ([double]$Bound['Fast']).ToString([Globalization.CultureInfo]::InvariantCulture) }
    if ($Bound.ContainsKey('NoBeep') -and [bool]$Bound['NoBeep']) { $p['NoBeep'] = $true }
    return $p
}

# powershell.exe's arguments for one console run. -Person and -Wand only when the items need a person.
function New-ConsoleArgs([string]$ConsolePath, [string]$Items, [string]$Person, [string]$Hand, [string]$Wand, $Extra) {
    $list = New-Object System.Collections.Generic.List[string]
    foreach ($a in @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Format-PathArg $ConsolePath), '-Run', $Items)) { $list.Add($a) }
    $forPerson = Test-PersonItems $Items
    if ($forPerson) { $list.Add('-Person'); $list.Add($Person) }
    $list.Add('-Hand'); $list.Add($Hand)
    if ($forPerson) { $list.Add('-Wand'); $list.Add($Wand) }
    $list.Add('-Once')
    if ($null -ne $Extra) {
        foreach ($k in @($Extra.Keys)) {
            $v = $Extra[$k]
            if ($v -is [bool]) {
                if ($v) { $list.Add('-' + $k) }
            } else {
                $list.Add('-' + $k)
                $list.Add([string]$v)
            }
        }
    }
    return ,($list.ToArray())
}

# What to start: conhost.exe (a classic console window, where the console can use its big font) running
# powershell.exe, or powershell.exe itself when there is no conhost.exe.
function Get-LaunchSpec([string[]]$ConsoleArgs, [string]$PsExe, [string]$ConhostExe) {
    if ($ConhostExe -ne '') {
        return @{ FilePath = $ConhostExe; Arguments = (ConvertTo-ArgLine (@($PsExe) + $ConsoleArgs)); WorkDir = '' }
    }
    return @{ FilePath = $PsExe; Arguments = (ConvertTo-ArgLine $ConsoleArgs); WorkDir = '' }
}

function Get-PowerShellExe {
    if ($OnWindows) {
        $p = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
        if (Test-Path -LiteralPath $p) { return $p }
        return 'powershell.exe'
    }
    return (Get-Process -Id $PID).Path      # tests on the Mac: the pwsh running this script
}

function Get-ConhostExe {
    if (-not $OnWindows) { return '' }
    $c = Join-Path $env:SystemRoot 'System32\conhost.exe'
    if (Test-Path -LiteralPath $c) { return $c }
    return ''
}

# A line in %TEMP%\wand-training-gui.log (what was started, how it ended), for finding problems afterwards.
function Write-GuiLog([string]$Text) {
    try {
        $path = Join-Path ([IO.Path]::GetTempPath()) 'wand-training-gui.log'
        [IO.File]::AppendAllText($path, ((Get-Date -Format 's') + '  ' + $Text + "`r`n"), [Text.Encoding]::ASCII)
    } catch { }
}

function Start-ConsoleRun([hashtable]$Spec, [bool]$Hidden) {
    $sp = @{ FilePath = $Spec.FilePath; ArgumentList = $Spec.Arguments; PassThru = $true; ErrorAction = 'Stop' }
    if ($Spec.WorkDir -and (Test-Path -LiteralPath $Spec.WorkDir)) { $sp.WorkingDirectory = $Spec.WorkDir }
    if ($Hidden -and $OnWindows) { $sp.WindowStyle = 'Hidden' }
    $proc = Start-Process @sp
    try { $null = $proc.Handle } catch { }    # keeps HasExited / ExitCode readable (Windows PowerShell)
    return $proc
}

# The person the console's last run was about: <session>\last-person.txt, if written since $Since.
function Read-LastPerson([string]$SessionDir, [datetime]$Since) {
    $path = Join-Path $SessionDir 'last-person.txt'
    if (-not (Test-Path -LiteralPath $path)) { return $null }
    $text = ''
    try {
        $item = Get-Item -LiteralPath $path -ErrorAction Stop
        if ($item.LastWriteTime -lt $Since.AddSeconds(-2)) { return $null }
        $text = (Read-TextShared $path).Trim()
    } catch {
        return $null
    }
    if ($text -match '^(p\d{2,3})(\s|$)') { return $Matches[1] }
    return $null
}

# Other Wand Training consoles still open (the text menu, or a run started before this window was reopened):
# two at once would hand out the same person numbers.
function Get-OtherConsoles([string]$ConsolePath) {
    $found = @()
    if (-not $OnWindows) { return ,$found }
    $leaf = [IO.Path]::GetFileName($ConsolePath)
    try {
        foreach ($p in @(Get-CimInstance -ClassName Win32_Process -Filter "Name='powershell.exe' OR Name='pwsh.exe'" -ErrorAction Stop)) {
            if ([int]$p.ProcessId -eq $PID) { continue }
            $cmd = [string]$p.CommandLine
            if ($cmd.IndexOf($leaf, [StringComparison]::OrdinalIgnoreCase) -ge 0) { $found += [int]$p.ProcessId }
        }
    } catch { }
    return ,$found
}

# ------------------------------------------------------------------ the window

function Initialize-WinForms {
    Add-Type -AssemblyName System.Windows.Forms
    Add-Type -AssemblyName System.Drawing
    [System.Windows.Forms.Application]::EnableVisualStyles()
    $script:FontUi = New-Object System.Drawing.Font('Segoe UI', [single]12)
    $script:FontBold = New-Object System.Drawing.Font('Segoe UI', [single]12, [System.Drawing.FontStyle]::Bold)
    $script:FontTitle = New-Object System.Drawing.Font('Segoe UI', [single]18, [System.Drawing.FontStyle]::Bold)
    $script:FontGrid = New-Object System.Drawing.Font('Segoe UI', [single]11)
    $script:FontGridBold = New-Object System.Drawing.Font('Segoe UI', [single]11, [System.Drawing.FontStyle]::Bold)
}

function New-Rgb([int]$R, [int]$G, [int]$B) { return [System.Drawing.Color]::FromArgb($R, $G, $B) }

function New-Pad([int]$L, [int]$T, [int]$R, [int]$B) { return (New-Object System.Windows.Forms.Padding($L, $T, $R, $B)) }

# One horizontal band of the window: wraps its controls onto more lines when the window is narrow.
function New-Row {
    $f = New-Object System.Windows.Forms.FlowLayoutPanel
    $f.Dock = [System.Windows.Forms.DockStyle]::Top
    $f.AutoSize = $true
    $f.AutoSizeMode = [System.Windows.Forms.AutoSizeMode]::GrowAndShrink
    $f.WrapContents = $true
    $f.Padding = New-Pad 8 4 8 4
    return $f
}

# A box for one group of radio buttons (radio buttons in one container exclude each other).
function New-RadioGroup {
    $f = New-Object System.Windows.Forms.FlowLayoutPanel
    $f.AutoSize = $true
    $f.AutoSizeMode = [System.Windows.Forms.AutoSizeMode]::GrowAndShrink
    $f.WrapContents = $false
    $f.Margin = New-Pad 0 0 18 0
    return $f
}

function New-RowLabel([string]$Text, [int]$Top) {
    $l = New-Object System.Windows.Forms.Label
    $l.Text = $Text
    $l.Font = $script:FontBold
    $l.AutoSize = $false
    $l.Size = New-Object System.Drawing.Size(100, 30)
    $l.Margin = New-Pad 4 $Top 4 4
    return $l
}

function New-Radio([string]$Text) {
    $r = New-Object System.Windows.Forms.RadioButton
    $r.Text = $Text
    $r.Font = $script:FontUi
    $r.AutoSize = $true
    $r.Margin = New-Pad 4 10 10 4
    return $r
}

function New-Button([string]$Text, [string]$Tag, [int]$Height, $Color) {
    $b = New-Object System.Windows.Forms.Button
    $b.Text = $Text
    $b.Tag = $Tag
    $b.Font = $script:FontUi
    $b.AutoSize = $true
    $b.AutoSizeMode = [System.Windows.Forms.AutoSizeMode]::GrowAndShrink
    $b.MinimumSize = New-Object System.Drawing.Size(90, $Height)
    $b.Padding = New-Pad 8 2 8 2
    $b.Margin = New-Pad 4 4 4 4
    if ($null -ne $Color) {
        $b.UseVisualStyleBackColor = $false
        $b.BackColor = $Color
    } else {
        $b.UseVisualStyleBackColor = $true
    }
    return $b
}

function New-Grid {
    $g = New-Object System.Windows.Forms.DataGridView
    $g.Dock = [System.Windows.Forms.DockStyle]::Fill
    $g.ReadOnly = $true
    $g.AllowUserToAddRows = $false
    $g.AllowUserToDeleteRows = $false
    $g.AllowUserToResizeRows = $false
    $g.AllowUserToOrderColumns = $false
    $g.RowHeadersVisible = $false
    $g.MultiSelect = $false
    $g.SelectionMode = [System.Windows.Forms.DataGridViewSelectionMode]::FullRowSelect
    $g.AutoSizeColumnsMode = [System.Windows.Forms.DataGridViewAutoSizeColumnsMode]::Fill
    $g.ColumnHeadersHeightSizeMode = [System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode]::AutoSize
    $g.BackgroundColor = [System.Drawing.Color]::White
    $g.Font = $script:FontGrid
    $g.ColumnHeadersDefaultCellStyle.Font = $script:FontGridBold
    $g.DefaultCellStyle.SelectionBackColor = New-Rgb 190 215 250
    $g.DefaultCellStyle.SelectionForeColor = [System.Drawing.Color]::Black
    $g.RowTemplate.Height = 30
    $weights = @{ 'Person' = 70; 'Hand' = 60; 'Wand' = 80; 'Takes' = 60; 'Practice' = 75; 'Tracked' = 75; 'Tape seen' = 85; 'Spells' = 65; 'Fizzles' = 65; 'Last' = 60 }
    for ($i = 0; $i -lt $GridColumns.Count; $i++) {
        $name = $GridColumns[$i]
        $null = $g.Columns.Add(('c' + $i), $name)
        $col = $g.Columns[$i]
        $col.SortMode = [System.Windows.Forms.DataGridViewColumnSortMode]::NotSortable
        $col.MinimumWidth = 40
        if ($weights.ContainsKey($name)) { $col.FillWeight = $weights[$name] } else { $col.FillWeight = 62 }
        if ($i -ge 3) { $col.DefaultCellStyle.Alignment = [System.Windows.Forms.DataGridViewContentAlignment]::MiddleCenter }
    }
    return $g
}

# Builds the window and keeps its controls in $script:Ui. Every event handler is wrapped in Invoke-Safe.
function New-MainForm {
    $ui = @{}
    $ui.Lock = New-Object System.Collections.ArrayList     # disabled while the console runs

    $form = New-Object System.Windows.Forms.Form
    $form.Text = 'Wand Training'
    $form.Font = $script:FontUi
    $form.StartPosition = [System.Windows.Forms.FormStartPosition]::CenterScreen
    $form.KeyPreview = $true
    $w = 1340
    $h = 740
    try {
        $area = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea    # no screen in an ssh session (self-test)
        if ($area.Width -gt 0) { $w = [Math]::Min($w, $area.Width) }
        if ($area.Height -gt 0) { $h = [Math]::Min($h, $area.Height) }
    } catch { }
    $form.Size = New-Object System.Drawing.Size($w, $h)
    $form.MinimumSize = New-Object System.Drawing.Size([Math]::Min(900, $w), [Math]::Min(560, $h))
    $ui.Form = $form

    # top: title, session line, refresh, folder
    $head = New-Row
    $title = New-Object System.Windows.Forms.Label
    $title.Text = 'Wand Training'
    $title.Font = $script:FontTitle
    $title.ForeColor = New-Rgb 30 60 120
    $title.AutoSize = $true
    $title.Margin = New-Pad 4 4 20 4
    $info = New-Object System.Windows.Forms.Label
    $info.Font = $script:FontBold
    $info.AutoSize = $true
    $info.Margin = New-Pad 4 12 20 4
    $ui.Info = $info
    $btnRefresh = New-Button 'Refresh' 'refresh' 40 $null
    $btnFolder = New-Button 'Open recordings folder' 'folder' 40 $null
    foreach ($c in @($title, $info, $btnRefresh, $btnFolder)) { $head.Controls.Add($c) }

    # person, hand, wand
    $rowP = New-Row
    $combo = New-Object System.Windows.Forms.ComboBox
    $combo.DropDownStyle = [System.Windows.Forms.ComboBoxStyle]::DropDownList
    $combo.Font = $script:FontUi
    $combo.Width = 470
    $combo.MaxDropDownItems = 16
    $combo.Margin = New-Pad 4 8 22 4
    $ui.Person = $combo
    $handBox = New-RadioGroup
    $ui.Right = New-Radio 'Right'
    $ui.Left = New-Radio 'Left'
    $ui.Right.Checked = $true
    $handBox.Controls.Add($ui.Right); $handBox.Controls.Add($ui.Left)
    $wandBox = New-RadioGroup
    $ui.Tip = New-Radio 'Wand with tip'
    $ui.None = New-Radio 'No wand (hand only)'
    $ui.Tip.Checked = $true
    $wandBox.Controls.Add($ui.Tip); $wandBox.Controls.Add($ui.None)
    foreach ($c in @((New-RowLabel 'Person:' 12), $combo, (New-RowLabel 'Hand:' 12), $handBox, (New-RowLabel 'Wand:' 12), $wandBox)) { $rowP.Controls.Add($c) }
    foreach ($c in @($combo, $ui.Right, $ui.Left, $ui.Tip, $ui.None)) { $null = $ui.Lock.Add($c) }

    # training buttons
    $rowT = New-Row
    $bFull = New-Button 'Full training set (7 takes, about 6 min)' 'full' 48 (New-Rgb 196 236 196)
    $bFull.Font = $script:FontBold
    $bSpells = New-Button 'The 4 spells only (5 takes, about 5 min)' 'spells' 48 (New-Rgb 204 224 250)
    $rowT.Controls.Add((New-RowLabel 'Train:' 14))
    $rowT.Controls.Add($bFull)
    $rowT.Controls.Add($bSpells)
    $rowT.SetFlowBreak($bSpells, $true)
    $rowT.Controls.Add((New-RowLabel 'One take:' 18))
    $takeButtons = @(
        @('Raise / lower', 'raise'),
        @("Thrust from chest`r`n= Ignira", 'thrust-chest'),
        @("Thrust from hip`r`n= Ignira", 'thrust-hip'),
        @("Circle`r`n= Fendoz", 'circle'),
        @("Zigzag`r`n= Dissolvo", 'zigzag'),
        @("Swipe up`r`n= Elevoza", 'swipe_up'),
        @("No spells`r`n(idle)", 'idle')
    )
    $run = New-Object System.Collections.ArrayList
    $null = $run.Add($bFull); $null = $run.Add($bSpells)
    foreach ($tb in $takeButtons) {
        $b = New-Button $tb[0] $tb[1] 60 $null
        $rowT.Controls.Add($b)
        $null = $run.Add($b)
    }

    # session buttons
    $rowS = New-Row
    $rowS.Controls.Add((New-RowLabel 'Session:' 14))
    $sessionButtons = @(
        @('Tape check (30 s)', 'tapecheck', $null),
        @('Empty room (15 s)', 'empty', $null),
        @('Practice in the game', 'practice', (New-Rgb 255 240 190)),
        @('Practice (tip steers the wand)', 'practice-steer', (New-Rgb 255 240 190))
    )
    foreach ($sb in $sessionButtons) {
        $b = New-Button $sb[0] $sb[1] 46 $sb[2]
        $rowS.Controls.Add($b)
        $null = $run.Add($b)
        if ($sb[1] -eq 'practice-steer') { $ui.Steer = $b }
    }
    foreach ($b in $run) {
        $null = $ui.Lock.Add($b)
        $b.Add_Click({ param($ctl, $evt) Invoke-Safe { Start-Run ([string]$ctl.Tag) } })
    }
    $ui.RunButtons = $run

    # the table and the status line
    $grid = New-Grid
    $ui.Grid = $grid
    $status = New-Object System.Windows.Forms.Label
    $status.Dock = [System.Windows.Forms.DockStyle]::Bottom
    $status.AutoSize = $false
    $status.Height = 42
    $status.Font = $script:FontBold
    $status.TextAlign = [System.Drawing.ContentAlignment]::MiddleLeft
    $ui.Status = $status

    # Docking goes from the last added control to the first: the head is added last, so it is at the top,
    # and the table (added first) fills what is left.
    foreach ($c in @($grid, $status, $rowS, $rowT, $rowP, $head)) { $form.Controls.Add($c) }

    $btnRefresh.Add_Click({ Invoke-Safe { Update-View; Set-Status 'Refreshed.' 'info' } })
    $btnFolder.Add_Click({ Invoke-Safe { Open-RecordingsFolder } })
    $combo.Add_SelectedIndexChanged({ Invoke-Safe { if (-not $script:Filling) { Set-PersonDefaults } } })
    $ui.Tip.Add_CheckedChanged({ Invoke-Safe { Update-ButtonStates } })
    $ui.None.Add_CheckedChanged({ Invoke-Safe { Update-ButtonStates } })
    $grid.Add_CellDoubleClick({
        param($ctl, $evt)
        Invoke-Safe {
            if ($evt.RowIndex -ge 0 -and -not (Test-RunActive)) {
                $id = [string]$script:Ui.Grid.Rows[$evt.RowIndex].Cells[0].Value
                $null = Select-Person $id
            }
        }
    })
    $form.Add_KeyDown({
        param($ctl, $evt)
        if ($evt.KeyCode -eq [System.Windows.Forms.Keys]::F5) { Invoke-Safe { Update-View; Set-Status 'Refreshed.' 'info' } }
    })
    $form.Add_FormClosing({
        param($ctl, $evt)
        Invoke-Safe {
            if (Test-RunActive) {
                $a = Show-Box 'A recording is still running in the console window. Close this window anyway? (The console keeps running; open this window again afterwards.)' 'Question' 'YesNo' 'Button2'
                if ($a -ne [System.Windows.Forms.DialogResult]::Yes) { $evt.Cancel = $true }
            }
        }
    })

    $timer = New-Object System.Windows.Forms.Timer
    $timer.Interval = 500
    $timer.Add_Tick({
        try {
            Test-RunFinished
        } catch {
            try { Set-Status ('Could not check the console: ' + $_.Exception.Message) 'error' } catch { }
        }
    })
    $script:Timer = $timer
    $script:Ui = $ui
    return $form
}

function Invoke-Safe([scriptblock]$Body) {
    try {
        $null = & $Body
    } catch {
        Show-ErrorBox $_
    }
}

function Show-Box([string]$Text, [string]$Icon = 'Information', [string]$Buttons = 'OK', [string]$Default = 'Button1') {
    $b = [System.Windows.Forms.MessageBoxButtons]$Buttons
    $i = [System.Windows.Forms.MessageBoxIcon]$Icon
    $d = [System.Windows.Forms.MessageBoxDefaultButton]$Default
    if ($null -ne $script:Ui -and $null -ne $script:Ui.Form -and $script:Ui.Form.Visible) {
        return [System.Windows.Forms.MessageBox]::Show($script:Ui.Form, $Text, 'Wand Training', $b, $i, $d)
    }
    return [System.Windows.Forms.MessageBox]::Show($Text, 'Wand Training', $b, $i, $d)
}

function Show-ErrorBox($Err) {
    $msg = "Something went wrong in the Wand Training window:`r`n`r`n" + [string]$Err.Exception.Message
    try {
        $pos = [string]$Err.InvocationInfo.PositionMessage
        if ($pos -ne '') { $msg += "`r`n`r`n" + $pos }
    } catch { }
    $msg += "`r`n`r`nThe recordings are not affected. If this keeps happening, use the text version of Wand Training."
    try { $null = Show-Box $msg 'Error' } catch { Write-Host $msg }
}

function Set-Status([string]$Text, [string]$Kind = 'info') {
    $s = $script:Ui.Status
    $s.Text = '   ' + $Text
    if ($Kind -eq 'run') { $s.BackColor = New-Rgb 255 230 140 }
    elseif ($Kind -eq 'ok') { $s.BackColor = New-Rgb 200 238 200 }
    elseif ($Kind -eq 'error') { $s.BackColor = New-Rgb 255 196 196 }
    else { $s.BackColor = New-Rgb 222 230 240 }
}

function Test-RunActive { return ($null -ne $script:Proc) }

function Update-ButtonStates {
    $running = Test-RunActive
    foreach ($c in $script:Ui.Lock) { $c.Enabled = -not $running }
    if (-not $running -and $script:Ui.None.Checked) { $script:Ui.Steer.Enabled = $false }   # no tip to steer with
}

function Get-SelectedPersonId {
    $i = $script:Ui.Person.SelectedIndex
    if ($null -eq $script:ComboIds -or $i -lt 0 -or $i -ge $script:ComboIds.Count) { return 'new' }
    return [string]$script:ComboIds[$i]
}

function Get-SelectedHand {
    if ($script:Ui.Left.Checked) { return 'left' }
    return 'right'
}

function Get-SelectedWand {
    if ($script:Ui.None.Checked) { return 'none' }
    return 'tip'
}

# Hand and wand of the chosen person, as recorded before (a new person starts with the right hand).
function Set-PersonDefaults {
    $id = Get-SelectedPersonId
    if ($id -eq 'new') {
        $script:Ui.Right.Checked = $true
    } else {
        $row = Find-PersonRow $script:Data $id
        if ($null -ne $row) {
            if ($row.Hand -eq 'left') { $script:Ui.Left.Checked = $true } elseif ($row.Hand -eq 'right') { $script:Ui.Right.Checked = $true }
            if ($row.Wand -eq 'none') { $script:Ui.None.Checked = $true } elseif ($row.Wand -eq 'tip') { $script:Ui.Tip.Checked = $true }
        }
    }
    Update-ButtonStates
}

function Select-Person([string]$Id) {
    if ($null -eq $script:ComboIds) { return $false }
    $idx = $script:ComboIds.IndexOf($Id)
    if ($idx -lt 0) { return $false }
    $script:Filling = $true
    try { $script:Ui.Person.SelectedIndex = $idx } finally { $script:Filling = $false }
    Set-PersonDefaults
    return $true
}

function Update-PersonCombo($Data) {
    $combo = $script:Ui.Person
    $keep = 'new'
    if ($null -ne $script:ComboIds) { $keep = Get-SelectedPersonId }
    $ids = New-Object System.Collections.ArrayList
    $script:Filling = $true
    try {
        $combo.BeginUpdate()
        $combo.Items.Clear()
        $null = $combo.Items.Add('New person (will be ' + $Data.NextId + ')')
        $null = $ids.Add('new')
        foreach ($p in $Data.People) {
            $null = $combo.Items.Add((Format-PersonChoice $p))
            $null = $ids.Add($p.Id)
        }
        $script:ComboIds = $ids
        $idx = $ids.IndexOf($keep)
        if ($idx -lt 0) { $idx = 0 }
        $combo.SelectedIndex = $idx
    } finally {
        $combo.EndUpdate()
        $script:Filling = $false
    }
}

function Update-Grid($Data) {
    $g = $script:Ui.Grid
    # keep the scroll position: Rows.Clear() jumps back to the top (the setter throws without a visible grid area)
    $top = -1
    try { $top = $g.FirstDisplayedScrollingRowIndex } catch { }
    $g.Rows.Clear()
    $trackedCol = [Array]::IndexOf($GridColumns, 'Tracked')
    foreach ($p in $Data.People) {
        $vals = ConvertTo-GridValues $p
        $i = $g.Rows.Add([object[]]$vals)
        if ($p.Done -ge $TakeNames.Count) { $g.Rows[$i].DefaultCellStyle.BackColor = New-Rgb 222 244 222 }
        $tracked = Get-Percent $p.PlayerFrames $p.Frames
        if ($tracked -ge 0 -and $tracked -lt 50) { $g.Rows[$i].Cells[$trackedCol].Style.BackColor = New-Rgb 255 214 140 }
    }
    $g.ClearSelection()
    if ($top -gt 0 -and $g.Rows.Count -gt 0) {
        try { $g.FirstDisplayedScrollingRowIndex = [Math]::Min($top, $g.Rows.Count - 1) } catch { }
    }
}

# Reads today's session again and shows it (top line, person list, table).
function Update-View {
    $data = Get-SessionData (Get-SessionDir)
    $script:Data = $data
    $script:Ui.Info.Text = Format-HeaderText $data
    Update-PersonCombo $data
    Update-Grid $data
}

function Open-RecordingsFolder {
    $dir = Get-SessionDir
    if (-not (Test-Path -LiteralPath $dir)) { $dir = $script:RootDir }
    if (-not (Test-Path -LiteralPath $dir)) {
        $null = Show-Box ('Nothing has been recorded on this computer yet: ' + $script:RootDir + ' does not exist.') 'Information'
        return
    }
    Start-Process -FilePath 'explorer.exe' -ArgumentList (ConvertTo-ArgLine @($dir))
}

function Get-RunTitle([string]$Items) {
    $names = @{ 'full' = 'full training set'; 'spells' = 'the 4 spells'; 'tapecheck' = 'tape check'; 'empty' = 'empty room'
                'practice' = 'practice in the game'; 'practice-steer' = 'practice, the tip steers' }
    $parts = @()
    foreach ($i in (Split-Items $Items)) {
        if ($names.ContainsKey($i)) { $parts += $names[$i] } else { $parts += $i }
    }
    return ($parts -join ', ')
}

# A training or session button: works out what to run, starts the console and lets the timer wait for it.
function Start-Run([string]$Kind) {
    if (Test-RunActive) { return }
    if (-not (Test-Path -LiteralPath $Console)) {
        $null = Show-Box ("The guided console is missing:`r`n" + $Console + "`r`n`r`nWand Training is not fully installed on this computer (the class setup installs it).") 'Warning'
        return
    }
    $data = Get-SessionData (Get-SessionDir)
    $script:Data = $data
    $person = Get-SelectedPersonId
    $hand = Get-SelectedHand
    $wand = Get-SelectedWand
    if ($Kind -eq 'practice-steer' -and $wand -eq 'none') {
        $null = Show-Box 'Without the wand there is no tip to steer with. Choose "Wand with tip", or "Practice in the game".' 'Information'
        return
    }
    $items = $Kind
    $forPerson = Test-PersonItems $Kind
    if ($forPerson -and $person -ne 'new') {
        $row = Find-PersonRow $data $person
        if ($null -eq $row) {
            Update-View
            $null = Show-Box ($person + ' is not in today''s session folder any more. Choose the person again.') 'Warning'
            return
        }
        if ($Kind -eq 'full' -or $Kind -eq 'spells') {
            $set = Get-SetTakes $Kind
            $missing = Get-MissingTakes $Kind $row.Counts
            if ($missing.Count -eq 0) {
                $a = Show-Box ($person + ' already has all ' + $set.Count + ' takes of this set. Record them all again?') 'Question' 'YesNo' 'Button2'
                if ($a -ne [System.Windows.Forms.DialogResult]::Yes) { return }
            } elseif ($missing.Count -lt $set.Count) {
                $q = $person + ' already has ' + ($set.Count - $missing.Count) + ' of the ' + $set.Count + " takes of this set.`r`n`r`n" +
                     'Yes = record only the ' + $missing.Count + ' missing: ' + ($missing -join ', ') + "`r`n" +
                     'No = record all ' + $set.Count + " again`r`nCancel = nothing"
                $a = Show-Box $q 'Question' 'YesNoCancel'
                if ($a -eq [System.Windows.Forms.DialogResult]::Cancel) { return }
                if ($a -eq [System.Windows.Forms.DialogResult]::Yes) { $items = ($missing -join ',') }
            }
        }
    }
    $others = Get-OtherConsoles $Console
    if ($others.Count -gt 0) {
        $a = Show-Box ("Wand Training is already open in another console window (the text menu, or an earlier recording).`r`n" +
                       "Two at once would give out the same person numbers. Close the other window first.`r`n`r`nStart anyway?") 'Warning' 'YesNo' 'Button2'
        if ($a -ne [System.Windows.Forms.DialogResult]::Yes) { return }
    }
    $consoleArgs = New-ConsoleArgs $Console $items $person $hand $wand $script:PassThrough
    $spec = Get-LaunchSpec $consoleArgs (Get-PowerShellExe) (Get-ConhostExe)
    $spec.WorkDir = Split-Path -Parent $Console
    $who = ''
    if ($forPerson) {
        if ($person -eq 'new') { $who = 'new person, ' } else { $who = $person + ', ' }
        $who += $hand + ' hand, '
        if ($wand -eq 'none') { $who += 'no wand: ' } else { $who += 'wand with tip: ' }
    }
    $script:RunStart = Get-Date
    $script:RunTitle = $who + (Get-RunTitle $items)
    Write-GuiLog ('start: ' + $spec.FilePath + ' ' + $spec.Arguments)
    try {
        $script:Proc = Start-ConsoleRun $spec $false
    } catch {
        $script:Proc = $null
        Write-GuiLog ('could not start: ' + $_.Exception.Message)
        $null = Show-Box ('The console window did not start: ' + $_.Exception.Message) 'Error'
        return
    }
    $script:Ticks = 0
    Update-ButtonStates
    Set-Status ('Recording in the console window - follow the instructions there.   (' + $script:RunTitle + ')') 'run'
    $script:Timer.Start()
}

# Timer tick: when the console has exited, unlock the buttons, refresh and select the person it worked on.
function Test-RunFinished {
    if ($null -eq $script:Proc) { $script:Timer.Stop(); return }
    $script:Ticks = $script:Ticks + 1
    $exited = $true
    try { $exited = $script:Proc.HasExited } catch { $exited = $true }
    if (-not $exited) {
        if ($script:Ticks % 10 -eq 0) { try { Update-View } catch { } }   # every 5 s the table follows the takes
        return
    }
    $script:Timer.Stop()
    $code = $null
    try { $code = $script:Proc.ExitCode } catch { }
    $script:Proc = $null
    $seconds = [int]((Get-Date) - $script:RunStart).TotalSeconds
    Write-GuiLog ('ended after ' + $seconds + ' s, code ' + $code)
    Update-ButtonStates
    Update-View
    try { $script:Ui.Form.Activate() } catch { }
    if ($seconds -lt 4) {
        # Every console run waits for ENTER at least once, so this is a console that could not start its run.
        Set-Status 'The console window closed straight away: nothing was recorded.' 'error'
        $null = Show-Box ("The console window closed straight away, so nothing was recorded.`r`n`r`n" +
                          "Try the same in the text version of Wand Training (it shows the error), or run the class setup again.`r`n" +
                          'What was started is in ' + (Join-Path ([IO.Path]::GetTempPath()) 'wand-training-gui.log') + '.') 'Warning'
        return
    }
    $text = 'Back from the console (' + $script:RunTitle + ').'
    $last = Read-LastPerson (Get-SessionDir) $script:RunStart
    if ($null -ne $last -and (Select-Person $last)) {
        $text += '  ' + $last + ' is selected.'
        $row = Find-PersonRow $script:Data $last
        if ($null -ne $row -and $row.Done -ge $TakeNames.Count) { $text += '  ' + $last + ' has all 7 takes: for the next person choose "New person".' }
    }
    if ($null -ne $code -and $code -ne 0) { $text += '  (The console ended with code ' + $code + '.)' }
    $irOff = $false
    try { $irOff = Test-Path -LiteralPath (Join-Path (Get-SessionDir) 'ir-off.txt') } catch { }
    if ($irOff) { $text += '  INFRARED OFF: the next recordings are made without the tip (close and reopen this window to try the infrared again).' }
    Set-Status $text 'ok'
}

function Start-Gui {
    Initialize-WinForms
    # a new window tries the infrared again: the console remembers "infrared off" in ir-off.txt for the window's runs
    try { Remove-Item -LiteralPath (Join-Path (Get-SessionDir) 'ir-off.txt') -Force -ErrorAction SilentlyContinue } catch { }
    $form = New-MainForm
    Set-Status 'Choose the person (or "New person"), the hand and the wand, then a training button.' 'info'
    Update-View
    $exeCheck = $DefaultExe
    if ($script:PassThrough.Contains('Exe')) { $exeCheck = $script:PassThrough['Exe'] }
    if (-not (Test-Path -LiteralPath $Console)) {
        Set-Status ('The guided console is missing: ' + $Console + '  - recording is not possible until the class setup has run.') 'error'
        $form.Add_Shown({ Invoke-Safe { $null = Show-Box ("The guided console is missing:`r`n" + $Console + "`r`n`r`nWand Training is not fully installed on this computer (the class setup installs it). The table still works.") 'Warning' } })
    } elseif (-not (Test-Path -LiteralPath $exeCheck)) {
        Set-Status ('The recorder is missing: ' + $exeCheck + '  - the class setup installs it.') 'error'
    }
    $null = $form.ShowDialog()
    try { $script:Timer.Stop(); $script:Timer.Dispose() } catch { }
    $form.Dispose()
}

# ------------------------------------------------------------------ self-test (no window; WinForms only on Windows)

function Invoke-SelfTest {
    Set-StrictMode -Version 2.0
    $script:Checks = 0
    $script:Failed = 0
    function Assert-Equal([string]$Name, $Expected, $Actual) {
        $script:Checks++
        if ([string]$Expected -ceq [string]$Actual) { return }
        $script:Failed++
        Write-Host ('FAIL ' + $Name + ': expected [' + $Expected + '] got [' + $Actual + ']')
    }
    function Join-Values($Values) { return (@($Values) -join '|') }

    $tmp = Join-Path ([IO.Path]::GetTempPath()) ('wand gui selftest ' + [guid]::NewGuid().ToString('N').Substring(0, 8))
    $ascii = [Text.Encoding]::ASCII
    $old = [datetime]'2099-01-01T10:00:00'
    function Write-Rec([string]$Path, [string[]]$Meta) {
        $dir = Split-Path -Parent $Path
        if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
        $text = "# wandrec v1`n"
        foreach ($m in $Meta) { $text += '# ' + $m + "`n" }
        $text += "100.000000 1 0`n100.033333 1 1 | 7 2 2`n"
        [IO.File]::WriteAllText($Path, $text, $ascii)
        (Get-Item -LiteralPath $Path).LastWriteTime = $old
    }
    $cols = (@('time', 'person', 'take', 'gesture', 'variant', 'hand', 'ir_mode', 'seconds', 'exit', 'frames', 'player_frames',
               'tape_seen', 'tape_looked', 'spells', 'fizzles', 'file') -join "`t")
    try {
        # ---- session 1: the console's columns, wand only in the recordings' metadata
        $s1 = Join-Path $tmp 'class-20990101'
        New-Item -ItemType Directory -Path $s1 -Force | Out-Null
        $log = @(
            $cols,
            "2099-01-01T11:37:00`t`ttapecheck`ttapecheck`t`tright`trecord`t30`t0`t96`t80`t64`t80`t5`t0`ttapecheck-113647.rec",
            "2099-01-01T11:38:00`t`tempty`tempty`t`tright`trecord`t15`t0`t64`t0`t0`t0`t0`t0`tempty-113751.rec",
            "2099-01-01T12:00:00`tp01`traise`traise`t`tright`trecord`t35`t0`t100`t90`t45`t90`t0`t1`tp01/raise.rec",
            "2099-01-01T12:01:00`tp01`tthrust-chest`tthrust`tchest`tright`trecord`t35`t0`t100`t90`t45`t90`t6`t1`tp01/thrust-chest.rec",
            "2099-01-01T12:02:00`tp01`tzigzag`tzigzag`t`tright`trecord`t45`t0`t100`t80`t40`t80`t5`t2`tp01/zigzag.rec",
            "2099-01-01T12:03:00`tp01`tzigzag`tzigzag`t`tright`trecord`t45`t0`t100`t100`t50`t100`t6`t0`tp01/zigzag-2.rec",
            "2099-01-01T12:10:00`tp01`tplay`tplay`t`tright`tsteer`t600`t0`t200`t100`t30`t100`t10`t3`tp01/play-120000.rec",
            "2099-01-01T12:20:00`tp02`traise`traise`t`tleft`trecord`t35`t4`t`t`t`t`t0`t0`t",
            "2099-01-01T12:21:00`tp02`traise`traise`t`tleft`toff`t35`t0`t100`t20`t0`t0`t0`t0`tp02/raise.rec",
            "2099-01-01T12:22:00`tp09`traise`traise`t`tright`trecord`t35`t0`t100`t90`t1`t2`t3`t4`tp09/raise.rec",
            $cols,
            "2099-01-01T12:30:00`tp01`tthrust-hip`tthrust`thip`tright`trecord`t35`t1`t0`t0`t0`t0`t0`t0`t",
            "2099-01-01T12:31:00`tp02`tcircle",
            "2099-01-01T12:05:00`tp01`tcircle`tcircle`t`tright`trecord`t`t0`t`t`t`t`t`t`tp01/circle.rec",
            "2099-01-01T12:25:00`tp02`tthrust-hip`tthrust`thip`tleft`trecord`t`t1`t`t`t`t`t`t`tp02/thrust-hip.rec"
        )
        [IO.File]::WriteAllText((Join-Path $s1 'log.tsv'), (($log -join "`n") + "`n"), $ascii)
        Write-Rec (Join-Path $s1 'p01/raise.rec') @('hand=right', 'person=p01', 'wand=tip')
        Write-Rec (Join-Path $s1 'p01/thrust-chest.rec') @('hand=right', 'wand=tip')
        Write-Rec (Join-Path $s1 'p01/zigzag.rec') @('wand=tip')
        Write-Rec (Join-Path $s1 'p01/zigzag-2.rec') @('wand=tip')
        Write-Rec (Join-Path $s1 'p01/play-120000.rec') @('wand=none')
        [IO.File]::WriteAllText((Join-Path $s1 'p01/notes.txt'), 'x', $ascii)
        Write-Rec (Join-Path $s1 'p02/raise.rec') @('hand=left')
        Write-Rec (Join-Path $s1 'p02/thrust-hip.rec') @('hand=left')     # exit 1 in the log: not done
        Write-Rec (Join-Path $s1 'p03/circle.rec') @('hand=left', 'wand=none')
        New-Item -ItemType Directory -Path (Join-Path $s1 'p1x') -Force | Out-Null
        Write-Rec (Join-Path $s1 'tapecheck-113647.rec') @('take=tapecheck')

        $rows = Read-LogTable (Join-Path $s1 'log.tsv')
        Assert-Equal 'log rows (repeated header skipped)' 14 $rows.Count
        Assert-Equal 'log field by name' 'p01/zigzag-2.rec' (Get-Field $rows[5] 'file')
        Assert-Equal 'log short row' '' (Get-Field $rows[11] 'hand')
        Assert-Equal 'log short row take' 'circle' (Get-Field $rows[11] 'take')
        Assert-Equal 'log missing column' '' (Get-Field $rows[2] 'wand')
        Assert-Equal 'log missing file' 0 (Read-LogTable (Join-Path $s1 'nothing.tsv')).Count

        $meta = Read-RecMeta (Join-Path $s1 'p01/raise.rec')
        Assert-Equal 'rec meta wand' 'tip' (Get-Field $meta 'wand')
        Assert-Equal 'rec meta person' 'p01' (Get-Field $meta 'person')
        Assert-Equal 'rec meta complete' '1' (Get-Field $meta '_complete')

        $d = Get-SessionData $s1
        Assert-Equal 'people' 'p01|p02|p03' (Join-Values ($d.People | ForEach-Object { $_.Id }))
        Assert-Equal 'next id (p09 is in log.tsv)' 'p10' $d.NextId
        Assert-Equal 'session name' 'class-20990101' $d.SessionName
        Assert-Equal 'summary recordings' 11 $d.Summary.Recordings
        Assert-Equal 'summary minutes' 15 $d.Summary.Minutes
        Assert-Equal 'summary tape' '80 % at 11:37' $d.Summary.Tape
        Assert-Equal 'summary empty' 1 $d.Summary.Empty
        Assert-Equal 'header' 'class-20990101     3 people, 11 recordings (15 min)     tape check: 80 % at 11:37     empty room: 1x' (Format-HeaderText $d)

        $p1 = Find-PersonRow $d 'p01'
        Assert-Equal 'p01 counts' '1|1|0|0|2|0|0' (Join-Values ($TakeNames | ForEach-Object { $p1.Counts[$_] }))
        Assert-Equal 'p01 done' 3 $p1.Done
        Assert-Equal 'p01 plays' 1 $p1.Plays
        Assert-Equal 'p01 hand' 'right' $p1.Hand
        Assert-Equal 'p01 wand' 'tip+none' $p1.Wand
        Assert-Equal 'p01 tracked' 77 (Get-Percent $p1.PlayerFrames $p1.Frames)
        Assert-Equal 'p01 tape (not the no-wand play)' 50 (Get-Percent $p1.TapeSeen $p1.TapeLooked)
        Assert-Equal 'p01 spells' 27 $p1.Spells
        Assert-Equal 'p01 fizzles' 7 $p1.Fizzles
        Assert-Equal 'p01 last (failed run counts)' '12:30' (Format-Clock $p1.Last)
        Assert-Equal 'p01 grid' 'p01|right|both|3/7|ok|ok|||2x|||1x|77 %|50 %|27|7|12:30' (Join-Values (ConvertTo-GridValues $p1))
        Assert-Equal 'grid width' $GridColumns.Count (ConvertTo-GridValues $p1).Count
        Assert-Equal 'p01 choice' 'p01    right hand    both    3/7 takes    practice 1x' (Format-PersonChoice $p1)

        $p2 = Find-PersonRow $d 'p02'
        Assert-Equal 'p02 grid' 'p02|left|?|1/7|ok||||||||20 %|-|0|0|12:31' (Join-Values (ConvertTo-GridValues $p2))
        $p3 = Find-PersonRow $d 'p03'
        Assert-Equal 'p03 (file without a log row: not done) grid' ('p03|left|no wand|0/7' + ('|' * 9) + '-|-|0|0|10:00') (Join-Values (ConvertTo-GridValues $p3))
        Assert-Equal 'p01 circle (exit 0, file gone) not done' 0 $p1.Counts['circle']
        Assert-Equal 'p02 thrust-hip (exit 1, file there) not done' 0 $p2.Counts['thrust-hip']
        Assert-Equal 'p09 (no folder) ignored' $null (Find-PersonRow $d 'p09')

        Assert-Equal 'missing full p01' 'thrust-hip|circle|swipe_up|idle' (Join-Values (Get-MissingTakes 'full' $p1.Counts))
        Assert-Equal 'missing spells p01' 'thrust-hip|circle|swipe_up' (Join-Values (Get-MissingTakes 'spells' $p1.Counts))
        Assert-Equal 'missing full new' 7 (Get-MissingTakes 'full' $null).Count
        Assert-Equal 'missing single' 0 (Get-MissingTakes 'circle' $p1.Counts).Count
        Assert-Equal 'set full' 7 (Get-SetTakes 'full').Count
        Assert-Equal 'set spells' 'thrust-chest|thrust-hip|circle|zigzag|swipe_up' (Join-Values (Get-SetTakes 'spells'))

        # ---- session 2: a "wand" column at the end of log.tsv wins over the metadata; empty session folder
        $s2 = Join-Path $tmp 'class-20990102'
        $log2 = @(
            ($cols + "`twand"),
            "2099-01-02T09:00:00`tp01`tcircle`tcircle`t`tleft`trecord`t45`t0`t100`t100`t80`t100`t6`t0`tp01/circle.rec`tnone",
            "2099-01-02T09:01:00`tp01`tidle`tidle`t`tleft`trecord`t30`t0`t100`t50`t40`t50`t1`t0`tp01/idle.rec`tnone",
            "2099-01-02T09:05:00`t`ttapecheck`ttapecheck`t`tright`trecord`t30`t4`t`t`t`t`t0`t0`t`t"
        )
        New-Item -ItemType Directory -Path $s2 -Force | Out-Null
        [IO.File]::WriteAllText((Join-Path $s2 'log.tsv'), (($log2 -join "`r`n") + "`r`n"), $ascii)
        Write-Rec (Join-Path $s2 'p01/circle.rec') @('wand=tip')
        Write-Rec (Join-Path $s2 'p01/idle.rec') @()
        $d2 = Get-SessionData $s2
        $q1 = Find-PersonRow $d2 'p01'
        Assert-Equal 'wand column (CRLF log)' 'none' $q1.Wand
        Assert-Equal 'no tape % without wand' '-' (Format-Pct (Get-Percent $q1.TapeSeen $q1.TapeLooked))
        Assert-Equal 'tracked s2' 75 (Get-Percent $q1.PlayerFrames $q1.Frames)
        Assert-Equal 'tape check without infrared' 'NO INFRARED at 09:05' $d2.Summary.Tape
        Assert-Equal 'failed tape check is no recording' 2 $d2.Summary.Recordings
        $d3 = Get-SessionData (Join-Path $tmp 'class-20990109')
        Assert-Equal 'empty session people' 0 $d3.People.Count
        Assert-Equal 'empty session next' 'p01' $d3.NextId
        Assert-Equal 'empty session header' 'class-20990109     0 people, 0 recordings (0 min)     tape check: not done yet     empty room: 0x' (Format-HeaderText $d3)

        # ---- names, items
        Assert-Equal 'session name' 'class-20261127' (Get-SessionName '' ([datetime]'2026-11-27T14:30:00'))
        Assert-Equal 'session override' 'test-1' (Get-SessionName 'test-1' ([datetime]'2026-11-27T14:30:00'))
        Assert-Equal 'items ok' $true (Test-ItemList 'full')
        Assert-Equal 'items list ok' $true (Test-ItemList 'circle, zigzag,practice-steer')
        Assert-Equal 'items bad' $false (Test-ItemList 'circle,dance')
        Assert-Equal 'items empty' $false (Test-ItemList ' ')
        Assert-Equal 'person items tapecheck' $false (Test-PersonItems 'tapecheck')
        Assert-Equal 'person items empty,tapecheck' $false (Test-PersonItems 'empty,tapecheck')
        Assert-Equal 'person items practice' $true (Test-PersonItems 'practice')
        Assert-Equal 'run title' 'full training set' (Get-RunTitle 'full')
        Assert-Equal 'run title list' 'circle, practice, the tip steers' (Get-RunTitle 'circle,practice-steer')
        Assert-Equal 'path arg' 'C:\a b' (Format-PathArg 'C:\a b\')
        Assert-Equal 'path arg root' 'C:\' (Format-PathArg 'C:\')

        # ---- the console's command line
        $none = Get-PassThrough @{}
        Assert-Equal 'no pass-through' 0 $none.Count
        $a1 = New-ConsoleArgs 'C:\kinect\class\class-training.ps1' 'full' 'new' 'right' 'tip' $none
        Assert-Equal 'args full new' '-NoProfile -ExecutionPolicy Bypass -File C:\kinect\class\class-training.ps1 -Run full -Person new -Hand right -Wand tip -Once' ($a1 -join ' ')
        $a2 = New-ConsoleArgs 'C:\kinect\class\class-training.ps1' 'tapecheck' 'p03' 'left' 'none' $none
        Assert-Equal 'args tapecheck (no person, no wand)' '-NoProfile -ExecutionPolicy Bypass -File C:\kinect\class\class-training.ps1 -Run tapecheck -Hand left -Once' ($a2 -join ' ')
        $pt = Get-PassThrough @{ Exe = 'C:\fake dir\K.exe'; Root = 'C:\rec dir\'; Fast = [double]2.5; NoBeep = [switch]$true; Session = 'class-x'; Console = 'ignored' }
        Assert-Equal 'pass-through keys' 'Exe|Root|Session|Fast|NoBeep' (Join-Values $pt.Keys)
        Assert-Equal 'pass-through fast' '2.5' $pt['Fast']
        Assert-Equal 'pass-through root trimmed' 'C:\rec dir' $pt['Root']
        $pt2 = Get-PassThrough @{ Fast = [double]10; NoBeep = [switch]$false; Exe = '' }
        Assert-Equal 'pass-through fast 10, no NoBeep, no empty Exe' 'Fast=10' (Join-Values ($pt2.Keys | ForEach-Object { $_ + '=' + $pt2[$_] }))
        $a3 = New-ConsoleArgs 'C:\kinect\class\class-training.ps1' 'thrust-hip,circle' 'p02' 'left' 'none' $pt
        $ps = 'C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe'
        $l1 = Get-LaunchSpec $a3 $ps 'C:\Windows\System32\conhost.exe'
        Assert-Equal 'launch conhost file' 'C:\Windows\System32\conhost.exe' $l1.FilePath
        Assert-Equal 'launch conhost args' ($ps + ' -NoProfile -ExecutionPolicy Bypass -File C:\kinect\class\class-training.ps1 -Run "thrust-hip,circle" -Person p02 -Hand left -Wand none -Once -Exe "C:\fake dir\K.exe" -Root "C:\rec dir" -Session class-x -Fast 2.5 -NoBeep') $l1.Arguments
        $l2 = Get-LaunchSpec $a1 $ps ''
        Assert-Equal 'launch no conhost' $ps $l2.FilePath
        Assert-Equal 'launch no conhost args' ($a1 -join ' ') $l2.Arguments

        # ---- quoting: what CommandLineToArgvW reads back
        function Split-WinArgs([string]$Line) {
            $out = New-Object System.Collections.Generic.List[string]
            $i = 0; $n = $Line.Length
            while ($true) {
                while ($i -lt $n -and ($Line[$i] -eq ' ' -or $Line[$i] -eq "`t")) { $i++ }
                if ($i -ge $n) { break }
                $sb = New-Object System.Text.StringBuilder
                $inQ = $false
                while ($i -lt $n) {
                    $c = [string]$Line[$i]
                    if (-not $inQ -and ($c -eq ' ' -or $c -eq "`t")) { break }
                    if ($c -eq '\') {
                        $bs = 0
                        while ($i -lt $n -and [string]$Line[$i] -eq '\') { $bs++; $i++ }
                        if ($i -lt $n -and [string]$Line[$i] -eq '"') {
                            $null = $sb.Append('\' * [int][Math]::Floor($bs / 2))
                            if ($bs % 2 -eq 1) { $null = $sb.Append('"'); $i++ }
                        } else {
                            $null = $sb.Append('\' * $bs)
                        }
                        continue
                    }
                    if ($c -eq '"') { $inQ = -not $inQ; $i++; continue }
                    $null = $sb.Append($c); $i++
                }
                $out.Add($sb.ToString())
            }
            return ,($out.ToArray())
        }
        $tricky = @('plain', 'C:\a b\c.ps1', 'thrust-hip,circle', 'say "hi"', 'x y\', 'a\\b', 'C:\', "tab`tin", '%PATH%')
        $back = Split-WinArgs (ConvertTo-ArgLine $tricky)
        Assert-Equal 'quoting round trip' (Join-Values $tricky) (Join-Values $back)
        Assert-Equal 'quoting round trip count' $tricky.Count $back.Count
        $back2 = Split-WinArgs (ConvertTo-ArgLine @('a', '', 'b'))
        Assert-Equal 'quoting empty argument' 3 $back2.Count

        # ---- last-person.txt
        $since = Get-Date
        $lp = Join-Path $s1 'last-person.txt'
        Assert-Equal 'last person missing' $null (Read-LastPerson $s1 $since)
        [IO.File]::WriteAllText($lp, "p05`r`n", $ascii)
        Assert-Equal 'last person' 'p05' (Read-LastPerson $s1 $since)
        (Get-Item -LiteralPath $lp).LastWriteTime = $since.AddHours(-1)
        Assert-Equal 'last person too old' $null (Read-LastPerson $s1 $since)
        [IO.File]::WriteAllText($lp, 'hello', $ascii)
        Assert-Equal 'last person garbage' $null (Read-LastPerson $s1 $since)
        [IO.File]::WriteAllText($lp, 'p103', $ascii)
        Assert-Equal 'last person 3 digits' 'p103' (Read-LastPerson $s1 $since)

        # ---- a real start: this PowerShell runs a fake console with the built command line, the GUI's wait loop
        $fakeDir = Join-Path $tmp 'fake console dir'
        New-Item -ItemType Directory -Path $fakeDir -Force | Out-Null
        $fake = Join-Path $fakeDir 'fake console.ps1'
        $fakeCode = @'
param([string]$Run = '', [string]$Person = '', [string]$Hand = '', [string]$Wand = '', [switch]$Once,
      [string]$Exe = '', [string]$Root = '', [string]$Game = '', [string]$Session = '', [double]$Fast = 1, [switch]$NoBeep)
$dir = Join-Path $Root $Session
if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
$o = [ordered]@{ Run = $Run; Person = $Person; Hand = $Hand; Wand = $Wand; Once = [bool]$Once; Exe = $Exe; Root = $Root
                 Game = $Game; Session = $Session; Fast = $Fast; NoBeep = [bool]$NoBeep; Keys = ((@($PSBoundParameters.Keys) | Sort-Object) -join ',') }
[IO.File]::WriteAllText((Join-Path $dir 'fake-args.json'), (ConvertTo-Json $o), [Text.Encoding]::ASCII)
if ($Person -eq 'new') { [IO.File]::WriteAllText((Join-Path $dir 'last-person.txt'), "p07`r`n", [Text.Encoding]::ASCII) }
exit 5
'@
        [IO.File]::WriteAllText($fake, $fakeCode, $ascii)
        $fakeRoot = Join-Path $tmp 'rec root'
        $ptRun = Get-PassThrough @{ Exe = 'C:\fake dir\K.exe'; Root = ($fakeRoot + [IO.Path]::DirectorySeparatorChar); Session = 'class-20990103'; Fast = [double]2.5; NoBeep = [switch]$true; Game = 'D:\g\WandArena.exe' }
        $runArgs = New-ConsoleArgs $fake 'raise,circle' 'new' 'left' 'none' $ptRun
        $spec = Get-LaunchSpec $runArgs (Get-PowerShellExe) ''
        $spec.WorkDir = $fakeDir
        $start = Get-Date
        $proc = Start-ConsoleRun $spec $true
        $deadline = (Get-Date).AddSeconds(90)
        while (-not $proc.HasExited -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 100 }
        Assert-Equal 'fake console exited' $true $proc.HasExited
        Assert-Equal 'fake console exit code' 5 $proc.ExitCode
        $jsonPath = Join-Path (Join-Path $fakeRoot 'class-20990103') 'fake-args.json'
        if (Test-Path -LiteralPath $jsonPath) {
            $got = Get-Content -LiteralPath $jsonPath -Raw | ConvertFrom-Json
            Assert-Equal 'console got Run' 'raise,circle' $got.Run
            Assert-Equal 'console got Person' 'new' $got.Person
            Assert-Equal 'console got Hand' 'left' $got.Hand
            Assert-Equal 'console got Wand' 'none' $got.Wand
            Assert-Equal 'console got Once' $true $got.Once
            Assert-Equal 'console got Exe' 'C:\fake dir\K.exe' $got.Exe
            Assert-Equal 'console got Root' $fakeRoot $got.Root
            Assert-Equal 'console got Game' 'D:\g\WandArena.exe' $got.Game
            Assert-Equal 'console got Session' 'class-20990103' $got.Session
            Assert-Equal 'console got Fast' '2.5' ([double]$got.Fast).ToString([Globalization.CultureInfo]::InvariantCulture)
            Assert-Equal 'console got NoBeep' $true $got.NoBeep
            Assert-Equal 'console got exactly these' 'Exe,Fast,Game,Hand,NoBeep,Once,Person,Root,Run,Session,Wand' $got.Keys
        } else {
            Assert-Equal 'fake console wrote its arguments' 'yes' ('no: ' + $jsonPath)
        }
        Assert-Equal 'last person after the run' 'p07' (Read-LastPerson (Join-Path $fakeRoot 'class-20990103') $start)

        # ---- on Windows: build the window (not shown) on the fake session and use it a little
        if ($OnWindows) {
            try {
                Initialize-WinForms
                $script:RootDir = $tmp
                $script:SessionOverride = 'class-20990101'
                $script:ComboIds = $null
                $form = New-MainForm
                Set-Status 'self-test' 'info'
                Update-View
                Assert-Equal 'ui people in the list' 4 $script:Ui.Person.Items.Count
                Assert-Equal 'ui table rows' 3 $script:Ui.Grid.Rows.Count
                Assert-Equal 'ui table columns' $GridColumns.Count $script:Ui.Grid.Columns.Count
                Assert-Equal 'ui select p02' $true (Select-Person 'p02')
                Assert-Equal 'ui p02 is left-handed' $true $script:Ui.Left.Checked
                Assert-Equal 'ui selected id' 'p02' (Get-SelectedPersonId)
                $null = Select-Person 'p03'
                Assert-Equal 'ui p03 has no wand' $true $script:Ui.None.Checked
                Assert-Equal 'ui steer off without wand' $false $script:Ui.Steer.Enabled
                Update-View
                Assert-Equal 'ui refresh keeps the person' 'p03' (Get-SelectedPersonId)
                $null = Select-Person 'new'
                Assert-Equal 'ui new person: right hand' $true $script:Ui.Right.Checked
                $script:Ui.Tip.Checked = $true
                Assert-Equal 'ui steer on with wand' $true $script:Ui.Steer.Enabled
                $script:Proc = 'running'
                Update-ButtonStates
                Assert-Equal 'ui locked while running' $false $script:Ui.Person.Enabled
                $script:Proc = $null
                Update-ButtonStates
                Assert-Equal 'ui unlocked' $true $script:Ui.Person.Enabled
                # the end of a run: the (exited) fake console as the run, p02 in last-person.txt
                $null = Select-Person 'new'
                [IO.File]::WriteAllText((Join-Path $s1 'last-person.txt'), "p02`r`n", $ascii)
                $script:Proc = $proc
                $script:RunStart = (Get-Date).AddSeconds(-10)
                $script:RunTitle = 'self-test'
                Test-RunFinished
                Assert-Equal 'ui run finished' $false (Test-RunActive)
                Assert-Equal 'ui last person selected' 'p02' (Get-SelectedPersonId)
                Assert-Equal 'ui status after the run' $true ($script:Ui.Status.Text.IndexOf('p02 is selected') -ge 0)
                Assert-Equal 'ui unlocked after the run' $true $script:Ui.Person.Enabled
                $script:Timer.Dispose()
                $form.Dispose()
            } catch {
                Assert-Equal 'ui build' 'ok' ('error: ' + $_.Exception.Message + ' ' + $_.InvocationInfo.PositionMessage)
            }
        } else {
            Write-Host '(window part skipped: no WinForms here)'
        }
    } catch {
        Assert-Equal 'self-test ran through' 'ok' ('error: ' + $_.Exception.Message + ' ' + $_.InvocationInfo.PositionMessage)
    } finally {
        Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue
    }
    Write-Host ('class-gui self-test: {0} checks, {1} failed' -f $script:Checks, $script:Failed)
    if ($script:Failed -gt 0) { return 1 }
    return 0
}

# ------------------------------------------------------------------ main

$script:RootDir = Format-PathArg $Root
$script:SessionOverride = $Session
$script:PassThrough = Get-PassThrough $PSBoundParameters
$script:MetaCache = @{}
$script:Ui = $null
$script:Data = $null
$script:ComboIds = $null
$script:Filling = $false
$script:Proc = $null
$script:Timer = $null
$script:Ticks = 0
$script:RunStart = Get-Date
$script:RunTitle = ''

if ($SelfTest) {
    $code = Invoke-SelfTest
    exit $code
}

try {
    Start-Gui
} catch {
    $msg = 'Wand Training could not open its window: ' + $_.Exception.Message + "`r`n" + $_.InvocationInfo.PositionMessage
    try { $null = [System.Windows.Forms.MessageBox]::Show($msg, 'Wand Training') } catch { Write-Host $msg }
    exit 1
}
exit 0
