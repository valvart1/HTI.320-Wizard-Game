# The Spell of the Crystals: how it works

The player holds a wand with reflective tape on its tip and casts spells by drawing gestures in the air in front of
a Kinect v2. A C# program, **WandBridge**, does all the Kinect work and sends the result to the Unity game as JSON
over UDP. The game never touches Kinect code, and a small Arduino box on the table shows every spell.

```
Kinect v2 ──USB──► WandBridge.exe ──UDP 127.0.0.1:5065 (JSON)──► Unity game ──serial──► Arduino box
                   picks the player                                the story, the level,
                   recognizes spells from the arm                  the dragon fight
                   finds where the wand points (infrared tip)
```

Everything runs on one Windows laptop. The messages (`wand` 30 times a second, `cast_start`, `spell`, `cast_fail`,
`player`, `status`) are described in [PROTOCOL.md](PROTOCOL.md), the contract between the bridge and the game.

## The spells

| Gesture | Spell in the game | The bridge's name | Key without a Kinect |
|---|---|---|---|
| thrust (a firm push toward the screen) | Ignira | bolt | 1 |
| circle | Fendoz (shield) | shield | 2 |
| zigzag | Dissolvo | lightning | 3 |
| swipe up | Elevoza | levitate | 4 |

- Draw spells **with the whole arm**, not a flick of the wrist: the Kinect sees the arm, not the wand.
- Start in front of the chest. Raising the arm into position and bringing it back after a spell do not count.
- A circle counts as soon as it closes; a spell is aimed where the wand points when the gesture starts.
- In the code and the logs the spells keep their old names (Ignite, Shield, Disintegration, Levitation).

**Wand pointing.** The bridge works out where the wand points on the screen from the infrared tape on its tip and
the player's skeleton. A short calibration, the **wand attunement** (the bottom-left corner of the title menu, or
the C key), fits it to the room: nine crystals, three or four rounds, about two minutes. It is saved and used until
the next attunement, so one good attunement can serve everyone.

## Play

On the laptop, double-click **`Start Wizard Game (wand pointing).cmd`** on the Desktop. It starts the bridge and then
the game, full screen. Stand about 2 m in front of the Kinect (from 3 m the tape may not be seen), attune the wand if
needed, and draw a circle to start the story.

- Quit: hold **Esc** for 1.5 s. **Enter** skips a step (for the operator). **F1** debug view.
- The game's log: `%USERPROFILE%\AppData\LocalLow\KinectWand\Wand Arena\Player.log`.

**Without a Kinect** (any computer, also in the Unity editor): with no bridge running, the mouse moves the wand and
the keys 1-4 cast the spells (0 = a failed cast). It switches back as soon as a bridge talks.

## The code

| Folder | What it is |
|---|---|
| [`src/`](src) | the C# solution `Wand.slnx` |
| `src/Wand.Core` | player selection, the wand from the skeleton, wand pointing, recordings |
| `src/Wand.Gestures` | cutting the movement into gestures and recognizing them: templates, a small trained veto model, the closed-loop circle rule |
| `src/WandBridge` | the bridge program: `run`, `replay`, `record`, the attunement; `templates/` and `models/` hold the spell files |
| `src/*Tests` | the tests (xUnit) |
| [`unity/WandArena`](unity/WandArena) | the game (Unity 6000.3.28f1, URP); the game is `Assets/Quest`, built on the older practice arena in `Assets/Arena` |
| [`unity/KinectWand`](unity/KinectWand) | the game's receiver (`WandReceiver`, `WandInput`); copied into the Unity project |
| [`arduino`](arduino) | the box: `wizard_box/wizard_box.ino` (Arduino Mega: RGB light, 8x8 matrix, keypad) |
| [`ml`](ml) | how the spell recognizer was trained and evaluated (Python), and how to retrain it |
| [`tools`](tools) | the launcher (`tools/class`) and the scripts that build and install everything on the laptop |

## Build and install (from the Mac)

The Mac has no .NET SDK and no Kinect: the bridge builds on the laptop over ssh (alias `kinect-laptop`).

1. **Bridge:** `kinect/tools/class-deploy.sh` copies `src` to the laptop, builds it and installs it.
2. **Game:** build the Windows player in a private copy of the Unity project:
   `kinect/unity/WandArena/Tools/mac-check.sh <copy> --all --method QuestBuild.SceneOnly --method QuestBuild.BuildWindows`
   (`SceneOnly` first: the scene is put together by the editor scripts at build time).
3. **Install:** `CLASS_GAME_PLAYER_COPY=<copy> kinect/tools/class-game.sh --player` puts the bridge, the player,
   `game-options.ps1` and the Desktop launcher in place.

To retrain the spells with new recordings, see [ml/README.md](ml/README.md).

## Laptop quirks

- **Kinect microphone (Windows 11).** With Windows' audio enhancements on the Kinect's microphone the sensor resets
  every 10-15 s. The bridge switches them off at every start (the Kinect then needs about 40 s). Details:
  [KINECT-WIN11-NOTES.md](KINECT-WIN11-NOTES.md).
- **GPU.** The game must run on the GeForce MX150, and at 1280x720: more takes GPU time the Kinect needs, and below
  24 fps tracking gets worse (the HUD then warns "Kinect slowed down").
- **Desktop session.** The Kinect and the game only work in the logged-in desktop session, not straight over ssh:
  run them through `C:\kinect\tools\run-in-desktop.ps1`.

## More

- [PROTOCOL.md](PROTOCOL.md): every message and its fields, and the attunement's messages
- [src/WandBridge/README.md](src/WandBridge/README.md): the bridge's commands and options
- [unity/WandArena/QUEST-README.md](unity/WandArena/QUEST-README.md): the game: stages, switches, tests
- [unity/KinectWand/README.md](unity/KinectWand/README.md): using the wand in another Unity scene
- [arduino/README.md](arduino/README.md): the box's commands and pins
- [RECORDING.md](RECORDING.md): the recording format
