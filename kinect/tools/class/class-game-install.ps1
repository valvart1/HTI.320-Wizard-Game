# Installs the game chooser on the Kinect laptop (run by kinect/tools/class-game.sh over ssh, from the staging
# folder C:\kinect\tmp\class-game):
#   1. checks game-options.ps1 (and this script) with this PowerShell's own parser, ASCII only, and both .cmd files
#      for CRLF
#   2. the new bridge: C:\kinect\class\recorder\* (installed by class-deploy.sh) -> <WizardGame>\builds\WandBridge-ir\,
#      KinectRecorder.exe(.config) renamed back to WandBridge.exe(.config). A WandBridge running from WandBridge-ir is
#      stopped first; other WandBridge processes (the usual game's) and KinectRecorder are left alone.
#   3. game-options.ps1 -> <WizardGame>\, Start-Wizard-Game-pointing.cmd -> <Desktop>\Start Wizard Game (wand pointing).cmd;
#      every other .cmd / .bat on the Desktop and in <WizardGame> -> C:\kinect\old-launchers
#   4. game-options.ps1 -SelfTest (the choices and the command lines, nothing started): a failure is reported (FAIL),
#      the files stay installed. Then whether the bridge knows wand pointing, and the calibration file.
# Never touches builds\WandBridge, builds\WandArena or builds\WandArena-next.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File class-game-install.ps1 [-Stage <folder>]
#            [-ClassDir C:\kinect\class] [-WizardGame C:\Users\Magnus\Desktop\wizard_game]
# Ends with "GAMEINSTALL=OK ..." or "GAMEINSTALL=FAIL <reasons>" (exit 0 / 1; exit 3 = refused: no recorder yet).
# Windows PowerShell 5.1, ASCII only.
param(
    [string]$Stage = '',
    [string]$ClassDir = 'C:\kinect\class',
    [string]$WizardGame = 'C:\Users\Magnus\Desktop\wizard_game'
)
$ErrorActionPreference = 'Stop'
if ($Stage -eq '') { $Stage = $PSScriptRoot }

$failures = New-Object System.Collections.Generic.List[string]
function Add-Failure([string]$why) { $script:failures.Add($why); Write-Output "  FAIL: $why" }
function Finish {
    if ($script:failures.Count -gt 0) { Write-Output ('GAMEINSTALL=FAIL ' + ($script:failures -join '; ')); exit 1 }
    Write-Output ('GAMEINSTALL=OK ' + $script:okText); exit 0
}
$okText = ''

function Copy-WithRetry([string]$from, [string]$to) {
    for ($try = 1; ; $try++) {
        try { Copy-Item -LiteralPath $from -Destination $to -Force; return }
        catch { if ($try -ge 5) { throw }; Start-Sleep -Milliseconds 700 }
    }
}

try {
    $recorder = Join-Path $ClassDir 'recorder'
    $recExe = Join-Path $recorder 'KinectRecorder.exe'
    $builds = Join-Path $WizardGame 'builds'
    $irDir = Join-Path $builds 'WandBridge-ir'
    $options = Join-Path $Stage 'game-options.ps1'
    $cmdStaged = Join-Path $Stage 'Start-Wizard-Game-pointing.cmd'
    $pointingFile = 'C:\kinect\pointing\pointing.txt'

    # 0. preconditions
    if (-not (Test-Path -LiteralPath $recExe)) {
        Write-Output "  REFUSED: no $recExe : the class bridge is not installed yet."
        Write-Output '  Run kinect/tools/class-deploy.sh on the Mac first (it builds the bridge and installs the recorder).'
        Write-Output 'GAMEINSTALL=FAIL refused: the recorder is not installed (run class-deploy.sh first)'
        exit 3
    }
    if (-not (Test-Path -LiteralPath $builds)) {
        Add-Failure "no $builds (is the game installed in $WizardGame ?)"
        Finish
    }
    foreach ($f in @($options, $cmdStaged)) {
        if (-not (Test-Path -LiteralPath $f)) { Add-Failure "not staged: $f" }
    }
    if ($failures.Count -gt 0) { Finish }

    # 1. parse check (Windows PowerShell 5.1 here)
    Write-Output ('== 1. parse check (PowerShell ' + $PSVersionTable.PSVersion.ToString() + ')')
    foreach ($f in @($options, $PSCommandPath)) {
        if (-not $f) { continue }
        $tokens = $null; $errors = $null
        [void][System.Management.Automation.Language.Parser]::ParseFile($f, [ref]$tokens, [ref]$errors)
        foreach ($e in $errors) { Add-Failure ("{0}:{1}: {2}" -f (Split-Path -Leaf $f), $e.Extent.StartLineNumber, $e.Message) }
        $bytes = [System.IO.File]::ReadAllBytes($f)
        $non = 0
        foreach ($b in $bytes) { if ($b -gt 127) { $non++ } }
        if ($non -gt 0) { Add-Failure ("{0}: {1} non-ASCII byte(s)" -f (Split-Path -Leaf $f), $non) }
    }
    foreach ($f in @($cmdStaged)) {
        $cmdText = [System.IO.File]::ReadAllText($f)
        if (($cmdText -replace "`r`n", '') -match "`n") { Add-Failure ((Split-Path -Leaf $f) + ' has LF line endings (needs CRLF)') }
        $non = 0
        foreach ($b in [System.IO.File]::ReadAllBytes($f)) { if ($b -gt 127) { $non++ } }
        if ($non -gt 0) { Add-Failure ("{0}: {1} non-ASCII byte(s)" -f (Split-Path -Leaf $f), $non) }
    }
    if ($failures.Count -gt 0) { Write-Output '  nothing installed'; Finish }
    Write-Output '  game-options.ps1 parses, ASCII only; the start file has CRLF'

    # 2. the new bridge -> builds\WandBridge-ir
    Write-Output "== 2. the new bridge -> $irDir"
    $running = @()
    foreach ($p in @(Get-Process -Name 'WandBridge' -ErrorAction SilentlyContinue)) {
        $path = $null
        try { $path = $p.Path } catch { }
        if (-not $path) {
            try { $path = (Get-CimInstance Win32_Process -Filter ("ProcessId=" + $p.Id) -ErrorAction Stop).ExecutablePath } catch { }
        }
        if ($path -and $path.StartsWith($irDir, [System.StringComparison]::OrdinalIgnoreCase)) { $running += $p }
    }
    if ($running.Count -gt 0) {
        Write-Output ("  stopping the WandBridge running from WandBridge-ir (process " + (($running | ForEach-Object { $_.Id }) -join ', ') + ')')
        $running | Stop-Process -Force -ErrorAction SilentlyContinue
        foreach ($p in $running) { try { [void]$p.WaitForExit(5000) } catch { } }
        Start-Sleep -Milliseconds 500
    }
    $new = $irDir + '.new'
    if (Test-Path -LiteralPath $new) { Remove-Item -LiteralPath $new -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $new | Out-Null
    foreach ($item in @(Get-ChildItem -LiteralPath $recorder -Force)) {
        $dest = $item.Name
        if ($item.Name -ieq 'KinectRecorder.exe') { $dest = 'WandBridge.exe' }
        elseif ($item.Name -ieq 'KinectRecorder.exe.config') { $dest = 'WandBridge.exe.config' }
        elseif ($item.Name -ieq 'WandBridge.exe' -or $item.Name -ieq 'WandBridge.exe.config') { continue }
        if ($item.PSIsContainer) { Copy-Item -LiteralPath $item.FullName -Destination (Join-Path $new $dest) -Recurse -Force }
        else { Copy-WithRetry $item.FullName (Join-Path $new $dest) }
    }
    $hashA = (Get-FileHash -LiteralPath $recExe -Algorithm SHA256).Hash
    $hashB = (Get-FileHash -LiteralPath (Join-Path $new 'WandBridge.exe') -Algorithm SHA256).Hash
    if ($hashA -ne $hashB) { Add-Failure 'the copied WandBridge.exe differs from KinectRecorder.exe'; Finish }
    if ((Test-Path -LiteralPath (Join-Path $recorder 'KinectRecorder.exe.config')) -and -not (Test-Path -LiteralPath (Join-Path $new 'WandBridge.exe.config'))) {
        Add-Failure 'WandBridge.exe.config was not copied'; Finish
    }
    $old = $irDir + '.old'
    if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old -Recurse -Force }
    if (Test-Path -LiteralPath $irDir) {
        $moved = $false
        for ($try = 1; $try -le 5 -and -not $moved; $try++) {
            try { Rename-Item -LiteralPath $irDir -NewName (Split-Path -Leaf $old); $moved = $true }
            catch { Start-Sleep -Milliseconds 800 }
        }
        if (-not $moved) { Add-Failure "cannot replace $irDir (a file in it is in use?); the new copy is in $new"; Finish }
    }
    Rename-Item -LiteralPath $new -NewName (Split-Path -Leaf $irDir)
    if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old -Recurse -Force -ErrorAction SilentlyContinue }
    $n = @(Get-ChildItem -LiteralPath $irDir -Recurse -File).Count
    $extras = @()
    foreach ($d in @('templates', 'models')) { if (Test-Path -LiteralPath (Join-Path $irDir $d)) { $extras += $d } }
    $built = (Get-Item -LiteralPath $recExe).LastWriteTime.ToString('yyyy-MM-dd HH:mm')
    Write-Output ("  WandBridge.exe (the recorder built $built), $n files" + $(if ($extras.Count) { ', with ' + ($extras -join ' and ') } else { '' }))

    # 3. game-options.ps1 next to the game and ONE start file on the Desktop (30 Nov): every other .cmd / .bat on the
    #    Desktop and in the game folder (the chooser, the calibration and training launchers, the old start file) is
    #    moved to C:\kinect\old-launchers, out of the way but not lost.
    $desktop = Split-Path -Parent $WizardGame
    $startName = 'Start Wizard Game (wand pointing).cmd'
    Write-Output "== 3. game-options.ps1 -> $WizardGame, $startName -> $desktop"
    Copy-WithRetry $options (Join-Path $WizardGame 'game-options.ps1')
    Copy-WithRetry $cmdStaged (Join-Path $desktop $startName)
    $archive = 'C:\kinect\old-launchers'
    foreach ($dir in @($desktop, $WizardGame)) {
        $old = @(Get-ChildItem -LiteralPath $dir -File -ErrorAction SilentlyContinue |
                 Where-Object { ($_.Extension -eq '.cmd' -or $_.Extension -eq '.bat') -and $_.Name -ne $startName })
        foreach ($f in $old) {
            if (-not (Test-Path -LiteralPath $archive)) { New-Item -ItemType Directory -Force -Path $archive | Out-Null }
            Move-Item -LiteralPath $f.FullName -Destination (Join-Path $archive $f.Name) -Force
            Write-Output ('  moved away: ' + $f.FullName)
        }
    }
    # shortcuts on the Desktop to a .cmd / .bat that is gone now (the old "Start Wizard Game.lnk") go the same way
    $shell = New-Object -ComObject WScript.Shell
    foreach ($l in @(Get-ChildItem -LiteralPath $desktop -Filter '*.lnk' -File -ErrorAction SilentlyContinue)) {
        $target = $shell.CreateShortcut($l.FullName).TargetPath
        if ($target -match '\.(cmd|bat)$' -and -not (Test-Path -LiteralPath $target)) {
            if (-not (Test-Path -LiteralPath $archive)) { New-Item -ItemType Directory -Force -Path $archive | Out-Null }
            Move-Item -LiteralPath $l.FullName -Destination (Join-Path $archive $l.Name) -Force
            Write-Output ('  moved away: ' + $l.FullName + ' (pointed to ' + $target + ')')
        }
    }
    Write-Output "  game-options.ps1, $startName"

    # 4. the chooser's self test (no process is started), and what wand pointing will find
    Write-Output '== 4. game-options.ps1 -SelfTest'
    $installed = Join-Path $WizardGame 'game-options.ps1'
    $psExe = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    if (-not (Test-Path -LiteralPath $psExe)) { $psExe = 'powershell.exe' }
    # Native programs' output read as text: stderr lines must not stop this script (Stop would make them errors).
    $ErrorActionPreference = 'Continue'
    $selfLines = @()
    $selfCode = 1
    try {
        $selfLines = @(& $psExe -NoProfile -ExecutionPolicy Bypass -File $installed -SelfTest -WizardGame $WizardGame 2>&1 | ForEach-Object { [string]$_ })
        $selfCode = $LASTEXITCODE
    }
    catch { $selfLines += ('could not run it: ' + $_.Exception.Message) }
    foreach ($l in $selfLines) { if ($l -match 'FAIL|SELFTEST=|could not') { Write-Output "  $l" } }
    if ($selfCode -ne 0) { Add-Failure "game-options.ps1 -SelfTest failed (exit $selfCode; the files are installed)" }
    $pointingNote = 'no wand pointing calibration yet (run "Calibrate Wand Pointing.cmd")'
    if (Test-Path -LiteralPath $pointingFile) {
        $pointingNote = 'wand pointing calibrated ' + (Get-Item -LiteralPath $pointingFile).LastWriteTime.ToString('yyyy-MM-dd HH:mm')
    }
    Write-Output "  $pointingFile : $pointingNote"
    $helpLines = @()
    try { $helpLines = @(& (Join-Path $irDir 'WandBridge.exe') --help 2>&1 | ForEach-Object { [string]$_ }) } catch { }
    $ErrorActionPreference = 'Stop'
    $knowsPointing = (($helpLines -join "`n") -match 'calibrate-pointing|--aim')
    if ($knowsPointing) { Write-Output '  WandBridge-ir knows wand pointing (calibrate-pointing, --aim pointing)' }
    else { Write-Output '  ! WandBridge-ir does not list calibrate-pointing or --aim in its help: an older bridge? (wand pointing then falls back to arm only)' }

    # what the chooser will find
    $next = Join-Path (Join-Path $builds 'WandArena-next') 'WandArena.exe'
    if (Test-Path -LiteralPath $next) {
        $dep = Join-Path (Join-Path $builds 'WandArena-next') 'DEPLOYED.txt'
        $when = (Get-Item -LiteralPath $next).LastWriteTime.ToString('yyyy-MM-dd HH:mm')
        if (Test-Path -LiteralPath $dep) {
            $line = @(Get-Content -LiteralPath $dep | Where-Object { $_ -match '^Player built' }) | Select-Object -First 1
            if ($line) { $when = $line }
        }
        Write-Output "  builds\WandArena-next: $when"
        $okText = 'WandBridge-ir and the start file installed; WandArena-next present; ' + $pointingNote
        if (-not $knowsPointing) { $okText += '; WandBridge-ir without wand pointing (older bridge?)' }
    }
    else {
        Write-Output '  builds\WandArena-next: MISSING (the chooser stops with a message)'
        Add-Failure 'WandBridge-ir and the chooser are installed, but builds\WandArena-next is missing: the chooser starts no game until class-game.sh --player deploys it'
    }
    Finish
}
catch {
    Add-Failure ("unexpected error: " + $_.Exception.Message)
    Write-Output ('GAMEINSTALL=FAIL ' + ($failures -join '; '))
    exit 1
}
