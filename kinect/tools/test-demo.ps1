# test-demo.ps1 - end-to-end test of the built Unity demo (WandDemo.exe) on the Kinect laptop.
# Starts the player, (by default) starts send-test-messages.ps1 as a stand-in WandBridge, takes window
# screenshots at the moments the spell effects should be on screen, waits for the player to quit by
# itself (-demo-quit-after), then copies Player.log next to the screenshots and prints a summary.
#
# It must run inside the logged-in desktop session (the player needs a desktop). From SSH:
#   ssh kinect-laptop "powershell -NoProfile -ExecutionPolicy Bypass -File C:\kinect\tools\run-in-desktop.ps1
#       -Exe 'C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe'
#       -Arguments '-NoProfile -ExecutionPolicy Bypass -File C:\kinect\tools\test-demo.ps1' -TimeoutSec 120"
# Options:
#   -NoSender        fake mode: no messages, screenshots at 3 s and 8 s (the help line should say "Fake mode")
#   -Tag <name>      prefix of the output files (default "udp", or "fake" with -NoSender)
#   -OutDir <dir>    where screenshots and the log go (default C:\kinect\tmp\demo-test, emptied first)
#   -QuitAfter <s>   passed to the player as -demo-quit-after (default 25)
# Output: <OutDir>\<tag>-<moment>.png (the player window), <tag>-desktop.png (whole screen),
#         <tag>-Player.log, <tag>-sender.log. Time zero for the shot times = the sender's time zero.
param(
    [switch]$NoSender,
    [string]$Tag = '',
    [string]$OutDir = 'C:\kinect\tmp\demo-test',
    [double]$QuitAfter = 25,
    [double]$SenderDuration = 20,
    [string]$Exe = 'C:\Users\Magnus\Desktop\wizard_game\builds\WandDemo\WandDemo.exe',
    [string]$Sender = 'C:\kinect\tools\send-test-messages.ps1'
)
$ErrorActionPreference = 'Stop'
$inv = [Globalization.CultureInfo]::InvariantCulture
if (-not $Tag) { $Tag = if ($NoSender) { 'fake' } else { 'udp' } }

# moment name -> seconds after time zero
if ($NoSender) {
    $shots = @(@{ t = 3.0; name = 'start' }, @{ t = 8.0; name = 'idle' })
} else {
    $shots = @(
        @{ t = 2.0;  name = 'connected' },
        @{ t = 3.15; name = 'bolt-flight' },
        @{ t = 3.4;  name = 'bolt' },
        @{ t = 6.4;  name = 'shield' },
        @{ t = 9.3;  name = 'lightning' },
        @{ t = 12.8; name = 'levitate' },
        @{ t = 13.6; name = 'levitate-hover' },
        @{ t = 15.4; name = 'fail' }
    )
}
$desktopShotAt = 2.2

Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class DemoTestWin {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
}
'@
[DemoTestWin]::SetProcessDPIAware() | Out-Null   # real pixels, not scaled ones

function Say([string]$text) { "{0,7}  {1}" -f ([DateTime]::Now.ToString('HH:mm:ss.f', $inv)), $text }

function Shot([string]$name, [switch]$Desktop) {
    $path = Join-Path $OutDir "$Tag-$name.png"
    if ($Desktop) {
        $b = [System.Windows.Forms.SystemInformation]::VirtualScreen
        $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen($b.Left, $b.Top, 0, 0, $bmp.Size)
    } else {
        if (-not [DemoTestWin]::IsWindow($script:hwnd)) { return "shot $name skipped: the player window is gone" }
        $r = New-Object DemoTestWin+RECT
        [DemoTestWin]::GetWindowRect($script:hwnd, [ref]$r) | Out-Null
        $bmp = New-Object System.Drawing.Bitmap ($r.Right - $r.Left), ($r.Bottom - $r.Top)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        # PrintWindow asks the window to draw itself, so windows or dialogs on top of it do not matter.
        $hdc = $g.GetHdc()
        $ok = [DemoTestWin]::PrintWindow($script:hwnd, $hdc, 2)   # 2 = PW_RENDERFULLCONTENT (DirectX content)
        $g.ReleaseHdc($hdc)
        if (-not $ok) { $g.CopyFromScreen($r.Left, $r.Top, 0, 0, $bmp.Size) }
    }
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $size = "$($bmp.Width)x$($bmp.Height)"
    $g.Dispose(); $bmp.Dispose()
    "shot {0} ({1})" -f $path, $size
}

# Reads a file another process is writing.
function Read-Shared([string]$path) {
    try {
        $fs = [IO.File]::Open($path, 'Open', 'Read', 'ReadWrite, Delete')
        try { (New-Object IO.StreamReader($fs)).ReadToEnd() } finally { $fs.Dispose() }
    } catch { '' }
}

# ---------------------------------------------------------------- start
New-Item -ItemType Directory -Force $OutDir | Out-Null
Get-ChildItem $OutDir -Filter "$Tag-*" | Remove-Item -Force
foreach ($name in 'WandDemo') {
    $old = Get-Process -Name $name -ErrorAction SilentlyContinue
    if ($old) { Say "WARNING: $name is already running (pid $($old.Id -join ', ')); it holds UDP 5065. Stopping it."; $old | Stop-Process -Force; Start-Sleep 1 }
}

# Player.log: %USERPROFILE%\AppData\LocalLow\<company>\<product>\Player.log
$playerLog = Join-Path $env:USERPROFILE 'AppData\LocalLow\KinectWand\Kinect Wand Demo\Player.log'
$launchedAt = Get-Date
$playerArgs = '-screen-width 1280 -screen-height 720 -screen-fullscreen 0 -demo-quit-after ' + $QuitAfter.ToString($inv)
Say "starting $Exe $playerArgs"
$p = Start-Process -FilePath $Exe -ArgumentList $playerArgs -PassThru
$null = $p.Handle   # keeps ExitCode readable after it exits

$sw = [Diagnostics.Stopwatch]::StartNew()
while ($p.MainWindowHandle -eq [IntPtr]::Zero -and -not $p.HasExited -and $sw.Elapsed.TotalSeconds -lt 30) {
    Start-Sleep -Milliseconds 100; $p.Refresh()
}
$script:hwnd = $p.MainWindowHandle
if ($script:hwnd -eq [IntPtr]::Zero) { Say "ERROR: no player window after $([int]$sw.Elapsed.TotalSeconds) s"; if (-not $p.HasExited) { $p.Kill() }; exit 1 }
Say ("window after {0:0.0} s" -f $sw.Elapsed.TotalSeconds)

# Wait until the demo has built its scene (DemoDiagnostics logs "[WandDemo] Started").
$started = $false
while (-not $started -and -not $p.HasExited -and $sw.Elapsed.TotalSeconds -lt 60) {
    if ((Test-Path $playerLog) -and (Get-Item $playerLog).LastWriteTime -ge $launchedAt.AddSeconds(-1)) {
        $started = (Read-Shared $playerLog) -match '\[WandDemo\] Started'
    }
    if (-not $started) { Start-Sleep -Milliseconds 100 }
}
if (-not $started) { Say "WARNING: no '[WandDemo] Started' in $playerLog after $([int]$sw.Elapsed.TotalSeconds) s; continuing" }
else { Say ("demo started after {0:0.0} s" -f $sw.Elapsed.TotalSeconds) }

# ---------------------------------------------------------------- sender + screenshots
$t0 = [DateTime]::UtcNow.AddSeconds(2.0)   # time zero: lets the sender's PowerShell start up first
$senderProc = $null
$senderLog = Join-Path $OutDir "$Tag-sender.log"
if (-not $NoSender) {
    $senderArgs = '-NoProfile -ExecutionPolicy Bypass -File "' + $Sender + '" -Duration ' + $SenderDuration.ToString($inv) +
                  ' -StartAtTicks ' + $t0.Ticks
    $senderProc = Start-Process -FilePath powershell.exe -ArgumentList $senderArgs -NoNewWindow -PassThru `
                      -RedirectStandardOutput $senderLog -RedirectStandardError (Join-Path $OutDir "$Tag-sender.err")
    $null = $senderProc.Handle
    Say "sender started (pid $($senderProc.Id)), time zero in 2.0 s"
}

function Wait-Until([double]$t) {
    while (([DateTime]::UtcNow - $t0).TotalSeconds -lt $t) { Start-Sleep -Milliseconds 5 }
}

$plan = @($shots | ForEach-Object { $_ }) + @(@{ t = $desktopShotAt; name = 'desktop'; desktop = $true })
foreach ($s in ($plan | Sort-Object { $_.t })) {
    Wait-Until $s.t
    if ($p.HasExited) { Say "player exited early (code $($p.ExitCode)); no more screenshots"; break }
    $result = if ($s.desktop) { Shot $s.name -Desktop } else { Shot $s.name }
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
$remaining = [Math]::Max(5, $QuitAfter + 15 - ([DateTime]::UtcNow - $t0).TotalSeconds)
if (-not $p.WaitForExit([int]($remaining * 1000))) { Say 'player did not quit by itself; killing it'; $p.Kill(); $p.WaitForExit(5000) | Out-Null }
else { Say "player quit by itself, exit code $($p.ExitCode)" }
Start-Sleep -Milliseconds 500

if (Test-Path $playerLog) {
    Copy-Item $playerLog (Join-Path $OutDir "$Tag-Player.log") -Force
    Say "copied $playerLog"
    $lines = Get-Content $playerLog
    "--- Player.log: demo lines"
    $lines | Where-Object { $_ -match '^\[(WandDemo|WandInput|WandReceiver|WandDebugView)\]' } | ForEach-Object { "  $_" }
    "--- Player.log: problems"
    $bad = $lines | Where-Object { $_ -notmatch '^\[Wand' -and $_ -match 'Exception|error|warning|NullReference|Shader|magenta|failed|missing' }
    if ($bad) { $bad | Select-Object -First 40 | ForEach-Object { "  $_" } } else { '  (none)' }
} else { Say "WARNING: $playerLog not found" }
Get-ChildItem $OutDir -Filter "$Tag-*" | ForEach-Object { "  out: $($_.FullName) ($($_.Length) bytes)" }
exit 0
