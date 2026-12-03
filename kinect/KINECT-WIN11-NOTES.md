# Kinect v2 on Windows 11: stream stalls and the fix

## Symptom
The Kinect v2 worked, but every 10-15 s the stream froze for up to ~10 s and the sensor reported
"unavailable", then came back (body tracking lost each time). Windows did not see a USB disconnect.

## Cause
Windows 11 (24H2 and later) applies **audio enhancements** ("Voice Clarity" / default effects) to the
Kinect's built-in microphone ("Microphone Array (Xbox NUI Sensor)"). The Kinect service then keeps
resetting the sensor. The Kinect unit itself was fine. Sources: brekel.com/kinect-disconnect-fix,
Microsoft Q&A "Kinect for Windows 11 has broken - solve found", vvvv forum "Kinect2 on/off disconnect
loop Windows 11 fixed", TouchDesigner forum "Kinect v2 and Windows 11 connection cycling".

## Fix (applied on the Kinect laptop 2026-11-11)
Turn off audio enhancements on the Kinect microphone, either:
- **GUI:** Sound settings > Recording > Microphone Array (Xbox NUI Sensor) > Properties > Advanced >
  untick "Enable audio enhancements" (Windows 11 Settings: System > Sound > the Kinect mic > Audio
  enhancements = Off). Do NOT disable or mute the Kinect microphone; that also causes the loop.
- **Script:** `tools/kinect-mic-enhancements.ps1` (admin PowerShell; `-ReadOnly` to check, `-Value 0` to undo).

Measured with `KinectCheck 90` (nobody in front of the sensor):

| | before | after |
|---|---|---|
| average frame rate | 16.6 fps | 29.2 fps |
| longest gap | ~9.9 s | 59 ms |
| gaps > 1 s | 4 | 0 |
| sensor dropouts | 4 | 0 |

## Automatic check in WandBridge
`WandBridge run` and `WandBridge record` check this setting every time they start, before they open
the Kinect, and turn the enhancements off if they are on (`--skip-mic-check` leaves this out). They
find the Kinect microphone by name ("Xbox NUI Sensor"), so this also works on another PC. On the
laptop this works without administrator rights; after the fix the Kinect needed about 40 s to deliver
frames again, without a restart. If it fails, the bridge prints a warning pointing here and starts
anyway. Details: `src/WandBridge/README.md` (run).

## Watch out
- **Windows Update can turn the enhancements back on.** The bridge fixes that at its next start (see
  above). By hand: run `tools/kinect-mic-enhancements.ps1 -ReadOnly` and re-apply. (Updates on the
  laptop are paused until 2026-12-16.)
- After restarting the Kinect service, the sensor needs ~30 s before frames arrive.
- Any other Windows 11 PC used with the Kinect needs the same fix.
