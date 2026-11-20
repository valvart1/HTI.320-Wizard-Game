# The laptop half of Tools/quest-check.sh: compile-checks one builder's PRIVATE copy of the WandArena Unity
# project, so several people (or agents) can check their code at the same time without ever running two Unity
# editors at once (the laptop has 8 GB of RAM) and without touching the real project.
#
# The check itself (the "job") runs as a scheduled task inside the desktop session, detached from the SSH
# session that started it: the Wi-Fi drops SSH connections now and then, and Unity needs the desktop session
# anyway (its licence belongs to the logged-in user). quest-check.sh starts the job and then polls its output.
#
#   quest-check.ps1 -Builder level -RunId <id> -Start [job options]   register + start the job, return at once
#   quest-check.ps1 -Builder level -RunId <id> -Poll [-Skip n]        print the job's output from line n on, then
#                                                                     "QC-STATE running", "done <exit code>" or "dead"
#   quest-check.ps1 -Builder level -RunId <id> [job options]          the job (only inside the desktop session):
#       1. takes the laptop-wide Unity lock (C:\kinect\unity-scratch\unity.lock) and waits until no Unity editor runs
#       2. first use: copies the real project, WITH its Library, to C:\kinect\unity-scratch\<builder>\WandArena
#       3. unpacks the files quest-check.sh sent and deletes source files that no longer exist on the Mac
#       4. runs Unity in batch mode: a compile-only run, or one run per -Methods entry
#       5. prints the 'error CS' / 'warning CS' lines and one RESULT line; exit code 0 = OK, 1 = failed
# Job options: [-Methods 'QuestBuild.SceneOnly,Other.Method'] [-TimeoutSec 2400] [-Fresh] [-Graphics] [-NoSync]
# Files of a run are in C:\kinect\tmp\quest-check\<builder>\<run id>: sync.tgz, kw.tgz, sources.txt (sent by
# quest-check.sh), out.txt (the job's output), done.txt (its exit code), unity-N.log.
param(
    [Parameter(Mandatory = $true)][string]$Builder,
    [Parameter(Mandatory = $true)][string]$RunId,
    [switch]$Start,
    [switch]$Poll,
    [int]$Skip = 0,
    [string]$Methods = '',
    [int]$TimeoutSec = 2400,          # per Unity run; a run sometimes waits ~5 min for the network at start-up
    [int]$LockTimeoutSec = 7200,      # how long to wait for the lock and for other Unity editors to exit
    [switch]$Fresh,                   # throw the private copy away and copy the real project again
    [switch]$Graphics,                # run Unity with a graphics device (default: -nographics)
    [switch]$NoSync,                  # do not unpack anything, just run Unity on the copy as it is
    [string]$Real = 'C:\Users\Magnus\Desktop\wizard_game\kinect\unity\WandArena',
    [string]$ScratchRoot = 'C:\kinect\unity-scratch',
    [string]$Unity = 'C:\Program Files\Unity\Hub\Editor\6000.3.28f1\Editor\Unity.exe'
)
$ErrorActionPreference = 'Stop'
if ($Builder -notmatch '^[a-z0-9][a-z0-9-]{0,30}$') { "!! builder name must be lower-case letters, digits or '-': $Builder"; exit 2 }
if ($RunId -notmatch '^[A-Za-z0-9-]{1,40}$') { "!! bad run id: $RunId"; exit 2 }
$builderDir = "C:\kinect\tmp\quest-check\$Builder"
$dir = Join-Path $builderDir $RunId
$taskName = "QuestCheck-$Builder-$RunId"
$outFile = Join-Path $dir 'out.txt'
$doneFile = Join-Path $dir 'done.txt'

# ====================================================================== -Start: launch the job, detached
if ($Start) {
    if (-not (Test-Path (Join-Path $dir 'quest-check.ps1'))) { "!! $dir\quest-check.ps1 is missing (run quest-check.sh, not this script)"; exit 1 }
    # Asked twice (the first answer got lost on the way): the job is already running, do not start it again.
    if (Test-Path $outFile) { "QC-STARTED $taskName (already)"; exit 0 }
    $jobArguments = "-Builder $Builder -RunId $RunId -TimeoutSec $TimeoutSec -LockTimeoutSec $LockTimeoutSec"
    if ($Methods) { $jobArguments += " -Methods $Methods" }
    if ($Fresh) { $jobArguments += ' -Fresh' }
    if ($Graphics) { $jobArguments += ' -Graphics' }
    if ($NoSync) { $jobArguments += ' -NoSync' }
    # cmd writes the job's exit code to done.txt when it ends, however it ends. (/v:on: !errorlevel! is read then, not now.)
    $command = "/v:on /c `"powershell -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File $dir\quest-check.ps1 $jobArguments > $outFile 2>&1 & echo !errorlevel! > $doneFile`""
    $action = New-ScheduledTaskAction -Execute 'cmd.exe' -Argument $command
    $principal = New-ScheduledTaskPrincipal -UserId "$env:USERDOMAIN\$env:USERNAME" -LogonType Interactive -RunLevel Limited
    # Task Scheduler refuses to start tasks on battery by default; the laptop must work unplugged too.
    $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Hours 6)
    Register-ScheduledTask -TaskName $taskName -Action $action -Principal $principal -Settings $settings -Force | Out-Null
    Start-ScheduledTask -TaskName $taskName
    "QC-STARTED $taskName"
    exit 0
}

# ====================================================================== -Poll: the job's output so far
if ($Poll) {
    $finished = Test-Path $doneFile       # looked at before reading, so a finished job's output is complete
    $text = ''
    if (Test-Path $outFile) {
        # The job still has the file open for writing: read it without locking it.
        $stream = [IO.File]::Open($outFile, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
        try { $text = (New-Object IO.StreamReader($stream)).ReadToEnd() } finally { $stream.Close() }
    }
    if (-not $finished) {
        # Only whole lines: the last one may still be growing.
        $end = $text.LastIndexOf("`n")
        $text = $(if ($end -ge 0) { $text.Substring(0, $end + 1) } else { '' })
    }
    $lines = New-Object 'System.Collections.Generic.List[string]'
    foreach ($line in ($text -split "`r?`n")) { $lines.Add($line) }
    if ($lines.Count -gt 0 -and $lines[$lines.Count - 1] -eq '') { $lines.RemoveAt($lines.Count - 1) }
    for ($i = $Skip; $i -lt $lines.Count; $i++) { 'QC| ' + $lines[$i] }
    if ($finished) {
        Unregister-ScheduledTask -TaskName $taskName -Confirm:$false -ErrorAction SilentlyContinue
        'QC-STATE done ' + ("$(Get-Content $doneFile | Select-Object -First 1)").Trim()
    } else {
        $task = Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
        if ($null -ne $task -and $task.State -eq 'Running') { 'QC-STATE running' } else { 'QC-STATE dead' }
    }
    exit 0
}

# ====================================================================== the job
if ([Diagnostics.Process]::GetCurrentProcess().SessionId -eq 0) {
    '!! the job must run inside the desktop session: start it with quest-check.sh (or -Start), not directly over SSH'
    exit 2
}
$scratch = Join-Path $ScratchRoot "$Builder\WandArena"
$ready = Join-Path $ScratchRoot "$Builder\.ready"
$lockPath = Join-Path $ScratchRoot 'unity.lock'
$started = Get-Date
New-Item -ItemType Directory -Force $ScratchRoot | Out-Null
# Keep the last few runs of this builder (logs), drop older ones.
Get-ChildItem $builderDir -Directory | Sort-Object Name -Descending | Select-Object -Skip 6 |
    ForEach-Object { Remove-Item $_.FullName -Recurse -Force -ErrorAction SilentlyContinue }

# The Unity EDITOR processes. (Unity Hub also runs a helper called unity.exe; that one does not count.)
function Get-UnityEditors {
    @(Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" | Where-Object { $_.ExecutablePath -like '*\Editor\Unity.exe' })
}

function Read-LockHolder {
    try {
        $stream = [IO.File]::Open($lockPath, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
        try { return (New-Object IO.StreamReader($stream)).ReadToEnd().Trim() } finally { $stream.Close() }
    } catch { return 'someone' }
}

# ---- 1. the lock: an exclusively opened file. Windows releases it by itself when this process ends, however it ends.
$lock = $null
$waited = 0
while ($null -eq $lock) {
    try {
        $lock = [IO.File]::Open($lockPath, [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::Read)
    } catch {
        if ($waited -ge $LockTimeoutSec) { "!! gave up after $waited s waiting for the Unity lock (held by $(Read-LockHolder))"; exit 1 }
        if ($waited % 30 -eq 0) { "   waiting for the Unity lock, held by $(Read-LockHolder) ($waited s)" }
        Start-Sleep -Seconds 3
        $waited += 3
    }
}
$exitCode = 1
try {
    $holder = [Text.Encoding]::UTF8.GetBytes("$Builder (pid $PID, since $(Get-Date -Format 'HH:mm:ss'))")
    $lock.SetLength(0)
    $lock.Write($holder, 0, $holder.Length)
    $lock.Flush()
    "== lock taken by '$Builder' at $(Get-Date -Format 'HH:mm:ss')" + $(if ($waited -gt 0) { " after waiting $waited s" } else { '' })

    # A Unity that somebody else started (push-arena.sh, or the editor left open on the desktop).
    $waited = 0
    while ($true) {
        $editors = Get-UnityEditors
        if ($editors.Count -eq 0) { break }
        if ($waited -ge $LockTimeoutSec) { "!! gave up: a Unity editor is still running (pid $($editors[0].ProcessId)). Close it and try again."; exit 1 }
        if ($waited % 30 -eq 0) { "   waiting for Unity pid $($editors[0].ProcessId) to exit ($waited s)" }
        Start-Sleep -Seconds 5
        $waited += 5
    }

    # ---- 2. the private copy
    if ($Fresh -and (Test-Path (Join-Path $ScratchRoot $Builder))) {
        "== removing the old copy of '$Builder'"
        cmd /c rd /s /q (Join-Path $ScratchRoot $Builder)
    }
    if (-not (Test-Path $ready)) {
        if (-not (Test-Path (Join-Path $Real 'ProjectSettings\ProjectVersion.txt'))) { "!! the real project is missing: $Real"; exit 1 }
        "== first use: copying $Real (with Library) to $scratch"
        $watch = [Diagnostics.Stopwatch]::StartNew()
        # Temp/Logs/obj are Unity's own scratch, Build(s) old players. /MT = many copy threads.
        & robocopy $Real $scratch /E /MT:16 /R:1 /W:1 /NFL /NDL /NJH /NJS /NP `
            /XD (Join-Path $Real 'Temp') (Join-Path $Real 'Logs') (Join-Path $Real 'obj') (Join-Path $Real 'Build') (Join-Path $Real 'Builds') | Out-Null
        if ($LASTEXITCODE -ge 8) { "!! robocopy failed with exit code $LASTEXITCODE"; exit 1 }
        Set-Content -Path $ready -Value (Get-Date -Format s)
        $size = (Get-ChildItem $scratch -Recurse -File -Force | Measure-Object Length -Sum).Sum / 1MB
        "   copied {0:0} MB in {1:0} s" -f $size, $watch.Elapsed.TotalSeconds
    }

    # ---- 3. this builder's files
    if (-not $NoSync) {
        foreach ($archive in 'kw.tgz', 'sync.tgz') {
            $path = Join-Path $dir $archive
            if (-not (Test-Path $path)) { "!! missing $path (run quest-check.sh, not this script)"; exit 1 }
            & tar -xzf $path -C $scratch
            if ($LASTEXITCODE -ne 0) { "!! tar could not unpack $archive"; exit 1 }
        }
        # Source files that are not on the Mac any more (renamed, deleted, or another builder's in an isolated
        # check) must go, or they would still be compiled. Generated files (.meta, scenes, materials) stay.
        $keep = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
        foreach ($line in [IO.File]::ReadAllLines((Join-Path $dir 'sources.txt'))) { if ($line) { [void]$keep.Add($line) } }
        $sourceTypes = '.cs', '.shader', '.hlsl', '.cginc', '.compute', '.asmdef', '.asmref'
        $removed = 0
        foreach ($root in 'Assets\Arena', 'Assets\Quest', 'Assets\KinectWand') {
            $folder = Join-Path $scratch $root
            if (-not (Test-Path $folder)) { continue }
            foreach ($file in Get-ChildItem $folder -Recurse -File | Where-Object { $sourceTypes -contains $_.Extension }) {
                $relative = $file.FullName.Substring($scratch.Length + 1).Replace('\', '/')
                if ($keep.Contains($relative)) { continue }
                Remove-Item $file.FullName -Force
                Remove-Item ($file.FullName + '.meta') -Force -ErrorAction SilentlyContinue
                $removed++
                if ($removed -le 12) { "   removed (not in this check's file set): $relative" }
            }
        }
        "== synced: $($keep.Count) source file(s) in the set" + $(if ($removed -gt 0) { ", $removed removed from the copy" } else { '' })
    }

    # ---- 4. Unity, once per method (or once to compile only)
    $methodList = @($Methods.Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    if ($methodList.Count -eq 0) { $methodList = @('') }
    $ok = $true
    $errorCount = 0
    $warningCount = 0
    $run = 0
    foreach ($method in $methodList) {
        $run++
        $log = Join-Path $dir "unity-$run.log"
        $arguments = "-batchmode -quit -projectPath $scratch -logFile $log"
        if (-not $Graphics) { $arguments += ' -nographics' }
        if ($method) { $arguments += " -executeMethod $method" }
        "== Unity run $run of $($methodList.Count): " + $(if ($method) { "-executeMethod $method" } else { 'compile only' })
        $watch = [Diagnostics.Stopwatch]::StartNew()
        $process = Start-Process -FilePath $Unity -ArgumentList $arguments -PassThru
        $null = $process.Handle       # without this, ExitCode stays empty after the process has ended
        $timedOut = $false
        $beat = 0
        while (-not $process.WaitForExit(5000)) {
            $beat += 5
            if ($beat % 60 -eq 0) { "   Unity running, {0:0} s" -f $watch.Elapsed.TotalSeconds }
            if ($watch.Elapsed.TotalSeconds -gt $TimeoutSec) {
                $timedOut = $true
                "   TIMEOUT after $TimeoutSec s: stopping Unity"
                Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
                break
            }
        }
        $code = $(if ($timedOut) { 1 } else { $process.ExitCode })

        # ---- 5. what the log says
        $errors = @()
        $warnings = @()
        if (Test-Path $log) {
            $errors = @(Select-String -Path $log -Pattern 'error CS\d+' | ForEach-Object { $_.Line.Trim() } | Select-Object -Unique)
            $warnings = @(Select-String -Path $log -Pattern 'warning CS\d+' | ForEach-Object { $_.Line.Trim() } | Select-Object -Unique)
            $errors | Select-Object -First 60 | ForEach-Object { "   $_" }
            $warnings | Select-Object -First 40 | ForEach-Object { "   $_" }
            if ($warnings.Count -gt 40) { "   ... and $($warnings.Count - 40) more warnings" }
            Select-String -Path $log -Pattern 'Scripts have compiler errors', 'Aborting batchmode', 'another Unity instance',
                'Shader error', 'Shader warning', 'Exception:', 'threw exception', '^\[Quest', '^\[Arena', 'executeMethod', 'Build completed with a result',
                'Error building Player', 'No valid Unity Editor license' |
                ForEach-Object { $_.Line.Trim() } | Where-Object { $_ -notmatch '(error|warning) CS\d+' -and $_ -ne '-executeMethod' } |
                Select-Object -Unique -First 60 | ForEach-Object { "   $_" }
            if (-not (Select-String -Path $log -Pattern 'error CS\d+', 'warning CS\d+', 'Tundra build success' -Quiet)) {
                '   (scripts were already compiled: nothing changed since the last run, so no warnings are listed)'
            }
        } else { "   no log file was written: $log" }
        $errorCount += $errors.Count
        $warningCount += $warnings.Count
        "   unity exit code $code after {0:0} s (log: $log)" -f $watch.Elapsed.TotalSeconds
        if ($code -ne 0 -or $errors.Count -gt 0 -or $timedOut) { $ok = $false; break }   # later methods would only repeat the failure
    }

    $total = ((Get-Date) - $started).TotalSeconds
    "== RESULT: {0} | {1} error(s), {2} warning(s) | builder '{3}' | {4:0} s | copy: {5}" -f $(if ($ok) { 'OK' } else { 'FAILED' }), $errorCount, $warningCount, $Builder, $total, $scratch
    $exitCode = $(if ($ok) { 0 } else { 1 })
} finally {
    $lock.Close()
}
exit $exitCode
