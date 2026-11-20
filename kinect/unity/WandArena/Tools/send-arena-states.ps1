# send-arena-states.ps1 - a second stand-in for WandBridge that walks through the states the scripted
# session (kinect/tools/send-test-messages.ps1) never shows, so their look can be checked:
#    0 -  4 s  player present, wand tracked (slow figure eight)
#    4 -  9 s  wand NOT tracked, status "unavailable" (what the faulty Kinect does during a stall)
#    9 - 12 s  tracked again (the tip re-ignites)
#   12 - 17 s  player gone (present=false, no wand messages): the room rests
#   17 - 20 s  player back
# Protocol: kinect/PROTOCOL.md (UDP, one JSON object per datagram, invariant culture).
# Usage: powershell -File send-arena-states.ps1 [-StartAtTicks <DateTime.UtcNow.Ticks>]
# (The other parameters exist only so capture-arena.ps1 can call it like send-test-messages.ps1.)
param(
    [string]$TargetHost = '127.0.0.1', [int]$Port = 5065, [double]$Duration = 20, [long]$StartAtTicks = 0,
    [double]$FirstCastAt = 0, [double]$CastInterval = 0, [double]$FigurePeriod = 12
)
$ErrorActionPreference = 'Stop'
$inv = [Globalization.CultureInfo]::InvariantCulture
function F([double]$v) { $v.ToString('0.000', $inv) }

$udp = New-Object Net.Sockets.UdpClient
$udp.Connect($TargetHost, $Port)
$script:seq = 0
function Send([string]$type, [string]$fields) {
    $script:seq++
    $json = '{"type":"' + $type + '","seq":' + $script:seq + ',"t":' + (F $script:now) + $fields + '}'
    $bytes = [Text.Encoding]::UTF8.GetBytes($json)
    [void]$udp.Send($bytes, $bytes.Length)
}

$t0 = if ($StartAtTicks -gt 0) { New-Object DateTime($StartAtTicks, [DateTimeKind]::Utc) } else { [DateTime]::UtcNow }
while ([DateTime]::UtcNow -lt $t0) { Start-Sleep -Milliseconds 5 }
$script:now = 0.0
Send 'player' ',"present":true,"id":"1"'
$present = $true
$nextStatus = 0.0
$last = @(0.2, 0.1, 0.42, 0.68, 0.56)     # x, y, z, screen x, screen y
"send-arena-states: to ${TargetHost}:$Port for $Duration s"
while ($true) {
    $script:now = ([DateTime]::UtcNow - $t0).TotalSeconds
    $t = $script:now
    if ($t -ge $Duration) { break }
    $tracked = -not ($t -ge 4 -and $t -lt 9)
    $shouldBePresent = -not ($t -ge 12 -and $t -lt 17)
    if ($shouldBePresent -ne $present) {
        $present = $shouldBePresent
        Send 'player' (',"present":' + $(if ($present) { 'true' } else { 'false' }) + ',"id":"1"')
        "{0,7}s  player present={1}" -f (F $t), $present
    }
    if ($t -ge $nextStatus) {
        $nextStatus += 1.0
        $sensor = if ($tracked) { 'ok' } else { 'unavailable' }
        Send 'status' (',"sensor":"' + $sensor + '","fps":' + $(if ($tracked) { '30.000' } else { '0.000' }) + ',"player":' + $(if ($present) { 'true' } else { 'false' }) + ',"version":"1"')
    }
    if ($present) {
        if ($tracked) {
            $a = 2 * [Math]::PI * $t / $FigurePeriod
            $x = 0.2 + 0.25 * [Math]::Sin($a); $y = 0.1 + 0.15 * [Math]::Sin(2 * $a); $z = 0.42
            $last = @($x, $y, $z, [Math]::Min(1, [Math]::Max(0, ($x + 0.55) / 1.1)), [Math]::Min(1, [Math]::Max(0, ($y + 0.35) / 0.8)))
        }
        # While not tracked the bridge repeats the last good values.
        Send 'wand' (',"tracked":' + $(if ($tracked) { 'true' } else { 'false' }) + ',"pos":[' + (F $last[0]) + ',' + (F $last[1]) + ',' + (F $last[2]) +
                     '],"dir":[0.100,0.300,0.949],"screen":[' + (F $last[3]) + ',' + (F $last[4]) + '],"speed":' + $(if ($tracked) { '0.150' } else { '0.000' }))
    }
    Start-Sleep -Milliseconds 30
}
$udp.Close()
"send-arena-states: sent $($script:seq) messages"
