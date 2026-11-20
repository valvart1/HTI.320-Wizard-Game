# fake-quest.ps1 - plays the start of the Wizard Quest in FAKE MODE (no WandBridge, no autopilot) the way a
# tester at the keyboard would, to check the fizzles, the hints and the keys. It must run inside the desktop
# session (it presses keys and moves the mouse), so start it through run-in-desktop.ps1 or Tools/capture-quest.sh --fake.
# The script: starts WandArena.exe in a 1280x720 window, points the mouse (= the wand) at the lantern, casts
# the wrong spell (2 = circle), two unrecognized gestures (0), the right spell beside the lantern (1, off
# target), then the right spell on it (1); at the chasm it skips the obstacle (N); then F2 to the practice
# arena and back, and R. It saves a window capture after each step and reads Player.log for the results.
# Output: <OutDir>\<Tag>\NN-<step>.png, Player.log, steps.txt. Exit code 0 = every expected [Quest] line came.
# A running WandBridge would turn fake mode off (WandInput hears it), so the game then gets -quest-ignore-bridge:
# it listens on a private port and the bridge keeps running untouched.
#   -NoKinect   instead leaves the game listening to the running bridge and waits for QuestNoKinect to hand the
#               wand to the mouse and keys ("[Quest] no Kinect ..."): the test for a launcher start on a PC
#               whose Kinect is unplugged. Needs WandBridge running WITHOUT a sensor.
param(
    [switch]$NoKinect,
    [string]$Tag = 'fake',
    [string]$OutDir = 'C:\kinect\tmp\quest\capture',
    [string]$Exe = 'C:\Users\Magnus\Desktop\wizard_game\builds\WandArena\WandArena.exe'
)
$ErrorActionPreference = 'Stop'
$dir = Join-Path $OutDir $Tag
if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }
New-Item -ItemType Directory -Force $dir | Out-Null
$steps = Join-Path $dir 'steps.txt'
function Say([string]$text) { $line = '{0}  {1}' -f (Get-Date).ToString('HH:mm:ss.f'), $text; $line; Add-Content $steps $line }

Add-Type -AssemblyName System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class QuestFakeWin {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint mapType);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
'@
[QuestFakeWin]::SetProcessDPIAware() | Out-Null

$log = Join-Path $env:USERPROFILE 'AppData\LocalLow\KinectWand\Wand Arena\Player.log'
function Read-Log {
    if (-not (Test-Path $log)) { return '' }
    $fs = [IO.File]::Open($log, 'Open', 'Read', 'ReadWrite, Delete')
    try { (New-Object IO.StreamReader($fs)).ReadToEnd() } finally { $fs.Dispose() }
}
function Wait-Log([string]$pattern, [double]$seconds) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $deadline) {
        if ((Read-Log) -match $pattern) { return $true }
        Start-Sleep -Milliseconds 250
    }
    Say "!! no '$pattern' in Player.log within $seconds s"
    $script:failed++
    return $false
}
function Count-Log([string]$pattern) { ([regex]::Matches((Read-Log), $pattern)).Count }

$script:shot = 0
function Shot([string]$name) {
    $r = New-Object QuestFakeWin+RECT
    [QuestFakeWin]::GetClientRect($script:hwnd, [ref]$r) | Out-Null
    $bmp = New-Object System.Drawing.Bitmap ($r.Right - $r.Left), ($r.Bottom - $r.Top)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $hdc = $g.GetHdc()
    [QuestFakeWin]::PrintWindow($script:hwnd, $hdc, 3) | Out-Null    # client only + DirectX content
    $g.ReleaseHdc($hdc); $g.Dispose()
    $script:shot++
    $path = Join-Path $dir ('{0:00}-{1}.png' -f $script:shot, $name)
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    Say "shot $path"
}
# Points the mouse (= the wand in fake mode) at a place in the window, in viewport units (0,0 = bottom left).
function Point([double]$x, [double]$y) {
    $r = New-Object QuestFakeWin+RECT
    [QuestFakeWin]::GetClientRect($script:hwnd, [ref]$r) | Out-Null
    $p = New-Object QuestFakeWin+POINT
    $p.X = [int]($x * $r.Right); $p.Y = [int]((1 - $y) * $r.Bottom)
    [QuestFakeWin]::ClientToScreen($script:hwnd, [ref]$p) | Out-Null
    # A real (injected) mouse move: the Input System, which WandInput's fake mode reads, does not see SetCursorPos.
    # Absolute coordinates run 0..65535 across the primary screen. 0x8001 = MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE.
    $w = [QuestFakeWin]::GetSystemMetrics(0); $h = [QuestFakeWin]::GetSystemMetrics(1)
    [QuestFakeWin]::mouse_event(0x8001, [int]($p.X * 65535 / ($w - 1)), [int]($p.Y * 65535 / ($h - 1)), 0, [UIntPtr]::Zero)
}
function Press([byte]$vk, [string]$what) {
    [QuestFakeWin]::SetForegroundWindow($script:hwnd) | Out-Null
    # The Input System (WandInput's fake keys) reads keys by scan code, the old Input Manager (R, N, F2) by
    # virtual key: send both, or the digits are not seen.
    $scan = [byte][QuestFakeWin]::MapVirtualKey($vk, 0)
    [QuestFakeWin]::keybd_event($vk, $scan, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 80
    [QuestFakeWin]::keybd_event($vk, $scan, 2, [UIntPtr]::Zero)     # 2 = key up
    Say "pressed $what"
}

$script:failed = 0
$extra = ''
$bridge = [bool](Get-Process WandBridge -ErrorAction SilentlyContinue)
if ($NoKinect -and -not $bridge) { Say '!! -NoKinect needs a running WandBridge (without a sensor)'; exit 1 }
if ($NoKinect) { Say 'WandBridge is running: the game listens to it and should take the mouse and keys when it reports no Kinect' }
elseif ($bridge) { $extra = ' -quest-ignore-bridge'; Say 'WandBridge is running: the game ignores it (-quest-ignore-bridge)' }
if (Get-Process WandArena -ErrorAction SilentlyContinue) { Say '!! a WandArena.exe is already running'; exit 1 }
$gpuKey = 'HKCU:\Software\Microsoft\DirectX\UserGpuPreferences'
if (-not (Test-Path $gpuKey)) { New-Item -Path $gpuKey -Force | Out-Null }
Set-ItemProperty -Path $gpuKey -Name $Exe -Value 'GpuPreference=2;'

$game = Start-Process $Exe -ArgumentList ('-screen-fullscreen 0 -screen-width 1280 -screen-height 720 -arena-mute -arena-quit-after 150' + $extra) -PassThru
try {
    Start-Sleep -Seconds 2
    if (-not (Wait-Log '\[Quest\] stage Lantern' 60)) { throw 'the quest did not start' }
    if ($NoKinect -and -not (Wait-Log '\[Quest\] no Kinect' 30)) { throw 'the mouse and keys did not take over (is a Kinect plugged in?)' }
    $game.Refresh(); $script:hwnd = $game.MainWindowHandle
    # Topmost, then a click into it: mouse moves go to the window under the cursor, and this script's own console
    # (a Windows Terminal window on Windows 11) or the bridge's can lie over the game, which then gets the keys
    # but no mouse moves. The game ignores clicks. 0x43 = SWP_NOSIZE | SWP_NOMOVE | SWP_SHOWWINDOW.
    [QuestFakeWin]::SetWindowPos($script:hwnd, [IntPtr](-1), 0, 0, 0, 0, 0x43) | Out-Null
    [QuestFakeWin]::SetForegroundWindow($script:hwnd) | Out-Null
    Point 0.5 0.5
    [QuestFakeWin]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 60
    [QuestFakeWin]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 300
    # Is the game really what the screen shows? A system prompt over it takes the mouse (desktop-check.ps1).
    $desktop = @(& "$PSScriptRoot\desktop-check.ps1" -Expect WandArena)
    $desktop | ForEach-Object { Say "$_" }
    if ($LASTEXITCODE -ne 0) { $script:failed++ }
    Point 0.40 0.53                                     # the lantern
    Start-Sleep -Seconds 2
    Shot 'lantern-aimed'

    Press 0x32 '2 (circle: the wrong spell)'
    Wait-Log '\[Quest\] fizzle WrongSpell' 5 | Out-Null
    Start-Sleep -Milliseconds 700
    Shot 'wrong-spell-hint'
    Start-Sleep -Seconds 4

    Press 0x30 '0 (not recognized)'
    Start-Sleep -Seconds 1.5
    Press 0x30 '0 (not recognized)'
    Start-Sleep -Milliseconds 1500                      # an unrecognized result waits until the wand rests (0.5 s)
    if ((Count-Log '\[Quest\] fizzle NotRecognized') -lt 2) { Say '!! expected two NotRecognized fizzles'; $script:failed++ }
    Shot 'not-recognized-hint'
    Start-Sleep -Seconds 4

    Point 0.92 0.85                                     # far from the lantern
    Start-Sleep -Seconds 1.5
    Shot 'pointer-beside'
    Press 0x31 '1 (thrust, beside the lantern)'
    Wait-Log '\[Quest\] fizzle OffTarget' 5 | Out-Null
    Start-Sleep -Milliseconds 700
    Shot 'off-target-hint'
    Start-Sleep -Seconds 2

    Point 0.40 0.53
    Start-Sleep -Seconds 1
    Press 0x31 '1 (thrust, on the lantern)'
    Wait-Log '\[Quest\] spell Ignite' 5 | Out-Null
    Start-Sleep -Seconds 1.5
    Shot 'ignite'

    Wait-Log '\[Quest\] stage Chasm' 20 | Out-Null
    Start-Sleep -Seconds 1
    Press 0x4E 'N (skip the chasm)'
    Wait-Log '\[Quest\] skip' 5 | Out-Null
    Wait-Log '\[Quest\] stage Barrier' 30 | Out-Null
    Start-Sleep -Seconds 1
    Shot 'barrier-after-skip'

    Press 0x71 'F2 (to the practice arena)'
    Start-Sleep -Seconds 6
    Shot 'arena'
    $before = Count-Log '\[Quest\] stage Lantern'
    Press 0x71 'F2 (back to the quest)'
    $deadline = (Get-Date).AddSeconds(30)
    while ((Count-Log '\[Quest\] stage Lantern') -le $before -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 250 }
    if ((Count-Log '\[Quest\] stage Lantern') -le $before) { Say '!! F2 did not bring the quest back'; $script:failed++ }
    Start-Sleep -Seconds 1
    Shot 'back-in-quest'

    $restarts = Count-Log '\[Quest\] restart'
    Press 0x52 'R (restart)'
    Start-Sleep -Seconds 3
    if ((Count-Log '\[Quest\] restart') -le $restarts) { Say '!! R did not restart'; $script:failed++ }
    Wait-Log '\[Quest\] stage Lantern' 10 | Out-Null
    Shot 'after-restart'
}
catch { Say "!! $_"; $script:failed++ }
finally {
    if (-not $game.HasExited) { Stop-Process -Id $game.Id -Force; Start-Sleep -Seconds 1 }
    if (Test-Path $log) { Copy-Item $log (Join-Path $dir 'Player.log') -Force }
}
$text = Read-Log
$exceptions = ([regex]::Matches($text, 'Exception')).Count
if ($exceptions -gt 0) { Say "!! $exceptions exception line(s) in Player.log"; $script:failed++ }
Say ('== RESULT: {0} | {1} problem(s) | {2} screenshot(s) in {3}' -f $(if ($script:failed -eq 0) { 'OK' } else { 'FAILED' }), $script:failed, $script:shot, $dir)
exit $(if ($script:failed -eq 0) { 0 } else { 1 })
