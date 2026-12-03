# Kinect Wand for Unity

The Kinect laptop runs **WandBridge.exe**. It does all the Kinect work: it finds the player, works out
where the wand is, recognizes spell gestures and sends small JSON messages over UDP. This folder is
the Unity side: it receives those messages and gives you one component, **`WandInput`**, with plain
C# events and properties. You never touch Kinect code.

```
Kinect v2 ─► WandBridge.exe ──UDP 5065 (JSON)──► WandReceiver ─► WandInput ─► your scripts
```

You don't need the Kinect to work on the game: without the bridge, `WandInput` fakes the wand with
the mouse and the number keys (see [Fake mode](#fake-mode-no-kinect-needed)).

## Install

1. Copy this whole `KinectWand` folder into your project's `Assets/` folder.
2. That's it. Works with Unity 2021.3 LTS and newer (Unity 6 too), with the old Input Manager, the new
   Input System package, or both (Project Settings > Player > Active Input Handling).

All scripts are in the namespace `KinectWand`, so add `using KinectWand;` to your scripts.

## Quick start (2 minutes)

1. **GameObject > Create Empty**, name it `KinectWand`.
2. **Add Component > Kinect Wand > Wand Input**. It adds a **Wand Receiver** automatically.
3. Optional: also **Add Component > Kinect Wand > Wand Debug View**. It draws the wand and a status
   panel in the top-left corner.
4. Press **Play**. With no bridge running, fake input starts after about 1.5 s: move the mouse and
   press **1**, **2**, **3** or **4**.
5. React to spells from a script:

```csharp
using KinectWand;
using UnityEngine;

public class SpellCaster : MonoBehaviour
{
    [SerializeField] private WandInput wand; // drag the KinectWand object here, or leave empty

    private void Start()
    {
        if (wand == null) wand = WandInput.Instance;
        wand.SpellCast += OnSpellCast;
        wand.CastFailed += OnCastFailed;
    }

    private void OnDestroy()
    {
        if (wand != null)
        {
            wand.SpellCast -= OnSpellCast;
            wand.CastFailed -= OnCastFailed;
        }
    }

    private void OnSpellCast(string spell, string gesture, float confidence)
    {
        switch (spell)
        {
            case "bolt": Debug.Log("Zap!"); break;
            case "shield": Debug.Log("Shield up"); break;
            case "lightning": Debug.Log("Lightning!"); break;
            case "levitate": Debug.Log("Up we go"); break;
        }
    }

    private void OnCastFailed(string reason, string best)
    {
        Debug.Log("The spell fizzled: " + reason);
    }

    private void Update()
    {
        // What is under the wand cursor?
        if (wand.IsTracked && Physics.Raycast(wand.GetScreenRay(Camera.main), out RaycastHit hit))
        {
            Debug.DrawLine(Camera.main.transform.position, hit.point, Color.yellow);
        }
    }
}
```

Subscribe in `Start` (not `Awake`) so `WandInput.Instance` already exists. Prefer no code? Every event
is also a UnityEvent in the Wand Input Inspector (**On Spell Cast**, **On Cast Start**, ...), so you can
wire it there like a UI button.

## API

All events fire on Unity's main thread, before your scripts' `Update`, so you may use any Unity API in
them. Real and fake input go through exactly the same events.

| C# event | Inspector event | Arguments | When |
|---|---|---|---|
| `SpellCast` | On Spell Cast | `string spell, string gesture, float confidence` | a gesture was recognized |
| `CastStarted` | On Cast Start | – | the player started a gesture; exactly one `SpellCast` or `CastFailed` follows |
| `CastFailed` | On Cast Fail | `string reason, string best` | a gesture was not accepted |
| `PlayerChanged` | On Player Changed | `bool present` | someone stepped in front of the Kinect or left |
| `ConnectionChanged` | On Connection Changed | `bool connected` | WandBridge started talking, or was silent for 2 s |

Spells and the gestures that cast them:

| spell | gesture | movement | fake key |
|---|---|---|---|
| `bolt` | `thrust` | quick stab of the wand toward the screen | 1 |
| `shield` | `circle` | draw a circle (either direction) | 2 |
| `lightning` | `zigzag` | zigzag going downward | 3 |
| `levitate` | `swipe_up` | sweep the wand upward | 4 |

`confidence` is 0..1; the bridge already throws away poor matches, so you can ignore it or use it to
scale the effect. Fail `reason`s: `unrecognized`, `too_short`, `too_long`, `lost_tracking`; `best` is
the closest gesture or `""`.

| Property | Type | Meaning |
|---|---|---|
| `WandInput.Instance` | `WandInput` | the active WandInput in the scene (static, null if none) |
| `WandPosition` | `Vector3` | wand tip, meters, relative to the player's shoulders (see [Coordinates](#coordinates)) |
| `WandDirection` | `Vector3` | unit vector the wand points along, same axes |
| `ScreenPoint` | `Vector2` | the wand tip's position mapped onto the screen, viewport 0..1 (`(0,0)` bottom-left). A 1.1 m × 0.8 m area in front of the shoulders covers the whole screen, so moving the wand moves it; turning the wrist barely does. |
| `IsTracked` | `bool` | wand hand tracked and the data is fresh. False when the hand is lost or the sensor stalls. |
| `Speed` | `float` | smoothed tip speed, m/s (0 while not tracked) |
| `IsConnected` | `bool` | a message from WandBridge arrived in the last 2 s |
| `SensorStatus` | `string` | `ok`, `unavailable` (Kinect missing or frozen), `replay`, `unknown`, or `disconnected` |
| `PlayerPresent` | `bool` | someone is in front of the Kinect (always true in fake mode) |
| `LastSpell` | `string` | the most recent spell, `""` before the first one |
| `BridgeFps` | `float` | Kinect frames per second reported by the bridge (about 30 normally; 0 before the first heartbeat) |
| `BridgeVersion` | `string` | protocol version the bridge reports (`"1"`; `""` before the first heartbeat) |
| `IsVersionMismatch` | `bool` | the connected bridge reports a different version than `WandInput.ProtocolVersion` (`"1"`); a warning is also logged once |
| `IsFakeActive` | `bool` | mouse and keyboard are driving the wand right now |
| `FakeMode` | `FakeMode` | `Auto`, `Off` or `Always` (also in the Inspector) |

| Helper | Returns |
|---|---|
| `GetScreenRay(Camera cam = null)` | ray from the camera through `ScreenPoint`, for `Physics.Raycast` (null = `Camera.main`) |
| `GetWorldTip(Transform anchor, float scale = 1)` | wand tip in world space, placed relative to `anchor` |
| `GetWorldDirection(Transform anchor)` | `WandDirection` rotated into world space like `anchor` |

When the wand is not tracked, `WandPosition`, `WandDirection` and `ScreenPoint` keep their last good
values (also when a player steps in and the hand is not found yet). Check `IsTracked` if that matters,
for example to dim the cursor.

`CastStarted` is always answered: if the bridge's result cannot arrive, `WandInput` sends `CastFailed`
with `lost_tracking` itself. That happens when the bridge restarts or the player leaves, 2 s after
the bridge went silent, or 5 s after `CastStarted` if only the result message got lost on the
network. The bridge itself answers within about 4 s, because a gesture may last up to 4 s. You can change the 5 s
with **Cast Result Timeout** in the Wand Input Inspector; keep it above 4 s, or slow gestures that
did succeed are reported as failed.

## Fake mode (no Kinect needed)

| Input | Does |
|---|---|
| mouse | moves the wand: `ScreenPoint` follows the cursor, `WandPosition` moves within the same area the real bridge uses |
| 1 / 2 / 3 / 4 | casts `bolt` / `shield` / `lightning` / `levitate` |
| 0 | a failed cast (`reason` = `unrecognized`) |

The top-row number keys and the numpad both work, and the Game view needs keyboard focus (click it).
Each key fires `CastStarted` right away and the result 0.4 s later, like a real gesture. Only one cast
runs at a time. You can change the delay with **Fake Cast Delay** in the Inspector. Fake mode reports
a player as present.

**Fake Mode** in the Wand Input Inspector:
- **Auto** (default): fake input whenever WandBridge is not connected. It switches off by itself as
  soon as the bridge talks, and comes back if the bridge goes silent for 2 s.
- **Off**: never fake.
- **Always**: always fake, ignoring the bridge. Use this to test with the keyboard while a bridge is
  running.

## Coordinates

`WandPosition` uses **meters with Unity's axes, relative to the player's body**:

- origin = the center between the player's shoulders (the Kinect `SpineShoulder` joint)
- `+x` = the player's right, `+y` = up, `+z` = forward, from the player toward the screen

The values are relative to the player's shoulders, so it does not matter where the player stands. Because the axes
match Unity, you can use the value directly as a local position. Make an empty "anchor" object where the
character's shoulders are, with its blue `+z` axis pointing the way the player faces (toward the
screen), and then either:

```csharp
wandTip.localPosition = wand.WandPosition;           // wandTip is a child of the anchor
// or
Vector3 tip = wand.GetWorldTip(anchor, scale: 2f);   // world position; scale exaggerates movement
```

If the camera looks at the character from behind (the player sees the character's back), the anchor
faces away from the camera, and everything moves the way the player moves. If the camera looks at the
character from the front, the anchor's `+z` points toward the camera. The player's right then shows up
on the screen's left, like watching someone who faces you. For a mirror feel instead, flip x:
`Vector3 p = wand.WandPosition; wandTip.localPosition = new Vector3(-p.x, p.y, p.z);`

`ScreenPoint` is the easy way to aim. It is the tip's x/y mapped onto the screen: a 1.1 m wide,
0.8 m tall area (from 0.55 m left to 0.55 m right of the shoulder center, and from 0.35 m below to 0.45 m
above it) covers the whole screen, like a big touch pad in front of the player. It does not follow the
wand's direction, so the player aims by moving the arm, not by turning the wrist. It uses viewport
coordinates, the same ones as `Camera.ViewportPointToRay`. Use `GetScreenRay` for raycasts. For a UI
cursor in pixels, use `Vector2.Scale(wand.ScreenPoint, new Vector2(Screen.width, Screen.height))`.

The exact wire format and meanings are in `kinect/PROTOCOL.md` in the project repository.

## Running with the real Kinect

**Unity on the Kinect laptop (simplest):**
1. Start `WandBridge.exe` on the Kinect laptop. By default it sends to `127.0.0.1:5065`.
2. Press Play. The debug panel shows **Bridge: connected** and fake input switches off by itself.
   Traffic within one machine is never blocked by the firewall.

The receiver listens on every network interface, so Windows Firewall still asks "allow access?" once for
each new `.exe` (and for the Unity Editor). On one PC both answers work. To keep the prompt away entirely,
for example in automated test runs where nobody can answer it, set `WandReceiver.LoopbackOnly = true`
before the scene loads (a `[RuntimeInitializeOnLoadMethod(BeforeSceneLoad)]` method): the receiver then
listens on `127.0.0.1` only, and WandBridge must run on the same PC.

**Unity on another PC:**
1. Put both computers on the same network. Find the Unity PC's IPv4 address (run `ipconfig` in a
   terminal).
2. On the Kinect laptop, run `WandBridge.exe --host <unity-pc-ip>`, for example
   `WandBridge.exe --host 192.168.1.23`. If you changed the port in Wand Receiver, also add `--port <n>`.
3. **Windows Firewall** on the Unity PC: the first time you press Play, Windows asks whether Unity may
   use the network. Allow it (at least on Private networks). A built game `.exe` asks again for itself.
   If you dismissed or denied the prompt, open **Allow an app through Windows Firewall** and allow the
   Unity Editor (a stored "block" entry for Unity wins over everything else). Or run this in an admin PowerShell:
   `New-NetFirewallRule -DisplayName "Kinect Wand UDP 5065" -Direction Inbound -Protocol UDP -LocalPort 5065 -Action Allow`
4. University or guest Wi-Fi (eduroam) often blocks traffic between devices. A phone hotspot or your
   own router avoids that.

The current Kinect unit is faulty: every now and then it freezes for up to about 10 s, and then it
recovers by itself. A freeze longer than about 1 s ends the player's turn, exactly as if the player had
walked away: `SensorStatus` becomes `unavailable`, `IsTracked` false, a cast in progress ends with
`CastFailed("lost_tracking")` (or with its `SpellCast` if the gesture was already finished), and
`PlayerChanged(false)` fires. When the frames come back, `PlayerChanged(true)` fires again. Make the
game survive that, for example by pausing aiming or showing "waving the wand..." instead of ending the
game on `PlayerChanged(false)`.

## Arduino: LEDs and buzzer (ArduinoLink)

`ArduinoLink` sends every cast spell to the team's Arduino over USB serial, so the LEDs and the buzzer
react together with the effects on screen. The Arduino runs the hardware team's sketch
(GitHub `valvart1/HTI.320-Wizard-Game`, `WIzard_game_LED_BUZZ.ino`): 9600 baud, one command per line,
and it answers every command with `Spell cast: <command>`.

| Game spell | Command | Arduino |
|---|---|---|
| bolt | `FIRE` | red LED, 220 Hz |
| shield | `SHIELD` | blue LED, 523 Hz |
| lightning | `LIGHT` | yellow LED, 880 Hz |
| levitate | `LIGHT` | yellow LED, 880 Hz (the sketch has no own levitate effect yet) |
| failed cast, player leaves, game quits | `OFF` | everything off |

The **wizard box** (`kinect/arduino/wizard_box/wizard_box.ino`, the same three LEDs and buzzer plus an RGB LED, an 8x8
matrix and a keypad) answers the same way and understands more: `HEAL` (green, rising tone), `WIN` (a 3 s show, then
dark), `HIT` (a ward hit: red double flash, low buzz), `SHOW FIRE|SHIELD|LIGHT|HEAL|NONE` (the matrix's resting
symbol) and `TEST`; anything else gets `Unknown command: <line>`. `ArduinoLink.Send` passes any command text on, so
these need no change here: the Wizard Quest sends them (`QuestArduino`, with `-quest-box wizard`; see the WandArena
project's `QUEST-README.md`, "The Arduino"). With no board, `WandArena/Tools/fake-box/` stands in for it on the Mac.

Setup:

1. Add an empty GameObject with **Arduino Link** (WandArena already has one under `Systems`).
2. **Project Settings > Player > Other Settings > Api Compatibility Level = .NET Framework.** The serial
   port class (`System.IO.Ports`) is not part of .NET Standard. With .NET Standard the script still
   compiles, but only logs a warning.
3. Plug in the Arduino and start the game. With **Port Name** `auto` it finds the board by itself: it
   opens each serial port, waits for the board's reset (about 2 s) and keeps the first one that answers
   like the wizard sketch. You can also type the port, e.g. `COM3`. On Windows `auto` tries every COM port;
   elsewhere (the Mac) only USB serial ports, `/dev/cu.usbmodem*`, `/dev/cu.usbserial*` and
   `/dev/cu.wchusbserial*` (never a terminal or a Bluetooth port). The player switch
   `-arduino-port <name|auto|none>` overrides Port Name; `none` opens no port at all.

Behaviour:

- All serial work runs on a background thread. A missing, busy or unplugged Arduino never stalls the game;
  the link retries every 3 s and reconnects by itself. Commands are dropped while it is not connected, so
  no old effects play when it comes back.
- **Follow Wand Input** (on): every `SpellCast` is sent, real Kinect spells and fake-mode keys alike. Turn
  it off and call `ArduinoLink.Instance.PlaySpell("bolt")` or `Send("FIRE")` from your own game logic if the
  game should decide (cooldowns, misses, ...).
- **Spell Commands** maps spells to commands in the Inspector; a new spell or command needs no code change.
- **Off After Seconds** (3 s): the sketch leaves a spell's LED on until the next command, so the link sends
  `OFF` this long after each spell. Set it to 0 to keep the LED on until the next spell.
- `IsConnected`, `ConnectedPort`, `PortSetting` and `LastReply` (the last answer to a command) show the link's
  state, e.g. for a HUD.
- **Lines the board sends by itself** (the wizard box's keypad: `KEY 4`, `KEY *`, `KEY A`) are queued on the
  serial thread and raised in `Update`, on the main thread and in order, as `event Action<string> LineReceived`
  (the line trimmed; answers like `Spell cast: ...` are not raised). The probe's `OFF` skips `KEY` lines for up to
  1.5 s. `SplitLines`, `IsKeyLine`, `IsAnswer`, `PortFromCommandLine` and `IsUsbSerialName` are pure static
  helpers, for tests without a board.
- At most 8 commands wait; one more is dropped and logged (`[ArduinoLink] dropped <command>`).
- Off Windows the link checks every 0.5 s that its device still exists, so an unplugged board is noticed even
  while nothing is sent (`lost the Arduino on ... is gone (unplugged)`).
- **Log Traffic** prints every command and answer to the Console / Player.log (`[ArduinoLink] -> FIRE`,
  `[ArduinoLink] <- Spell cast: FIRE`).
- Only one program can use a serial port at a time: close the Arduino IDE's Serial Monitor while the game
  runs.

## Troubleshooting

| Symptom | What to do |
|---|---|
| Panel says **not connected** although WandBridge runs | Check that the bridge sends to this machine (`--host`) and port (`--port`, default 5065), and that the port in Wand Receiver matches. Other PC: check the firewall and the network (see above). |
| Console: **UDP port 5065 is already in use** | Something else is listening: a second Unity Editor, a running build of the game, or a second Wand Receiver. Close it; the receiver retries every 2 s on its own. Or use another port on both sides. |
| Connected, but **Player: no** | Nobody is in view. Stand about 1.5–3 m in front of the Kinect and give it a few seconds to pick you up. |
| **Sensor: unavailable** | The Kinect is unplugged or frozen (the faulty unit freezes for up to ~10 s). Wait. If it stays that way, re-plug the Kinect's USB and power, then restart WandBridge. |
| Keys 1–4 do nothing | Click the Game view so it has focus. In **Auto** mode keys only work while the bridge is *not* connected; set Fake Mode to **Always** to use them with a bridge running. |
| My script never gets events | `WandInput.Instance` was still null when you subscribed. Subscribe in `Start`, or drag the KinectWand object into a serialized field. Make sure the scene has exactly one Wand Input. |
| Compile error: type or namespace `InputSystem` does not exist | Active Input Handling says "Input System Package" or "Both" but the package is not installed. Install **Input System** in the Package Manager, or set Active Input Handling to **Input Manager (Old)**. |
| The game stops reacting when another window is focused | Wand Receiver's **Run In Background** (on by default) keeps it running. Check that it is still ticked. |
| Debug wand is drawn magenta in a build | The `Sprites/Default` shader was stripped. Add it under Project Settings > Graphics > Always Included Shaders, or ignore it, since the view is only for debugging. |
| Several scenes | Put a KinectWand object in each scene; the socket reopens in milliseconds. If you use `DontDestroyOnLoad` instead, keep exactly one. |
| See the raw messages | Tick **Log Messages** on Wand Receiver; every datagram is printed to the Console. The debug panel also counts lost and malformed messages. |

## What's in the folder

| File | Purpose |
|---|---|
| `Scripts/WandInput.cs` | the component your game uses (events, properties, fake mode) |
| `Scripts/WandReceiver.cs` | UDP listener on a background thread; parses messages on the main thread |
| `Scripts/WandMessage.cs` | one class holding every message field, for `JsonUtility` |
| `Scripts/FakeInputDevices.cs` | mouse and keyboard reading for fake mode (old and new input systems) |
| `Scripts/WandDebugView.cs` | optional wand and trail drawing plus a status panel |
| `Scripts/ArduinoLink.cs` | optional: sends spells to the LED/buzzer Arduino over USB serial |

There is no `.asmdef` on purpose: the scripts compile into your game's normal assembly and use the
Input System package automatically if it is installed. Entering Play mode with domain reload turned off
(Enter Play Mode Options) is fine too.

## The .meta files (keep their GUIDs)

The `.meta` files next to the scripts keep the GUIDs the scenes use: `WandArena`'s `Arena.unity` and `Quest.unity`
name each component's script by GUID, not by file name. Copy them along with the scripts (the WandArena tools do:
`Tools/mac-setup.sh`, `push-arena.sh`, `quest-check.sh`), and never let Unity make new ones: a script with a new
GUID is a "missing script" in those scenes, and the practice arena would lose its `WandInput` and `ArduinoLink`.

They were reconstructed on the Mac from the scenes' references (on 21 Nov, while the Kinect laptop was offline),
not copied from the laptop. Each scene's MonoBehaviour names its class (`m_EditorClassIdentifier`), and its
serialized fields match exactly one script:

| Script | GUID | Evidence in both scenes |
|---|---|---|
| `ArduinoLink` | `cd1a8aeca166c0d4086d60ccada06378` | known; class `KinectWand.ArduinoLink`; `portName`, `baudRate`, `followWandInput`, `spellCommands`, `castFailCommand`, `offAfterSeconds` (only in `Quest.unity`, the newer scene), `logTraffic` |
| `WandInput` | `22492be9a0b10bf4580b1a59dc6ebdab` | known; class `KinectWand.WandInput`; `fakeMode`, `fakeCastDelay`, `castResultTimeout`, `onSpellCast`, `onCastStart`, `onCastFail`, `onPlayerChanged`, `onConnectionChanged` |
| `WandReceiver` | `1fcc88b31f0b9174cb8dd97d27b10e21` | class `KinectWand.WandReceiver`; `port`, `maxMessagesPerFrame`, `runInBackground`, `logMessages` |
| `WandDebugView` | `e5ee6a15de47d2747a8ec2a885e14d53` | class `KinectWand.WandDebugView`; `wandInput`, `anchor`, `scale`, `showWand`, `wandLength`, `lineWidth`, `trackedColor`, `untrackedColor`, `showTrail`, `trailSeconds`, `showOverlay`, `messageSeconds`, `fontSize` |
| `WandMessage`, `FakeInputDevices` | new GUIDs | not components (a plain class and a static class): no scene refers to them |

`Scripts.meta` and `README.md.meta` have new GUIDs too; nothing refers to them. Every other script GUID in the two
scenes belongs to a package (uGUI, URP, core) and resolves in `Library/PackageCache`.

**When the laptop is online**, check them against its `Assets/KinectWand/**/*.meta` (from `kinect/unity/WandArena`),
**before the first `Tools/push-arena.sh`**: push-arena copies this folder, `.meta` files included, over the laptop's
`Assets/KinectWand`, so after a push the comparison would only compare these files with themselves:

```bash
Tools/mac-setup.sh --compare-laptop     # copies the laptop's Assets/KinectWand, compares every GUID; exit 1 if a script's differs
```

The four components' GUIDs cannot differ: they are the ones the laptop wrote into the scenes. If `WandMessage`'s or
`FakeInputDevices`' differs (no scene records those), copy the laptop's `.cs.meta` over the one here, so both machines
agree, and run `Tools/mac-setup.sh` again.
