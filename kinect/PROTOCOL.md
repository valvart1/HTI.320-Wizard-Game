# Kinect bridge → Unity message protocol (v1)

The Kinect side (`WandBridge.exe` on the Kinect laptop) does all sensor work, wand tracking and
spell recognition. Unity only receives the messages below. This file is the contract between the
two sides: change it only together with both implementations.

## Transport

- **UDP**, one JSON object per datagram, UTF-8, no trailing newline required.
- Default destination: `127.0.0.1:5065` (Unity on the same machine). The bridge takes
  `--host <ip> --port <n>` to send to Unity on another machine.
- Numbers always use `.` as the decimal separator (invariant culture), floats with 3 decimals.
- Every message has:
  - `type`: message kind (below)
  - `seq`: integer, +1 per message sent (lets the receiver notice dropped datagrams)
  - `t`: seconds since the bridge started (float)
- Receivers must ignore unknown fields and unknown `type`s (forward compatibility).

## Coordinates ("game space")

All positions and directions are in meters in **Unity's axis convention**, relative to the player:

- origin = the player's `SpineShoulder` joint (center between the shoulders)
- `+x` = the player's right, `+y` = up, `+z` = forward, from the player toward the sensor/screen

Conversion from Kinect camera space (right-handed, `+X` = player's right when facing the sensor,
`+Y` up, `+Z` from the sensor toward the player):
`game = (kx - sx, ky - sy, -(kz - sz))` where `s` is the SpineShoulder joint.

## Messages

### `wand` — every sensor frame (~30 Hz) while a player is present

Sent for every frame, also when the wand hand is not tracked in it (`tracked: false`), e.g. while
the player's body is briefly lost (the bridge keeps the player for 0.5 s before `player` `present: false`).

```json
{"type":"wand","seq":812,"t":27.034,"tracked":true,"pos":[0.312,0.104,0.455],"dir":[0.120,0.310,0.943],"screen":[0.760,0.560],"speed":1.234}
```

| field | meaning |
|---|---|
| `tracked` | `false` if the wand hand is not tracked this frame (also for one frame while a sudden jump of the hand joint is checked for being a Kinect glitch); `pos`/`dir`/`screen` then repeat the last good values (see below) |
| `pos` | wand **tip** position, game space, meters |
| `dir` | unit vector the wand points along, game space |
| `screen` | the pointer in Unity viewport coords: `[0,0]` bottom-left, `[1,1]` top-right, clamped to 0..1; by default the tip's position in a box, with `--aim pointing` where the wand points on the TV (see below) |
| `speed` | smoothed tip speed, m/s; `0` while `tracked` is `false` |

`screen` depends on the bridge's `--aim` option; the message looks the same either way:

- **`--aim box` (the default):** `screen` is **not** where the wand points (no ray is cast). It is the
  tip's `x`/`y` in game space mapped linearly from a box in front of the player: `x` from -0.55 m (`0`)
  to +0.55 m (`1`) and `y` from -0.35 m (`0`) to +0.45 m (`1`), relative to the shoulder center. These
  are the defaults of `WandEstimatorOptions.ScreenMinX/MaxX/MinY/MaxY` in `Wand.Core`.
- **`--aim pointing`:** `screen` is where the real wand points on the TV: the ray through the infrared
  tape at the wand's tip (and the hand, head or elbow, whichever the calibration chose), met with the TV,
  whose place the bridge's `calibrate-pointing` measured (`Wand.Core.Pointing`). While the tape is not
  seen it holds the tape's last offset for a moment and then follows the forearm, so it does not jump.
  Clamped to 0..1 (pointing past the edge gives the edge). While the pointer has no position (the body
  missing for a moment) the last one is repeated; a new player starts at `[0.500,0.500]`. Only `screen`
  changes: `tracked`, `pos`, `dir`, `speed` and all gesture messages are exactly those of `--aim box`.
  Without a usable calibration file the bridge falls back to the box (it says so at start-up) until the
  game's attunement (below) has made one.

Before the player's first tracked frame there are no good values to repeat yet (every new player
starts fresh): `pos` is `[0.000,0.000,0.000]` (the shoulder center), `dir` is `[0.000,0.000,1.000]`
(at the screen) and `screen` is where that point maps, `[0.500,0.438]` with the default box
(`[0.500,0.500]` with `--aim pointing` until the pointer has a position).

### `cast_start` — the player started a gesture

```json
{"type":"cast_start","seq":813,"t":27.067}
```

Sent as soon as a movement is big and fast enough to be a gesture, before its shape is known. Many
everyday arm movements (lowering the wand, scratching the head, waving) also start a cast and then
end in `cast_fail`. Treat `cast_start` as a hint (e.g. a subtle glow), not as a promise of a spell.

A movement that starts less than 1 s after the previous cast ended (for example bringing the arm
back after a spell) is not announced in advance: if it turns out to be a spell, `cast_start` and
`spell` are sent together (same `t`); if not, nothing is sent for it at all. Every `cast_start` still
gets exactly one `spell` or `cast_fail`.

The same holds for a movement that goes back the way the previous cast went, starting where that
cast ended, up to 3 s after it (pulling the wand back after a thrust, bringing it down after a swipe
up, going back to the start after a zigzag, after holding the wand still for a moment). It is no cast
to go back from, but a movement less than 1 s after it is not announced either.

The same holds for a movement that starts in the rest pose, with the arm hanging (the wand tip more
than 0.6 m below the shoulders): raising the wand into position is getting ready, not a spell, so it
sends nothing. A spell the arm is raised straight into still counts, with `cast_start` and `spell`
together. Such a movement also counts as a cast for the 1 s rule above, so lowering the arm right
after it sends nothing either. Raising the arm straight up has the shape of a swipe up, so a swipe up
from the hanging arm is usually not recognized; the bridge option `--swipe-from-rest` (off by default)
lets a fast one that ends clearly above the head count as `levitate`.

A gesture drawn with short stops (for example a zigzag with a stop at each corner) arrives as several
movements. A movement that is no spell is also tried joined with the movements right before it (each
less than 0.4 s after the previous one): if the join is a spell, that `spell` is the result of the last
movement (its `duration` covers the whole join). The earlier pieces may already have sent their own
`cast_start` and `cast_fail`.

Gameplay note: spells start with the wand in front of the chest. Tell players to raise the wand
first, hold it there for a moment and then cast. If they wait at least 1 s after raising the arm, the
spell's `cast_start` comes while it is being drawn; otherwise it comes together with the `spell`.

The result comes at most about 4 s (bridge `t`) after its `cast_start`: a movement may last up to 4 s,
and one that goes on longer fails with `too_long`. In the real recordings the longest wait was 3.7 s
(a slow circle). A receiver that gives up on a lost result datagram should wait clearly longer than
4 s, for example 5 s.

### `spell` — a gesture was recognized

```json
{"type":"spell","seq":840,"t":27.901,"gesture":"circle","spell":"shield","confidence":0.912,"duration":0.834}
```

`confidence` is 0..1. `duration` is the gesture length in seconds.

Gesture → spell mapping (v1):

| gesture | spell | movement |
|---|---|---|
| `thrust` | `bolt` | quick stab of the wand toward the screen |
| `circle` | `shield` | draw a circle (either direction) |
| `zigzag` | `lightning` | zigzag going downward, like a lightning bolt |
| `swipe_up` | `levitate` | sweep the wand upward |

Note for game design: gestures are recognized by the shape of the tip's path, so quickly moving the
wand up by about 22 cm or more (e.g. re-aiming much higher on the screen) is a `swipe_up`. Smaller
quick flicks fail with `too_short` (thrust: below about 17 cm).

### `cast_fail` — a gesture was made but not accepted

```json
{"type":"cast_fail","seq":841,"t":29.120,"reason":"unrecognized","best":"zigzag","confidence":0.412,"duration":0.700}
```

`reason`: `unrecognized` (no template matched well enough), `too_short` (the movement had a
spell's shape but was too small to count, less than about half the spell's normal size, or it had
no real extent), `too_long`, `lost_tracking` (player or hand lost mid-gesture, the sensor stalled,
or the hand joint glitched). `best` is the closest gesture or `""`.

### `player` — a player appeared or left (sent on change)

```json
{"type":"player","seq":12,"t":3.200,"present":true,"id":"72057594037930000"}
```

`present: true` comes about 0.5 s after a person steps into the play area: 0.8-3.5 m from the
sensor and at most 1 m to the side of it, with the body size of a real person (smaller "bodies",
like the phantoms the Kinect sometimes sees in furniture, never become the player). Once someone
is the player they stay the player, even if someone else stands in a better spot, until the Kinect
loses their body for more than 0.5 s, or until they leave the play area for more than 1.5 s: farther
than 3.8 m from the sensor or more than 1.3 m to the side of it (the play area plus a 0.3 m margin).
Then `present: false` is sent, and someone else who stands in the play area can become the player
(at the same `t` if they have been standing there for 0.5 s already). A player who steps out briefly
and comes back keeps the wand.

### `status` — heartbeat, once per second, always

```json
{"type":"status","seq":30,"t":30.000,"sensor":"ok","fps":29.800,"player":true,"version":"1"}
```

`sensor`: `ok`, `unavailable` (Kinect missing/stalled), or `replay` (playing a recording).
Unity should treat the bridge as disconnected if no message arrives for 2 seconds.

## Attunement (the in-game pointing calibration, `run --aim pointing` only)

Two more localhost UDP channels, one JSON object per datagram, not part of the `seq` stream above.
Game → bridge on port 5066 (`--attune-port`): `{"type":"attune","cmd":"ping"}` (answered with one
`attune_state`), `"start"` (ignored while one runs), `"next"` (start the round now / skip the results'
wait) and `"stop"` (end now; the rounds so far stay saved). Bridge → game on port 5067
(`--attune-reply-port`, to the address the commands came from): about 30 a second while attuning, one
per ping, and a final `done` (sent 3 times, 0.1 s apart):

```json
{"type":"attune_state","phase":"intro","round":1,"dot":-1,"u":0.500,"v":0.500,"progress":0.000,"dots_done":0,"dots_total":13,"player":true,"tape":true,"distance":2.21,"text":"Stand about 2 m from the TV and hold the wand the way you do when you play.","seconds_left":4,"quality_cm":-1,"headline":"","finished":false,"saved":false,"dropped_round":0,"error":""}
```

`phase`: `off`, `intro`, `countdown`, `move`, `hold`, `paused`, `fitting`, `results`, `done`. `u`,`v`: the
crystal (viewport); `dot` -1 when none is up. `tape`: the tip was seen in at least half of the last
~0.5 s (single missed frames do not flip it). `saved`: a calibration was saved and the pointer uses it
now. While attuning no `cast_start`/`spell`/`cast_fail` is sent (an open cast gets its `cast_fail` first).
