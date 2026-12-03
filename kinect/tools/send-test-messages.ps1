# send-test-messages.ps1 - a stand-in for WandBridge: sends protocol-conformant UDP messages
# (kinect/PROTOCOL.md, v1) so the Unity side can be tested without a Kinect and without WandBridge.
#
# What it sends (to 127.0.0.1:5065 by default, one JSON object per datagram, invariant culture,
# every number with 3 decimals, seq +1 per message, t = seconds since this script's time zero):
#   - player  {"present":true}                      once at the start
#   - status  sensor "replay", fps 30, player true, version "1"   every second (fps = the wand rate)
#   - wand    at 30 Hz: the tip slowly traces a figure eight in front of the player
#             (game space: x -0.3..0.3, y -0.1..0.3, z 0.35..0.5 m; while drawing a gesture the tip moves
#             up to ~0.3 m further, e.g. z 0.65 at the end of a thrust), dir = from a point behind/below
#             the hand through the tip, screen = the tip mapped like WandBridge does
#             (x -0.55..0.55 -> 0..1, y -0.35..0.45 -> 0..1), speed = smoothed tip speed
#   - casts   cast_start, the wand performs the gesture, then the result:
#               3 s  bolt      (thrust)       9 s  lightning (zigzag)     15 s  cast_fail (unrecognized, best zigzag)
#               6 s  shield    (circle)      12 s  levitate  (swipe_up)
#             (the times are when the result is sent; cast_start comes one gesture length earlier)
#
# Usage (Windows PowerShell 5.1 or later, on the machine running Unity or anywhere that can reach it):
#   powershell -NoProfile -ExecutionPolicy Bypass -File C:\kinect\tools\send-test-messages.ps1
#   ... -Duration 0                         run until Ctrl+C, repeating the spell sequence
#   ... -Duration 60 -Loop                  60 s, spell sequence repeats every 15 s
#   ... -NoCasts                            only status + player + wand (e.g. to look at the wand/trail)
#   ... -TargetHost 192.168.1.20 -Port 5065 Unity on another PC
#   ... -FirstCastAt 5 -CastInterval 4      cast results at 5, 9, 13, 17, 21 s
#   ... -Sensor ok                          pretend a live Kinect instead of a replay
#   ... -Sensor ok -Fps 15 -FpsUntil 10     report a slowed-down Kinect (15 fps) for the first 10 s, then
#                                           the normal rate again (wand messages keep coming at -Rate)
#   ... -Version 2                          report another protocol version (the game should warn)
# -StartAtTicks <DateTime.UtcNow.Ticks> makes time zero a given moment (used by test-demo.ps1 to take
# screenshots in sync with the casts). Do not run it while the real WandBridge sends to the same port:
# Unity would see two interleaved seq counters (counted as lost messages) and a jumping wand.
# Exit code 0. Prints one line per cast and a summary at the end.
param(
    [string]$TargetHost = '127.0.0.1',
    [int]$Port = 5065,
    [double]$Duration = 20,        # seconds; 0 = until Ctrl+C (the spell sequence then always repeats)
    [double]$Rate = 30,            # wand messages per second
    [string]$Sensor = 'replay',    # status "sensor": ok | unavailable | replay
    [double]$Fps = 0,              # status "fps"; 0 = the wand rate (-Rate)
    [double]$FpsUntil = 0,         # seconds: report -Fps only until then, -Rate afterwards; 0 = the whole run
    [string]$Version = '1',        # status "version"
    [double]$FirstCastAt = 3,      # seconds: when the first cast result is sent
    [double]$CastInterval = 3,     # seconds between cast results
    [double]$FigurePeriod = 12,    # seconds per figure-eight loop of the wand
    [switch]$Loop,                 # repeat the 5-cast sequence until the end
    [switch]$NoCasts,
    [long]$StartAtTicks = 0,       # time zero as DateTime.UtcNow.Ticks; 0 = now
    [switch]$Quiet                 # no per-cast lines
)
$ErrorActionPreference = 'Stop'
$inv = [Globalization.CultureInfo]::InvariantCulture

Add-Type -Namespace KinectTest -Name WinMM -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint ms);
[System.Runtime.InteropServices.DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint ms);
'@

# ---------------------------------------------------------------- the scripted casts
# gesture: what the wand draws; spell '' = cast_fail; d = gesture length in seconds
$castPlan = @(
    @{ gesture = 'thrust';   spell = 'bolt';      confidence = 0.912; d = 0.40 },
    @{ gesture = 'circle';   spell = 'shield';    confidence = 0.874; d = 0.90 },
    @{ gesture = 'zigzag';   spell = 'lightning'; confidence = 0.801; d = 0.80 },
    @{ gesture = 'swipe_up'; spell = 'levitate';  confidence = 0.933; d = 0.50 },
    @{ gesture = 'zigzag';   spell = '';          confidence = 0.412; d = 0.70; reason = 'unrecognized' }
)
$relaxTime = 0.6   # seconds the hand takes to drift back onto the figure after a gesture

# ---------------------------------------------------------------- helpers
function F([double]$v) { $v.ToString('0.000', $inv) }
function Clamp01([double]$v) { [Math]::Min(1.0, [Math]::Max(0.0, $v)) }
function Smooth([double]$s) { $s = Clamp01 $s; $s * $s * (3 - 2 * $s) }

# Offset (x, y, z meters) the gesture adds to the figure, s = 0..1 through the gesture.
function GestureOffset([string]$gesture, [double]$s) {
    $s = Clamp01 $s
    switch ($gesture) {
        'thrust' {      # quick stab toward the screen
            $e = 1 - (1 - $s) * (1 - $s)
            return @(0.0, (-0.03 * $e), (0.17 * $e))
        }
        'circle' {      # one full circle, radius 12 cm, back where it started
            $a = 2 * [Math]::PI * $s
            return @((0.12 * [Math]::Sin($a)), (-0.12 * (1 - [Math]::Cos($a))), 0.0)
        }
        'zigzag' {      # left-right zigzag going downward
            $tri = [Math]::Asin([Math]::Sin(2 * [Math]::PI * 2.5 * $s)) * 2 / [Math]::PI   # triangle wave -1..1
            return @((0.09 * $tri), (-0.28 * $s), 0.0)
        }
        'swipe_up' {    # sweep upward
            return @((0.03 * $s), (0.30 * (Smooth $s)), 0.0)
        }
        default { return @(0.0, 0.0, 0.0) }
    }
}

# ---------------------------------------------------------------- socket
$udp = New-Object System.Net.Sockets.UdpClient
# Windows reports an ICMP "port unreachable" (nobody listening yet) as an error on the next socket call;
# switch that off so the sender keeps going while Unity is not running.
try { [void]$udp.Client.IOControl(-1744830452, [byte[]](0, 0, 0, 0), $null) } catch { }   # SIO_UDP_CONNRESET = off
$endpoint = New-Object System.Net.IPEndPoint ([System.Net.IPAddress]::Parse($TargetHost)), $Port

$script:seq = 0
$script:sendErrors = 0
$counts = @{}
function Send([string]$type, [string]$fields) {
    $script:seq++
    $json = '{"type":"' + $type + '","seq":' + $script:seq + ',"t":' + (F $script:now) + $fields + '}'
    $bytes = [Text.Encoding]::UTF8.GetBytes($json)
    try { [void]$udp.Send($bytes, $bytes.Length, $endpoint) } catch { $script:sendErrors++ }
    $counts[$type] = 1 + [int]$counts[$type]
}

# ---------------------------------------------------------------- main loop
[void][KinectTest.WinMM]::timeBeginPeriod(1)   # 1 ms sleep granularity for steady 30 Hz
try {
    # Time zero: now, or the -StartAtTicks moment. If this script got there late (PowerShell and Add-Type
    # take a second or two to start), the clock still counts from that moment, so the casts stay in sync.
    $late = 0.0
    if ($StartAtTicks -gt 0) {
        $wait = ($StartAtTicks - [DateTime]::UtcNow.Ticks) / 1e7
        if ($wait -gt 0) { Start-Sleep -Milliseconds ([int]($wait * 1000)) }
        $late = [Math]::Max(0.0, ([DateTime]::UtcNow.Ticks - $StartAtTicks) / 1e7)
    }
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $clock = { $late + $sw.Elapsed.TotalSeconds }
    $script:now = & $clock
    $target = "${TargetHost}:$Port"
    if (-not $Quiet) {
        "send-test-messages: to $target for " + $(if ($Duration -gt 0) { "$Duration s" } else { 'ever (Ctrl+C)' }) +
            ", wand $Rate Hz, sensor $Sensor" + $(if ($NoCasts) { ', no casts' } else { '' }) +
            $(if ($Fps -gt 0) { ", status fps $(F $Fps)" + $(if ($FpsUntil -gt 0) { " until $(F $FpsUntil) s" } else { '' }) } else { '' }) +
            $(if ($Version -ne '1') { ", version $Version" } else { '' }) +
            $(if ($late -gt 0.05) { ", started {0} s after time zero" -f (F $late) } else { '' })
    }

    $frameDt = 1.0 / $Rate
    $castIndex = 0          # counts casts sent so far (also across loops)
    $castStarted = $false
    $active = $null         # @{ gesture; start; end } of the gesture being drawn or relaxing
    $prevTip = $null
    $prevTime = 0.0
    $speed = 0.0
    $loopCasts = $Loop -or $Duration -le 0
    $omega = 2 * [Math]::PI / $FigurePeriod

    Send 'player' ',"present":true,"id":"72057594037930000"'

    $nextFrame = $script:now
    $nextStatus = $script:now
    while ($Duration -le 0 -or (& $clock) -lt $Duration) {
        $script:now = & $clock

        # ---- casts
        if (-not $NoCasts -and ($loopCasts -or $castIndex -lt $castPlan.Count)) {
            $c = $castPlan[$castIndex % $castPlan.Count]
            $resultAt = $FirstCastAt + $castIndex * $CastInterval
            if (-not $castStarted -and $script:now -ge $resultAt - $c.d) {
                Send 'cast_start' ''
                $castStarted = $true
                $active = @{ gesture = $c.gesture; start = $script:now; end = $script:now + $c.d }
            }
            elseif ($castStarted -and $script:now -ge $resultAt) {
                if ($c.spell) {
                    Send 'spell' (',"gesture":"' + $c.gesture + '","spell":"' + $c.spell + '","confidence":' + (F $c.confidence) +
                                  ',"duration":' + (F $c.d))
                    $what = "spell $($c.spell) ($($c.gesture))"
                } else {
                    Send 'cast_fail' (',"reason":"' + $c.reason + '","best":"' + $c.gesture + '","confidence":' + (F $c.confidence) +
                                      ',"duration":' + (F $c.d))
                    $what = "cast_fail $($c.reason) (best $($c.gesture))"
                }
                if (-not $Quiet) { "{0,7}s  cast_start + {1}" -f (F $script:now), $what }
                $active.end = $script:now
                $castIndex++
                $castStarted = $false
            }
        }

        # ---- wand, 30 Hz
        if ($script:now -ge $nextFrame) {
            $nextFrame += $frameDt
            if ($nextFrame -lt $script:now) { $nextFrame = $script:now + $frameDt }   # fell behind: do not burst

            # The figure eight (x -0.3..0.3, y -0.1..0.3, z 0.35..0.5).
            $a = $omega * $script:now
            $x = 0.30 * [Math]::Sin($a)
            $y = 0.10 + 0.20 * [Math]::Sin(2 * $a)
            $z = 0.425 + 0.075 * [Math]::Cos($a)

            # Plus the gesture being drawn, then easing back onto the figure.
            if ($active) {
                $len = [Math]::Max(0.05, $active.end - $active.start)
                if ($castStarted -or $script:now -lt $active.end) {
                    $o = GestureOffset $active.gesture (($script:now - $active.start) / $len)
                } else {
                    $o = GestureOffset $active.gesture 1.0
                    $k = 1 - (Smooth (($script:now - $active.end) / $relaxTime))
                    $o = @(($o[0] * $k), ($o[1] * $k), ($o[2] * $k))
                    if ($k -le 0) { $active = $null }
                }
                $x += $o[0]; $y += $o[1]; $z += $o[2]
            }

            # Direction: from a point behind and below the hand (roughly the elbow) through the tip.
            $dx = $x - 0.15; $dy = $y + 0.25; $dz = $z + 0.35
            $dl = [Math]::Sqrt($dx * $dx + $dy * $dy + $dz * $dz)
            $sx = Clamp01 (($x + 0.55) / 1.10)
            $sy = Clamp01 (($y + 0.35) / 0.80)

            if ($prevTip) {
                $dt = [Math]::Max(1e-3, $script:now - $prevTime)
                $ex = $x - $prevTip[0]; $ey = $y - $prevTip[1]; $ez = $z - $prevTip[2]
                $raw = [Math]::Sqrt($ex * $ex + $ey * $ey + $ez * $ez) / $dt
                $speed += (1 - [Math]::Exp(-$dt / 0.05)) * ($raw - $speed)
            }
            $prevTip = @($x, $y, $z); $prevTime = $script:now

            Send 'wand' (',"tracked":true,"pos":[' + (F $x) + ',' + (F $y) + ',' + (F $z) +
                         '],"dir":[' + (F ($dx / $dl)) + ',' + (F ($dy / $dl)) + ',' + (F ($dz / $dl)) +
                         '],"screen":[' + (F $sx) + ',' + (F $sy) + '],"speed":' + (F $speed))
        }

        # ---- heartbeat, 1 Hz
        if ($script:now -ge $nextStatus) {
            $nextStatus += 1.0
            $statusFps = if ($Fps -gt 0 -and ($FpsUntil -le 0 -or $script:now -lt $FpsUntil)) { $Fps } else { $Rate }
            Send 'status' (',"sensor":"' + $Sensor + '","fps":' + (F $statusFps) + ',"player":true,"version":"' + $Version + '"')
        }

        Start-Sleep -Milliseconds 2
    }
}
finally {
    [void][KinectTest.WinMM]::timeEndPeriod(1)
    $udp.Close()
    $summary = ($counts.Keys | Sort-Object | ForEach-Object { "$_ $($counts[$_])" }) -join ', '
    "send-test-messages: sent $script:seq messages in {0} s ({1}){2}" -f (F $(if ($sw) { $sw.Elapsed.TotalSeconds } else { 0 })), $summary,
        $(if ($script:sendErrors) { ", $script:sendErrors send error(s)" } else { '' })
}
exit 0
