# What lies on top of the laptop's screen right now? Must run inside the desktop session (run-in-desktop.ps1).
# Why: the game's own screenshots cannot see what Windows draws over the game. A Windows Firewall prompt once
# stayed on the screen for hours after a test run: it dimmed the game, covered its middle and swallowed the
# mouse, and every in-game screenshot still looked fine. This asks Windows which window owns 15 points (a
# 5 x 3 grid) spread over the screen or, with -Expect <process>, over that program's window, and reports
#   - a system prompt (Windows Security, UAC ...) at any point: always a problem
#   - with -Expect: every point that belongs to another program (something covers the game)
# Usage: desktop-check.ps1 [-Expect WandArena]      exit code 0 = nothing in the way, 1 = covered
param([string]$Expect = '')
Add-Type @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class QuestDesktopCheck {
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(IntPtr className, string title);   // IntPtr: PowerShell would pass "" for a null string
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int command);
    [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    // "class|title|pid" of the top-level window at a screen point.
    public static string At(int x, int y) {
        POINT p; p.X = x; p.Y = y;
        IntPtr top = GetAncestor(WindowFromPoint(p), 2);            // 2 = GA_ROOT
        var c = new StringBuilder(200); GetClassName(top, c, 200);
        var t = new StringBuilder(200); GetWindowText(top, t, 200);
        uint pid; GetWindowThreadProcessId(top, out pid);
        return c + "|" + t + "|" + pid;
    }
}
'@
[QuestDesktopCheck]::SetProcessDPIAware() | Out-Null     # real pixels, whatever the display scaling
# run-in-desktop.ps1 gives this script a console window of its own, which opens on top of everything: put it
# away first (found by a title only this run has), or it would be the thing that covers the game.
$ownTitle = "quest-desktop-check-$PID"
$Host.UI.RawUI.WindowTitle = $ownTitle
$own = [IntPtr]::Zero
for ($try = 0; $try -lt 25 -and $own -eq [IntPtr]::Zero; $try++) {      # the terminal takes a moment to show the new title
    Start-Sleep -Milliseconds 200
    $own = [QuestDesktopCheck]::FindWindow([IntPtr]::Zero, $ownTitle)
}
if ($own -ne [IntPtr]::Zero) { [QuestDesktopCheck]::ShowWindow($own, 6) | Out-Null; Start-Sleep -Milliseconds 800 }    # 6 = minimize
$left = 0; $top = 0
$width = [QuestDesktopCheck]::GetSystemMetrics(0); $height = [QuestDesktopCheck]::GetSystemMetrics(1)
if ($Expect -ne '') {
    # The expected program's own window (the whole screen when it runs full screen).
    $window = Get-Process $Expect -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
    if (-not $window) { "!! DESKTOP: no window of $Expect"; exit 1 }
    $rect = New-Object QuestDesktopCheck+RECT
    [QuestDesktopCheck]::GetWindowRect($window.MainWindowHandle, [ref]$rect) | Out-Null
    $left = $rect.Left; $top = $rect.Top; $width = $rect.Right - $rect.Left; $height = $rect.Bottom - $rect.Top
}
# Windows that only the system puts up, above every program (the firewall prompt is a Shell_SystemDialog).
$promptClasses = 'Shell_SystemDialog', 'Credential Dialog Xaml Host', '#32770'
$covering = @{}
foreach ($fy in 0.25, 0.5, 0.7) {
    foreach ($fx in 0.1, 0.3, 0.5, 0.7, 0.9) {
        $class, $title, $procId = [QuestDesktopCheck]::At($left + [int]($width * $fx), $top + [int]($height * $fy)) -split '\|'
        $process = (Get-Process -Id ([int]$procId) -ErrorAction SilentlyContinue).Name
        $isPrompt = $promptClasses -contains $class
        if ($isPrompt -or ($Expect -ne '' -and $process -ne $Expect)) {
            $key = "'{0}' ({1}, {2}{3})" -f $title, $class, $process, $(if ($isPrompt) { ', a system prompt' } else { '' })
            $covering[$key] = 1 + [int]$covering[$key]
        }
    }
}
if ($covering.Count -eq 0) { "== DESKTOP: OK (nothing covers the $(if ($Expect) { $Expect } else { 'screen' }))"; exit 0 }
foreach ($key in $covering.Keys) { "!! DESKTOP: $key covers $($covering[$key]) of 15 points of the $(if ($Expect) { "$Expect window" } else { 'screen' })" }
if (@($covering.Keys | Where-Object { $_ -match 'a system prompt' }).Count -gt 0) {
    '   A "Windows Security" firewall prompt: answer it at the laptop (Cancel is enough on one PC), then run again.'
}
exit 1
