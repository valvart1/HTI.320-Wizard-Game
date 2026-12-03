# Kinect wand: how the wizard game reads the player

The player holds an (imaginary) wand in the right hand and casts spells by drawing gestures in the air.
A Kinect v2 watches the player. A small C# program, **WandBridge**, turns the Kinect data into the
wand's position and recognized spells and sends them to the Unity game as JSON over UDP. The game never
touches Kinect code. Without a Kinect, the game falls back to the mouse and the number keys.

```
Kinect v2 ──USB──► WandBridge.exe ──UDP 127.0.0.1:5065 (JSON)──► Unity game
                   finds the player                               KinectWand scripts:
                   estimates the wand                             WandReceiver ─► WandInput ─► game scripts
                   recognizes spells

messages:  wand        30 per second: wand tip position, direction, screen point, speed
           cast_start  a gesture started
           spell       a gesture was recognized: bolt, shield, lightning or levitate
           cast_fail   a movement that was not a spell
           player      someone became the player, or the player left
           status      once a second: sensor ok / unavailable / replay, Kinect fps, protocol version
```

Everything runs on the Kinect laptop. The bridge can also send to Unity on another PC (`--host`).

The game is **The Spell of the Crystals** (Wizard Quest until 29 Nov 2026; `unity/WandArena`, started by **Start
Wizard Game**): it gives the four gestures story names, one spell per gesture everywhere (decision 48, 23 Nov 2026):
thrust = Ignira, circle = Fendoz, zigzag = Dissolvo, swipe up = Elevoza (in the code and the logs still Ignite, Shield,
Disintegration and Levitation; Restoration is retired). How to play:
[`unity/WandArena/QUEST-README.md`](unity/WandArena/QUEST-README.md). The bridge's own spell names stay as below.

| Gesture | Spell (the bridge's name) | Fake key |
|---|---|---|
| thrust (quick stab toward the screen) | bolt | 1 |
| circle | shield | 2 |
| zigzag going down | lightning | 3 |
| swipe up | levitate | 4 |
| anything else | failed cast | 0 |

Start every gesture with the wand in front of the chest. Raising the arm from the side into that ready
position does not count as a cast, and neither does bringing the wand back after a spell. A swipe up
straight from the hanging arm is therefore usually not recognized; the bridge option `--swipe-from-rest`
(off by default) lets a fast one that ends above the head count. A zigzag may have short stops at its
corners. Stepping out of the play area for a moment does not lose the wand. Details: [PROTOCOL.md](PROTOCOL.md).

## Where things are

**In the repository** (`main` holds only the game; the hardware team's earlier box sketches are on the branch
`old-main`). The Mac's course project folder is a working copy and the source of truth for code and docs:

```
README.md                    the repository's front page
kinect/
  README.md                  this file
  PROTOCOL.md                the messages bridge -> Unity (the contract between the two sides)
  RECORDING.md               the .rec recording format
  KINECT-WIN11-NOTES.md      the Windows 11 Kinect microphone fix
  LAPTOP.md                  the laptop's folders and how to keep them up to date
  SPELL-ACTIVATION.md        proposal: a game mechanic to activate spell detection
  src/Wand.slnx              the C# solution (built and tested on the laptop)
    Wand.Contracts/          shared types (frozen)
    Wand.Core/ (+ .Tests)    player selection, wand estimation, protocol writer, recordings
    Wand.Gestures/ (+ .Tests) cutting the wand path into movements, template gesture recognizer,
                             the trained models' C# inference (Ml/)
    WandBridge/ (+ Tests/)   the bridge exe; templates/gestures.txt = the spell templates,
                             models/veto.txt + gesture-mlp.txt = the trained models
  KinectCheck/               a tiny "does the Kinect deliver frames?" check
  arduino/                   the wizard box: wizard_box/wizard_box.ino (Arduino Mega) and its tests
  tools/                     scripts run from the Mac or on the laptop (see below); the launcher is
                             tools/class/Start Wizard Game (wand pointing).cmd with game-options.ps1
  recordings/real/           real Kinect recordings (*.rec) used for training and tests
  ml/                        labeled strokes, training and evaluation of the spell recognizer (ml/README.md)
  unity/KinectWand/          the Unity receiver scripts (one copy; push scripts copy it into the projects)
  unity/WandArena/           the game (URP showcase); a mirror of the laptop project without Library
  unity/WandDemo/            a small, simple demo scene; also a mirror
```

**On the Kinect laptop** in `C:\Users\Magnus\Desktop\wizard_game` (same layout, plus the built programs), and
on the Desktop the one launcher, **`Start Wizard Game (wand pointing).cmd`** (every other launcher was moved to
`C:\kinect\old-launchers`):

```
game-options.ps1             what the launcher runs: the bridge with wand pointing, then the game
builds\WandArena-next\       the game the launcher starts, WandArena.exe
builds\WandBridge-ir\        the bridge the launcher starts (with the infrared tip and wand pointing)
builds\WandArena\            the game, WandArena.exe
builds\WandDemo\             the demo, WandDemo.exe
builds\WandBridge\           WandBridge.exe + templates\ + models\ (the bridge the game uses)
kinect\                      a copy of the Mac's kinect folder (tools/sync-laptop.sh keeps it up to date)
kinect\unity\WandArena       the complete Unity projects, with Library. Open them with
kinect\unity\WandDemo          Unity Hub > Add > Add project from disk (Unity 6000.3.28f1)
Research Plan - Chill group.pdf, wizard_game.code-workspace
```

`C:\kinect` on the laptop is only a scratch area for the scripts: `tmp\` (logs), `build\<name>\`
(builds made by `remote-build.sh`), `tools\` (helper scripts such as `run-in-desktop.ps1`),
`recordings\real\` (fresh takes from `record-session.ps1`). [LAPTOP.md](LAPTOP.md) has the details.

## Play

On the Kinect laptop, double-click **`Start Wizard Game (wand pointing).cmd`** on the Desktop. It starts the bridge
with wand pointing (the wand's infrared tip aims the spells), then the whole story with the short dragon fight,
full screen. Attune the wand once in the title menu (the bottom-left corner, or the C key), then draw a circle to start.
Stand about 2 m in front of the Kinect (0.8-3.5 m, at most 1 m to the side). The status chip in the
game's HUD shows whether the bridge is connected, the sensor state and the Kinect's frame rate.

- Quit the game: hold **Esc** for 1.5 s. Stop the bridge: Ctrl+C in its window, or close it.
- Other keys: **F1** debug view, **H** hide the HUD, **[ ]** darker / brighter.
- From the Mac (programs that use the Kinect or the screen must run in the laptop's desktop session):

  ```bash
  ssh kinect-laptop "powershell -NoProfile -ExecutionPolicy Bypass -File C:\kinect\tools\run-in-desktop.ps1 -Exe 'C:\Users\Magnus\Desktop\Start Wizard Game (wand pointing).cmd' -TimeoutSec 30"
  ```

- The game's log: `%USERPROFILE%\AppData\LocalLow\KinectWand\Wand Arena\Player.log`.

## Without a Kinect

- **Fake mode:** start the game (or press Play in Unity) with no bridge running. After about 1.5 s the
  mouse moves the wand and the keys 1-4 cast bolt, shield, lightning, levitate (0 = a failed cast). As
  soon as a bridge talks, fake mode turns itself off; if the bridge is silent for 2 s it comes back.
  Works on any computer, also the Mac.
- **Replay a recording** through the real bridge pipeline, instead of the live bridge (on the laptop,
  in `wizard_game`): `builds\WandBridge\WandBridge.exe replay kinect\recordings\real\circle_162804.rec --loop`.
  The game then shows sensor `replay`.
- **Scripted stand-in bridge:** `tools/send-test-messages.ps1` sends the real protocol with a scripted
  sequence of all spells (options in its header, e.g. `-Sensor ok -Fps 15` to try the slow-Kinect
  warning). Like a replay, run it only while the real bridge is stopped.

## Record new takes and retrain the spells

By default the bridge names each movement with templates (example paths, `src/WandBridge/templates/gestures.txt`)
and lets a small trained model veto spells it thinks are no spell (`src/WandBridge/models/veto.txt`). Both
are made from the hand-labeled movements of the real recordings in `kinect/ml`. If spells are missed for a
new player or style, record them, label them and retrain: [ml/README.md](ml/README.md), "Adding new
recordings and retraining", has every command. In short:

1. **Record** on the laptop, in a PowerShell window, standing in front of the Kinect (stop the game and
   the bridge first):

   ```bat
   powershell -NoProfile -ExecutionPolicy Bypass -File C:\Users\Magnus\Desktop\wizard_game\kinect\tools\record-session.ps1
   ```

   It guides you through empty room, natural movement and 6 repetitions of each spell, and saves
   `C:\kinect\recordings\real\<gesture>_<time>.rec`. One take on its own: `WandBridge.exe record circle_05.rec --seconds 30`.
2. **Copy the takes to the Mac**: `scp 'kinect-laptop:C:/kinect/recordings/real/*_<time>.rec' kinect/recordings/real/`,
   then `kinect/tools/sync-laptop.sh`.
3. **Cut, look, label** (Mac): `kinect/ml/labeling/export_segments.sh`, `inspect_strokes.py --plot`, add the
   new strokes to `REVIEWED` in `kinect/ml/labeling/label_strokes.py` and run it.
4. **Evaluate and retrain** (Mac): the protocol scripts and `kinect/ml/compare.py`, then
   `make_templates.py`, `train_final.py` and `train_veto.py` write the shipped files.
5. **Test and ship**: `kinect/tools/remote-build.sh <name> test Wand.slnx -c Release`, check with
   `WandBridge.exe eval recordings\real\*.rec`, and update the game's bridge (next section).

`WandBridge.exe train` still makes a template file straight from recordings, for quick experiments and new
gestures, but it cannot know which movements are not spells: a file made that way has no `none` templates.
More in [src/WandBridge/README.md](src/WandBridge/README.md) (`record`, `train`, `eval`, `--classifier`) and
[RECORDING.md](RECORDING.md) (the file format).

## Build, test and update the laptop (from the Mac)

The Mac has no .NET SDK and no Kinect, so everything builds on the laptop over ssh (alias
`kinect-laptop`):

| What | Command |
|---|---|
| build + test the C# solution | `kinect/tools/remote-build.sh <name> build Wand.slnx -c Release`, then `... <name> test Wand.slnx -c Release` |
| update the game's bridge | build as above, stop the bridge, then `ssh kinect-laptop "robocopy C:\kinect\build\<name>\src\WandBridge\bin\Release\net48 C:\Users\Magnus\Desktop\wizard_game\builds\WandBridge /E"` (the whole folder: `templates\` and `models\` too) |
| WandArena changed | `kinect/unity/WandArena/Tools/push-arena.sh --method ArenaBuild.BuildWindows` (`--method ArenaBuild.Scene` if the scene builder changed) |
| WandDemo changed | `kinect/tools/push-demo.sh --build` |
| docs, tools, recordings, KinectWand | `kinect/tools/sync-laptop.sh` (`--dry-run` to only list) |

`<name>` is your own scratch folder on the laptop (`C:\kinect\build\<name>`). Unity-generated files go
back to the Mac with `pull-arena.sh` / `pull-demo.sh`. Both push scripts copy `unity/KinectWand` into
the projects, so change the receiver scripts only there.

## Laptop quirks you need to know

- **Windows 11 Kinect microphone fix.** With Windows 11's audio enhancements on the Kinect's microphone,
  the sensor keeps resetting: the Kinect stream freezes every 10-15 s and tracking is lost. The fix is to turn
  the enhancements off for "Microphone Array (Xbox NUI Sensor)" (never disable or mute the microphone).
  `WandBridge run` and `record` check this at every start and switch them off themselves; after such a
  fix the Kinect needs about 40 s before frames arrive. Windows updates can switch them back on. By hand:
  `tools/kinect-mic-enhancements.ps1 -ReadOnly`. Details: [KINECT-WIN11-NOTES.md](KINECT-WIN11-NOTES.md).
- **GPU and full screen.** The laptop has an Intel GPU and a GeForce MX150. The game must run on the MX150
  (a Windows graphics preference is set for `builds\WandArena\WandArena.exe`; after moving the exe, set it
  again with `unity/WandArena/Tools/set-gpu-preference.ps1 -Exe <path>`). Full-screen 1080p takes GPU time
  the Kinect runtime needs, and the Kinect then drops below 30 fps, so tracking and spells get worse. That
  is why the launcher starts a 1280x720 window, and why the HUD warns "Kinect slowed down" when the Kinect
  stays under 24 fps.
- **Desktop session.** The Kinect, Unity batch mode, the game and screenshots only work in the logged-in
  desktop session, not directly over ssh. Wrap them in `C:\kinect\tools\run-in-desktop.ps1` (see Play).
- The laptop runs Windows PowerShell 5.1 with a Finnish locale: all files and messages use `.` as the
  decimal separator (invariant culture), never `,`.

## More documentation

- [PROTOCOL.md](PROTOCOL.md): every message, its fields, the coordinates, when a player counts as present
- [RECORDING.md](RECORDING.md): the recording format
- [CLASS-TRAINING.md](CLASS-TRAINING.md): the class wand-training session (guided takes from many people, desktop icon "Wand Training")
- [KINECT-WIN11-NOTES.md](KINECT-WIN11-NOTES.md): the Windows 11 microphone fix
- [LAPTOP.md](LAPTOP.md): the laptop's folders, `sync-laptop.sh`, settings tied to the exe paths
- [SPELL-ACTIVATION.md](SPELL-ACTIVATION.md): proposal for a game mechanic to activate spell detection (not implemented yet)
- [src/WandBridge/README.md](src/WandBridge/README.md): the bridge's commands and how it works
- [unity/KinectWand/README.md](unity/KinectWand/README.md): using the wand in your own Unity scene (`WandInput` API, fake mode)
- [unity/WandArena/README.md](unity/WandArena/README.md): the game: build steps, keys, switches, performance
- [unity/WandDemo/README.md](unity/WandDemo/README.md): the simple demo and the automated end-to-end test
