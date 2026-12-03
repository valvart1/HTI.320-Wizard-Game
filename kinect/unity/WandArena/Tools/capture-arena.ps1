# capture-arena.ps1 - end-to-end run of the built player (WandArena.exe) on the Kinect laptop.
# Starts the player, waits for "[WandArena] Ready", starts send-test-messages.ps1 as a stand-in WandBridge
# (results: bolt 3 s, shield 7 s, lightning 11 s, levitate 15 s, fizzle 19 s; each cast_start one gesture earlier), saves window screenshots at the moments
# that show each effect, waits for the player to quit by itself (-arena-quit-after) and copies Player.log.
#
# It must run inside the logged-in desktop session. From SSH:
#   ssh kinect-laptop "powershell -NoProfile -ExecutionPolicy Bypass -File C:\kinect\tools\run-in-desktop.ps1
#       -Exe 'C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe'
#       -Arguments '-NoProfile -ExecutionPolicy Bypass -File C:\Users\Magnus\Desktop\wizard_game\kinect\unity\WandArena\Tools\capture-arena.ps1' -TimeoutSec 180"
# Options:
#   -NoSender        fake mode: no messages, screenshots at 2 s and 5 s after Ready
#   -Tag <name>      prefix of the output files (default "arena")
#   -OutDir <dir>    where screenshots and logs go (default C:\kinect\tmp\arena\capture; files with the tag are replaced)
#   -QuitAfter <s>   passed to the player as -arena-quit-after (default 34)
#   -ExtraArgs "..." more player arguments, e.g. "-arena-quality 2" or "-arena-no-hud"
#   -NoFpsLog        run with the 60 fps cap instead of -arena-fps-log
#   -NoShots         no screenshots (capturing the window costs frames: use this for fps measurements)
#   -ShotList 5.5:untracked,12:resting   your own screenshot moments (seconds after time zero : name)
#   -Sender <ps1>    another sender script, e.g. Tools\send-arena-states.ps1 (tracking lost, player gone)
#   -SilentAudio     run the sound code at volume 0 (-arena-volume 0) instead of skipping it (-arena-mute)
# Output: <OutDir>\<tag>-<nn>-<moment>.png, <tag>-Player.log, <tag>-sender.log. Exit code 0 = ok,
# 2 = the player did not run on the NVIDIA GPU, 3 = WandDemo.exe kept running (it holds UDP 5065), 1 = other failure.
# It never stops other programs: if WandDemo.exe is running it waits (up to -WaitForDemo seconds) and gives up.
param(
    [switch]$NoSender,
    [string]$Tag = 'arena',
    [string]$OutDir = 'C:\kinect\tmp\arena\capture',
    [double]$QuitAfter = 34,
    [double]$SenderDuration = 24,
    [string]$ExtraArgs = '',
    [switch]$NoFpsLog,
    [switch]$NoShots,
    [string]$ShotList = '',
    [switch]$SilentAudio,
    [int]$WaitForDemo = 240,
    [string]$Exe = 'C:\Users\Magnus\Desktop\wizard_game\builds\WandArena\WandArena.exe',
    [string]$Sender = 'C:\kinect\tools\send-test-messages.ps1'
)
$ErrorActionPreference = 'Stop'
$inv = [Globalization.CultureInfo]::InvariantCulture

# moment name -> seconds after the sender's time zero
if ($NoSender) {
    $shots = @(@{ t = 2.0; name = 'fake-idle' }, @{ t = 5.0; name = 'fake-idle-2' })
} else {
    $shots = @(
        @{ t = 1.5;   name = 'idle' },
        @{ t = 2.88;  name = 'charge' },
        @{ t = 3.36;  name = 'bolt-flight' },
        @{ t = 3.57;  name = 'bolt-impact' },
        @{ t = 3.66;  name = 'bolt-ring' },
        @{ t = 3.76;  name = 'bolt-burst' },
        @{ t = 3.90;  name = 'bolt-fire' },
        @{ t = 4.7;   name = 'bolt-aftermath' },
        @{ t = 6.85;  name = 'shield-charge' },
        @{ t = 7.42;  name = 'shield-forming' },
        @{ t = 8.05;  name = 'shield-up' },
        @{ t = 8.72;  name = 'shield-ripple' },
        @{ t = 11.12; name = 'lightning-anticipation' },
        @{ t = 11.27; name = 'lightning-strike-first' },
        @{ t = 11.39; name = 'lightning-strike' },
        @{ t = 11.60; name = 'lightning-arcs' },
        @{ t = 12.3;  name = 'lightning-aftermath' },
        @{ t = 15.22; name = 'levitate-anticipation' },
        @{ t = 16.2;  name = 'levitate-lift' },
        @{ t = 17.3;  name = 'levitate-hover' },
        @{ t = 18.74; name = 'levitate-landing' },
        @{ t = 19.14; name = 'fail' },
        @{ t = 19.9;  name = 'fail-aftermath' }
    )
}

Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class ArenaCaptureWin {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
}
'@
[ArenaCaptureWin]::SetProcessDPIAware() | Out-Null   # real pixels, not scaled ones

function Say([string]$text) { "{0,7}  {1}" -f ([DateTime]::Now.ToString('HH:mm:ss.f', $inv)), $text }

$script:shotIndex = 0
$script:pending = New-Object System.Collections.ArrayList
# Grabs the player window into memory (fast); Save-Shots writes the PNG files after the run, so encoding
# never delays the next shot.
function Shot([string]$name) {
    $script:shotIndex++
    $path = Join-Path $OutDir ("{0}-{1:00}-{2}.png" -f $Tag, $script:shotIndex, $name)
    if (-not [ArenaCaptureWin]::IsWindow($script:hwnd)) { return "shot $name skipped: the player window is gone" }
    $r = New-Object ArenaCaptureWin+RECT
    [ArenaCaptureWin]::GetClientRect($script:hwnd, [ref]$r) | Out-Null
    $bmp = New-Object System.Drawing.Bitmap ($r.Right - $r.Left), ($r.Bottom - $r.Top)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    # PrintWindow asks the window to draw itself, so other windows on top of it do not matter.
    # 1 = PW_CLIENTONLY (no title bar), 2 = PW_RENDERFULLCONTENT (DirectX content).
    $hdc = $g.GetHdc()
    $ok = [ArenaCaptureWin]::PrintWindow($script:hwnd, $hdc, 3)
    $g.ReleaseHdc($hdc)
    $g.Dispose()
    [void]$script:pending.Add(@{ path = $path; bmp = $bmp })
    "shot {0} ({1}x{2}{3})" -f $path, $bmp.Width, $bmp.Height, $(if ($ok) { '' } else { ', PrintWindow failed' })
}
function Save-Shots {
    foreach ($s in $script:pending) { $s.bmp.Save($s.path, [System.Drawing.Imaging.ImageFormat]::Png); $s.bmp.Dispose() }
    $script:pending.Clear()
}

# Reads a file another process is writing.
function Read-Shared([string]$path) {
    try {
        $fs = [IO.File]::Open($path, 'Open', 'Read', 'ReadWrite, Delete')
        try { (New-Object IO.StreamReader($fs)).ReadToEnd() } finally { $fs.Dispose() }
    } catch { '' }
}

# ---------------------------------------------------------------- preconditions
New-Item -ItemType Directory -Force $OutDir | Out-Null
Get-ChildItem $OutDir -Filter "$Tag-*" | Remove-Item -Force

# Another agent's demo player holds UDP 5065 and skews the fps numbers. Never kill it: wait.
$waited = 0
while (Get-Process -Name WandDemo -ErrorAction SilentlyContinue) {
    if ($waited -ge $WaitForDemo) { Say "ERROR: WandDemo.exe is still running after $WaitForDemo s; not starting."; exit 3 }
    if ($waited % 20 -eq 0) { Say 'WandDemo.exe is running; waiting for it to finish...' }
    Start-Sleep 2; $waited += 2
}
$others = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -match '^(Unity|WandDemo|WandBridge|dotnet|MSBuild)$' } | ForEach-Object { $_.ProcessName })
Say ("conditions: waited {0} s for WandDemo; other heavy processes now: {1}" -f $waited, $(if ($others) { ($others | Sort-Object -Unique) -join ', ' } else { 'none' }))

# Ask Windows to run the player on the NVIDIA GPU (Optimus would otherwise pick the Intel one).
$gpuKey = 'HKCU:\Software\Microsoft\DirectX\UserGpuPreferences'
if (-not (Test-Path $gpuKey)) { New-Item -Path $gpuKey -Force | Out-Null }
Set-ItemProperty -Path $gpuKey -Name $Exe -Value 'GpuPreference=2;'

# ---------------------------------------------------------------- start the player
$playerLog = Join-Path $env:USERPROFILE 'AppData\LocalLow\KinectWand\Wand Arena\Player.log'
$launchedAt = Get-Date
$playerArgs = '-screen-width 1280 -screen-height 720 -screen-fullscreen 0 ' + $(if ($SilentAudio) { '-arena-volume 0' } else { '-arena-mute' }) + ' -arena-quit-after ' + $QuitAfter.ToString($inv)
if (-not $NoFpsLog) { $playerArgs += ' -arena-fps-log' }
if ($ExtraArgs) { $playerArgs += ' ' + $ExtraArgs }
Say "starting $Exe $playerArgs"
$p = Start-Process -FilePath $Exe -ArgumentList $playerArgs -PassThru
$null = $p.Handle   # keeps ExitCode readable after it exits
$exitCode = 0
try {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($p.MainWindowHandle -eq [IntPtr]::Zero -and -not $p.HasExited -and $sw.Elapsed.TotalSeconds -lt 40) {
        Start-Sleep -Milliseconds 100; $p.Refresh()
    }
    $script:hwnd = $p.MainWindowHandle
    if ($script:hwnd -eq [IntPtr]::Zero) { Say "ERROR: no player window after $([int]$sw.Elapsed.TotalSeconds) s"; exit 1 }
    Say ("window after {0:0.0} s" -f $sw.Elapsed.TotalSeconds)

    # Wait until the arena is on screen (ArenaBootstrap logs "[WandArena] Ready" after the fade).
    $ready = $false
    while (-not $ready -and -not $p.HasExited -and $sw.Elapsed.TotalSeconds -lt 90) {
        if ((Test-Path $playerLog) -and (Get-Item $playerLog).LastWriteTime -ge $launchedAt.AddSeconds(-1)) {
            $ready = (Read-Shared $playerLog) -match '\[WandArena\] Ready'
        }
        if (-not $ready) { Start-Sleep -Milliseconds 100 }
    }
    if (-not $ready) { Say "WARNING: no '[WandArena] Ready' in $playerLog after $([int]$sw.Elapsed.TotalSeconds) s; continuing" }
    else { Say ("ready after {0:0.0} s" -f $sw.Elapsed.TotalSeconds) }

    $started = ((Read-Shared $playerLog) -split "`n" | Where-Object { $_ -match '^\[WandArena\] Started' } | Select-Object -First 1)
    if ($started) { Say $started.Trim() }
    if ($started -notmatch 'MX150') { Say 'ERROR: the player is not running on the NVIDIA MX150.'; $exitCode = 2 }

    # ---------------------------------------------------------------- sender + screenshots
    $t0 = [DateTime]::UtcNow.AddSeconds(6.0)   # time zero: the sender's PowerShell needs a few seconds to start on this laptop
    $senderProc = $null
    $senderLog = Join-Path $OutDir "$Tag-sender.log"
    if (-not $NoSender) {
        $senderArgs = '-NoProfile -ExecutionPolicy Bypass -File "' + $Sender + '" -FirstCastAt 3 -CastInterval 4 -FigurePeriod 14.5 -Duration ' +
                      $SenderDuration.ToString($inv) + ' -StartAtTicks ' + $t0.Ticks
        $senderProc = Start-Process -FilePath powershell.exe -ArgumentList $senderArgs -NoNewWindow -PassThru `
                          -RedirectStandardOutput $senderLog -RedirectStandardError (Join-Path $OutDir "$Tag-sender.err")
        $null = $senderProc.Handle
        Say "sender started (pid $($senderProc.Id)), time zero in 6.0 s"
    }

    if ($NoShots) { $shots = @() }
    if ($ShotList) {
        # Tolerant of how the list arrives through ssh / cmd / PowerShell: any separator between the pairs.
        $shots = @([regex]::Matches($ShotList, '([0-9]+(?:\.[0-9]+)?):([A-Za-z0-9_-]+)') | ForEach-Object {
            @{ t = [double]::Parse($_.Groups[1].Value, $inv); name = $_.Groups[2].Value } })
        Say "custom shots: $(($shots | ForEach-Object { '{0}@{1}' -f $_.name, $_.t.ToString($inv) }) -join ' ')"
    }
    foreach ($s in ($shots | Sort-Object { $_.t })) {
        while (([DateTime]::UtcNow - $t0).TotalSeconds -lt $s.t) { Start-Sleep -Milliseconds 5 }
        if ($p.HasExited) { Say "player exited early (code $($p.ExitCode)); no more screenshots"; break }
        $result = Shot $s.name
        Say ("t={0,5:0.00}  {1}" -f ([DateTime]::UtcNow - $t0).TotalSeconds, $result)
    }

    # ---------------------------------------------------------------- wind down
    if ($senderProc) {
        if (-not $senderProc.WaitForExit([int](($SenderDuration + 10) * 1000))) { Say 'sender did not finish; killing it'; $senderProc.Kill() }
        Get-Content $senderLog | ForEach-Object { "         sender: $_" }
        $err = Join-Path $OutDir "$Tag-sender.err"
        if ((Test-Path $err) -and (Get-Item $err).Length -gt 0) { Get-Content $err | ForEach-Object { "         sender ERR: $_" } }
        elseif (Test-Path $err) { Remove-Item $err }
    }
    # Who else was busy while we measured (the laptop is shared): say so next to the numbers.
    $busy = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -match '^(Unity|WandDemo|WandBridge|dotnet|MSBuild|VBCSCompiler|csc)$' -and $_.Id -ne $p.Id } |
              Group-Object ProcessName | ForEach-Object { '{0} x{1}' -f $_.Name, $_.Count })
    Say ("conditions at the end: {0}" -f $(if ($busy) { $busy -join ', ' } else { 'no other heavy processes' }))
    $remaining = [Math]::Max(5, $QuitAfter + 15 - $sw.Elapsed.TotalSeconds)
    if (-not $p.WaitForExit([int]($remaining * 1000))) { Say 'player did not quit by itself' }
    else { Say "player quit by itself, exit code $($p.ExitCode)" }
}
finally {
    Save-Shots
    # Always close our own player.
    if (-not $p.HasExited) { $p.Kill(); $p.WaitForExit(5000) | Out-Null; Say 'player killed' }
}
Start-Sleep -Milliseconds 500

if (Test-Path $playerLog) {
    Copy-Item $playerLog (Join-Path $OutDir "$Tag-Player.log") -Force
    $lines = Get-Content $playerLog
    "--- Player.log: arena lines"
    $lines | Where-Object { $_ -match '^\[(WandArena|WandInput|WandReceiver)\]' } | ForEach-Object { "  $_" }
    "--- Player.log: problems"
    $bad = $lines | Where-Object { $_ -notmatch '^\[Wand' -and $_ -match 'Exception|error|NullReference|magenta|failed|missing|not supported|Shader' }
    if ($bad) { $bad | Select-Object -Unique -First 40 | ForEach-Object { "  $_" } } else { '  (none)' }
} else { Say "WARNING: $playerLog not found"; if ($exitCode -eq 0) { $exitCode = 1 } }
exit $exitCode
