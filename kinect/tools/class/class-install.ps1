# Installs the class wand-training kit on the Kinect laptop (run by kinect/tools/class-deploy.sh over ssh;
# the team's page is kinect/CLASS-TRAINING.md):
#   - the freshly built bridge (bin\Release\net48 with templates\ and models\) -> C:\kinect\class\recorder,
#     WandBridge.exe renamed to KinectRecorder.exe and WandBridge.exe.config to KinectRecorder.exe.config, so
#     tools that stop "WandBridge" processes cannot interrupt a take (the game's builds\WandBridge is not touched)
#   - the guided console (class-training.ps1 and any other console scripts from -Stage) -> C:\kinect\class\
#   - the desktop launchers from -Stage: Wand-Training.cmd -> <Desktop>\Wand Training.cmd (the window) and
#     Wand-Training-text.cmd -> <Desktop>\Wand Training (text).cmd (the text menu); nothing else is removed
# A KinectRecorder that is still running is stopped first (a take in progress is lost).
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File class-install.ps1 -Build <...\bin\Release\net48>
#            [-Stage <folder with the console files>] [-ClassDir C:\kinect\class] [-Desktop C:\Users\Magnus\Desktop]
# Prints one line per step and ends with "INSTALL=OK" or "INSTALL=FAIL <reasons>" (exit code 0 / 1).
param(
    [Parameter(Mandatory = $true)][string]$Build,
    [string]$Stage = '',
    [string]$ClassDir = 'C:\kinect\class',
    [string]$Desktop = 'C:\Users\Magnus\Desktop'
)
$ErrorActionPreference = 'Stop'
if ($Stage -eq '') { $Stage = $PSScriptRoot }

# The deploy's own helpers are staged next to the console but are not part of it.
$helpers = @('class-install.ps1', 'class-smoke.ps1', 'class-parsecheck.ps1', 'class-eval.ps1', 'run-in-desktop.ps1')

$failures = New-Object System.Collections.Generic.List[string]
function Add-Failure([string]$why) { $script:failures.Add($why); Write-Output "  FAIL: $why" }

# Runs a program and returns its exit code and output lines (stderr included) without stopping this script.
function Invoke-Program([string]$exe, [string[]]$arguments) {
    $old = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $lines = @(& $exe @arguments 2>&1 | ForEach-Object { "$_" })
        $code = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $old }
    return [pscustomobject]@{ Code = $code; Lines = $lines }
}

# Copy-Item with a few retries: a process that was just stopped can hold its exe for a moment.
function Copy-WithRetry([string]$from, [string]$to) {
    for ($try = 1; ; $try++) {
        try { Copy-Item -LiteralPath $from -Destination $to -Force; return }
        catch {
            if ($try -ge 5) { throw }
            Start-Sleep -Milliseconds 700
        }
    }
}

try {
    $recorder = Join-Path $ClassDir 'recorder'
    $exe = Join-Path $recorder 'KinectRecorder.exe'

    # 1. the build
    $built = Join-Path $Build 'WandBridge.exe'
    if (-not (Test-Path -LiteralPath $built)) {
        Add-Failure "no WandBridge.exe in $Build (did the build run?)"
        Write-Output ('INSTALL=FAIL ' + ($failures -join '; '))
        exit 1
    }
    $builtTime = (Get-Item -LiteralPath $built).LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss')
    Write-Output "  build: $built ($builtTime)"
    $templates = Join-Path $Build 'templates\gestures.txt'
    if (-not (Test-Path -LiteralPath $templates)) { Add-Failure "the build has no templates\gestures.txt (spells would use the built-in templates only)" }
    if (-not (Test-Path -LiteralPath (Join-Path $Build 'models'))) { Add-Failure "the build has no models\ folder (no trained veto model)" }

    # 2. stop a running recorder (and an eval running from its KinectEval.exe copy: it holds the DLLs)
    $running = @(Get-Process -Name 'KinectRecorder', 'KinectEval' -ErrorAction SilentlyContinue)
    if ($running.Count -gt 0) {
        Write-Output "  stopping $($running.Count) running KinectRecorder/KinectEval (pid $(($running | ForEach-Object { $_.Id }) -join ', '))"
        $running | Stop-Process -Force -ErrorAction SilentlyContinue
        for ($i = 0; $i -lt 20 -and @(Get-Process -Name 'KinectRecorder', 'KinectEval' -ErrorAction SilentlyContinue).Count -gt 0; $i++) { Start-Sleep -Milliseconds 250 }
    }

    # 3. copy the build, then the renamed exe and config
    foreach ($dir in $ClassDir, $recorder, (Join-Path $ClassDir 'recordings')) {
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
    }
    $copy = Invoke-Program 'robocopy' @($Build, $recorder, '/E', '/XF', 'WandBridge.exe', 'WandBridge.exe.config',
        '/NJH', '/NJS', '/NDL', '/NP', '/NS', '/NC', '/R:2', '/W:1')
    if ($copy.Code -ge 8) {
        $copy.Lines | Where-Object { $_.Trim() } | Select-Object -First 10 | ForEach-Object { Write-Output "    $_" }
        Add-Failure "robocopy $Build -> $recorder failed (exit code $($copy.Code))"
    }
    else {
        $n = @($copy.Lines | Where-Object { $_.Trim() }).Count
        Write-Output "  copied the build to $recorder ($n changed files)"
    }
    Copy-WithRetry $built $exe
    $builtConfig = Join-Path $Build 'WandBridge.exe.config'
    if (Test-Path -LiteralPath $builtConfig) { Copy-WithRetry $builtConfig (Join-Path $recorder 'KinectRecorder.exe.config') }
    else { Write-Output '  note: the build has no WandBridge.exe.config (no binding redirects to copy)' }

    # 4. check what is installed
    if ((Get-FileHash -LiteralPath $exe).Hash -ne (Get-FileHash -LiteralPath $built).Hash) { Add-Failure "$exe is not the new build" }
    $dlls = @(Get-ChildItem -LiteralPath $recorder -Filter '*.dll' -File).Count
    $templateFile = Join-Path $recorder 'templates\gestures.txt'
    $templateLines = if (Test-Path -LiteralPath $templateFile) { @(Get-Content -LiteralPath $templateFile | Where-Object { $_ -and -not $_.StartsWith('#') }).Count } else { 0 }
    $models = @(Get-ChildItem -LiteralPath (Join-Path $recorder 'models') -File -ErrorAction SilentlyContinue | ForEach-Object { $_.Name })
    Write-Output "  installed: $exe, $dlls DLLs, templates\gestures.txt ($templateLines lines), models\: $(if ($models.Count) { $models -join ', ' } else { 'none' })"

    # 5. does this build know the class options? "record <existing file> --ir-record --meta ..." stops with
    #    "already exists" when it does (before it would open the Kinect) and with "does not know the option" when not.
    $probe = Invoke-Program $exe @('record', $PSCommandPath, '--ir-record', '--skip-mic-check', '--meta', 'person=p00;take=probe')
    $probeText = $probe.Lines -join ' '
    if ($probeText -match 'already exists') {
        Write-Output '  the recorder knows --ir-record and --meta'
    }
    elseif ($probeText -match 'does not know the option|unknown option') {
        Add-Failure ("this build does not know the class options: " + (($probe.Lines | Select-Object -First 1) -join ''))
    }
    else {
        Write-Output "  note: unexpected answer to the option check (exit code $($probe.Code)): $probeText"
    }

    # 6. the console and its launcher
    $consoleFiles = @(Get-ChildItem -LiteralPath $Stage -Filter 'class-*.ps1' -File | Where-Object { $helpers -notcontains $_.Name })
    if (-not ($consoleFiles | Where-Object { $_.Name -eq 'class-training.ps1' })) {
        Add-Failure "class-training.ps1 is missing in $Stage"
    }
    foreach ($f in $consoleFiles) {
        Copy-WithRetry $f.FullName (Join-Path $ClassDir $f.Name)
        Write-Output "  console: $(Join-Path $ClassDir $f.Name)"
    }
    $launchers = [ordered]@{ 'Wand-Training.cmd' = 'Wand Training.cmd'; 'Wand-Training-text.cmd' = 'Wand Training (text).cmd' }
    foreach ($staged in $launchers.Keys) {
        $launcher = Join-Path $Stage $staged
        if (-not (Test-Path -LiteralPath $launcher)) {
            Add-Failure "$staged (a desktop launcher) is missing in $Stage"
        }
        elseif (-not (Test-Path -LiteralPath $Desktop -PathType Container)) {
            Add-Failure "no desktop folder $Desktop"
        }
        else {
            $target = Join-Path $Desktop $launchers[$staged]
            Copy-WithRetry $launcher $target
            Write-Output "  desktop launcher: $target"
        }
    }
}
catch {
    Add-Failure ('unexpected error: ' + $_.Exception.Message)
}

if ($failures.Count -eq 0) { Write-Output 'INSTALL=OK'; exit 0 }
Write-Output ('INSTALL=FAIL ' + ($failures -join '; '))
exit 1
