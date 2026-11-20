# Wizard Quest

The crystal in the temple has lost its magic. The wizard walks in (the camera glides by itself), gets past three
obstacles with three spells and restores the crystal with a fourth. The player plays with a (paper) wand in front
of the Kinect. WandBridge recognizes four gestures, and the quest gives each one a story name.

The quest is the first scene of the WandArena player (`WandArena.exe`). The arena from [`README.md`](README.md)
is still in the same exe as a practice room: press **F2** to switch. The gameplay plan is in
[`kinect/QUEST-PLAN.md`](../../QUEST-PLAN.md) and the full build spec in [`QUEST-SPEC.md`](QUEST-SPEC.md).

![The entrance hall after Ignite](Screenshots/quest/05-after-Lantern.jpg)

A full playthrough, from the dark hall to the victory, with the game's sound (71 s, 1920x1080, 60 fps):
[`Videos/wizard-quest-playthrough.mp4`](Videos/wizard-quest-playthrough.mp4). How it was made: [Recording a video](#recording-a-video).

The first version and the game after the art pass and the two polish rounds of 20 Nov, per station:
[hall](Screenshots/quest/compare-1-hall.jpg), [chasm](Screenshots/quest/compare-2-chasm.jpg),
[barrier](Screenshots/quest/compare-3-barrier.jpg), [sanctum](Screenshots/quest/compare-4-sanctum.jpg).
What the second polish round alone changed (round 1 left, round 2 right):
[hall](Screenshots/quest/round2-1-hall.jpg), [chasm](Screenshots/quest/round2-2-chasm.jpg),
[barrier](Screenshots/quest/round2-3-barrier.jpg), [sanctum](Screenshots/quest/round2-4-sanctum.jpg).

## How to play

1. Double-click **Start Wizard Game** in `wizard_game\` on the laptop. It starts WandBridge (the Kinect
   recognizer, with `--swipe-from-rest`) and then the game, full screen at 1280x720.
   On a PC where the game has never run, Windows asks once whether WandArena may use the network (a
   "Windows Security" prompt). With the bridge on the same PC both answers work, but do answer it: the prompt
   lies on top of the game and takes the mouse.
2. Stand about 2 m in front of the Kinect with the wand. The status chip at the bottom left says
   `Bridge: connected` and `Player: yes · tracked`. If nobody stands in front of the Kinect, a message in the
   lower third of the screen says so ("Step in front of the Kinect"); "Raise your wand hand" and "Kinect not
   found" work the same way. The message lies below the things to aim at, so it never covers the target.
   Without a Kinect the mouse and the keys 1-4 take over after 6 s (see Keys).
3. The **pointer ring** shows where the game thinks the wand points. Move your hand until the ring is on the
   target. The target glows when it is aimed at; the gesture's icon floats beside it.
4. Draw the gesture shown on the card at the top of the screen. The right spell on the right target solves
   the obstacle, and the camera then moves on by itself. The next obstacle's card comes up as soon as the camera
   starts walking, and a spell recognized in the last 1.5 s of the walk counts on arrival.

| # | Obstacle | Target | Story spell | Gesture | Arduino |
|---|---|---|---|---|---|
| 1 | The entrance hall is dark | the lantern | **Ignite** | `thrust`: thrust the wand forward | `FIRE` (red) |
| 2 | A 4 m chasm, a plank lies beside it | the plank | **Levitation** | `circle`: draw a circle | `SHIELD` (blue) |
| 3 | A wall of magic closes the corridor | the barrier | **Disintegration** | `zigzag`: draw a zigzag downward | `LIGHT` (yellow) |
| 4 | The dull crystal in the sanctum | the crystal | **Restoration** | `swipe_up`: sweep the wand upward | `LIGHT` x 6, pulsing |

- **At the chasm** Levitation lifts the plank. After that, the plank follows the wand: move the hand right and up
  to carry it over the gap, onto the glowing outline. A ring on the screen marks the drop zone; when the plank is
  inside it the ring lights up, the outline flashes with a ting, the plank is pulled in and snaps into place, and
  the view crosses the bridge.
- **The victory** holds for 14 s ("A new quest begins in N s"). Then the quest starts again from the dark hall.

### When something goes wrong

A miss costs nothing. Nothing goes to the Arduino, and the HUD gives a hint for 4 s.

| What happened | What the game does |
|---|---|
| The right spell, but the ring was not on the target | fizzle, hint "Put the ring on the lantern, then thrust the wand forward"; the aim assist grows (x1.6 per miss) |
| Another spell | fizzle, hint "That was Levitation. Put the ring on the lantern, ..." |
| A gesture the recognizer did not know (twice in a row) | "Hold the wand still at your chest, then thrust the wand forward". It is reported only once the wand has rested for 0.5 s (at most 2 s), so a zigzag drawn with short stops is not cut off |
| 20 s at an obstacle without success | the hints take turns (how to aim, how to start a gesture) and the target pulses |
| 45 s | the whole screen counts as aimed, and a failed gesture whose closest match is the right one counts |
| 75 s | any gesture counts ("The temple lends you its magic") |
| 105 s | the obstacle solves itself |
| Carrying the plank takes long | from 4 s the drop zone grows, from 12 s the plank is pulled toward the slot, at 28 s it goes in by itself |
| Nobody in front of the Kinect for 45 s (after the lantern) | the quest starts over for the next player |

The help timers only run while someone stands in front of the Kinect. They are fields of `QuestDirector` and
`PlankController`.

The pointer is latched when a gesture starts, so the end of a swipe or zigzag does not move it off the target.
Being on the target in the last 0.8 s also counts.

## Keys

| Key | What it does |
|---|---|
| **1 2 3 4**, **0** | fake mode only: cast thrust, circle, zigzag, swipe up; 0 = an unrecognized gesture. The mouse is the wand. Fake mode is on when no WandBridge is heard, and also when the bridge runs without a Kinect (see below). With a working Kinect, start the game with `-quest-ignore-bridge` to play from the keyboard |
| **R** | restart the quest now |
| **N** | skip the current obstacle as if the right spell had hit (for whoever runs the demo; logs `[Quest] skip`) |
| **F2** | switch between the quest and the practice arena |
| **H** | hide or show the HUD |
| **F1** | the wand debug view; the status chip then also shows the render frame rate and lost messages |
| **[** and **]** | darker or brighter (exposure) |
| hold **Esc** | quit |

Fake mode turns on by itself when no WandBridge is heard. It needs no Kinect, so you can play the whole quest on
any PC: open the project, or start `WandArena.exe` without the bridge.

**The launcher without a Kinect.** The launcher always starts WandBridge. If the Kinect is unplugged, the
bridge runs and reports `sensor: unavailable`; the game shows "Kinect not found" and, after 6 s of that, hands
the wand to the mouse and the keys 1-4 (`QuestNoKinect`; `Player.log` says `[Quest] no Kinect ... the mouse and
keys 1-4 play`, and the key line appears at the bottom of the screen). Plug the Kinect in and the wand plays
again within a second or two (`[Quest] the Kinect is back`). So the game can be shown on the laptop without
the sensor and without closing the bridge's window. As in every fake mode, a player counts as present: left
alone, the help timers run and the quest solves an obstacle every 105 s by itself. Press R to start over.

## The Arduino

The scene's `ArduinoLink` has **Follow Wand Input** off: the quest decides. Only a successful spell on the right
target sends its command (`QuestArduino`), and `OFF` follows 3 s later. Restoration pulses `LIGHT` once a second
for its 7 s, and the victory sends `LIGHT` once more. A restart and quitting send `OFF`. If no Arduino is plugged
in, the game logs `[ArduinoLink] no Arduino found` and retries every 3 s, so you can plug it in while the game runs.

## Changing the quest

The scene is generated by editor scripts, never edited by hand, like the arena's. After changing code, rebuild on the Mac
with:

```bash
cd kinect/unity/WandArena
Tools/quest-check.sh me --all --method QuestBuild.SceneOnly   # compile + build the scene in a private copy (safe)
ssh kinect-laptop "Stop-Process -Name WandArena -ErrorAction SilentlyContinue"   # the running game locks the exe
Tools/push-arena.sh --method QuestBuild.Scene                 # the real project: scene + player
Tools/pull-arena.sh                                           # bring the generated files (.meta, scene, assets) back
```

In the Unity editor the same steps are under the menu **Wizard Quest** (Build Scene, Build Scene + Windows
Player, Check Shaders, Gameplay Self Test).

| To change | Edit |
|---|---|
| **Which gesture casts which spell**, the spell names, objective and hint texts, Arduino command, colour, how long a success plays | `Assets/Quest/Settings/QuestSpells.asset` in the Inspector (the `QuestSpellTable`). It is created once from the defaults in `Scripts/Contract/QuestSpellTable.cs`. Delete the asset to start again from those. Nothing else names a gesture |
| A new gesture (e.g. a sideways swipe) | record and train it first (`kinect/ml/README.md`), then put its name in the table |
| Where rooms, targets, camera stations, torches and braziers stand | `Editor/Level/QuestLevelLayout.cs` (every position is written there once) |
| The temple's meshes, props and materials | `Editor/Level/QuestLevelMeshes*.cs` (one file per room, plus `.Props`), `QuestMeshKit.cs` (stones, runes, ropes), `QuestLevelMaterials.cs`, `QuestLevelBuilder*.cs`; the stone shader `Shaders/Level/QuestSurface.shader` |
| Lights, fog, light shafts, dust, colour grading | `Editor/Level/QuestLevelLighting*.cs` (every light and haze card), `QuestLevelLightGrade.cs` (the four grade volumes), `Scripts/Level/QuestLightGrade.cs` (blends them at runtime) |
| Shadows and depth | Only the moon casts real shadows. The darkening where things meet (a jar on the floor, a pillar on its plinth, mortar joints) is **ambient occlusion**: `Editor/Level/QuestLevelRenderer.cs` makes the quest's own URP renderer with it (`Intensity`, `Radius` at the top of the file; the arena keeps its renderer). The lantern's pillar shadows and the dark under its plinth are painted cards: `PillarShadow` / `GroundShadow` in `QuestLevelLighting.Parts.cs`, shader `Shaders/Level/QuestLightShadow.shader`. Blobs under loose props: `Blob` in `QuestLevelBuilder.Parts.cs` |
| The rules, timings, help timers | the fields of `QuestDirector`, `QuestAim`, `PlankController` (`Scripts/Gameplay`), set in `Editor/Gameplay/QuestGameplayBuilder.cs` |
| Camera moves | `QuestLevelLayout.PathSeconds` and the station poses in `QuestLevelLayout.cs` (the waypoints in `QuestLevelBuilder.Stations`); `QuestCameraMover` for the curve. A station's picture must keep its target clear of the HUD card: the barrier is looked at from the cave's far ledge (`BarrierStationZ`) for that reason |
| How a target shows that the wand points at it | `Scripts/Fx/QuestTargetGlow.cs` (a rim on the lantern and the plank; `targetStrength`, `targetRimPower`), `_Highlight` in `Shaders/Fx/QuestBarrier.shader`, `_Wake` in `Shaders/Fx/QuestCrystal.shader` (set by `QuestCrystalFx`) |
| HUD | `Editor/Gameplay/QuestHudBuilder.cs` (layout), `Scripts/Gameplay/QuestHud.cs` (behaviour), icons `Editor/Gameplay/QuestGestureIcons.cs`; its look (frames, medallion, serif) `Editor/Fx/QuestHudSkin.cs` and `Scripts/Fx/QuestHudSkinTint.cs` |
| Effects, sounds, the wand | `Scripts/Fx/Quest*Fx.cs`, `QuestSynth.cs` (sounds are synthesised, no audio files), shaders in `Shaders/Fx`, wired in `Editor/Fx/QuestFxBuilder.cs`; the wand model `Editor/Fx/QuestWandModel.cs` |

How the parts talk: the gameplay (`QuestDirector`) is the only script that listens to WandInput's cast events. It
raises `QuestEvents` (`StageChanged`, `SpellSucceeded`, `SpellFizzled`, `PlankGrabbed`, ...), and the effects,
sounds and HUD listen to those. Every event writes a `[Quest] ...` line to `Player.log`. `QuestLevel` is
the directory of the level (stations, targets, lights) that everyone reads. Details: `QUEST-SPEC.md` sections 6
and 7.

### Where things are

```
Assets/Quest/
  Scripts/Contract/   QuestEvents, QuestLevel, QuestTarget, QuestSpellTable, QuestTypes, QuestNames (shared types)
  Scripts/Gameplay/   QuestDirector (rules), QuestAim, PlankController, QuestCameraMover, QuestHud, QuestArduino,
                      QuestAutopilot, QuestCommandLine, QuestKeys, QuestSceneSwitch (F2), QuestQuitAfter,
                      QuestTestNetwork (test runs listen on 127.0.0.1 only),
                      QuestNoKinect (mouse and keys while the bridge has no Kinect)
  Scripts/Fx/         one script per effect (Ignite, Levitation, Barrier, Crystal, Travel, TargetGlow, ...),
                      QuestAudio + QuestSynth, QuestLighting (ambient/fog blend), QuestFxDemo (effects reel)
  Scripts/Level/      QuestBillboards, QuestSway (banners, chains), QuestLightGrade (grade blend),
                      QuestLevelTour (a developer's tour of the stations)
  Editor/Contract/    QuestSceneBuilder (the scene frame), QuestBuild (build methods), QuestGreybox, QuestShaderCheck
  Editor/Level/       the temple: QuestLevelBuilder* (rooms), QuestLevelMeshes* + QuestMeshKit (meshes),
                      QuestLevelLighting* + QuestLevelLightGrade + QuestLevelLightAssets (light and air),
                      QuestLevelRenderer (the quest's URP renderer: the arena's plus ambient occlusion)
  Editor/Gameplay|Fx/ each part's scene builder and asset generators (Fx: also the wand and the HUD skin)
  Shaders/Level/      Quest/Surface (stone, wood, rock), QuestLightHaze, QuestLightRays, QuestLightCaustics,
                      QuestLightShadow (painted shadows)
  Shaders/Fx/         Quest/Barrier, Quest/Crystal, Quest/Ghost, Quest/GhostMask, Quest/GroundGlow (URP HLSL)
  Settings/           QuestSpells.asset (the spell table), QuestLighting.lighting,
                      Level/ (grades, QuestRenderer.asset)                                (generated)
  Scenes/Quest.unity                                                                     (generated)
  Materials|Meshes|Textures/...                                                          (generated, + 4 Poly Haven sets)
  CREDITS.md          the Poly Haven textures used by the quest
```

## Player switches

All the arena's `-arena-*` switches keep working (`-arena-mute`, `-arena-volume 0`, `-arena-fps-log`,
`-arena-quit-after <s>`, `-arena-no-hud`, `-arena-quality <n>`, ...). The quest adds:

| Switch | Effect |
|---|---|
| `-quest-autopilot` | the game plays itself and quits 6 s after the victory |
| `-quest-autopilot-delay <s>` | pause at each station before the autopilot aims (default 3) |
| `-quest-autopilot-mistakes` | first a wrong spell at the lantern, a cast beside the barrier and two unknown gestures at the crystal |
| `-quest-autopilot-trouble` | Kinect trouble on the way: the player leaves while carrying the plank, a lost result, a sensor stall |
| `-quest-autopilot-stuck` | a player whose gestures fail: the help times are cut to a fifth, so the whole help ladder plays |
| `-quest-autopilot-loop` | do not quit after the victory: restart and play again |
| `-quest-autopilot-shots <dir>` | save a screenshot of every beat into that folder |
| `-quest-victory-seconds <s>` | how long the victory holds before the restart (default 14) |
| `-quest-fx-demo [stage]` | the effects reel without gameplay (stage 0..3) |
| `-quest-level-tour [s]` | the camera visits every station in each lighting state and saves a picture of each (`-quest-level-tour-only a,b` picks views, `-quest-level-tour-dir <name>` the folder) |
| `-quest-ignore-bridge` | listen on a private port: a running WandBridge is not heard, so fake mode (mouse and keys) works without stopping it |
| `-quest-loopback` | listen on 127.0.0.1 only, so Windows Firewall never asks about this exe (`QuestTestNetwork`). The autopilot and `-quest-ignore-bridge` imply it; `Tools/quest-smoke` adds it. The game as the launcher starts it listens on every interface, as before |
| `-quest-record <dir>` | record a video: every frame as a JPG and the sound as `audio.wav` into that folder (`QuestRecorder`, see [Recording a video](#recording-a-video)) |
| `-quest-record-fps <n>` | the recorded video's frame rate (default 60) |

## Automatic tests

**The autopilot** is a stand-in WandBridge inside the game. It sends real protocol datagrams
([`PROTOCOL.md`](../../PROTOCOL.md)) to the game's own receiver on a private port (the first free one from UDP 5066). Everything then behaves
as with the Kinect (WandInput events, the wand, the ribbon, the HUD), and a WandBridge that is running is
not heard. Follow the `[Quest]` lines in `Player.log`. A full run logs `stage Lantern, spell Ignite on
Lantern, camera 0 -> 1, ..., VICTORY, camera arrived 4, AUTOPILOT DONE` in about 65 s.

From the Mac (each prints the `[Quest]` lines and copies screenshots and `Player.log` to
`Screenshots/capture/quest-<tag>/`):

```bash
Tools/capture-quest.sh run1                                    # autopilot, full screen 1280x720, a shot per beat
Tools/capture-quest.sh mistakes -- -PlayerArgs "-quest-autopilot -quest-autopilot-mistakes -arena-mute"
Tools/capture-quest.sh fps -- -NoShots -PlayerArgs "-quest-autopilot -arena-volume 0"   # clean fps numbers
Tools/capture-quest.sh --fake keys                             # fake mode: mouse + keys like a tester (adds -quest-ignore-bridge if the bridge runs)
Tools/capture-quest.sh --fake nokinect -- -NoKinect            # the same through the running bridge, which must have no Kinect
```

The `--fake` run (`Tools/fake-quest.ps1`) points the mouse at the lantern and presses 2 (wrong spell), 0 twice,
1 beside the lantern and 1 on it, then N at the chasm, F2 to the arena and back, and R. It checks that each
expected `[Quest]` line appears. With `-NoKinect` the game keeps listening to the running WandBridge, and the
run first waits for `[Quest] no Kinect`: the test for a launcher start on a laptop whose Kinect is unplugged.

`Tools/quest-check.sh` and `Tools/quest-smoke.sh` compile and run the project in private copies on the
laptop, one Unity at a time (`QUEST-SPEC.md` section 9).

**What the game's own screenshots cannot show** is anything Windows draws over the game. A firewall prompt for
a private test copy of the player once stayed on the laptop's screen for hours and swallowed the mouse, while
every in-game screenshot looked fine. Two things keep that from happening again: test runs listen on 127.0.0.1
only (no prompt, see `-quest-loopback`), and `Tools/desktop-check.ps1` asks Windows which window owns 15 points
of the screen. `capture-quest` and `quest-smoke` run it after the game and fail on a system prompt
(`!! DESKTOP: ...`); the `--fake` run checks, before it moves the mouse, that the game really is what the screen
shows.

### Results (2026-11-20, after polish round 2; the laptop: i5-8250U, NVIDIA MX150)

On the final build unless noted, full screen 1280x720, WandBridge running (without a Kinect, see the last
point).

- Autopilot with mistakes: the full sequence of `[Quest]` lines up to `AUTOPILOT DONE` in 80 s, no exception
  in `Player.log`, no system prompt left on the screen (`== DESKTOP: OK`). The screenshots are in
  [`Screenshots/quest/`](Screenshots/quest/): `NN-*.jpg` (that run), `compare-*.jpg` (the first version and
  now), `round2-*.jpg` (before and after this round) and the logs in `Screenshots/quest/logs/`.
- Autopilot with Kinect trouble (the player leaves while carrying the plank, a lost result, a 3 s sensor
  stall): played through to `AUTOPILOT DONE` (`logs/autopilot-trouble-Player.log`). This run was on the
  round's second build; the builds after it changed the chasm's meshes and lights and `QuestNoKinect` only.
  `trouble-player-gone.jpg` shows where the "Step in front of the Kinect" message now lies: in the lower
  third, clear of the plank's slot.
- Fake mode through the running bridge (`fake-*.jpg`, `logs/fake-mode-*`, `--fake ... -- -NoKinect`): 0
  problems. The game heard the bridge report no Kinect, handed the wand to the mouse and keys after 6 s, and
  again at once after F2 and after R. The wrong spell, two unrecognized gestures and the cast beside the
  lantern each fizzled with their hint; with the mouse on the lantern, key 1 ignited it.
- Frame rate, autopilot without screenshots: **avg 153.2 fps, 1 % low 109.4 fps, slowest frame 13.4 ms**
  (61 s). Per 5 s window (avg / 1 % low): hall 160 / 96, walk to the chasm 136 / 99, chasm 156 / 127 and
  152 / 109, bridge 153 / 119, barrier 134 / 114 and 122 / 108, corridor 129 / 106, sanctum 182 / 142,
  181 / 140 and 174 / 132, victory 157 / 117. Round 2 costs about 0.7 ms a frame in all (170.9 fps avg,
  122.4 fps 1 % low before it). It added the ambient occlusion pass, the painted shadows, a finer cave and
  a longer view down the corridor from the barrier's new station; what each costs was not measured
  separately. The level: 129 mesh renderers, 225 000 triangles, 28 point lights (hall 6, chasm 9,
  corridor 5, sanctum 8), the moon the only shadow caster.
- The Kinect was **not plugged in** for any of this (Windows lists the sensor as not present; the bridge
  reports `sensor: unavailable`, fps 0, once a second: `logs/bridge-status.txt` from round 1). So the 50 fps
  budget is confirmed only without the sensor: the Kinect's own GPU load and the bridge's 30 fps under
  full-screen load are still to be checked. With the sensor plugged in, run
  `Tools/capture-quest.sh fps -- -NoShots -PlayerArgs "-quest-autopilot -arena-volume 0"` and read
  `Kinect 30 fps` on the status chip while playing. The margin to the budget is 3 x, and normal play is capped
  at 60 fps. If the Kinect does slow down, the first thing to try is switching the ambient occlusion off
  (`Intensity = 0` in `QuestLevelRenderer.cs`, then rebuild): it is the one full-screen pass this round added.

What round 2 changed, by station (`round2-*.jpg`):

- **Everywhere**: ambient occlusion, so props, pillars and stones sit on the floor instead of floating on it.
- **Hall**: a moon-blue fill from the entrance comes up with the fire; the pillars throw painted shadows away
  from the lantern.
- **Chasm**: bedded rock on the cave's walls, broken needles instead of cones in the pit, a ruined kerb with
  fallen stones, the remains of a wall beside the portal, one rope of the old bridge with hanging boards
  across the right bay, a cold back light against the warm braziers, a dark patch under each brazier.
- **Barrier**: looked at from the cave's far ledge (7.8 m instead of 5.5 m), so the whole arch and its ring of
  runes are below the HUD card; the wall no longer washes out to white when aimed at.
- **Sanctum**: the floor candles stand at the foot of the dais (the frame's edge cut them before), the niche
  crystals are thicker shards on a faint cold glow, the countdown sits under the victory subtitle.

## Recording a video

A screen recording on the laptop shows Windows' "Activate Windows" mark over the game, so the game records
itself: `-quest-record <folder>` (`QuestRecorder`) saves every frame, HUD included, as `frame_000001.jpg`, ...,
`frames.txt` (when each frame was shown), `audio.wav` (what the AudioListener hears, in sync from the first
frame) and `events.txt` (the `[Quest]` lines on the video's clock). The game runs in real time at
`-quest-record-fps` (default 60): `Time.captureFramerate` cannot slow the quest down, since the quest times
everything with `Time.unscaledTime`. The frames are read back from the GPU asynchronously and encoded on
low-priority threads (about 85 ms of CPU a frame on the laptop, 35 MB of JPGs per second of video). At
1920x1080 the MX150 renders a little under 60 fps at the barrier (about 57; it holds 60 everywhere else, and the
1280x720 game easily), which `frames.txt` shows as gaps.

The playthrough video was recorded on the laptop, in the desktop session (`C:\kinect\tools\run-in-desktop.ps1`),
with no other `WandArena.exe` running:

```
WandArena.exe -screen-fullscreen 1 -screen-width 1920 -screen-height 1080 -quest-autopilot -quest-autopilot-delay 3.5
    -quest-autopilot-loop -quest-victory-seconds 10 -arena-quit-after 78 -quest-record C:\kinect\tmp\rec\frames
```

`-quest-autopilot-delay 3.5` leaves time to read each card; `-quest-autopilot-loop` and `-arena-quit-after` keep
the game going through the victory's countdown and the restart fade (the autopilot alone quits 6 s after the
victory), and the video ends with that fade (`[Quest] restart` in `events.txt` + 0.8 s). On the Mac, in the
copied folder:

```bash
awk '{ if (NR > 1) printf "duration %.6f\n", $2 - t; print "file " $1; t = $2 }' frames.txt > frames.ffconcat
ffmpeg -f concat -i frames.ffconcat -i audio.wav -t 70.7 -fps_mode cfr -r 60 \
  -vf "scale=in_range=full:out_range=tv:out_color_matrix=bt709,format=yuv420p" -c:v libx264 -preset slow -crf 18 \
  -colorspace bt709 -color_primaries bt709 -color_trc bt709 -c:a aac -b:a 192k -movflags +faststart playthrough.mp4
```

This repeats a frame where the game was late. In the playthrough video those 72 slots (1.7 %, nearly all at
the barrier) were instead filled with a time-weighted blend of the frames before and after, and the sound was
raised by 1.4 dB to a -1 dB peak (-22 LUFS).

## Troubleshooting

| Problem | Fix |
|---|---|
| Status chip `Bridge: not connected (fake input)` | WandBridge is not running: start the launcher again (it only starts what is missing) |
| `Sensor: unavailable · Kinect 0 fps`, "Kinect not found" | the Kinect is unplugged or its power supply is off; plug it in, the bridge picks it up. Until then the mouse and the keys 1-4 play (after 6 s) |
| `Player: no` | step into view, about 2 m from the sensor; nobody for 45 s restarts the quest |
| The ring never reaches the target | the aim box follows your hand, not the wand tip: move the whole arm. After a miss the assist grows |
| A gesture is never recognized | hold the wand still in front of your chest for a moment, then draw the gesture in one go, with the whole arm. Training more examples: `kinect/ml/README.md` |
| The Arduino LEDs do nothing | `Player.log` says `[ArduinoLink] no Arduino found`: plug it in (COM3), the game retries every 3 s. Fizzles never light it |
| A "Windows Security" box lies over the game, the picture is dimmed, the mouse does nothing in fake mode | Windows Firewall asks about a new `WandArena.exe`. Answer it at the laptop (Cancel is enough when the bridge runs on the same PC). `Tools/desktop-check.ps1` reports it |
| Keys 1-4 do nothing | WandBridge is running with a working Kinect, so fake mode is off: start `WandArena.exe -quest-ignore-bridge`, or close the bridge's window. (With the Kinect unplugged the keys work by themselves after 6 s) |
| `push-arena.sh` / build fails with "file in use" | the game is running and locks `WandArena.exe`: `Stop-Process -Name WandArena`, never the bridge |
| `quest-check` waits for the Unity lock | another Unity run holds it; only one Unity runs on the laptop at a time (8 GB RAM). A lock file left by a dead process is free |
| A setting in `QuestSpells.asset` came back | `push-arena.sh` copies the Mac's copy over the laptop's: after editing it in Unity on the laptop, run `pull-arena.sh` first |
| Something looks wrong | `Player.log` is in `%USERPROFILE%\AppData\LocalLow\KinectWand\Wand Arena\`; every quest event is a `[Quest]` line |

## Credits

The temple, the wand, the effects, the HUD and all sounds are generated by code. Four Poly Haven CC0 texture
sets (Rock Face 03, Wood Planks, Worn Rock Natural 01, Plastered Stone Wall) are listed with their URLs in
[`Assets/Quest/CREDITS.md`](Assets/Quest/CREDITS.md). Everything the quest reuses from the arena (among it the
gothic statue, the crate and the vase models) is credited in [`CREDITS.md`](CREDITS.md).
