# The Spell of the Crystals (Wizard Quest until 29 Nov 2026): build spec

> **Names (29 Nov 2026):** the game is now called **The Spell of the Crystals** (the title screen's letters, the window's
> title on Windows), and the player sees the spells as **Ignira** (here and in the code: Ignite), **Elevoza**
> (Levitation), **Dissolvo** (Disintegration) and **Fendoz** (Shield). This spec keeps the code's names: the `QuestSpell`
> values, the log lines (`[Quest] spell Ignite on ...`) and the box's commands did not change. The quoted texts the player
> reads (the card's spell name, the wrong-spell hint) are given with the new names.

Status: **spec, ready to build** (2026-11-19). The plan this implements: [`kinect/QUEST-PLAN.md`](../../QUEST-PLAN.md).
> **Addition (2026-11-20):** the dragon storyline (a code door and a young dragon in Act I, the stair up, the dragon in the castle's yard, the final crystal), in [`QUEST-SPEC-ACTS-2-3.md`](QUEST-SPEC-ACTS-2-3.md). Build 1 (the code door and the young dragon) is built; Build 2 (the rest of the medium length) is being built.
>
> **THE PLAYER DOES IT (team decision, 2026-11-21):** nothing completes an action for the player, in any length, Act I included: no step solves itself, there is no "any gesture" help, the plank never goes in by itself and is never pulled toward its slot, and the operator's skip key is **Enter** (N stays as its alias for the test tools). The help that stays only guides. Details: decision 47 in section 0 of [`QUEST-SPEC-ACTS-2-3.md`](QUEST-SPEC-ACTS-2-3.md). It wins over anything below.
>
> **ONE GESTURE, ONE SPELL (decision 48, 2026-11-23):** each gesture casts one story spell everywhere: thrust = **Ignite** (the lantern and both crystals), circle = **Shield** only, zigzag = **Disintegration**, swipe up = **Levitation** (the plank and the gate key). **Restoration is retired**: the sanctum's crystal is woken with Ignite ("Wake the crystal with light"; on the basic box `FIRE` x 6 instead of `LIGHT` x 6), and the plank is lifted with the swipe up, not the circle. The tables below (2, the stage rows, the Restoration effect) show the old mapping. Details: decision 48 in section 0 of [`QUEST-SPEC-ACTS-2-3.md`](QUEST-SPEC-ACTS-2-3.md); what the game does today: [`QUEST-README.md`](QUEST-README.md). It wins over anything below.

The quest is a second scene in the WandArena Unity project. The player walks (the camera glides) through a
temple and solves four obstacles with four spells. Three builders work in parallel:

| Builder | Makes | Its folders are named |
|---|---|---|
| **LEVEL** | the temple: geometry, props, materials, lights, atmosphere, camera stations and paths as data | `Level` |
| **GAMEPLAY** | the rules: state machine, aiming, plank steering, camera mover, HUD, Arduino, keys, autopilot | `Gameplay` |
| **FX** | effects and sound: ignite, levitation, barrier (shader), restoration and finale, fizzle, ambience | `Fx` |

Three things already exist, were compiled and run on the laptop, and are **not to be edited by the builders**:

1. **The contract, as code**: `Assets/Quest/Scripts/Contract/*.cs` and `Assets/Quest/Editor/Contract/*.cs`
   (sections 6 and 7). The parts only talk to each other through these types.
2. **The scene frame**: `QuestSceneBuilder.Run` builds `Assets/Quest/Scenes/Quest.unity` with the arena's camera
   rig, wand, effect toolbox, post-processing, audio and start-up, then calls each builder's part. Without a
   level part it builds a **grey-box level**, so GAMEPLAY and FX can build and run before the real level exists.
3. **The compile helper** `Tools/quest-check.sh <builder>` (section 9): each builder compiles in its own copy
   of the Unity project on the laptop, one Unity at a time.

Read sections 1, 6, 7, 8, 9 and your own section (2 LEVEL, 3 GAMEPLAY, 4 FX). Section 10 is for the integrator.

### Changed since this spec was written

This file is the plan the three builders worked from. The game was polished after it, and the text below was
not rewritten. **[`QUEST-README.md`](QUEST-README.md) describes the game as it is**; where the two differ,
the README and the code are right. The contract (sections 6 and 7), the build methods (5) and the compile
helper (9) still hold. What differs:

| Section | The spec says | The game now |
|---|---|---|
| 2.3 stations | `Station2_Barrier` at z 26.5, 1 degree down, the barrier 5.5 m ahead | the barrier is looked at from the cave's far ledge, z 24.2, 5 degrees up and 7.8 m away, so the whole arch is below the HUD card. Path 2 takes 6.2 s (`QuestLevelLayout`) |
| 2.4 light | only the moon casts shadows, nothing else darkens | still only the moon casts shadows, but the lantern's pillar shadows are painted cards (`Quest/Light/Shadow`) and the quest's camera uses its own URP renderer with ambient occlusion (`QuestLevelRenderer`); the arena's renderer is unchanged. A moon-blue fill comes up with the fire in the hall |
| 2.6 props | (the cave's rock, kerb and bridge remains are not described) | bedded rock, broken needles in the pit, a ruined kerb and wall, one rope of the old bridge across the gap (`QuestLevelMeshes.Chasm.cs`) |
| 3.1 help and keys | 20 s hint, 45 s whole-screen aim, nothing solved for the player | as the spec, again: the polished game had added "any gesture" at 75 s and "solves itself" at 105 s (and the plank going in by itself), and THE PLAYER DOES IT (21 Nov 2026) removed them. At 45 s a near miss counts too. The operator's skip is Enter, counted as skipped on the end screen; sections 3.1, 3.4 and 3.7 are updated for it |
| 3.7 HUD | objective card bottom centre, hint above it, status chip top left, presence message in the middle | card top centre with the hint strip hung under it, status chip bottom left (frame rate only with F1), presence message in the lower third, the victory countdown under the subtitle at the top |
| 3.8 fake mode | only when no WandBridge is heard | also when the bridge runs without a Kinect: after 6 s of `sensor: unavailable` the mouse and keys take over, and hand back when the sensor returns (`QuestNoKinect`) |
| 3.9 autopilot | listens on every interface | test runs listen on 127.0.0.1 only (`-quest-loopback`, `QuestTestNetwork`) |
| 4 effects | the aim highlight is the arena's energy overlay | a rim per target (`QuestTargetGlow`), `_Highlight` in the barrier's shader, `_Wake` in the crystal's |

---

## 1. The game

The crystal in the temple has lost its magic. The wizard goes in, gets past three obstacles and restores it.

| # | Stage (`QuestStage`) | Target (`QuestTarget.id`) | Story spell | Gesture | On success | Arduino |
|---|---|---|---|---|---|---|
| 1 | `Lantern`: the entrance hall is almost dark | `Lantern` | **Ignite** | `thrust` | the lantern flares up, the torches catch one after another, warm light fills the hall | `FIRE` |
| 2 | `Chasm`: a 4 m gap, a plank lies beside it | `Plank` | **Levitation** | `circle` | the plank rises and follows the wand; near the gap it snaps into place as a bridge | `SHIELD` |
| 3 | `Barrier`: a wall of magic closes the corridor | `Barrier` | **Disintegration** | `zigzag` | cracks run out from where the wand points, the barrier burns away | `LIGHT` |
| 4 | `Crystal`: the dull crystal in the sanctum | `Crystal` | **Restoration** | `swipe_up` | light climbs the crystal over 7 s, then spreads through the sanctum: victory | `LIGHT` x 6, pulsing |

After each success the camera glides to the next station by itself (5-6 s). After the victory the quest
restarts by itself. The gesture names are WandInput's (`SpellCast(spell, gesture, confidence)`); the quest
ignores the bridge's spell names (bolt, shield, ...), which belong to the arena.

**The table above lives in one asset**, `Assets/Quest/Settings/QuestSpells.asset` (`QuestSpellTable`): gesture,
names, objective and hint texts, Arduino command, colour and how long the success plays. Nothing else may
hard-code a gesture name.

---

## 2. LEVEL: the temple

Units are metres. The way runs along **+z**, the floor of every room is **y = 0** (the arena's floor effects
assume it), the player's eye is 1.62 m up. Everything LEVEL builds goes under `World/Level` (given as
`q.levelRoot`), one child object per room, and each room's lights are children of the room (rooms far
ahead are switched off, section 2.6).

### 2.1 Rooms

| Room object | z from..to | Width | Height | What it is |
|---|---|---|---|---|
| `Room0_Hall` | -3 .. 12 | 10 (x = -5..5) | 7 | pillared entrance hall; end wall at z = 12 with a pointed doorway 3 wide, 4.2 high |
| `Room1_Chasm` | 12 .. 26 | 14 (x = -7..7) | 10 | rough cave. Near ledge z 12..17.5, **gap 17.5..21.5**, far ledge 21.5..26. The pit's walls go down to y = -14 and are lost in fog |
| `Room2_Corridor` | 26 .. 38 | 4.4 (x = -2.2..2.2) | 4.6 | barrel-vaulted corridor; the barrier stands at z = 32 in a stone arch with rune stones |
| `Room3_Sanctum` | 38 .. 54 | octagon, radius 8 around (0, 46) | 11 | domed chamber; three-step dais in the middle, the crystal on it |

### 2.2 Targets and anchors (exact names, sections 6.3 and 6.4)

| Object | Where (world) | Details |
|---|---|---|
| `Lantern` | (-0.9, 0.9, 4.5), on a 0.9 m stone pedestal | a temple lantern about 0.8 wide, 1.3 tall: iron cage, bowl, pointed roof. Children: `AimPoint` at local (0, 0.65, 0), `LanternFlame` at local (0, 0.45, 0). `aimRadius` 0.75. Left of the middle so the wand (lower right) does not cover it |
| `Plank` | centre (-2.0, 0.07, 16.6), yaw 62 degrees | 1.0 wide, 0.14 thick, 5.0 long (`plankSize` = (1, 0.14, 5)); the object's origin is the plank's centre, its local z the long axis. Child `AimPoint` at the centre. `aimRadius` 1.2. A lighter wood than the arena's so it reads in the dim cave |
| `PlankSlot` | (0, 0.07, 19.5), rotation identity | the Plank object's pose as the bridge: 0.5 m of overlap on each ledge. Mark the place: stone abutments, broken plank stumps, two short posts on each side |
| `PlankPlane` | position (0, 0, 19.5), rotation `LookRotation(Cross(along, up), up)` with `along` = horizontal direction from the plank's start to the slot | the vertical plane through the plank's start and the slot. `plankHover` 1.0, `plankPlaneMin` (-4.3, 0.35), `plankPlaneMax` (1.0, 2.4). See 3.4 |
| `Barrier` | (0, 2.3, 32), rotation identity | child `Wall`: the arena's `Quad` mesh scaled to `barrierSize` (4.4, 4.6), layer FX, any additive material (FX replaces it). Child `AimPoint` at local 0. `aimRadius` 2.2. No overlay, **no light** (FX owns the barrier's light) |
| `Crystal` | (0, 0.9, 46), on the dais | a cluster: one shard 2.5 m tall, 4-6 small ones around its foot (procedural hexagonal prisms with pointed ends). Children `AimPoint` and `CrystalCore` at local (0, 1.25, 0). `aimRadius` 1.3. FX replaces the material of `visuals` |

`Lantern`, `Plank` and `Crystal` need **overlays**: copies of their visual meshes with `M_EnergyOverlay`,
layer FX, no shadows, `enabled = false` (as the arena's dummies have; `QuestGreybox.Target` shows how).

### 2.3 Camera stations and paths

Stations are empty objects under `World/Level/Stations`; each is a pose for the `CameraRig` (position at eye
height, rotation = where to look). `QuestGreybox.Station(name, parent, position, pitchDown)` makes one.

| Station | Position | Pitch | What the player sees |
|---|---|---|---|
| `Station0_Entrance` | (0, 1.62, 0) | 3 down | the dark hall; the lantern 4.6 m ahead at about (0.40, 0.53) of the screen, in a pool of moonlight |
| `Station1_Chasm` | (0, 1.62, 12.8) | 11 down (8 until polish round 1: the pit, not the roof, is the picture; screen positions in this row are from the 8 degree view) | just through the doorway: the plank lower left at about (0.23, 0.31), the gap ahead, the slot at (0.5, 0.41), the corridor mouth glowing violet beyond |
| `Station2_Barrier` | (0, 1.62, 26.5) | 1 down | the barrier 5.5 m ahead, filling the middle 40 % of the width and three quarters of the height |
| `Station3_Sanctum` | (0, 1.62, 39.5) | 4 up | the crystal 6.5 m ahead in the middle of the screen, about 0.38 of its height |
| `Station4_Victory` | (0, 1.62, 41.5) | 6 up | a slow push-in on the shining crystal |

| Path | Seconds | Waypoints |
|---|---|---|
| `paths[0]` Entrance -> Chasm | 5.5 | none (straight down the hall, 0.55 m clear of the pedestal) |
| `paths[1]` Chasm -> Barrier | 6.5 | (0, 1.76, 17.5) and (0, 1.76, 21.5): over the plank the eye is a plank's thickness higher |
| `paths[2]` Barrier -> Sanctum | 5.5 | none |
| `paths[3]` Sanctum -> Victory | 6.0 | none |

Keep the moves comfortable: no turns over 10 degrees, no roll, nothing closer than 0.4 m to the path. Check
every station view against the "what the player sees" column; the screen positions matter for aiming.

### 2.4 Light

**Only the moon casts shadows** (the URP asset has no shadows for point lights). Everything warm is a point
light with the arena's `FlickerLight`: `RoomReactions` keeps all of those at zero until the lantern is lit
(`FlickerLight.Master`), which is exactly "dark until ignited".

- **Moon**: one directional light `Lights/Moon` with the arena's `MoonBeams` component (it sets the shader
  globals the arena's effect shaders read; set `windowRect = (1000, 1000, 1, 1)` so nothing counts as "inside
  a stained-glass beam", `particleAmbient` about (0.25, 0.23, 0.21), `moonIntensity` about 0.5, cold colour
  0x9DB8FF). Soft shadows. It shines from behind and above the player: rotation about `Euler(60, 0, 0)`, so
  the faces turned toward the player are the lit ones. Set `RenderSettings.sun` to it.
- The roofs are closed and **cast shadows** (`ShadowCastingMode.TwoSided`: the meshes are single-sided), with
  three openings that each drop a pool of moonlight on a target: a roof slot above the hall (the pool falls on
  the lantern, so it can be found in the dark; with the light coming down at 60 degrees the slot is about
  3.2 m nearer the player than the lantern), a crack in the cave roof (the plank and the near edge of the gap),
  a skylight in the dome (the crystal). A faint additive shaft card in each beam is welcome, not required.
- **Hall** (dark until Ignite): `LanternLight` at the lantern (0xFF9A45, intensity 14, range 11) and four wall
  torches on the pillars (intensity 5, range 7), all `FlickerLight`.
- **Chasm**: two braziers on the near ledge (9, range 10) and one torch on the far ledge, `FlickerLight`; one
  steady teal light deep in the pit at (0, -6, 19.5) (6, range 14) so the depth reads.
- **Corridor**: two torches beyond the barrier (5, range 7), `FlickerLight`.
- **Sanctum** (dim until restored): two small candle groups by the entrance (2, range 4), `FlickerLight`.
  `restoredLights`: `CrystalLight` at (0, 2.6, 45.2) (0x9FFFE8, 30, range 16) and four wall-crystal lights on
  the octagon's walls (8, range 9), saved at full intensity; FX turns them off at start and raises them.
  `restoredGlows`: a rune ring on the floor around the dais, light channels running out from it, the wall
  crystals' glow cards: additive materials with their full colour in `_Color`; FX scales it from 0.
- **Flames**: one mesh for all flames, in the arena's flame format (`Arena/Flame`, material `M_Flame`; see
  `ArenaMeshGen.Flames`: uv0 = corner, uv1 = (width, height), colour = (phase, ignite delay, turbulence,
  brightness)). The ignite delay makes the wave: lantern 0, hall torches 0.15..0.45 by distance from the
  lantern, chasm 0.6, corridor 0.8, sanctum 0.9. The lantern's flame (about 0.45 x 0.7, turbulence 1) sits at
  `LanternFlame`. Warm halo and wash cards (`M_FxHalo`, `M_FxWash`) go into `RoomReactions.warmGlows`; they
  must face the player from the station they are seen from.
- **`RoomReactions`**: one on `Systems/RoomReactions` with `moonBeams` set, `warmGlows` filled and
  `idleSway` empty. Do not hand it to the arena's bootstrap (`q.arena.room` stays null), or the flames would
  light at the start.

### 2.5 Ambient light, fog, background

Three states in `QuestLevel` (`QuestGreybox.Ambient(sky, equator, ground, fog, density)` builds one). FX
blends between them with `QuestLevel.ApplyLighting(lit, restored)`; nothing else writes `RenderSettings`.

| State | Sky | Equator | Ground | Fog colour | Fog density (exp2) |
|---|---|---|---|---|---|
| `ambientDark` (before Ignite) | 0x070A12 | 0x05070C | 0x040404 | 0x04060A | 0.050 |
| `ambientLit` (lantern burning) | 0x1A1D2A | 0x16130F | 0x0E0B09 | 0x0C0D12 | 0.028 |
| `ambientRestored` (crystal shining) | 0x2A4048 | 0x1C2A2C | 0x10100E | 0x12202A | 0.020 |

These are starting values: tune them on the laptop's screen. **The dark hall must be really dark but
readable**: the player must make out the lantern (moon pool, its ember from FX), the nearest pillars as
silhouettes and the wand; everything else may be black. Fog must be exponential squared (the build strips the
other fog variants). There is no sky: the camera clears to a near-black (`q.arena.mainCamera.backgroundColor`,
about 0x030407), far plane 45 m.

### 2.6 Materials, props, performance

- **Reuse the arena's materials first** (`ArenaSceneBuilder.Mat("M_...")`): `M_Stone`, `M_Slate`, `M_Marble`,
  `M_Wood`, `M_Iron`, `M_Brass`, `M_Coals`, `M_Wax`, `M_Flame`, `M_FxHalo`, `M_FxWash`, `M_BlobShadow`,
  `M_FxMist`, `M_Quartz`, `M_EnergyOverlay`, `M_FxMoonwellRunes`, `M_FxInk`; models `gothic_statue`,
  `wooden_crate_01`, `antique_ceramic_vase_01`, `wooden_candlestick` (`ArenaSceneBuilder.Model`). `M_Floor`
  has its reflections switched off for the arena's mirror: make your own floor material from the same textures.
- Your own materials go to `Assets/Quest/Materials/Level/M_Q*.mat`, meshes to `Assets/Quest/Meshes/Level/`
  (procedural, with `ArenaMeshBuilder`; save with `ArenaEditorUtil.SaveAsset`). New downloads only if the
  arena's six texture sets really cannot do the job: at most three Poly Haven CC0 sets at 1k, into
  `Assets/Quest/Textures/Level/PolyHaven/`, imported like `ArenaAssetImport` does, and credited with file and
  URL in `Assets/Quest/CREDITS.md`.
- Atmosphere: slow dust in each room (your own additive material without the arena's moon mask), mist drifting
  in the pit (`M_FxMist`), blob shadows under heavy things (`M_BlobShadow`, layer FloorDecal).
- Layers: `ArenaLayers` (Floor, Architecture, Props, FX, FXNoReflect, FloorDecal). No colliders: nothing uses physics.
- **Budget** (at any station): at most 9 point lights in a room and 28 in the level (8 and 24 until polish round 1; `QuestLevelBuilder.LogBudget` checks it), originally about 20 in the scene; at most 12 mesh
  renderers of architecture per room (merge by material in the mesh builder), 120 renderers and 150 000
  triangles in view; no transparent surface larger than the barrier; dust at most 200 particles per room, mist
  at most 12 large ones. No baked lighting, no reflection probes, no second camera.
- The gameplay shows the player's room and the two after it (`QuestLevel.ShowRoomsUpTo`; at the start the
  sanctum is off), so a room's object must hold everything that belongs to it, lights included, and nothing
  a nearer room needs.

LEVEL fills **every** field of `QuestLevel` (section 6.3); `QuestSceneBuilder` stops with a list of what is
missing otherwise. `Assets/Quest/Editor/Contract/QuestGreybox.cs` is the complete small example.

---

## 3. GAMEPLAY: the rules

### 3.1 State machine (`QuestDirector`, the only script that listens to WandInput's cast events)

```
Starting -> Aiming(Lantern) -> Succeeding -> Travelling -> Aiming(Chasm) -> Succeeding -> Steering
         -> Travelling -> Aiming(Barrier) -> Succeeding -> Travelling -> Aiming(Crystal) -> Succeeding
         -> Victory -> Restarting -> (the scene reloads)
```

| Phase | What happens | Leaves when |
|---|---|---|
| `Starting` | the arena's start fade runs; `ShowRoomsUpTo(2)` | about 1.5 s after `Start`: `RaiseStageChanged(Lantern)` |
| `Aiming` | the stage's target can be aimed at and cast on (3.2, 3.3) | the right spell hits: `RaiseSpellSucceeded` |
| `Succeeding` | the effect plays; casts are answered with `Busy` | `successSeconds` of the spell later. Chasm: `RaisePlankGrabbed` -> `Steering`. Crystal: `RaiseVictory` -> `Victory`. Else -> `Travelling` |
| `Steering` (Chasm) | the plank follows the wand (3.4) | the plank is in the slot: `RaisePlankPlaced`, 1.2 s to settle -> `Travelling` |
| `Travelling` | `RaiseCameraMoveStarted(i, i+1, seconds)`, `ShowRoomsUpTo(i+3)`, the camera mover runs; casts get `Busy` | arrival: `RaiseCameraArrived(i+1)`, `RaiseStageChanged(next)` -> `Aiming` |
| `Victory` | the camera pushes in (`paths[3]`), the victory overlay shows; a cast does nothing | 14 s (`-quest-victory-seconds`) -> `Restarting` |
| `Restarting` | `RaiseRestarting`, Arduino `OFF`, the screen fades to black in 0.8 s | `SceneManager.LoadScene` of the same scene |

Timeouts and keys:

- **Nobody there**: `WandInput.PlayerPresent` false for 45 s after any progress (stage beyond Lantern, or the
  plank held) -> `Restarting`, so the next player starts at the beginning. At the Lantern nothing happens.
- **Stuck at an obstacle**: 20 s in `Aiming` without a success: the hint line pulses and the target's
  highlight "beacons" (0.25, pulsing) even when not aimed at. 45 s: the aim assist covers the whole screen.
  The player must still cast the right gesture: nothing is solved for them (THE PLAYER DOES IT, 21 Nov 2026,
  keeps this in every length).
- **R** restarts now. **Enter** (Return or the numpad's Enter) skips the current obstacle as if the right spell
  had hit (for the person running the demo; logs `[Quest] skip <stage> <phase> (operator)`); **N** stays as its
  alias for the test tools. **F2** switches between the quest and the arena (3.8). F1, H, `[`, `]` and
  hold-Esc-to-quit come from the arena's `ArenaHotkeys`, which the scene already has.
- A restart is always a scene reload: no script needs reset code.

### 3.2 Aiming (`QuestAim`)

- The pointer is `WandInput.ScreenPoint` (viewport 0..1: where the hand is, mapped to the screen; turning the
  wrist barely moves it). `WandInput.GetScreenRay(camera)` is the ray through it.
- Each stage has exactly one target: `QuestLevel.TargetFor(stage)`. It counts as **aimed at** when the pointer
  is within `r + assist` of the target's `AimPoint` on screen, measured in screen heights (x scaled by the
  aspect ratio). `r` is `aimRadius` as it appears at that distance; `assist` starts at **0.12** and is
  generous on purpose (Kinect aiming is coarse). Leaving needs 1.25 x that distance, so it does not flicker.
- Every `OffTarget` fizzle multiplies `assist` by 1.6 (up to 0.6); a new stage resets it.
- The hand moves during a gesture (a swipe ends high, a zigzag low), so the pointer is **latched** at
  `WandInput.CastStarted` for up to 2.5 s and that point decides. Without a recent cast start the current
  pointer decides, and having been on target within the last 0.8 s also counts.
- `QuestTarget.Highlight` is written every frame: 1 while aimed at (eased over about 0.15 s), 0 otherwise,
  the beacon value when stuck. FX draws it. While the wand is not tracked the pointer keeps its last place.
- A soft **pointer ring** on the HUD shows where the game thinks the wand points (it brightens on target and
  hides while not tracked). The player needs it: the wand model is not at the pointer.

### 3.3 What a cast does

On `WandInput.SpellCast(spell, gesture, confidence)` in `Aiming`, with `entry = spells.ForGesture(gesture)`:

| Case | Result | Hint on the HUD (4 s) |
|---|---|---|
| `entry.stage` is this stage and the target is aimed at | **success**: `RaiseSpellSucceeded(cast)` with `cast.aimPoint` on the target (for the barrier: where the ray meets the wall, kept inside `barrierSize`) | none |
| `entry.stage` is this stage, target not aimed at | `RaiseSpellFizzled(OffTarget, cast)` | the stage's `hint`, e.g. "Point the wand at the plank, then draw a circle" |
| another spell (or a gesture not in the table) | `RaiseSpellFizzled(WrongSpell, cast)` | "That was Ignira. " + the stage's `hint` (the spell's `displayName`) |
| `WandInput.CastFailed(reason, best)` | `RaiseSpellFizzled(NotRecognized, cast)` with `cast.reason` | after two in a row: "Hold the wand still in front of your chest, then " + `gestureLabel` |
| a cast in any other phase | `RaiseSpellFizzled(Busy, cast)` | none |

`WandInput.CastStarted` is passed on as `RaiseCastBegan()` in every phase. A fizzle costs nothing and never
sends anything to the Arduino.

### 3.4 The plank (`PlankController`)

From `SpellSucceeded(Levitation)` on, the Plank object's transform belongs to the gameplay.

1. **Rise** (inside Levitation's `successSeconds`, 1.6 s): the plank trembles for 0.35 s, then rises
   `plankHover` above where it lay. Then `RaisePlankGrabbed()`.
2. **Follow**: the goal is where the pointer's ray meets the `plankPlane` (a plane through the plank's start
   and the slot), limited to `plankPlaneMin..Max` in the plane's own x and y. Because it is a ray-plane hit,
   the plank is always **under the pointer on screen**: move the wand right and it travels toward the gap,
   up and it rises. The plank follows the goal on a critically damped spring (0.25 s, at most 4 m/s), bobs a
   few centimetres and banks a little with its speed; its yaw turns from the start yaw to the slot's as it
   gets closer. While the wand is not tracked the goal stays where it is.
3. **Snap**: when the plank is within 0.8 m of the point 0.5 m above `plankSlot` for 0.25 s, it glides into
   the slot's pose in 0.7 s and `RaisePlankPlaced()` follows.
4. **Help for a struggling player**, by seconds since the grab: the snap zone grows (today from 4 s to 16 s; the
   HUD draws it as a ring). The plank is never pulled toward the slot and never goes in by itself (THE PLAYER
   DOES IT, 21 Nov 2026): the player brings it in, or the operator's Enter snaps it.

While steering the HUD says "Carry the plank over the gap" / "Move the wand: the plank follows. Bring it to
the glowing outline".

### 3.5 Camera (`QuestCameraMover`)

Moves `q.arena.cameraRig` through the poses `stations[i]`, `paths[i].waypoints...`, `stations[i+1]` in
`paths[i].seconds`: position on a Catmull-Rom curve through them, rotation blended through the same poses,
both on a smootherstep of time (starts and stops gently). Optional walking bob of at most 1 cm, off by a
field. It only moves the rig: shake and field-of-view kicks stay with the arena's `CameraFeedback`.

### 3.6 Arduino (`QuestArduino`)

The scene's `ArduinoLink` has `followWandInput = false` (the frame sets it). On `SpellSucceeded` send
`cast.spell.arduinoCommand` with `ArduinoLink.Instance.Send(...)`, and `OFF` 3 s later (`Send` has no
automatic off). `arduinoPulses` above 1 (Restoration: 6): send the command once a second over the success
time, `OFF` 0.45 s after each; at `Victory` once more, `OFF` after 3 s. `OFF` on restart and on quit. Never
on a fizzle. `ArduinoLink.Instance` may be null or not connected: `Send` then does nothing.

### 3.7 HUD (`QuestHud`, canvas `QuestHud`, 1280 x 720 reference like the arena's)

Build it with the arena's UI helpers (`ArenaSceneBuilder.OverlayCanvas`, `UiRect`, `UiText`, `UiBorder`) in
the arena's style, and set `q.arena.hudCanvas` to its canvas (H then hides it, `-arena-no-hud` too).

- **Kinect status: reuse `ArenaHud` as it is** on the same canvas for the status chip (top left), the slow-
  Kinect warning (top centre), the tracking toast and the fake-mode help line. Give it `director = null`,
  empty `icons`, `gestureLabels` and `keyBadges` arrays, a hidden dummy `caption`, a real `toast` text and the
  fake-mode `help` text.
- **Objective card**, bottom centre: the gesture icon (64 px, tinted with the spell's `tint`), line 1 the
  spell and how to cast it ("IGNIRA · thrust the wand forward"), line 2 the `objective`, and four progress
  pips (done, current pulsing, to do). It dims during camera moves.
- **Hint toast** above the card (amber, 4 s) for the hints of 3.3; the tracking toast above that.
- **Gesture icons** show the movement, not a rune: thrust = a dot inside a ring with a short arrow toward the
  viewer, circle = a round arrow, zigzag = a Z-shaped stroke going down with an arrow head, swipe up = an arrow
  up. Generate them as one small atlas (`Assets/Quest/Textures/Gameplay/`).
- **Pointer ring** (3.2). **Fake-mode help**: "No Kinect: mouse = wand · 1 thrust · 2 circle · 3 zigzag ·
  4 swipe up · 0 = miss · Enter = skip · R = restart · F2 = practice arena" (today also "F3 = length").
- **Victory overlay**: "The crystal's magic is restored", a second line, and "A new quest begins in N s".
- Texts change only when their content changes (no per-frame string building), unscaled time throughout.

### 3.8 Fake mode, the arena as practice room, command line

- **Fake mode** is WandInput's own: with no bridge the mouse is the wand and keys 1-4 cast thrust, circle,
  zigzag, swipe_up, 0 a failed cast. The quest needs no extra code for it.
- **F2**: `QuestSceneSwitch`, created once by `[RuntimeInitializeOnLoadMethod]` and kept across scenes, loads
  the other scene (build index 0 = quest, 1 = arena). The arena scene is unchanged and needs no script for it.
- Keys are read like `ArenaHotkeys` does (`#if ENABLE_LEGACY_INPUT_MANAGER`, `Input.GetKeyDown`).
- Player switches (`QuestCommandLine`, parsed like `ArenaCommandLine`, invariant culture):

| Switch | Effect |
|---|---|
| `-quest-autopilot` | the game plays itself (3.9) and quits 6 s after the victory |
| `-quest-autopilot-delay <s>` | pause at each station before the autopilot aims (default 3; time for a screenshot) |
| `-quest-autopilot-mistakes` | first one wrong spell at the lantern and one cast beside the barrier, to show fizzle and hint |
| `-quest-autopilot-loop` | do not quit after the victory: restart and play again |
| `-quest-victory-seconds <s>` | how long the victory holds before the restart (default 14) |

  All `-arena-*` switches keep working (`-arena-quit-after`, `-arena-fps-log`, `-arena-mute`, `-arena-no-hud`, ...).

### 3.9 Autopilot (`QuestAutopilot`)

The autopilot is a **stand-in WandBridge inside the game**: it sends real protocol datagrams
(`kinect/PROTOCOL.md`) over UDP to the game's own receiver, so everything behaves exactly as with the
Kinect: WandInput's events, the wand on screen, the ribbon, the HUD. KinectWand is not changed.

- At start it moves the receiver to a private port (`WandInput.Instance.Receiver.Port = 5066`), so a real
  WandBridge that happens to run (port 5065) is not heard, and sends to 127.0.0.1:5066.
- It sends `status` once a second (`sensor` "replay", `fps` 30, `player` true, `version` "1"), `player`
  present once, and `wand` 30 times a second with `tracked` true. The pose comes from the pointer the same
  way WandInput's fake mode does it: `pos = (lerp(-0.55, 0.55, x), lerp(-0.35, 0.45, y), 0.35)`,
  `dir = normalize(pos - (0, -0.2, -0.3))`, `screen = [x, y]`. `seq` counts up, `t` is seconds since start,
  numbers are written with the invariant culture.
- Per obstacle: wait for `StageChanged`, wait the delay, glide the pointer to the target's `AimPoint` on
  screen (1 s), hold 0.5 s, `cast_start`, trace the gesture for 0.8 s (thrust: 25 cm forward in z; circle:
  12 cm radius; zigzag: three strokes going down 30 cm; swipe up: 30 cm up), then `spell` with the stage's
  gesture and confidence 0.92. At the chasm, after `PlankGrabbed`, glide the pointer to the slot (3 s) and
  hold until `PlankPlaced`.
- 6 s after `Victory`: log `[Quest] AUTOPILOT DONE` and quit (unless `-quest-autopilot-loop`).
- A whole run takes about 70 s with the default delay. Automation should follow the `[Quest]` lines in
  `Player.log` (6.2), not the clock.

---

## 4. FX: effects and sound

FX listens to `QuestEvents` and reads `QuestLevel`; it never moves the camera rig or the plank and never
decides anything. Everything is built in the scene by `FxScene` (no `Instantiate`, no allocation while
playing), uses the arena's toolbox (`FxLibrary`, `CardPool`, `LightPool`, `CameraFeedback`, `PostPulse`,
`HitStop`, `ArenaAudio`) and draws once behind the start fade (`IPrewarm`, add to `q.arena.prewarm`).
Colours come from the spell's `tint` in the table. Each success effect must fit its `successSeconds`.

| When | What |
|---|---|
| **Start** | `RoomReactions.Instance.SetPresent(true)`. `restoredLights` to 0 and `restoredGlows` to black (remember their saved values). An ember in the lantern at `lanternFlame`: a faint glow card pulsing slowly, now and then one spark |
| **Any stage** | `QuestTargetGlow`: `QuestTarget.Highlight` -> rim on the target's `overlays` (`Arena/EnergyOverlay`: `_Color`, `_Rim`), as the arena's `AimCue` does; the barrier takes it as extra brightness in its own shader |
| `CastBegan` | the arena's `ChargeEffect.Begin()` |
| `SpellSucceeded` | `ChargeEffect.End()`, `GestureRibbon.EndSuccess(tint)`, `SpellGlyphPop.Pop(cast.spell.GlyphCell, tint.Hdr)`, the tip takes the spell's colour (`WandTip.Tint`) |
| `SpellFizzled` | `NotRecognized`: `FizzleEffect.Play(cast.reason, "")`. `WrongSpell`: `FizzleEffect.Play("unrecognized", cast.gesture)` (that spell's glyph flickers) and a soft "wrong" tone. `OffTarget`: `FizzleEffect.Play("too_short", "")` and the target's highlight flashes once. `Busy`: `ChargeEffect.End()` only |
| **Ignite** (3.0 s) | 0 s: the tip flares, a streak of fire flies from the wand to `lanternFlame` in 0.25 s. 0.25 s: the lantern catches: flash light, star, sparks and embers, `RoomReactions.Instance.IgniteAll()` (the flames and warm lights then come up as a wave from the lantern outward), a small shake and FOV kick. 0.25..2.3 s: `ApplyLighting(lit 0 -> 1, 0)` with an ease-out. Sound: whoosh, the catch, a swell of crackle |
| **Levitation** (1.6 s, then until placed) | on success: a rune circle draws itself on the floor under the plank, threads of light rise, the plank's overlay takes an aura (`_Aura`). From `PlankGrabbed`: the arena's `SfxLoop.LevitatePad`, motes rising from the plank, a tether ribbon from the wand tip to the plank (`M_FxRibbon`), and a **ghost outline** of the plank lying at `plankSlot` (size from `plankSize`), pulsing, brighter as the plank comes near. `PlankPlaced`: thud, dust at both ends, a floor ring, a small shake; ghost, tether and aura fade |
| **Barrier**, standing | shader `Quest/Barrier` on `barrier.visuals[0]`: a wall of slowly flowing runes and cells, brighter at the stone frame, soft where it meets floor and walls; a violet flickering light in front of it; a hum that gets louder as the camera comes closer (audible from the far ledge) |
| **Disintegration** (2.8 s) | 0..0.5 s: cracks of light run out from `cast.aimPoint`. 0.5..2.2 s: the wall burns away outward from that point with a bright edge, shards and sparks fly, the light flickers and dies, a flash (`PostPulse`; honour `ArenaCommandLine.ReduceFlash`). 2.2 s: renderer off, hum off. Sound: zap, shatter, low boom |
| **Crystal**, powerless | shader `Quest/Crystal` on `crystal.visuals`: dull dark quartz with a very faint slow pulse deep inside |
| **Restoration** (7.0 s) | 0..5 s: light climbs the crystal from its foot to its tip (`_Power` 0 -> 1, a bright front, veins behind it), motes spiral up around it faster and faster, `restoredLights[0]` rises to 60 %, `ApplyLighting(1, 0 -> 0.6)`, a rising shimmer. 5..6.5 s: the light spreads: `restoredGlows` and the other `restoredLights` come up as a wave outward from `crystalCore`. 6.5..7 s: crescendo |
| `Victory` | the burst: flash, rings in the air and on the floor, a fountain of sparks, everything restored at 100 %, `ApplyLighting(1, 1)`, a chord. Afterwards a calm state: the crystal breathes, motes rise |
| `CameraMoveStarted` / `CameraArrived` | soft footsteps or a whoosh for the length of the move; none of it loud |
| `Restarting` | fade the sounds out |

Shaders are hand-written URP HLSL like the arena's, in `Assets/Quest/Shaders/Fx/`. They can include the
arena's helpers by project path (`#include "Assets/Arena/Shaders/ArenaCommon.hlsl"`: fog fade, depth fade,
noise; tested). Use `#pragma multi_compile_fog`. Check them with `--method QuestShaderCheck.Run` (section 9):
a shader mistake otherwise only shows in the player build. FX's materials (`Assets/Quest/Materials/Fx/`) are
assigned in `FxScene`: it replaces the material of `barrier.visuals[0]` and of every `crystal.visuals` entry.

Sound: `QuestAudio` with its own small pool of voices and loops, built in `FxScene` with
`ArenaSceneBuilder.Source`, and its clips synthesised at start like the arena's, using `SynthClips`' public
building blocks (`Samples`, `Noise`, `Sine`, `Ticks`, `BandPass`, `Clip`). Nothing is synthesised when
`ArenaCommandLine.Mute` is set. The arena's own sounds stay available (`ArenaAudio.Play(Sfx.Thud, ...)`).
No audio files.

FX also builds the three arena objects the wand feedback needs, as `ArenaSceneBuilder.Spells` does for the
arena: `ChargeEffect`, the `SpellGlyphPop` card and `FizzleEffect` (wired to `q.arena.wandRig`, `wandTip`,
`ribbon`).

---

## 5. How the scene and the player are built

Like the arena: nothing is made by hand in the editor, the scene is regenerated on every run.

| Method (`-executeMethod`, or menu **Wizard Quest**) | Does |
|---|---|
| `QuestSceneBuilder.Run` | the three parts' assets, then `Assets/Quest/Scenes/Quest.unity` |
| `QuestBuild.SceneOnly` | the same, wrapped so a failure exits batch mode with code 1 (use this one in checks) |
| `QuestBuild.Scene` | scene + Windows player: the usual one after changing quest code |
| `QuestBuild.All` | everything from project setup: arena assets and scene, quest scene, player |
| `QuestBuild.BuildWindows` | only the player |
| `QuestShaderCheck.Run` | compiles every shader under `Assets/Quest` and reports errors |

`QuestSceneBuilder.Run` in order:

1. `LevelAssets()`, `GameplayAssets()`, `FxAssets()`: each part makes its meshes, materials and textures and
   saves them as assets (before the scene exists).
2. A new scene; the arena's shared steps: `Cameras` (the mirror camera is removed), `Post`,
   `InputAndDiagnostics` (`ArduinoLink.followWandInput = false`), `Feedback`, `Effects`, `Wand` (the arena's
   aim objects are removed).
3. The `Quest` object with `QuestEvents` and `QuestLevel`; the roots `World/Level`, `Systems/Gameplay`, `FX/QuestFx`.
4. `LevelScene(q)`, or the grey-box level if no level part exists. The level is checked against the contract
   (`QuestLevel.Problems()`); the camera rig is put on `stations[0]`; the dark lighting is applied.
5. `GameplayScene(q)`, then `FxScene(q)`.
6. The arena's `Audio` and `Bootstrap` (start fade, diagnostics, hotkeys); the bootstrap does not light the
   flames and gets the dark ambient colours.
7. The scene is saved and the build settings are set.

**One player, two scenes.** `ArenaBuild.PlayerScenes()` is the scene list for every build method, the arena's
included: `Assets/Quest/Scenes/Quest.unity` first (the game starts there) if it exists, then
`Assets/Arena/Scenes/Arena.unity` (the practice room, F2). The player is the same
`C:\Users\Magnus\Desktop\wizard_game\builds\WandArena\WandArena.exe` as before, so the launcher, the firewall
rule and the GPU preference stay valid. Product name and `Player.log` path are unchanged.

---

## 6. The contract

All of this is code in `Assets/Quest/Scripts/Contract` (namespace `WandQuest`) and
`Assets/Quest/Editor/Contract`. If something is missing for your part, do not edit these files: add what you
need in your own folder and say so in your report, so the integrator can decide.

### 6.1 Types

- `enum QuestStage { Lantern = 0, Chasm = 1, Barrier = 2, Crystal = 3, Victory = 4 }`: also the station index.
- `enum QuestSpell { None, Ignite, Levitation, Disintegration, Restoration }`
- `enum QuestFizzle { NotRecognized, WrongSpell, OffTarget, Busy }`
- `struct QuestCast { QuestSpellEntry spell; string gesture; float confidence; QuestTarget target; Vector3 aimPoint; Vector2 viewportPoint; string reason; }`
- `class QuestSpellEntry { spell, stage, gesture, displayName, gestureLabel, targetName, objective, hint, arduinoCommand, arduinoPulses, Tint tint, successSeconds; int GlyphCell }`
- `class QuestSpellTable : ScriptableObject { QuestSpellEntry[] spells; ForStage(stage); ForGesture(gesture); For(spell) }`.
  Reach it at runtime through `QuestEvents.Instance.spells`, in editor code through `q.spells`.

| Spell | Gesture | Stage | `successSeconds` | Arduino | Tint |
|---|---|---|---|---|---|
| Ignite | `thrust` | Lantern | 3.0 | `FIRE` x 1 | 0xFF8A2A x 5 (ember gold) |
| Levitation | `circle` | Chasm | 1.6 | `SHIELD` x 1 | 0x4FB8FF x 3.5 (azure) |
| Disintegration | `zigzag` | Barrier | 2.8 | `LIGHT` x 1 | 0xB98CFF x 5 (violet) |
| Restoration | `swipe_up` | Crystal | 7.0 | `LIGHT` x 6 | 0x7FFFE0 x 4 (crystal teal) |

### 6.2 `QuestEvents` (on the `Quest` object; `QuestEvents.Instance`)

GAMEPLAY calls the `Raise...` methods; FX and the HUD subscribe in `Start` and unsubscribe in `OnDestroy`.

| Event | Arguments | Raised | `Player.log` line |
|---|---|---|---|
| `StageChanged` | `QuestStage` | at the start (Lantern) and on arriving at each next obstacle | `[Quest] stage Chasm` |
| `CastBegan` | none | `WandInput.CastStarted`, in every phase | none |
| `SpellSucceeded` | `QuestCast` | the right spell hit the stage's target | `[Quest] spell Ignite on Lantern (thrust, 0.90)` |
| `SpellFizzled` | `QuestFizzle, QuestCast` | every other cast | `[Quest] fizzle WrongSpell (circle) at Lantern` |
| `PlankGrabbed` | none | the plank floats and follows the wand | `[Quest] plank grabbed` |
| `PlankPlaced` | none | the plank lies in the slot | `[Quest] plank placed` |
| `CameraMoveStarted` | `int from, int to, float seconds` | the camera leaves a station | `[Quest] camera 0 -> 1 (5.5 s)` |
| `CameraArrived` | `int station` | the camera stands at a station | `[Quest] camera arrived 1` |
| `Victory` | none | the end of Restoration's `successSeconds` | `[Quest] VICTORY` |
| `Restarting` | none | just before the fade and the scene reload | `[Quest] restart` |

State anyone may read: `Stage`, `PlankHeld`, `CameraMoving`. A listener that throws is logged and skipped.
A full run logs, in this order: stage Lantern, spell Ignite, camera 0 -> 1, camera arrived 1, stage Chasm,
spell Levitation, plank grabbed, plank placed, camera 1 -> 2, camera arrived 2, stage Barrier, spell
Disintegration, camera 2 -> 3, camera arrived 3, stage Crystal, spell Restoration, VICTORY, camera 3 -> 4,
camera arrived 4, restart.

### 6.3 `QuestLevel` (on the `Quest` object; `QuestLevel.Instance`): what LEVEL fills, what the others read

| Field | Type | Meaning |
|---|---|---|
| `stations` | `Transform[5]` | CameraRig poses: Entrance, Chasm, Barrier, Sanctum, Victory |
| `paths` | `QuestPath[4]` | `paths[i]` leads from `stations[i]` to `stations[i+1]`: `waypoints`, `seconds` |
| `rooms` | `GameObject[4]` | Hall, Chasm, Corridor, Sanctum |
| `lantern`, `plank`, `barrier`, `crystal` | `QuestTarget` | the four targets; `TargetFor(stage)` |
| `lanternFlame` | `Transform` | where the lantern's flame burns |
| `plankSlot` | `Transform` | the Plank object's pose as the bridge |
| `plankPlane` | `Transform` | position = a point of the plane, +z = its normal, +x and +y = the axes of the bounds |
| `plankPlaneMin`, `plankPlaneMax` | `Vector2` | limits in the plane's x and y |
| `plankHover` | `float` | how high above its resting place the plank floats |
| `plankSize` | `Vector3` | width, thickness, length |
| `barrierSize` | `Vector2` | width, height of the wall |
| `crystalCore` | `Transform` | the middle of the crystal |
| `restoredLights` | `Light[]` | saved at full intensity; FX owns them at runtime. `[0]` is the crystal's own light |
| `restoredGlows` | `Renderer[]` | additive, full colour in `_Color`; FX scales it |
| `ambientDark`, `ambientLit`, `ambientRestored` | `QuestAmbient` | sky, equator, ground, fog, fogDensity |

Methods: `ApplyLighting(float lit, float restored)` (FX only), `ShowRoomsUpTo(int last)` (GAMEPLAY only),
`Problems()` (the builder's check). Conditions it checks: 5 stations, 4 paths with seconds above 0, 4 rooms,
every target with the right `stage`, an `aimPoint`, an `aimRadius` above 0 and at least one visual, the slot
and the plank's lifted start within 5 cm of the plank plane, fog densities above 0.

### 6.4 `QuestTarget` and the object names

`QuestTarget { QuestStage stage; string id; Transform aimPoint; float aimRadius; Renderer[] visuals; Renderer[] overlays; float Highlight; Vector3 AimPoint }`.
`Highlight` is written by GAMEPLAY and read by FX. `overlays` may be empty (the barrier).

`QuestNames` holds every agreed name. Scripts use `QuestLevel`'s fields, not `Find`; the names are for the
Hierarchy and the logs.

```
Quest                      QuestEvents, QuestLevel                                     (frame)
World/Level                Room0_Hall, Room1_Chasm, Room2_Corridor, Room3_Sanctum      (LEVEL)
World/Level/Stations       Station0_Entrance ... Station4_Victory, path waypoints      (LEVEL)
   Room0_Hall/Lantern      AimPoint, LanternFlame
   Room1_Chasm/Plank       AimPoint          Room1_Chasm/PlankSlot, PlankPlane
   Room2_Corridor/Barrier  Wall, AimPoint
   Room3_Sanctum/Crystal   AimPoint, CrystalCore
Lights/Moon                Light + MoonBeams                                           (LEVEL)
Systems/RoomReactions      RoomReactions                                               (LEVEL)
Systems/Gameplay           director, aim, plank, camera mover, Arduino, autopilot      (GAMEPLAY)
QuestHud                   the HUD canvas, with ArenaHud and QuestHud                  (GAMEPLAY)
FX/QuestFx                 the quest's effects and QuestAudio                          (FX)
CameraRig > IdleSway > ShakePivot > Main Camera > ShoulderAnchor, Wand, KinectWand, Post,
FX/Effects, Systems/ArduinoLink, Systems/HitStop, Audio, Systems/Bootstrap, FadeCanvas ...  (frame, from the arena)
```

### 6.5 The scene builder's hooks and `QuestBuildContext`

Each builder owns one file of the partial class `QuestSceneBuilder` and implements its two hooks there
(they are C# partial methods: a missing part is skipped). Keep the file short and put the real work in your
own static classes.

```csharp
// Assets/Quest/Editor/Level/QuestSceneBuilder.Level.cs  (Gameplay and Fx alike)
public static partial class QuestSceneBuilder
{
    static partial void LevelAssets() { QuestLevelAssets.Run(); }
    static partial void LevelScene(QuestBuildContext q) { QuestLevelBuilder.Build(q); }
}
```

`QuestBuildContext q`: `q.arena` (the arena builder's `Context`: `cameraRig`, `shakePivot`, `mainCamera`,
`shoulderAnchor`, `world`, `lights`, `fx`, `systems`, `assets`, `palette`, `wandInput`, `wandRig`, `wandTip`,
`ribbon`, `fxLibrary`, `prewarm`, `hudCanvas`), `q.spells`, `q.events`, `q.level`, `q.levelRoot`,
`q.gameplayRoot`, `q.fxRoot`. Public helpers of `ArenaSceneBuilder` you may call: `Mat`, `MeshAsset`, `Child`,
`MeshObject`, `Card`, `PointLight`, `Model`, `Fade`, `Particles`, `BounceOnFloor`, `Line`, `Source`,
`OverlayCanvas`, `UiRect`, `UiText`, `UiBorder`, `UiLine`; `ArenaEditorUtil` (`SaveAsset`, `Load`, `Hex`,
`HexHdr`, `EnsureFolder`); `ArenaMeshBuilder`; `QuestPaths.Folder(kind, owner)`.

### 6.6 Who may change what at runtime

| Thing | Owner |
|---|---|
| `CameraRig` position and rotation | GAMEPLAY (camera mover). Shake and FOV: the arena's `CameraFeedback`, which FX may call |
| the Plank object's transform, from `SpellSucceeded(Levitation)` on | GAMEPLAY |
| `QuestTarget.Highlight` | GAMEPLAY writes, FX reads |
| the HUD, the Arduino, scene loading, `ShowRoomsUpTo` | GAMEPLAY |
| materials and material properties of targets, the barrier's renderer, `restoredLights`, `restoredGlows` | FX |
| `RenderSettings` ambient and fog (through `ApplyLighting`), `RoomReactions` calls | FX |
| every sound | FX |
| static geometry, the level's lights and their base values | LEVEL (at build time only) |

### 6.7 Rules for all code

- Runtime scripts in namespace `WandQuest`, class names start with `Quest` (or say what they are:
  `PlankController`); editor scripts without a namespace, like the arena's. One responsibility per script, a
  summary comment on each class, comments where the why is not obvious. Students will read and extend this.
- No `Shader.Find`, `Resources.Load` or `GameObject.Find` at runtime: references are wired by the scene
  builder. No new packages. Assets are procedural or Poly Haven CC0 (credited).
- UI, the wand and timers that must survive hit-stop use unscaled time; numbers in logs and command lines use
  the invariant culture (the laptop's locale has a decimal comma).
- Do not change `Assets/KinectWand` or anything under `Assets/Arena` (section 8 lists what was changed for
  the quest; that is all).

---

## 7. File ownership

**A folder named `Level`, `Gameplay` or `Fx` anywhere under `Assets/Quest` belongs to that builder: source
files and generated assets alike. Nobody writes into another builder's folder, into a `Contract` folder or
into `Assets/Arena`.** `quest-check.sh` relies on these names.

| Path | Owner | Contents |
|---|---|---|
| `Assets/Quest/Scripts/Contract/` | spec (frozen) | `QuestTypes`, `QuestSpellTable`, `QuestEvents`, `QuestTarget`, `QuestLevel`, `QuestNames` |
| `Assets/Quest/Editor/Contract/` | spec (frozen) | `QuestSceneBuilder` (frame), `QuestBuild`, `QuestGreybox`, `QuestPaths`, `QuestShaderCheck` |
| `Assets/Quest/Scripts/Level/`, `Editor/Level/` | LEVEL | runtime helpers (e.g. a billboard); `QuestSceneBuilder.Level.cs`, layout, mesh and material generators, the level builder |
| `Assets/Quest/Meshes/Level/`, `Materials/Level/`, `Textures/Level/`, `Models/Level/`, `Assets/Quest/CREDITS.md` | LEVEL | generated and downloaded assets, credits |
| `Assets/Quest/Scripts/Gameplay/`, `Editor/Gameplay/` | GAMEPLAY | `QuestDirector`, `QuestAim`, `PlankController`, `QuestCameraMover`, `QuestHud`, `QuestArduino`, `QuestAutopilot`, `QuestCommandLine`, `QuestKeys`, `QuestSceneSwitch`; `QuestSceneBuilder.Gameplay.cs`, HUD builder, icon generator |
| `Assets/Quest/Textures/Gameplay/` | GAMEPLAY | generated HUD icons |
| `Assets/Quest/Scripts/Fx/`, `Editor/Fx/`, `Shaders/Fx/` | FX | effect scripts, `QuestAudio`, `QuestSynth`; `QuestSceneBuilder.Fx.cs`, material generator; shaders |
| `Assets/Quest/Materials/Fx/`, `Textures/Fx/`, `Meshes/Fx/` | FX | generated assets |
| `Assets/Quest/Settings/`, `Assets/Quest/Scenes/` | frame (generated) | `QuestSpells.asset`, `QuestLighting.lighting`, `Quest.unity` |
| `QUEST-SPEC.md`, `Tools/quest-check.*`, `Tools/quest-smoke.*` | spec | |
| `README.md`, `Tools/push-arena.sh`, `pull-arena.sh`, `arena-pack.ps1`, the capture scripts, `kinect/README.md` | integrator | section 10 |

Generated assets (`.asset`, `.mat`, `.png`, `.unity`, every `.meta`) are created by the editor scripts on the
laptop and are not written by hand on the Mac. Generated asset names start with `M_Q` (materials), `Q`
(meshes) and `T_Q` (textures) so they are never mistaken for the arena's.

---

## 8. Arena files changed for the quest (done; do not change further)

| File | Change |
|---|---|
| `Assets/Arena/Editor/ArenaSceneBuilder.cs` | `Context`, the steps `Cameras`, `Post` and the helpers `Mat`, `MeshAsset`, `Child`, `MeshObject`, `Card`, `PointLight`, `Model` are public; `Run` sets the build settings through `ArenaBuild.ApplyBuildSettings()` |
| `Assets/Arena/Editor/ArenaSceneBuilder.Systems.cs` | the steps `InputAndDiagnostics`, `Feedback`, `Effects`, `Wand`, `Audio`, `Bootstrap` and the helpers `Fade`, `Particles`, `BounceOnFloor`, `Line`, `Source` are public |
| `Assets/Arena/Editor/ArenaSceneBuilder.Hud.cs` | `UiLayer`, `QuitHint`, `OverlayCanvas`, `UiBorder`, `UiRect`, `UiLine`, `UiText` are public |
| `Assets/Arena/Editor/ArenaBuild.cs` | new `QuestScenePath`, `PlayerScenes()`, `ApplyBuildSettings()`: every build puts the quest scene first if it exists; `Steps` and `BuildOrThrow` are public |
| `Assets/Arena/Scripts/Feedback/SynthClips.cs` | the building blocks `Samples`, `Noise`, `Sine`, `Ticks`, `BandPass`, `Clip` are public |
| `Tools/arena-unity.ps1` | takes the same laptop-wide Unity lock as `quest-check` and waits for a running editor |
| `.gitignore` | ignores `/.quest-check/` (the helper's time stamps) |

Only visibility and the scene list changed, no behaviour: the arena's scene builder was run again in a
private copy after the change. `Assets/KinectWand` is unchanged: the autopilot uses `WandReceiver.Port`, which was already
public.

---

## 9. Compile check: `Tools/quest-check.sh`

Run from `kinect/unity/WandArena` on the Mac:

```bash
Tools/quest-check.sh level                                   # LEVEL: compile the shared code + the Level folders
Tools/quest-check.sh gameplay                                # GAMEPLAY: the same with the Gameplay folders
Tools/quest-check.sh fx                                      # FX: the same with the Fx folders
Tools/quest-check.sh level --method QuestBuild.SceneOnly     # compile, then build the quest scene in your copy
Tools/quest-check.sh fx --method QuestBuild.SceneOnly --method QuestShaderCheck.Run
Tools/quest-check.sh gameplay --all --method QuestBuild.SceneOnly    # with everybody's current files
Tools/quest-check.sh integrator --method QuestBuild.Scene    # any other name: everything, here also a player
Tools/quest-check.sh level --last                            # show the latest check's output again
```

What it does:

- Each name has a **private copy** of the Unity project on the laptop,
  `C:\kinect\unity-scratch\<name>\WandArena`, made on first use from the real project **with its Library**
  (2 GB, 15-50 s), so nothing is reimported. The real project is never touched.
- It sends the Mac mirror's `Assets/Arena` and `Assets/Quest` plus `kinect/unity/KinectWand` to that copy and
  deletes source files there that are no longer on the Mac.
- `level`, `gameplay` and `fx` check **their own folders plus the shared code** (`--own`, the default for
  these names): the other two builders' folders are left out, so their half-written files cannot break your
  check, and your part must compile against the contract alone. The scene then gets the grey-box level and
  no other part. `--all` checks everything in the mirror as it is at that moment.
- It takes a **laptop-wide lock** and waits until no Unity editor runs: only one Unity at a time, whoever
  starts it (`push-arena.sh` takes the same lock). Waiting is normal: "waiting for the Unity lock, held by fx".
- Unity runs in batch mode: compile only, or once per `--method` (stops at the first failure).
- It prints the `error CS` and `warning CS` lines, the `[Quest...]`, `[Arena...]`, exception and shader lines,
  and one result line; exit code 0 = OK, 1 = failed:

```
== quest-check 'fx' (own): sending 441 file(s), 82 source file(s) in the set (run 1119-185336-84226)
   waiting for the Unity lock, held by level (pid 17376, since 18:53:43) (0 s)
== lock taken by 'fx' at 18:53:58 after waiting 15 s
== Unity run 1 of 1: compile only
   Assets\Quest\Scripts\Fx\SelfTestBroken.cs(4,33): error CS0103: The name 'missingName' does not exist in the current context
   Scripts have compiler errors.
== RESULT: FAILED | 1 error(s), 0 warning(s) | builder 'fx' | 22 s | copy: C:\kinect\unity-scratch\fx\WandArena
```

How to use it:

- **Run it in the background (or with a timeout of at least 15 minutes) and wait for it. Do not kill it.** A
  check takes 15-40 s when Unity starts quickly, 2 minutes after a first copy, 5 minutes or more when Unity
  waits for the network at start-up, plus the time others hold the lock.
- The check runs on the laptop by itself (a scheduled task in the desktop session). If your call is
  interrupted or the Wi-Fi drops, it still finishes and releases the lock; `--last` shows its result.
- Warnings are only listed when Unity recompiled. The two `CS0618` warnings in `Assets\Arena\Editor` are old
  and not yours. A new warning in your files is yours to fix.
- A broken copy: `--fresh` throws it away and copies the real project again.
- Never start Unity on the laptop any other way while builders work.

**Smoke run** (optional, at most about 90 s): after `Tools/quest-check.sh <name> --method QuestBuild.Scene`
the copy holds its own player (`<copy>\Build\WandArena.exe`; the real build is untouched).
`Tools/quest-smoke.sh <name> [seconds] [player arguments]` runs it in a 640 x 360 window, muted, and prints
the `[WandArena]`, `[Quest]` and exception lines of `Player.log`, for example
`Tools/quest-smoke.sh gameplay 80 -quest-autopilot`. It never stops a running game: it waits two minutes for
a running `WandArena.exe` and then gives up.

Proof (2026-11-19, on the laptop):

| Test | Result |
|---|---|
| the unchanged project, first use of a copy | `RESULT: OK`, 0 errors, 2 old warnings, 106 s (copy 15 s, Unity 91 s) |
| contract code + `QuestBuild.SceneOnly` + `QuestShaderCheck.Run` | OK; grey-box scene of 134 objects built in 0.9 s; whole check 36 s |
| `level`, `gameplay` and `fx` started at the same moment, a deliberate error in the Fx folder | Unity ran three times one after the other (lock taken 18:53:43, 18:53:58, 18:54:07); `level` and `gameplay` OK (they do not see Fx), `fx` FAILED with the `error CS0103` line and exit code 1 |
| a shader with a mistake + one that includes `ArenaCommon.hlsl` | the mistake is reported with file and line, the good one passes |
| `QuestBuild.Scene` in a copy, then `quest-smoke.sh` | player with both scenes built in 93 s; it starts in the quest scene, logs `[WandArena] Ready`, no exception |
| a dropped SSH connection during a check (it happened) | the reason the check now runs detached and is polled |

---

## 10. Integration (after the three parts are done)

1. `Tools/quest-check.sh integrator --all --method QuestBuild.SceneOnly --method QuestShaderCheck.Run`: all
   three parts together in a private copy. Fix what does not fit; then `--method QuestBuild.Scene` and
   `Tools/quest-smoke.sh integrator 80 -quest-autopilot` must show the `[Quest]` lines of 6.2 up to
   `[Quest] AUTOPILOT DONE` without an exception.
2. Teach the Mac <-> laptop tools about `Assets/Quest`: in `Tools/push-arena.sh` add `Assets/Quest` to both
   `find Assets/Arena Packages/manifest.json Tools` lists; in `Tools/arena-pack.ps1` collect the same file
   types from `Assets\Quest` (and `Assets\Quest.meta`); in `Tools/pull-arena.sh` clean orphan `.meta` files
   under `Assets/Quest` too.
3. Stop the running game (it locks the exe; never the bridge):
   `ssh kinect-laptop "Stop-Process -Name WandArena -ErrorAction SilentlyContinue"`. Then
   `Tools/push-arena.sh --method QuestBuild.Scene` builds the scene and the player in the real project. (The
   first time, `QuestBuild.All` is not needed: the arena's assets exist.)
4. Screenshot run: start the built player with `-quest-autopilot -arena-fps-log -arena-mute` in the desktop
   session (extend `Tools/capture-arena.ps1` or write `capture-quest.ps1` next to it: no test sender is needed,
   the autopilot is the sender), take a window capture after each `[Quest] stage ...`, `[Quest] spell ...`,
   `plank grabbed`, `plank placed` and `VICTORY` line, and one more run with `-quest-autopilot-mistakes` for
   the fizzle and the hint. Check: the dark hall is dark but the lantern can be found; each target is where
   2.3 says; nothing is magenta; `Player.log` has no exception.
5. **Performance**: `[WandArena] SUMMARY avg=...` of a full-screen 1280 x 720 autopilot run
   (`-screen-fullscreen 1 -screen-width 1280 -screen-height 720 -arena-fps-log`, WandBridge running) must be
   at least 50 fps, and the HUD's Kinect rate must stay near 30. If not: the quality ladder
   (`-arena-quality`) shows what costs most; fewer lights per room and smaller transparent surfaces first.
6. `Tools/pull-arena.sh` brings the generated files (`.meta`, scene, materials, meshes, settings) back to the Mac.
7. Start the normal setup again:
   `ssh kinect-laptop "powershell -NoProfile -ExecutionPolicy Bypass -File C:\kinect\tools\run-in-desktop.ps1 -Exe 'C:\Users\Magnus\Desktop\wizard_game\Start Wizard Game.cmd' -TimeoutSec 30"`.
   The launcher needs no change: the same exe now starts in the quest.
8. Documentation: a quest section in `kinect/unity/WandArena/README.md` (how to play, keys, switches, build
   methods, where things are), the play instructions in `kinect/README.md`, status in `kinect/QUEST-PLAN.md`.
9. The private copies (`C:\kinect\unity-scratch\*`, 2 GB each) can be deleted when the work is done.

---

## 11. Done means

- **LEVEL**: `Tools/quest-check.sh level --method QuestBuild.SceneOnly` is OK without the grey-box warning
  and without contract problems; the layout, names and anchors are as in section 2; the budget of 2.6 holds.
- **GAMEPLAY**: `Tools/quest-check.sh gameplay --method QuestBuild.SceneOnly` is OK on the grey-box level; in
  a smoke run with `-quest-autopilot` the log shows the full sequence of 6.2 and `[Quest] AUTOPILOT DONE`; R,
  Enter (or N), F2 and the hints work in fake mode.
- **FX**: `Tools/quest-check.sh fx --method QuestBuild.SceneOnly --method QuestShaderCheck.Run` is OK; a smoke
  run logs no exception; every row of the table in section 4 is there and fits its `successSeconds`.
- **Everyone**: no file outside your folders was changed, no warning of your own is left, and your report
  lists anything you needed from the contract that was not there.
