# Spell activation: a game mechanic to "arm" spell detection

Status: **proposal, not implemented yet** (2026-11-11).

## Problem

In live play, spells sometimes trigger when the player did not mean to cast: ordinary arm
movements (raising the arm, waving, scratching the head, re-aiming) can look like a spell
gesture. The recognizer has been tuned to make false spells rare (see [ml/README.md](ml/README.md):
0 false spells on the recorded test movements with the default `combined` classifier), but it
can never be certain from movement alone whether the player *meant* to cast.

The fix is a game mechanic: spell detection is only active after the player explicitly
**activates** it. This gives the player control, and the game can show clearly when it is
listening for a spell.

## Options

| Option | How it feels | Effort | Reliability |
|---|---|---|---|
| **1. Focus pose (recommended first)** | Point the wand at the screen and **hold still for about 0.5 s**. The wand tip lights up ("charged"). The next movement within about 2 s is recognized as a spell; otherwise movements are ignored. | Software only: mostly the bridge, plus a glow effect in Unity | High: uses tracking that already works well |
| **2. Off-hand trigger** | Raise the **left hand**, or **close it into a fist**, while casting, like holding a button. The Kinect reports open/closed hand states. | Software only | Medium: the Kinect's open/closed hand detection is somewhat noisy |
| **3. Button on the physical wand (recommended later)** | A **button on the wand**, wired to the Arduino. Hold it while casting. | Needs hardware (HWD), then a small change in Unity, which already talks to the Arduino | Highest. Also fits the project's "tangible interaction" theme |
| 4. Game rule | Spells only count in certain game moments (e.g. when an enemy appears, or during the player's turn) | Game design (Unity side) | Depends on the game |

## Recommendation

**Build option 1 now and option 3 later, and let Unity accept either one.**

- The focus pose works without hardware and feels natural for a wizard: focus, then cast. The
  glow tells the player when the game is listening.
- When the wand button exists, Unity can accept the focus pose **or** the button, which makes
  a good comparison for the course report: gesture activation versus physical activation.

## Sketch of option 1 (focus pose)

**Bridge (WandBridge):**
- New state per player: *idle → charging → armed → (spell or timeout) → idle*.
- *Charging* starts when the wand tip is in front of the chest (in the "ready" zone, not in the
  rest pose) and nearly still (speed below roughly 0.15 m/s).
- After about 0.5 s of charging the state becomes *armed*. The next stroke that starts within
  about 2 s goes to the recognizer as normal. Strokes that start while not armed are silent:
  no `cast_start`, no `cast_fail`, no `spell`.
- Thresholds (zone, stillness speed, hold time, armed window) are options, tuned on a short
  new recording: a few "focus → spell" repetitions per spell, plus normal movement without
  focusing.
- A command-line switch keeps the current behavior (no activation needed) for testing.

**Protocol addition (backward compatible):** a new message, for example
`{"type":"ready","seq":..,"t":..,"state":"charging"|"armed"|"idle","progress":0.0-1.0}`, sent
when the state changes (and `progress` while charging). Receivers already ignore unknown message
types (see [PROTOCOL.md](PROTOCOL.md)), so existing Unity code keeps working unchanged.

**Unity (KinectWand + games):**
- `WandInput` gets `ReadyState`, `ReadyProgress` and an `OnReadyChanged` event (C# + UnityEvent),
  and fake mode gets a key to simulate focusing.
- WandArena / WandDemo: the wand tip glow grows while charging and stays bright while armed,
  maybe with a soft sound.
- Later: accept the Arduino wand button as an alternative way to become armed.

**Estimated work:** about an hour of agent work for the bridge, protocol and Unity changes,
plus about 5 minutes of the player's time for the tuning recording.

## Open questions for the team

- Is "hold still 0.5 s" comfortable in play, or should the time be shorter?
- Should a spell need a new focus every time, or should the armed state last for a few spells
  in a row (e.g. during a fight)?
- Does the hardware team want to build the wand button (option 3), and when?
