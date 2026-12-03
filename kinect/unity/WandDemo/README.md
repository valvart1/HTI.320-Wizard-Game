# WandDemo: the Kinect wand in a small Unity scene

A first-person demo of the Kinect wand. You stand in a dark hall with pillars, torches, two training
dummies and three floating crystals. The camera is your eyes; the screen and the Kinect are in front of
you. The wand is drawn in front of the camera, slightly to the right, and follows your hand. A small
ring shows where it points. Cast a spell and it happens in the scene:

| Spell | Gesture | Fake key | What you see |
|---|---|---|---|
| bolt | thrust | 1 | a glowing orange ball flies from the wand tip to the target you point at and bursts there; the target flashes and shakes |
| shield | circle | 2 | a cyan hexagon bubble pops up around you and fades out over about 2 s |
| lightning | zigzag | 3 | a jagged bolt strikes the target nearest the pointer from the sky, with an arc from your wand and a flash that lights up the hall |
| levitate | swipe up | 4 | the target nearest the pointer floats up glowing violet, hovers and settles back down |
| (failed cast) | anything else | 0 | a grey puff of smoke at the wand tip |
| (cast started) | start of any gesture | any | the wand tip charges up (grows and glows) |

The spell name appears in big letters and fades out. The top-left panel (KinectWand's `WandDebugView`)
shows the bridge connection, sensor state, Kinect fps, whether a player is tracked and the UDP message
counters. The bottom line shows help: in fake mode,
"Fake mode: move mouse = wand, keys 1-4 = spells, 0 = fail".

Everything is made in code: no imported models, textures or sounds. Built-in render pipeline,
Unity 6.3 LTS (6000.3.28f1), old Input Manager.

## Where things are

| Path | What |
|---|---|
| `Assets/Demo/WandDemo.unity` | the scene. It only holds the camera and a **Demo Bootstrap** object. |
| `Assets/Demo/Scripts/DemoBootstrap.cs` | **start reading here.** Builds the whole scene at runtime: camera, room, targets, the `KinectWand` object (WandInput + WandReceiver), the `PlayerAnchor` with WandDebugView, spells, HUD |
| `Assets/Demo/Scripts/DemoSpells.cs` | how a game uses the wand: subscribes to `CastStarted` / `SpellCast` / `CastFailed`, aims with `GetScreenRay`, starts the effects at `GetWorldTip` |
| `Assets/Demo/Scripts/BoltProjectile.cs`, `ShieldBubble.cs`, `LightningStrike.cs`, `TipGlow.cs` | the spell effects |
| `Assets/Demo/Scripts/DemoTarget.cs` | crystals and dummies: hit flash, shake, levitation |
| `Assets/Demo/Scripts/DemoHud.cs` | big spell text, wand cursor, help line (IMGUI, no UI package needed) |
| `Assets/Demo/Scripts/DemoDiagnostics.cs` | logs UDP messages per second; `-demo-quit-after` |
| `Assets/Demo/Scripts/DemoArt.cs`, `DemoFx.cs`, `Billboard.cs`, `FadingLight.cs`, `Flicker.cs` | generated textures, materials, meshes, particles and lines |
| `Assets/Demo/Materials/*.mat` | four template materials. The scene references them so that their shaders (Standard, Particles/Additive, Sprites/Default) end up in the build. |
| `Assets/Demo/Editor/DemoSetup.cs` | menu **Wand Demo > Create Demo Scene**: recreates the scene, the materials, the build scene list, the player and graphics settings |
| `Assets/Demo/Editor/DemoBuild.cs` | menu **Wand Demo > Build Windows Player** |
| `Assets/KinectWand/` | the receiver scripts. **Not stored here**: the one copy lives in `kinect/unity/KinectWand/`, and `kinect/tools/push-demo.sh` copies it in. See its README for the API. |

Coordinates: the camera is at (0, 1.6, 0) looking along +z. `PlayerAnchor` at (0.15, 1.5, 0.4) stands for
the player's shoulders, so `WandInput.GetWorldTip(anchor)` puts the wand tip about 0.8 m in front of the
eyes. That is further forward than real shoulders on purpose: from there, every tip position WandBridge
maps onto the screen (x -0.55..0.55 m, y -0.35..0.45 m around the shoulders) is in view, so the wand stays
visible even with the hand at chest height. The targets stand 3.6 to 6 m away.

## Open it in Unity

**On the Kinect laptop** the complete project (KinectWand already copied in) is in
`C:\Users\Magnus\Desktop\wizard_game\kinect\unity\WandDemo`:

1. Open **Unity Hub** > **Projects** > **Add** (the arrow next to it) > **Add project from disk**, and
   pick `C:\Users\Magnus\Desktop\wizard_game\kinect\unity\WandDemo`. Unity 6000.3.28f1 is installed there.
2. Open the project, then in the Project window open `Assets/Demo/WandDemo.unity`.
3. Press **Play**.

**On another computer:** copy this `WandDemo` folder somewhere, copy `kinect/unity/KinectWand` into its
`Assets/` folder (so you get `Assets/KinectWand/Scripts/...`), install Unity 6000.3 (any 6000.3.x
should work), then do steps 1-3. `Assets/KinectWand/` is in `.gitignore`, so the copy stays out of git.

If the scene is missing or looks wrong, run **Wand Demo > Create Demo Scene**.

## Run it

### Without a Kinect (fake mode)

Press Play (or start the built `WandDemo.exe`). About 1.5 s later fake input starts by itself because
no WandBridge is talking: move the mouse to move the wand, press **1** bolt, **2** shield, **3** lightning,
**4** levitate, **0** failed cast. In the Editor, click the Game view first so it has keyboard focus.

### With the real Kinect

1. Start **WandBridge.exe** on the Kinect laptop (built from `kinect/src`). By default it sends to
   `127.0.0.1:5065`, which is what the demo listens on. A bridge replaying a recording works the same
   (the panel then says `Sensor: replay`).
2. Start the demo (Play in the Editor, or the built exe). The panel switches to **Bridge: connected**,
   fake mode turns itself off and the help line shows the gestures.
3. Stand 1.5-3 m in front of the Kinect and cast.

Start order does not matter, and the demo keeps receiving while its window is in the background
(Run In Background is on). If the bridge stops for 2 s, fake mode comes back.

**Unity on another PC:** start the bridge with `--host <that PC's IP>` (see `kinect/PROTOCOL.md`), and
allow the game through the Windows Firewall on that PC. The first time the built `WandDemo.exe` starts,
Windows asks "Do you want to allow public and private networks to access this app?". You only need
**Allow** (admin rights needed) when the bridge runs on a *different* computer. Messages from a bridge on
the same laptop (127.0.0.1) arrive even if you click **Cancel**.

### Without a Kinect, over UDP (a stand-in bridge)

`kinect/tools/send-test-messages.ps1` (on the laptop: `C:\kinect\tools\`) pretends to be WandBridge. It
sends the real protocol to `127.0.0.1:5065`: a player, a status every second (`sensor replay`), the wand
at 30 Hz drawing a slow figure eight, and five casts with the wand drawing each gesture:
bolt at 3 s, shield at 6 s, lightning at 9 s, levitate at 12 s and a failed cast at 15 s. Start the demo,
then:

```
powershell -NoProfile -ExecutionPolicy Bypass -File C:\kinect\tools\send-test-messages.ps1            # 20 s
powershell -NoProfile -ExecutionPolicy Bypass -File C:\kinect\tools\send-test-messages.ps1 -Duration 0  # until Ctrl+C, casts repeat
```

The header of the script lists the other options (`-Loop`, `-NoCasts`, `-TargetHost`, cast timing). Do not
run it while the real WandBridge is sending to the same port.

**Automated end-to-end test:** `kinect/tools/test-demo.ps1` starts the built player, runs the sender,
takes window screenshots when each effect should be on screen, waits for the player to quit by itself
and copies `Player.log` next to the screenshots (`C:\kinect\tmp\demo-test\`). It needs the desktop
session, so from the Mac:

```bash
ssh kinect-laptop "powershell -NoProfile -ExecutionPolicy Bypass -File C:\kinect\tools\run-in-desktop.ps1 -Exe 'C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe' -Arguments '-NoProfile -ExecutionPolicy Bypass -File C:\kinect\tools\test-demo.ps1' -TimeoutSec 150"
scp 'kinect-laptop:C:/kinect/tmp/demo-test/*' somewhere/   # then look at the PNGs
```

Add `-NoSender` to test fake mode instead. A good run logs `udp msgs/s: 30`-`33` with `lost 0, bad 0`,
`bridge: connected, sensor replay, 30.0 fps, player yes`, all four spells and the failed cast. The
pictures in `Screenshots/` come from such a run.

### The built player

`C:\Users\Magnus\Desktop\wizard_game\builds\WandDemo\WandDemo.exe`: a 1280x720 resizable window, "Kinect Wand Demo".

- Its log is `%USERPROFILE%\AppData\LocalLow\KinectWand\Kinect Wand Demo\Player.log`, or wherever
  `-logFile <path>` says. Once a second it writes a line like
  `[WandDemo] udp msgs/s: 31 (total 1234, lost 0, bad 0) | bridge: connected, sensor ok, 30.0 fps, player yes | fake: off | render: 60 fps`.
  About 31 messages per second (30 wand + 1 status) means the bridge is working. Every spell is
  logged as well.
- `-demo-quit-after <seconds>` quits by itself, for automated tests:
  `WandDemo.exe -demo-quit-after 15 -logFile C:\kinect\tmp\demo.log`
- Only one program can listen on UDP 5065. Close the Editor's Play mode before starting the exe, and the
  other way round.

## Rebuild

**In the Editor:** **Wand Demo > Build Windows Player**. When the Unity project is the course project's
`kinect/unity/WandDemo`, it writes to the course project's `builds/WandDemo/WandDemo.exe` (on the laptop
`C:\Users\Magnus\Desktop\wizard_game\builds\WandDemo\WandDemo.exe`); anywhere else to `Build/WandDemo.exe`
inside the Unity project. **File > Build Profiles** works too: the scene is already in the build list.

**From the Mac (or any shell with ssh access to the laptop):**

```bash
kinect/tools/push-demo.sh --setup --build   # copy KinectWand + this folder to the laptop, create the scene, build
kinect/tools/pull-demo.sh                   # copy Unity-generated files (scene, .meta, materials, ProjectSettings) back
```

`push-demo.sh` runs Unity in batch mode inside the laptop's desktop session (the license belongs to the
logged-in user) and prints compiler errors and the build result. The Unity Editor must not have the
project open at the same time. Without flags it only copies. The full logs are `C:\kinect\tmp\wd-setup.log`
and `C:\kinect\tmp\wd-build.log`.

**Batch mode by hand on the laptop:**

```
"C:\Program Files\Unity\Hub\Editor\6000.3.28f1\Editor\Unity.exe" -batchmode -quit -nographics ^
    -projectPath C:\Users\Magnus\Desktop\wizard_game\kinect\unity\WandDemo -logFile C:\kinect\tmp\build.log -executeMethod DemoBuild.BuildWindows
```

(`-executeMethod DemoSetup.CreateScene` recreates the scene and settings.) The exit code is non-zero
if the build fails. Optional: `-demo-build-path D:/somewhere/WandDemo.exe`.

### Source of truth

- Code: edit the `.cs` files here, in `kinect/unity/WandDemo/Assets/Demo/`, then run `push-demo.sh`.
  If you edit code on the laptop in Unity, copy it back by hand: `pull-demo.sh` never pulls `.cs` files.
- Scene, materials, `.meta` files, `ProjectSettings/`: Unity writes them on the laptop; `pull-demo.sh`
  copies them here.
- KinectWand: only in `kinect/unity/KinectWand/`. Every push copies it fresh.

## Project settings worth knowing

- **Active Input Handling: Input Manager (Old).** KinectWand's fake mode supports both input systems,
  so no Input System package is needed. If your game adds the Input System package, set this to
  *Input System Package* or *Both*; fake mode follows automatically.
- **Run In Background: on.** Without it the game stops receiving while another window has focus.
- **Always Included Shaders** has `Legacy Shaders/Particles/Additive` and `Sprites/Default`, and fog
  shader variants are kept (Graphics settings > Fog modes: custom), because the fog is switched on from
  code. If you build your own scene from code like this, reference your materials from the scene or add
  their shaders here, or they render magenta in the build.
- Product name "Kinect Wand Demo", company "KinectWand", windowed 1280x720, resizable, no splash screen.
