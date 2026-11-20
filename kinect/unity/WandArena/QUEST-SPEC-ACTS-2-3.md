# Wizard Quest: Acts II and III (spec addition)

Status: **proposal for team review** (2026-11-20). Nothing in this file is built or tested, and every time in it
is an estimate. Revised the same day: the tone is now dark fantasy for adults (section 1). Stages, casts, times
and help rules are as before.

This file adds to [`QUEST-SPEC.md`](QUEST-SPEC.md). For how Act I works today, [`QUEST-README.md`](QUEST-README.md)
and the code are right; `QUEST-SPEC.md` is out of date in places.

- **Section 0 is the review** (about 7 minutes). It ends with the decisions the team has to make.
- Sections 1-6 are the design and section 10 the risks (about 23 more minutes). Sections 7-9 are for the builders.
- "(new)" marks things that do not exist yet. Spells are always given with their gesture, because the bridge's
  own spell names differ from the story's.

| Word | Meaning in this file |
|---|---|
| stage | one obstacle, with one pip on the HUD (`QuestStage`). The full quest has 12 |
| station | a place where the camera stands |
| step | one required cast inside a stage: a stage with two thorn webs has two steps |
| Warden phase | one of the four stages at the Warden |
| near miss | a failed cast whose closest match (`best` in the bridge's `cast_fail`) is the needed gesture |
| helped | solved with help (2.2), not by a clean cast |
| ward | the wizard's unseen shield. It shows only when the Warden strikes it, and it stops every attack (5) |

---

## 0. Overview

### The story

While the temple's crystal slept, a shadow grew inside it. The wizard wakes the crystal (Act I, exists) and wakes
the shadow with it: it tears out of the crystal, smothers the light, whispers a threat and dives through a crack
in the floor. The wizard follows it underground, past the remains of wizards who came before and did not return,
to a door sealed with the shadow's runes (Act II). In the hall behind the door the shadow has taken the temple's
ancient guardian, the Warden, and the Warden attacks. Its heart is a shard of the same crystal, so the spell that
woke the crystal burns the shadow out of it. But the shadow is all that still holds the old stone together:
freed, the guardian thanks the wizard, hands over its light and crumbles to dust. The temple doors open on a
valley at dawn, and the temple has a new keeper (Act III).

### The whole quest

| Act | Stage | Spell (gesture) | What the player does | Casts | Est. time, live player |
|---|---|---|---|---|---|
| **I The Sleeping Temple** (exists) | Dark hall | Ignite (thrust) | lights the lantern | 1 | 25 s |
| | Chasm | Levitation (circle) | lifts the plank and carries it into the gap | 1 + carry | 32 s |
| | Barrier | Disintegration (zigzag) | breaks the barrier | 1 | 24 s |
| | Crystal | Restoration (swipe up) | wakes the crystal. **New:** the shadow breaks out and smothers the light | 1 | 24 s |
| | *Act break* | none | fade to black, title card; the arm rests | 0 | 10 s |
| **II The Shadow's Trail** (new) | Thorn tunnel ° | Ignite (thrust) | burns two thorn webs, one behind the other | 2 | 29 s |
| | Fallen arch ° | Restoration (swipe up) | makes a fallen arch's stones fly back into place | 1 | 24 s |
| | Dark river ° | Levitation (circle) | raises two drifting stepping stones out of the black water | 2 | 31 s |
| | Rune door | three spells, in the order shown | breaks the shadow's seal: casts three runes in the order the door and the Arduino's LEDs show | 3 | 46 s |
| **III The Shadow Warden** (new) | Dark | Ignite (thrust) | lights the fire bowl; the Warden is revealed, and strikes | 1 | 17 s |
| | Shield | Disintegration (zigzag) | breaks the shadow's shield; the Warden hurls a stone, and the ward stops it | 1 | 17 s |
| | Stone | Levitation (circle) | catches the hanging stone and drives it back into the Warden's chest | 1 + carry | 23 s |
| | Heart | Restoration (swipe up) | burns the shadow out of the guardian | 1 | 20 s |
| | *Dawn* | none | the guardian's last words; it crumbles to dust; the doors open on dawn; end screen | 0 | 8 s |
| **Total, full length** | 12 stages | | | **16** | **330 s, about 5 1/2 min** |

° = only in the full length. The three lengths (6.2):

| Length | Plays | Stages | Casts | Est. time, live player | For |
|---|---|---|---|---|---|
| `short` | Act I | 4 | 4 | 105 s, about 1 3/4 min | a long queue. It is today's game |
| `medium` (the default) | Act I, the rune door, Act III | 9 | 11 | 246 s, about 4 min | demos |
| `full` | everything | 12 | 16 | 330 s, about 5 1/2 min | the M3 showing, if its stages get built |

- Times cover aiming, casting, the success effect and the walk. They are scaled from Act I (65-71 s on
  autopilot, about 1 1/2-2 min live): 15 s per cast in Act I, later 12 s for a stage's first cast and 9 s for a
  further step. The live tests (9.1, 9.5) replace them, and 2.6 caps what a slow player adds.
- Each new stage tries the same four gestures in one new way: a sequence shown on hardware (rune door), four
  spells in a row (Warden), a moving target (river), repetition (thorns). The fallen arch tries nothing new and
  is the first to be cut (8.5).

### New and reused

New: four rooms, eight stages, a stage table (so one spell can solve several stages; today each is tied to
one), steps, the rune sequence, a second carried object, help that counts misses, a time budget per run, the act
break, the end screen, three lengths, and the Warden's two attacks with the player's ward (effects only: they
change no rule). Reused unchanged: the gestures and the bridge, Act I, aiming, the help ladder, camera walks, the
plank's carry logic, fake mode, the autopilot, the build and test tools.

### For the hardware team (HWD, HWT)

1. **Must, by Sun 22 Nov: test the whole chain** (Kinect -> bridge -> Unity -> Arduino -> LEDs and buzzer) with
   Act I, and film it. It is M2's deliverable in the research plan, and no saved game log shows the quest with an
   Arduino connected. Owners: HWD and HWT, with one SWD for the laptop (9.4).
2. **The rune door needs no sketch change.** The box plays the order the player must cast: red (`FIRE`), blue
   (`SHIELD`), yellow (`LIGHT`), each with its tone. On screen each rune lights in its LED's colour.
3. **To build for M3 (decision 8):** `HEAL` and `WIN` in the sketch, and the box itself: LEDs behind a diffuser,
   readable from 3.5 m, under the screen beside the Kinect. Today Disintegration and Restoration share `LIGHT`.
4. **To confirm from the sketch** (the HWD's GitHub repository, named in `ArduinoLink.cs`): what an unknown
   command does, whether a tone ends by itself, whether anything waits with `delay()` (7.6).

### Milestones

| When | What |
|---|---|
| By Sun 22 Nov | Decision 1 goes to the course staff (Sat 21). Step 0 (8.1). The chain test, filmed (9.4). The live test with the Kinect and the box (9.1) |
| **M2, Tue 24 Nov** | **Must:** the chain tested on Act I. **Stretch:** the medium length up to the open rune door, the LEDs playing the runes |
| **M3, Tue 1 Dec** | **Must:** the medium length complete and gated (8.4), the chain checked again on the frozen build of Sun 29 Nov. **Nice to have, in this order:** river, thorns, fallen arch (together the full length) |

Build: step 0, three overnight sessions and a half session for fixes (8.3). If a gate is not passed, the demo
runs the longest length that passed.

### Decisions for the team

| # | Question | Options | Recommended | Decide by |
|---|---|---|---|---|
| 1 | **Is a longer story in scope?** The research plan puts gestures and immediate feedback before "graphics or stories" | (a) yes: the same four gestures in new forms of interaction, each with immediate feedback on screen and on the box. (b) no: stop at Act I | **(a)**. Ask the course staff now, not at M2 (8.3). The rune door is built first: it fits the plan either way | Sat 21; answer before session 1 |
| 2 | **Default length.** The pitched content comes to 5 1/2-6 min, not 3-4 | (a) medium for demos, full for the M3 showing, short for a queue; F3 switches. (b) medium without the rune door: about 3:20, but the LEDs lose their job. (c) full everywhere | **(a)** | after 9.1; again after 9.5 |
| 3 | **M2 scope** | (a) the chain test on Act I is the must, the rune door a stretch. (b) Act II is the goal, as pitched | **(a)**: the research plan's M2 is the hardware chain | now |
| 4 | **Runes on the door** | (a) three: Ignite, Levitation, Disintegration = red, blue, yellow. No sketch change, and swipe up, the weakest gesture, stays out. (b) all four; needs `HEAL` | **(a)** | Sun 22 |
| 5 | **Rune door: memory or not** | (a) the runes stay lit, numbered 1-2-3. (b) they go dim after the show | **(a)** for demos: one right gesture in four is missed, so in (b) a memory slip and a missed gesture look the same. (b) stays a data switch | Sun 22 |
| 6 | **Help by miss count (2.2) in Act I too?** | (a) Acts II-III only; Act I stays as tested. (b) all acts | **(a)** now. (b) later is a data change with new reference logs | after 9.1 |
| 7 | **Steps at the thorns and the river** | (a) two each: 16 casts. (b) three each (the pitch had three stepping stones): 18 casts, about 20 s more | **(a)**. Three is a data switch if the live test shows no arm fatigue | after 9.1 |
| 8 | **What the HWD builds for M3** | (a) `HEAL`, `WIN` and the box. (b) an LED in the wand's tip. (c) a button on the wand (`kinect/SPELL-ACTIVATION.md`, option 3) | **(a)** | M2 |

### Changes from the first chat pitch (20 Nov)

Besides the decisions above:

- **The tone is dark fantasy for adults.** It changed on 20 Nov at the student's request: everyone on the course
  is an adult. Ominous, real stakes, a bittersweet ending, no gore (1). Every forgiving rule stays: they answer
  the recognizer, which misses about one cast in four, not the players' age.
- **Act I to Act II is a cut** (fade through black, title card), not a walk through the crack: it is cheaper,
  and it rests the arm.
- **The staircase became a level tunnel** with thorn webs and a fallen arch: every script assumes floors at y = 0.
- **The Warden attacks, but only as a set piece.** It hurls a stone, the player's ward stops it in mid-air, and
  the player drives it back into the Warden's chest with the plank's carry logic. Attacks come only in the
  Warden's reactions, never while the player must cast, and cost nothing: a ward flash and a screen shake (5).
- **The guardian does not survive:** freed of the shadow, it hands over its light and crumbles to dust (5.5).
- **Rune door:** a wrong spell keeps the progress; a failed gesture never replays or resets anything.
- **The end screen** says "first-try spells", not mistakes, and has no rank: both would grade the recognizer.
- **Build order:** the rune door, then Act III, then the rest of Act II.

---

## 1. Story and tone

- **Dark fantasy for adults.** Everyone on the course is an adult, so on 20 Nov the tone changed: ominous, with
  real stakes and a bittersweet ending. Wizards have died on this trail (4), the Warden attacks (5), and freeing
  it costs it its life (5.5). Dark, not shocking: bones, dust and shadow, but no blood, no gore and no jump
  scares. It is shown at a university course demo.
- **Every forgiving rule stays, and age was never the reason.** The recognizer catches only about three casts in
  four (78 of 104), so a missed gesture must cost nothing: no damage, no health, no game over, no time pressure,
  and the help ladder (2.2) as before. The Warden's attacks come only in its reactions, never while the player
  must cast, and end on the player's ward with a flash and a short screen shake (5). The stakes are in the
  story, not in a score.
- **No spoken text.** The story is told by what happens, by the HUD card and by the short lines below. The
  shadow's whisper and the Warden's last line are captions in italics, each with a wordless sound.
- **The Warden** (new) is the temple's ancient guardian: 4.2 m of floating stone blocks (head, chest, two arms;
  no joints, no weapon), cracked and blackened, wrapped in dark smoke, with two burning eyes. The shadow moves
  it, and by now only the shadow holds it together. Freed, the smoke is gone, the stone is pale and its runes
  glow teal like the crystal; then it gives up its light and falls to dust. Optional: two statues like those in
  the sanctum's niches (the `gothic_statue` model) flank the great doors, so the hall reads as the same temple.
- **One mood per act.** Act I: moonlight and fire (exists). Act II: cave green, thorn embers, black water.
  Act III: black, then firelight, then a pale gold dawn through dust.
- **Names in code keep the word "heal"** (`WardenHeal`, `HEAL`, `healedLights`, `warden-healed`): labels only.
  Nothing the player reads says "heal".

| When | Story line on screen (all new) |
|---|---|
| The crystal wakes (medium, full) | caption "The crystal wakes." |
| The shadow breaks out | the shadow's whisper: "You woke me. Now come and take your light back." |
| Act break | title card (the black card) "The Shadow's Trail" |
| Walking through the rune door | caption "The Shadow Warden" (no fade) |
| A run over its budget (2.6), full length | "The shadow will not wait ..." |
| The Warden's first attack breaks on the ward | caption "Your ward holds." |
| The shadow is burnt out | the Warden's last line: "Thank you. Keep the light. I can rest." |
| The doors open | caption "The temple has a new keeper." |

The HUD builds its hints as today, from `aimHintFormat`, the stage's `targetName` and the spell's `gestureLabel`:
"Put the ring on the thorns, then thrust the wand forward".

| Stage | `targetName` | Objective on the card | Other new lines |
|---|---|---|---|
| `Thorns` | thorns | "Burn the thorns" | step counter "1 of 2" |
| `Arch` | fallen arch | "Rebuild the fallen arch" | |
| `River` | stepping stone | "Raise the stepping stones" | step counter |
| `RuneDoor` | rune door | "Break the seal: cast the runes in the order they lit" | "Watch the door"; "Watch the runes first"; "Right rune? The wand did not catch it. Try that spell again" |
| `WardenDark` | fire bowl | "Light the fire bowl" | |
| `WardenShield` | shield | "Break the shadow's shield" | "Wait for the Warden ..." |
| `WardenStone` | stone | "Drive the stone back into its chest" | carry: "Carry the stone to the cracked socket" / "Move the wand: bring the stone into the ring" |
| `WardenHeal` | heart | "Burn the shadow out" | helped: "The heart drinks your light" |

---

## 2. Rules for every new stage

### 2.1 What stays from Act I

No fail state. Every director phase ends on a timer or on an event that is sure to come. A fizzle costs nothing
and never reaches the Arduino. An unknown gesture is reported only once the wand rests. A cast in the last 1.5 s
of a walk is judged on arrival. The help timers run only while a player is present; 45 s with nobody restarts the
quest. N skips, R restarts. Fake mode (mouse and keys 1-4) plays everything.

### 2.2 Help grows with time and with misses (new)

Today help grows only with the time a player is stuck. New, in Acts II-III (decision 6): it also grows with
misses on the current step, whichever gives more help. A miss is a fizzle of kind `NotRecognized`, `WrongSpell`
or `OffTarget`. `Busy` is never a miss.

| Help level (`QuestHelp`) | After misses (new) | After time, Act I (exists) | After time, Acts II-III | What changes |
|---|---|---|---|---|
| (none) | 0 | | | a fizzle shows its hint; an off-target miss widens the aim assist x1.6 (exists) |
| `Hint` | **1** | 20 s | 10 s | the target pulses, the hints take turns. River: the stone rests twice as long. Rune door: the next rune stays lit |
| `AimAnywhere` | **2** | 45 s | 22 s | the pointer counts anywhere, and a near miss counts. River: the stone stays at rest |
| `AnyCast` | **3** | 75 s | 37 s | any recognized gesture, or any failed cast except `lost_tracking`, solves the step |
| solves itself | | 105 s | 52 s | |

- **Swipe-up steps** (the weakest gesture: 13 of 25 recognized) get help one miss earlier: `AimAnywhere` after
  1 miss, `AnyCast` after 2. **At the Warden's heart** a near miss counts from the first cast and `AnyCast`
  comes after 1 miss: the climax must not hang on the recognizer.
- So a player repeats a step at most four times: three for swipe up, two at the heart.
- **Help carries forward,** so a player whose gesture the recognizer handles badly does not start from zero
  each time:
  - Inside a stage, a new step starts one level below the level the last step ended at.
  - If a gesture needed `AimAnywhere` or more earlier in the run, its later steps start at `Hint`, and near
    misses count from their first cast.
  - At the rune door, once `Hint` has held one rune lit, the runes after it stay lit too.
- A helped step shows "The temple lends you its magic" (exists) and does not count as a first-try spell.
- All numbers are data in the stage table (7.1). The live test sets them (9.1).

### 2.3 Steps, carries, reactions and the bridge's timing

- **Between two steps** there is a beat of at least 1.0 s before the next target is live. It covers the bridge's
  0.25 s cooldown and the hand's way back to the chest.
- **A spell cast a moment too early is kept.** A recognized spell that arrives in a step's beat, in a Warden's
  reaction (2.5-3 s) or in the last 1.5 s of a walk (exists) is judged when the next target goes live, with the
  aim forgiven (`ForgiveNextCast`). The one exception is the rune door's first show.
- **Any other cast while nothing is live is `Busy`,** as today: not a miss, and it lets go of the wand's ribbon.
  Its text: on a walk "Wait until you reach the ..." (exists), in a reaction "Wait for the Warden ...", in the
  first rune show "Watch the runes first".
- **During a carry** (plank, Warden's stone) casts are `Busy` without a text, as today. Carrying fires casts:
  moving the wand up 22 cm quickly is a swipe up for the bridge.
- **Nothing depends on `cast_start`.** A movement that starts under 1 s after the last cast is not announced;
  the aim's 2 s window covers it (exists).

### 2.4 Pacing and arm rest

There is no fatigue data yet. The limits are in 7.5; the live tests check them.

- On every walk and in the act break the HUD shows a "lower your wand" icon. A hanging arm sends nothing, so
  lowering it is safe. When the next target goes live, the "ready" cue plays: a rim flash on the target and a
  sound, and after a walk also the words "Raise your wand". Every gesture has to start at the chest.
- There is no time pressure anywhere: no countdown, nothing to dodge, nothing to hold. The Warden's attacks (5)
  need no answer: the player's ward stops them by itself.
- The repeated steps sit on the reliable gestures: circle (25 of 27 recognized) and thrust (21 of 28).

### 2.5 Arduino

- Unchanged: a command goes out only on a success, never on a fizzle; `OFF` on restart, quit and scene change;
  the game is the same on screen without an Arduino.
- New: the rune show (4.4); a flicker when the shadow breaks out (3); the finale at the Warden's heart (5); and
  `QuestArduino` logs each command it sends as `[Quest] arduino <command>`, connected or not, so a log proves
  Unity's side. The Warden's attacks send nothing.
- Unity sends only `FIRE`, `SHIELD`, `LIGHT` and `OFF` until the HWD confirms `HEAL` and `WIN` (7.6). Then two
  strings in the settings asset change.

### 2.6 A time budget for the run (new)

One player must not hold up a queue. The stage table holds each stage's planned live time (`liveSeconds`: the
estimates of section 0 until the live test replaces them). At the start of each stage after Act I the director
compares the run with the plan. If the run is more than 60 s behind, or has 8 misses, the quick rules hold for
the rest of the run:

1. Every stage still to come needs one step only. Its other webs, stones or runes solve themselves as part of
   the effect.
2. The help times drop to 0.3 of Act I's: 6 / 13 / 22 / 31 s.
3. In the full length, stages of Act II that have not begun are skipped, except the rune door: a fade through
   black with "The shadow will not wait ..." and a jump to the rune door.

The log says `[Quest] budget over (95 s behind, 9 misses): quick rules from RuneDoor`. Both limits are data.
Whoever runs the demo still has N and R.

---

## 3. Act I: the new ending

**Short length:** as today. The crystal's burst is followed by the victory at once. **Medium and full** (the
events named here are new, 7.1):

| Seconds after the Restoration cast succeeds | What happens |
|---|---|
| 0 - 7 | as today: light climbs the crystal, the Arduino pulses six times |
| 7 | `ActEnded(1, true)` in place of the victory. The crystal's burst plays as it does at today's victory. Caption "The crystal wakes." (2 s). The camera pushes in to `Station4_Victory` (6 s), as today |
| 9 - 12.5 | the shadow (dark smoke, two burning eyes) bursts out of the crystal and smothers the light: the restored light falls to 15 %, and the crystal keeps only a faint glow. For a moment it hangs over the dais and faces the player, and its whisper shows as the second caption, until the fade. Then it dives into a crack that splits the floor at the foot of the dais. Arduino: `LIGHT` and `OFF` four times at uneven gaps of 80-200 ms, a flicker that ends dark |
| 13 - 17 | fade to black 0.8 s, title card 2.5 s, fade in 0.8 s. Behind the black: the camera jumps to the next stage's station, the room groups swap (7.3), the moon goes off, `ActStarted(2)` is raised and the new rooms' materials warm up |

There is no walk between the acts. N does nothing during the break; R works.

**Accept when:** the short length passes gate step 6 (8.4); medium and full show no `VICTORY` line after the
crystal; no frame over 33 ms outside the black.

---

## 4. Act II: The Shadow's Trail

The help ladder (2.2) and the done list (9.3) apply to every stage. The tables give what is special. The medium
length plays only 4.4.

**The dead on the trail.** Other wizards followed the shadow down here, and none came back: a skeleton tangled in
the thorns (4.1), a broken wand on the tunnel floor beyond the webs. Optional, so that the medium length shows
the dead too: a wizard slumped against the wall of the gate chamber, the wand still pointing at the door. They
are props: bones, torn cloth and broken wands, no blood; no targets, off the paths, inside the room budgets
(7.5), and the first thing LEVEL drops if it runs short.

### 4.1 Thorn tunnel (`Thorns`): Ignite x 2

| | |
|---|---|
| Goal | Burn the webs of thorns that choke the tunnel. A dead wizard hangs in the thorns beside the last web: bones in a rotted robe, the wand arm still raised. Tries: repetition, the same gesture again at once |
| Spell | Ignite (thrust), two steps. LEVEL builds three webs; with two steps the nearest is already burnt through |
| Targets, aim | `ThornWeb1..3` across the tunnel, 3, 5 and 7 m ahead, shifted a little left and right. Only the front web is live; burning it shows the next. Aim radius 1.0 m |
| On success | the web catches fire where the wand pointed and burns outward in 1.0 s (embers, crackle). After the last web (2.0 s) the fire runs along the thorns on the walls and lights the tunnel, and the dead wizard with it. Then the walk |
| Arduino | `FIRE` at each web, `OFF` after 1 s |
| Autopilot | two casts. Mistakes run: one cast beside the last web |
| Accept when | the `spell Ignite on ThornWeb<n>` lines come in order; a spell cast during a burn is kept for the next web |

### 4.2 Fallen arch (`Arch`): Restoration

| | |
|---|---|
| Goal | An arch of the tunnel has fallen and its stones block the way. Put it back. Tries: nothing new (one cast like the crystal's), so it is the first to be cut |
| Spell | Restoration (swipe up), one step |
| Target, aim | `FallenArch`, the heap of stones 6 m ahead. Aim radius 1.6 m |
| On success | over 3.5 s the stones rise from the heap and fly back into the arch one by one, each with a knock and a teal trail; then the dust settles. It is the barrier's break played backwards. Then the walk under the arch |
| Help | swipe-up thresholds (2.2) |
| Arduino | `LIGHT` x 4 pulses over 3.5 s (or `HEAL`) |
| Autopilot | one cast. Stuck run: one failed cast, then a near miss solves it |
| Accept when | every stone ends within 5 cm of its built pose; no stone crosses the camera; the way under the arch is 0.4 m clear |

### 4.3 Dark river (`River`): Levitation x 2

| | |
|---|---|
| Goal | Cross the black river on its sunken stepping stones. Something large moves under the surface and drags the stones about: a bulge and a wake on the opaque water that pass under the live stone as it glides (FX; no creature model, and it never comes out). Tries: a moving target, timing the cast |
| Spell | Levitation (circle), two steps, near to far. LEVEL builds three stones; with two steps the nearest already stands |
| Targets, aim | `RiverStone1..3` glow just under the water. The live stone glides sideways to a new spot in 1.5-2 s, at most 1.5 m from its place in the line, then rests for 3 s and glows brighter. The player casts while it rests. It also waits when a cast begins, for up to 4 s, but nothing relies on that. At `Hint` it rests 6 s; at `AimAnywhere` it stays at rest. Aim radius 0.7 m |
| On success | the stone rises out of the water in 1.2 s (drips, ripples, a low hum), glides to its place and locks with a knock (1.0 s). There is no carry: it goes by itself. After the last: the walk over the stones |
| Arduino | `SHIELD` at each stone, `OFF` after 1 s |
| Autopilot | waits for a rest, glides onto the stone and casts. Mistakes run: one unknown gesture at the last stone |
| Accept when | a spell begun while the stone rests succeeds even if its result comes 2 s later, when the stone has moved on; in the second live test a player who waits for a rest hits 8 times in 10 before any help |

### 4.4 Rune door (`RuneDoor`): three spells in order

| | |
|---|---|
| Goal | Break the shadow's seal on the door: three runes, which the door repeats in the order they were set. Cast them in that order. Black smoke seeps from the door's seams until it opens. Tries: a sequence, shown on the hardware and on screen at once |
| Spells | Ignite (thrust), Levitation (circle), Disintegration (zigzag), each once, in a random order. Restoration is not in it (decision 4) |
| Target, aim | the door, 6.5 m ahead, 3.2 x 4.2 m, aim radius 2.4 m. Aiming hardly matters here; the order does |
| The show | 1.0 s after arrival, with the line "Watch the door". The three rune stones light up one after the other, 1.0 s each, 0.25 s apart, each **in its LED's colour** (red, blue, yellow) with its gesture icon. **The Arduino lights the matching LED with its tone**, and the game plays the same three notes (220, 523, 880 Hz). A cast before the show ends is `Busy` |
| After the show | default (decision 5): the runes stay lit, numbered 1-2-3, and the next one pulses. Memory mode (data): they go dim and the card shows three empty slots |
| Right spell | its rune locks bright, its slot fills with the gesture icon and the spell's name, its note plays; a 1.0 s beat. After the third the seal breaks: the smoke is drawn back through the seams and the door grinds open on a dark hall (2.5 s). Then the walk |
| Wrong spell | a fizzle and the usual hint ("That was Levitation." and how to cast the next rune). The next rune and its LED flash; in memory mode the runes still to come play once more first. **Progress is kept** |
| Failed or unknown gesture | a fizzle with "Right rune? The wand did not catch it. Try that spell again". **Never a replay, never a reset:** about one ordinary movement in six gives a failed cast |
| Replays | after 12 s without progress the runes still to come play again on the door and the LEDs. A replay never blocks a cast, and none starts while a gesture is under way (a cast begun without a result yet, or the wand faster than `fizzleStillSpeed` in the last 2 s) |
| Help | the ladder runs per step. At `Hint` the next rune stays lit and pulses, and so do the ones after it (2.2) |
| Arduino | show and replay: each rune's command when it lights, `OFF` 0.8 s later. Right step: its command for 0.6 s. Door open: `FIRE`, `SHIELD`, `LIGHT` 0.2 s apart, then `OFF` |
| Autopilot | waits for the show, reads the order from the director and casts it. Mistakes run: a wrong spell at step 2 (the step must not change) and a right spell whose result arrives during a replay (it must succeed) |
| Accept when | the self test finds all six orders; `-quest-sequence` forces one; a wrong spell never lowers the step; a failed cast never replays; with no Arduino nothing differs on screen; each rune's colour on screen matches its LED; on video, LED and rune light up within 0.1 s of each other; a first-time player names the same order from the door alone and from the box alone |

---

## 5. Act III: The Shadow Warden

One station, four Warden phases. Each is a stage of its own, and the camera stays where it is. Help times are as
in Act II.

- **Entering:** when the walk through the rune door starts, `ActStarted(3)` is raised. The torchlight dies, the
  caption "The Shadow Warden" shows, and a slow heartbeat starts. On arrival two eyes open in the dark, high
  above the player.
- **Between phases** the Warden reacts for 2.5-3 s. The next phase's card and gesture icon come up when the
  reaction starts, a spell cast during it is kept (2.3), and the "ready" cue (2.4) marks the moment the target
  goes live.
- **The Warden is hostile. It attacks twice, each time inside a reaction:** a lash of shadow after the fire
  bowl, a thrown stone after the shield. Never while a target is live, during a carry or at the heart.
- **An attack cannot hurt or fail the player.** It ends on the player's ward: a ring of light flashes where it
  hits (at most 2 m across, 0.4 s) and the screen shakes (at most 4 cm, 0.4 s; FX adds it on top of the
  station's pose). Both are over before the "ready" cue. No damage, no miss, no fizzle, no Arduino command, and
  nothing the player must do: an attack that had to be answered with a gesture would punish the player for the
  recognizer's misses (1).
- **Nothing reaches the camera.** The thrown stone stops about 1.5 m before it (notes below the table).
- **It builds up.** The heartbeat quickens with each phase (60, 80, 100, 120 beats a minute) and stops when the
  shadow is burnt out. The smoke is thinner and the eyes are dimmer after each phase.

| | 5.1 Dark (`WardenDark`) | 5.2 Shield (`WardenShield`) | 5.3 Stone (`WardenStone`) | 5.4 Heart (`WardenHeal`) |
|---|---|---|---|---|
| Spell | Ignite (thrust) | Disintegration (zigzag) | Levitation (circle), then a carry | Restoration (swipe up) |
| Target, aim | `WardenBrazier`, a cold fire bowl left of centre, 5.5 m ahead. Its rim glows faintly from the start. Radius 0.8 m | `WardenShield`, a round shield of shadow, 4 x 4 m (smaller than the barrier), aimed at like the barrier. Radius 2.0 m | `WardenStone`, the thrown block, hanging on the ward about 1.5 m before the camera, left of centre, glowing. Radius 1.0 m, which this close covers most of the view: aiming hardly matters here | `WardenHeart`, the dull shard in the split chest, wound in shadow. Radius 1.3 m |
| On success | 2.5 s: the bowl catches, the wall braziers catch one after another, and the Warden stands revealed. It turns its head to the player | 2.2 s: cracks run from the aim point, the shield bursts into shards that fade; the smoke thins and the Warden staggers | 1.2 s catch: the stone lifts off the ward and swings out to the carry plane, then follows the wand like the plank. Held for 0.25 s in the drop zone, the cracked socket in the chest, it is driven in (0.5 s). The blow splits the chest along the crack and bares the heart; the Warden sags (2.0 s) | 6 s, an effect of its own: light catches in the heart and burns outward through the joints between the blocks, and the shadow writhes. At 5 s it is burnt out of the stone in one burst and is gone. The stone is left pale and cracked, the runes glow teal, the hall's light returns |
| Reaction after it | 2.5 s, the first attack: a lash of shadow crosses the hall and breaks on the player's ward (flash, shake, caption "Your ward holds."). What is left of it gathers into a shield in front of the Warden | 3.0 s, the second attack: the Warden tears a block out of its own chest and hurls it at the player. The ward flashes and stops it in mid-air about 1.5 m before the camera (shake). It hangs there and glows; the socket it left is cracked and glows too | none: the Warden is broken open and does not strike again | none: the dawn follows (5.5) |
| Special help | | | none for the throw: the ward always stops it. Carry: the zone grows from 3 to 10 s, the stone is pulled in from 8 to 16 s and goes by itself at 20 s. At `Hint` the socket pulses | a near miss counts from the first cast; `AnyCast` after 1 miss (2.2). A helped cast shows "The heart drinks your light" |
| Arduino | `FIRE` | `LIGHT` | `SHIELD` at the catch and again when the stone is driven in. Nothing for the throw | `HEAL` (until it exists: `LIGHT` x 5 pulses). At the burst the finale: `WIN` (until it exists: `FIRE`, `SHIELD`, `LIGHT` twice round, 0.2 s apart, then `OFF`) |
| Autopilot | one cast | one cast. Trouble run: a lost result | waits until the stone hangs still, casts, then glides to the zone over 3 s. Trouble run: the player leaves for 5 s during the carry, and one cast is begun during the throw (it must be kept and catch the stone) | one cast, begun 1 s into the reaction before it (it must count). Stuck run: the phase solves itself |
| Accept when | a new player finds the target in the dark before the first hint | the shield is at most 4 x 4 m; the cracks start where the wand pointed | in every run the thrown stone stops 1.5 m before the camera, and nothing crosses the near clip plane; flash and shake end before the stone goes live; the throw adds no miss and sends no Arduino command; a fast upward carry causes no miss and no hint; the HUD ring marks the socket as it marks the plank's slot | a helped cast plays the same effect as a clean one |

**The thrown stone** (the reaction after 5.2, and 5.3):

- **Time:** the throw fits the 3.0 s reaction the shield already had: 1.2 s to tear the block out (the wind-up:
  the player sees it coming, so it is no jump scare), 0.8 s of flight, 1.0 s for the stop. No estimate changes.
- **It stops about 1.5 m before the camera** and never comes nearer: starting value (-0.5, 1.6, 110.0), with the
  camera at z 108.5. FX moves the block along a fixed curve that ends at that pose, so no frame rate can bring
  it closer. Nothing touches or clips the camera.
- **The target** `WardenStone` stands at that pose from the start, hidden. It is live only once the block hangs
  still. N during the throw puts the block there at once.
- **The view:** the block is at most 0.5 m across and hangs left of centre, so the Warden's chest and the socket
  stay in view. LEVEL may move it under the view rule (7.3), but never nearer than 1.5 m.
- **The carry:** the catch (1.2 s) takes the stone out to `WardenStonePlane` in front of the Warden. From there
  it is the plank's carry (7.2).

### 5.5 Dawn (no cast)

The shadow was all that still held the old stone together. Without it the guardian cannot last.

| Seconds after the heart's effect ends | What happens |
|---|---|
| 0 | `ActEnded(3, false)`. The heartbeat has stopped. The Warden, pale and cracking, sinks low before the player, and its last line shows (3 s). It holds out the light of its heart |
| 3 | the light crosses to the wand and stays in its tip. The Warden falls to dust, block by block (2.5 s), and the great doors behind it grind open (3 s). A valley at dawn lies beyond, and its light floods the hall through the hanging dust. Caption "The temple has a new keeper." (3 s). The camera pushes in 4 m (path 9, 5 s; director phase `Outro`, new) |
| 8 | the camera arrives: `Victory` and `RunFinished`. The end screen follows 1.5 s later |

Sound: wind from the valley and one held chord. The crumbling stays inside the Warden's and the room's budgets
(7.5): the blocks sink and fade, and the dust is one particle burst.

---

## 6. End screen, lengths, switches

### 6.1 End screen (replaces the victory overlay's fixed texts)

Shown in every length, 1.5 s after `Victory`. It holds for `-quest-victory-seconds` (14 s), then the quest
restarts as today.

| Line | Content |
|---|---|
| Title | short: "The crystal's magic is restored" (exists). Medium and full: "The Warden is free" |
| Result, large | `First-try spells 9 of 11` |
| Small | `Time 4:06` |
| Countdown | "A new quest begins in N s" (exists) |

- **First-try spell:** a step solved by the first cast judged on it. A near miss that counted is a first try too.
- **No rank and no best time:** both would reward luck with the recognizer, and a clock makes a waiting queue
  rush its gestures.
- **Time:** from the first cast the player begins in this run to the last success.
- **Log lines** for the report (new): one per stage, `[Quest] done RuneDoor time=41.2 misses=2 helped=0`, and one
  per run, `[Quest] result length=medium time=246.0 steps=11 firstTry=9 helped=1 notRecognized=3 wrongSpell=1 offTarget=0 budget=ok arduino=connected`.

### 6.2 Lengths

The three lengths of section 0 are lists of stages in the stage table. A length runs the stages of its list that
are built, and ends with the end screen after the last one. So until Act III is built, the medium length ends at
the open rune door ("The seal is broken" / "The shadow waits beyond ...").

### 6.3 New switches and keys

| Switch or key (new) | Does |
|---|---|
| `-quest-length <short/medium/full>` | the length. Default `medium` |
| **F3** | cycles the length for the next run and shows it for 2 s. R starts that run at once |
| `-quest-start-act <2/3>` | testing: the run starts at that act's first stage, as after the act break |
| `-quest-sequence <g,g,g>` | testing: forces the rune order, for example `thrust,circle,zigzag` |
| `-quest-budget <off/over>` | testing: `off` = no time budget (2.6); `over` = the quick rules hold from the first stage after Act I |

All existing switches and keys stay. The fake-mode help line gains "F3 = length".

---

## 7. Technical design

Builders: `QUEST-SPEC.md` sections 5-9 (build methods, contract, ownership, rules for code, compile helper) still
hold, except as changed here. File paths are under `Assets/Quest/`.

### 7.1 The contract is reopened once (step 0)

Why: `QuestSpellEntry` ties each spell to exactly one stage, and `QuestDirector.Judge` calls a cast the wrong
spell when `cast.stage != needed.stage`. `QuestStage` is at once the obstacle, the camera station and the room
ahead. The HUD, the autopilot, `QuestAim`, `QuestTargetGlow`, `QuestLevel.Problems()` and the self test assume
exactly four obstacles.

| File (exists) | Change (all new) |
|---|---|
| `Scripts/Contract/QuestTypes.cs` | `QuestStage` gains `Thorns = 4, Arch = 5, River = 6, RuneDoor = 7, WardenDark = 8, WardenShield = 9, WardenStone = 10, WardenHeal = 11`; `Victory` moves to 12 and stays last. A stage is no longer the station index. New `enum QuestStageKind { Single, Steps, Carry, Sequence }` (`Steps`: Thorns, River. `Carry`: Chasm, WardenStone. `Sequence`: RuneDoor. `Single`: the rest). `QuestCast` gains `int step`. New `QuestActLight { dark, lit, restored }` (three `QuestAmbient`), `QuestCarry { target, slot, plane, planeMin, planeMax, hover }` and `QuestRunResult` |
| `Scripts/Contract/QuestSpellTable.cs` | `QuestSpellEntry` keeps what belongs to the spell (`spell, gesture, displayName, gestureLabel, arduinoCommand, tint`) and gains `ledColor`. New `QuestStageEntry`, one per stage: `stage, act, kind, spell` (the required `QuestSpell`; `None` for the sequence), `steps, station, targetName, objective, stepSeconds, successSeconds, reactSeconds, arduinoPulses, liveSeconds, helpScale`, the three miss thresholds (0 = help by time only), `nearMissFromStart`, and for the sequence `pool` and `staysLit`. The table gains `stages`, the three length lists, `budgetBehindSeconds`, `budgetMisses`, `healCommand`, `winCommand` and the lookup `Stage(stage)`. `ForStage(stage)` stays and returns the spell entry of that stage's spell; `ForGesture` and `For` are unchanged. The `hint` text, which the HUD never shows, goes |
| `Scripts/Contract/QuestEvents.cs` | new state `Act`, `Step`, `Steps`; the events below |
| `Scripts/Contract/QuestLevel.cs` | `TargetsFor(stage)` (in step order) beside `TargetFor(stage)`, which returns the first; the fields of 7.3; `stations` 11, `paths` 10, `rooms` 8; `QuestPath` gains `cut` (path 4: never walked); `ShowRooms(first, last)`; `actLights` (one `QuestActLight` per act; Act I's holds today's three states) and `ApplyLighting(act, lit, restored)`; `carries` (the plank's, from today's plank fields, and the Warden's stone's); `healedLights`, `healedGlows`; `Problems()` checks against the stage table, not fixed counts |
| `Scripts/Contract/QuestTarget.cs` | `step` (index within its stage) and `flatSize` (zero = a sphere; set for the shield and the door, which are aimed at like the barrier) |
| `Scripts/Contract/QuestNames.cs` | the names in 7.3 |
| `Editor/Contract/QuestSceneBuilder.cs`, `QuestGreybox.cs` | `SpellTable()` rewrites `stages` and the other table-level values from the code defaults on every build; only `spells` stays editable in the Inspector. Grey-box versions of rooms 4-7 and of every new target and anchor, so GAMEPLAY and FX can run before LEVEL is done |

**The settings asset.** `Settings/QuestSpells.asset` is created once and never overwritten, and neither
`push-arena.sh` nor `pull-arena.sh` deletes an asset. So step 0 deletes the old asset on the Mac and on the
laptop (it equals the code defaults today, so nothing is lost), and the self test fails if the asset's `stages`
differ from the code defaults or a spell has no `ledColor`. After step 0 the numbers and texts of the stage rows
are the one part of the contract the INTEGRATOR may change: tuning after the live tests, and the effect lengths
FX reports.

| New event | Log line | Raised |
|---|---|---|
| `ActStarted(int act)` | `[Quest] act 2` | act 1 at the start; act 2 behind the act break's black, after the camera jump and the room swap and before the fade-in; act 3 when the walk through the rune door starts |
| `ActEnded(int act, bool questGoesOn)` | `[Quest] act 1 ended` | when the success effect of an act's last stage ends, in every length. In the short length `Victory` follows at once |
| `StepChanged(QuestStage stage, int step, int steps)` | `[Quest] step River 2/2` | when a step's target goes live |
| `StageDone(QuestStage stage, float seconds, int misses, bool helped)` | `[Quest] done ...` (6.1) | when a stage's last step succeeds |
| `SequenceShown(QuestSpell[] order, int show)` | `[Quest] sequence Ignite Levitation Disintegration (show 1)` | at the show and at every replay |
| `RuneLit(int index, QuestSpell spell, float seconds)` | `[Quest] rune 1 Ignite` | for each rune as it lights, so the door, the HUD and the Arduino follow one clock. 0 seconds = it stays lit |
| `CarryStarted(QuestTarget)`, `CarryPlaced(QuestTarget)` | `[Quest] carry WardenStone`, `[Quest] placed WardenStone` | every carry. The plank also still raises `PlankGrabbed` and `PlankPlaced` |
| `RunFinished(QuestRunResult)` | `[Quest] result ...` (6.1) | together with `Victory` |

`Victory` now means "the run is won": it follows the last stage of the chosen length. Its listeners change in
step 0. `QuestCrystalFx` plays its burst at `ActEnded(1)` and stops writing `QuestLighting.Restored` after it
(today it moves on only at `Victory`). `QuestHud` takes its end texts by length. `QuestArduino` repeats the last
command at `Victory` only in the short length. The director reports the push-in's arrival with the station's own
index (4, or 10 at the dawn), not with `(int)QuestStage.Victory`.

### 7.2 GAMEPLAY

| Script | Change |
|---|---|
| `QuestDirector` | `Judge` compares the cast's spell with the step's required spell. What follows a success is decided by the stage's kind, not by a `switch` over stages: the next step; a carry (`Steering`, `Placing` as today); a reaction, not a walk, if the next stage is at the same station; an act break, the dawn or the victory after an act's last stage. New phases: `Interlude` (the act break: push-in, fade, jump, `ShowRooms`, `ActStarted`, fade in), `Showing` (the first rune show), `Reacting` (2.3) and `Outro` (5.5). `HelpAt` also takes the miss count and the level the step starts at. The run budget (2.6). `Skip()` also ends a show, solves one step and snaps any carried object |
| `QuestSequence` (new) | pure logic: makes the order from the pool, says right or wrong, never resets |
| `PlankController` | reads its target, slot, plane, bounds and hover height from a `QuestCarry`, and its help times from its own fields. One instance for the plank with today's values, one for the Warden's stone. `PlaneGoal` is reused |
| `QuestDrift` (new) | moves the live river stone: glide, then rest; the rest's length follows the help level; it waits up to 4 s after `CastBegan` |
| `QuestAim` | takes every target from `QuestLevel` (today four are hard-coded in `Start()`); flat targets through `flatSize`; when it latches it also remembers whether the pointer was on the target |
| `QuestHud`, `QuestHudBuilder` | texts and tints from the stage table. The pips show the stages of the current act that this run plays (one to four), with the act's name beside them. A step counter on the card. Three rune slots. The title card and the captions. The wand cues (2.4). Carry texts and the drop-zone ring for either carry (today the ring reads the plank's controller only). The end screen |
| `QuestRunStats` (new), `QuestRun` (new, static) | count casts, misses and times and build the result; the chosen length survives the scene reload that a restart is |
| `QuestArduino` | pulses from the stage entry; the rune show from `RuneLit`; the flicker (3); the finale (5); the log line. Never more than 8 commands in a second |
| `QuestAutopilot` | loops over the run's stages by kind, not over four fixed stages; the new cases named in sections 4 and 5 |
| `QuestCommandLine`, `QuestKeys` | 6.3 |

### 7.3 LEVEL

The new rooms continue along +z beyond the sanctum (which ends at z 54) and do not touch it: the act break is a
cut. Every floor is at y = 0, as in Act I. Act I shows its rooms as today and never beyond room 3. Behind the
act break's black, rooms 0-3 switch off and the new rooms switch on, and they stay on to the end (medium length:
rooms 6-7 only).

| Room (new) | z | Shape | Point lights, at most | Contents |
|---|---|---|---|---|
| `Room4_Tunnel` | 60-80 | rock-cut tunnel, half width 2.5, crown 4.5 | 5 | thorn webs at z 64.5, 66.5, 68.5; thorns along the walls; the fallen arch and its heap at z 76; the remains (4) |
| `Room5_River` | 80-96 | cave, half width 7, height 8 | 6 | near bank; the river from z 86 to 94, its water 0.5 m below the floor, flowing across; far bank. The stones' tops are level with the banks |
| `Room6_Gate` | 96-104 | chamber, half width 4, height 6 | 3 | the rune door in the end wall at z 103, 3.2 x 4.2 m, with three rune stones at y 2.0; optional remains (4) |
| `Room7_Warden` | 104-132 | hall, half width 8, height 9 | 9 | the fire bowl, the Warden's place at z 119.5, wall braziers, the great doors at z 130, the valley backdrop (opaque, emissive) at z 146 |

| # | Station (5-10 new) | Position | Pitch, down + | Looks at | Path to it |
|---|---|---|---|---|---|
| 5 | `Station5_Thorns` | (0, 1.62, 61.5) | 2 | the webs | the cut (path 4) |
| 6 | `Station6_Arch` | (0, 1.62, 70.0) | -2 | the heap and the arch at z 76 | 4.5 s |
| 7 | `Station7_River` | (0, 1.62, 82.0) | 13 | the stones' places at z 87.5, 90, 92.5 | 6.0 s, under the arch |
| 8 | `Station8_RuneDoor` | (0, 1.62, 96.5) | -4 | the door | 6.0 s, over the stones |
| 9 | `Station9_Warden` | (0, 1.62, 108.5) | -3 | the Warden at (0, 0, 119.5), socket and heart at y 2.6; fire bowl (-1.8, 1.4, 114); the thrown stone where the ward holds it (-0.5, 1.6, 110.0); shield at z 117 | 6.5 s, through the door |
| 10 | `Station10_Dawn` | (0, 1.62, 112.5) | -5 | the great doors | 5.0 s push-in |

These are starting values. LEVEL may move a station or a target by up to 1.5 m to meet the view rule: the target
and its marker sit below the HUD card, above the lower third and under viewport y 0.62. LEVEL reports the final
numbers. The cut jumps to the station of the run's next stage: `Station5_Thorns` in the full length,
`Station8_RuneDoor` in the medium.

| Stage | Targets (`QuestTarget.id`, new) | Anchors (new) |
|---|---|---|
| `Thorns` | `ThornWeb1`, `2`, `3` | |
| `Arch` | `FallenArch` | `ArchStones` (parent of 12-16 stones at their built poses), `ArchRubble` (where they lie before) |
| `River` | `RiverStone1`, `2`, `3` | `RiverSlot1`, `2`, `3` |
| `RuneDoor` | `RuneDoor` | `RuneStone1`, `2`, `3`; `RuneDoorLeaves` |
| `WardenDark` | `WardenBrazier` | `WardenBrazierFlame` |
| `WardenShield` | `WardenShield` | |
| `WardenStone` | `WardenStone` | `WardenStoneSlot`, `WardenStonePlane` |
| `WardenHeal` | `WardenHeart` | `Warden` (FX builds the body here), `DawnDoors`, `DawnLight` |
| Act I's ending | | `ShadowCrack`, on the sanctum floor at the foot of the dais, in view from `Station4_Victory` |

Rules for the new rooms:

- **Same pipeline and style:** meshes in new files `QuestLevelMeshes.Tunnel.cs`, `.River.cs`, `.Gate.cs`,
  `.Warden.cs`; layout numbers in `QuestLevelLayout.cs`; lights in `QuestLevelLighting.cs`; rooms, stations and
  tour shots in `QuestLevelBuilder*.cs`. Build order: gate chamber, Warden's hall, river cave, tunnel.
- **A stage that is cut is not built at all:** no row, no station, no room. The path before it leads on to the
  next station that exists.
- **Light:** no shadow casters; painted shadows, blob shadows and ambient occlusion as in Act I. `LogBudget`
  counts each room group (0-3 and 4-7) against the cap of 28.
- **Ambient light and fog** are LEVEL's per act (`actLights`). Act II has one state. Act III needs three: dark,
  with fog thin enough to show the bowl's rim and the eyes; lit by fire; and restored, once the shadow is burnt
  out, with a fog density of at most 0.014, so that three quarters of the valley backdrop 37.5 m away comes
  through (Act I's dark fog, 0.050, would hide 97 % of it).
- **Colour grades** stay zones along z (`QuestLevelLightGrade.cs`, `QuestLightGrade`): tunnel, river, gate, and
  the Warden's hall in its three states. `QuestLightWhen` gains `Lit` and `Healed`.
- **Nothing transparent larger than the barrier:** the water is opaque, the thorn webs are cutout, the shield is
  4 x 4 m, the ward's flash is a ring at most 2 m across.
- **Far clip 45 m:** from `Station9_Warden` the doors are 21.5 m away, the backdrop 37.5 m.
- **Paths** as in Act I: no turn over 10 degrees, no roll, 0.4 m clear of everything.
- **Tour shots (new):** tunnel-thorns, tunnel-burnt, arch-fallen, arch-rebuilt, river, river-stones, rune-door,
  rune-door-open, warden-dark, warden-lit, warden-shield, warden-healed, dawn.

### 7.4 FX

- **Effects must follow the target, not the spell kind** (step 0). `QuestIgniteFx`, `QuestLevitationFx`,
  `QuestBarrierFx` and `QuestCrystalFx` react to "their" spell today. `QuestLevitationFx` has no guard at all, so
  a second Levitation would replay the plank's effect.
- **The carry's effects serve either carry** (step 0). `QuestLevitationFx` (tether, landing), `QuestPlankAura`
  and `QuestPlankMarker` read `level.plank*` today. They follow `CarryStarted` and `CarryPlaced` and take target,
  slot and size from the `QuestCarry`.
- **`QuestLighting`:** `lit` and `restored` stay the only two values, now per act. `Restored` has one writer per
  act.

| Moment | Change |
|---|---|
| Ignite at the lantern; Restoration at the crystal | as today (`QuestCrystalFx` writes `restored` until `ActEnded(1)`) |
| the shadow breaks out (medium, full) | `restored` falls to 0.15 in 3.5 s (`QuestShadowFx`) |
| `ActStarted(2)`, behind the black | Act II's states, `lit` 1, `restored` 0. The moon (`RenderSettings.sun`) goes off: the new rooms are underground. The second warm-up pass |
| `ActStarted(3)`, the walk through the door | Act III's states; `lit` falls to 0 over the walk |
| `WardenDark` solved | `lit` rises to 1 |
| `WardenHeal` solved | `restored` rises to 1; `healedLights` and `healedGlows` fade in (`QuestWardenFx`) |
| the dawn's push-in starts | `DawnLight` fades in |
| Ignite and Restoration in Act II | nothing global |

- **`QuestTargetGlow`** takes its targets from the level. `QuestHudSkinTint` and `QuestWandLook` take the tint of
  the current step's spell (the sequence: of the next rune, or neutral in memory mode).
- **New effect scripts,** one per stage: `QuestThornFx`, `QuestArchFx`, `QuestRiverFx` (also the wake of what
  moves under the water), `QuestRuneDoorFx`, `QuestShadowFx` (Act I's ending), `QuestWardenFx` (body, four phases,
  the two attacks, the ward's flash and the shake, the burning-out), `QuestDawnFx` (the light handed over, the
  crumbling, the doors). The Warden's body is built by a new editor script `QuestWardenModel.cs`, as
  `QuestWandModel.cs` builds the wand.
- **Sound** (new entries in `QuestSfx` and `QuestLoop`, made by `QuestSynth`): thorn burn, stone knock, splash,
  stone rise, three rune notes at 220, 523 and 880 Hz, door grind, shadow tear, shadow whisper (wordless), shadow
  lash, ward hit, shield up, stone torn out, stone thrown, stone driven in, burn rise, burn burst, the Warden's
  last breath (wordless), crumble, dawn chord, the "ready" cue; loops for the river, the Warden's drone and its
  heartbeat (four tempos). `QuestTravelFx`: wet stone on the stepping stones.
- **Warm-up:** `QuestFxBuilder` warms at most 60 materials behind the start fade, and rooms come first. The new
  rooms' and effects' materials go into a second list, warmed behind the act break's black at `ActStarted(2)`.
- **`-quest-fx-demo`** also plays the new stages.

### 7.5 Budgets

| What | Budget | Today |
|---|---|---|
| Frame rate with the Kinect running, 1280 x 720, MX150 | at least 50 fps | not measured with the sensor; 153 fps average, 109 fps 1 % low without it |
| Every 5 s autopilot window and tour shot, old and new, without the Kinect; the median of 3 runs | at least 100 fps average, 75 fps 1 % low | Act I windows: 122-182 average, 96-142 1 % low |
| Point lights | at most 28 per room group, 9 per room, 3 far ones (range over 10 m) per room | 28 in Act I; 23 planned in rooms 4-7 |
| Rooms 4-7 together | at most 110 renderers and 120 000 triangles; 12 architecture renderers per room | Act I: 129 renderers, 225 000 triangles |
| The Warden | at most 12 renderers, 8 000 triangles | |
| Particles per room | dust 200, embers 60, mist 16 | same |
| Slowest frame outside black | 33 ms | 13.4 ms |
| Required casts | 16 full (thrust 5, circle 5, zigzag 3, swipe up 3), 11 medium (3, 3, 3, 2), 4 short | 4 |
| Gestures a player makes at today's recognition rates | about 22 full, about 15 medium, before help | about 6 |
| Steps per stage | at most 3 | 1 |
| Rest | at least 4 s after each stage (the walk), 10 s at the act break, 2.5-3 s between Warden phases | 5.5-6.5 s walks |
| Arm held out in a carry | the stone places itself after 20 s | the plank after 28 s |

Never render at 1080p: it starves the Kinect. If the frame rate is short: first ambient occlusion off (an existing
fallback in `QuestLevelRenderer.cs`), then fewer particles, then hide the rooms behind the player.

### 7.6 The Arduino's protocol

`kinect/PROTOCOL.md` covers only bridge to Unity. This is what Unity (`ArduinoLink`, `QuestArduino`) relies on,
as documented in `ArduinoLink.cs`, and it is the acceptance test for any change to the sketch. Once the team
accepts it, it moves to a file of its own, `kinect/ARDUINO.md` (new).

| Command | LED | Sound | |
|---|---|---|---|
| `FIRE` | red | 220 Hz | exists |
| `SHIELD` | blue | 523 Hz | exists |
| `LIGHT` | yellow | 880 Hz | exists |
| `OFF` | all off | none | exists |
| `HEAL` | green | a rising tone, at most 1 s | new |
| `WIN` | a show on all LEDs, at most 3 s | a short tune | new |

- 9600 baud, one command per line. An LED stays on until the next command.
- **Every command, `OFF` included, is answered with `Spell cast: <COMMAND>`.** The game finds the board by
  sending `OFF` and accepts only an answer that starts with "Spell cast". A sketch that answers differently is
  reported as `no Arduino found`, and the LEDs stay dark without any other sign.
- **The sketch never waits longer than 50 ms.** `HEAL` and `WIN` run on `millis()`, and any new command ends a
  running show at once, so an `OFF` is always obeyed.
- Unity sends at most 8 commands in a second (`ArduinoLink` holds at most 8 waiting).
- **Test after a sketch change:** in the Serial Monitor every command answers as above, and `OFF` typed during
  `WIN` ends it within 0.1 s. Then, with the monitor closed, the game's `Player.log` says
  `connected to the wizard Arduino on COM<n>`.

### 7.7 Test tools to extend

| Tool (exists) | Change |
|---|---|
| `QuestGameplaySelfTest` | replace "no other obstacle uses the gesture" by checks of the stage table (and that the asset equals the code defaults); add cases for `Judge` with a reused spell, `HelpAt` with misses and with help carried forward, `QuestSequence` (all six orders, never a reset), the budget, the result numbers, the second carry |
| `QuestAutopilot`, `Tools/capture-quest.ps1`, `Tools/capture-quest.sh` | runs per length; `TimeoutSec` from 300 to 900 in both files (the `.sh` has its own 300 for `fake-quest`). With a board connected, the capture fails unless every `[Quest] arduino X` line has its `[ArduinoLink] <- Spell cast: X` line, in the same order |
| `Tools/fake-quest.ps1` | today's script runs unchanged with `-quest-length short`; a second part plays from the rune door with keys, using `-quest-start-act 2` and `-quest-sequence` |
| `QuestLevelTour` and the shot list in `QuestLevelBuilder` | the new shots (7.3) |
| `QuestFxDemo` | the new stages |

---

## 8. Build plan

### 8.1 Step 0: one builder, before anything runs in parallel

First record today's reference logs: the autopilot's plain, mistakes, trouble and stuck runs and `fake-quest`.
Then make the contract changes of 7.1 and fix every place that uses them (`Judge`, the HUD's arrays, the
autopilot's loop, `QuestAim`'s target list, the effect filters, the carry's effects, the `Victory` listeners, the
self test), **without changing how Act I plays.**

Done when: `quest-check --all` compiles; the self test passes; the five runs pass with `-quest-length short` and
meet gate step 6 (8.4); the frame-rate budget of 7.5 holds; the grey-box rooms 4-7 load.

### 8.2 Workstreams (in parallel after step 0)

The folder rule of `QUEST-SPEC.md` section 7 holds: a folder named `Level`, `Gameplay` or `Fx` belongs to that
builder; nobody writes into another builder's folder, a `Contract` folder, `Assets/Arena` or `Assets/KinectWand`.
After step 0 the contract is frozen again, except for the stage rows (7.1). A builder that needs more says so in
its report.

| Workstream | Owns | Makes |
|---|---|---|
| **LEVEL** | `Editor/Level/`, `Scripts/Level/`, the generated `Level` asset folders | rooms 4-7, targets, anchors, stations, paths, lights, ambient states, grades, tour shots (7.3) |
| **GAMEPLAY** | `Scripts/Gameplay/`, `Editor/Gameplay/` | 7.2; new files `QuestSequence.cs`, `QuestDrift.cs`, `QuestRunStats.cs`, `QuestRun.cs` |
| **FX** | `Scripts/Fx/`, `Editor/Fx/`, `Shaders/Fx/`, the generated `Fx` asset folders | 7.4; the new effect scripts and `QuestWardenModel.cs` |
| **INTEGRATOR** | `Tools/`, `QUEST-README.md`, `README.md`, the launcher, the stage rows | merge, build, the runs of 9.2, frame rates, tuning, documentation |
| **HARDWARE** (HWD and HWT, by hand) | the sketch (the HWD's repository) and the box | the chain test (9.4); `HEAL`, `WIN` and the box (decision 8) |
| **TESTS** (SWT, by hand) | the live tests | 9.1, 9.5 and gate step 5 |

### 8.3 Sessions

| When | Who | Does | Ends with |
|---|---|---|---|
| Sat 21 Nov | SWD | sends decision 1 to the course staff. Step 0 (one builder) | Act I unchanged (8.1) |
| Sat 21 - Sun 22 | HWD, HWT, SWT, one SWD | chain test (9.4); live test with the box connected (9.1); decisions 2-5 | M2's must; the numbers for 2.2 |
| **Session 1**, night of Sun 22 | builders | Act I's ending and the act break; the gate chamber and the rune door with its LED show; lengths; end screen and log lines | the gate for "Act I + rune door" |
| Mon 23 | team | plays it; the chain test again with the rune door | what M2 shows |
| **Tue 24** | | **M2** | |
| **Session 2**, Wed 25 | builders | the Warden's hall, Act III, the dawn; one critic and polish round for the rune door | the medium length's gate |
| **Session 3**, Fri 27 | builders | critic and polish over the medium length first. Then river, thorns and fallen arch, in that order, as far as the budget goes | the full length's gate, or the cut (8.5) |
| Sat 28, day | SWT, team | second live test (9.5) | data |
| Sat 28, night | builders, half a session | fixes from 9.5: data and bugs only | |
| Sun 29, evening | team | **freeze**; gate step 7 on the frozen build, filmed | |
| Mon 30 | | only fixes a gate demands | **M3 on Tue 1 Dec** |

**Capacity.** Each session is one overnight multi-agent build run with a fixed budget. A session that runs out
is not run again: what is left moves to the next session, and the cut order (8.5) gives way from the bottom.
Step 0 runs on its own before session 1. If it does not finish in time, it opens session 1 and the gate chamber
stays a grey box for M2.

**For the course staff** (decision 1): "Our plan says the prototype focuses on simple gestures and immediate
feedback rather than on graphics or stories. We would like to extend the game from four obstacles to about nine,
reusing the same four gestures in new forms (a sequence shown on the Arduino's LEDs, four spells in a row), each
with immediate feedback on screen and on the hardware. Is that in scope, or should we stop at the current game
and spend the time on hardware and evaluation?"

### 8.4 Gate for each length

1. It compiles (`quest-check --all`) and the self test passes.
2. The autopilot's plain, mistakes, trouble and stuck runs reach `AUTOPILOT DONE` in every length that is built.
3. `fake-quest` passes.
4. Every window meets the budgets of 7.5.
5. A teammate who did not build it plays it through with the Kinect without being told what to do (SWT's step).
6. Act I is unchanged: in the short length, every `[Quest]` line of the reference logs (8.1) appears in the new
   log, in the same order. Lines the reference logs do not have are ignored (for example `act`, `step`, `done`,
   `carry`, `arduino`, `result`).
7. It is played once with the Kinect and the Arduino both connected, and the capture's Arduino check (7.7)
   passes. For M3 this is done on the frozen build and filmed, rune show and finale included.

If a gate is not passed on the morning of a demo, the launcher starts the longest length whose gate is passed
(`-quest-length`).

### 8.5 Cut order

| | Item | If it is not there |
|---|---|---|
| Must | step 0; Act I's ending and the act break; the lengths; the end screen and the log lines | the demo is today's game |
| Must | the rune door with the LED show | the hardware has no job beyond one LED per spell |
| Must | the Warden's four phases and the dawn | the medium length ends at the open rune door |
| Cut third | dark river | |
| Cut second | thorn tunnel | |
| Cut first | fallen arch | |
| Also droppable | the F3 key (the switch stays); the rune door's memory mode; `-quest-start-act` | |

---

## 9. Test plan

### 9.1 Live test before the build (by Sun 22 Nov, about 45 minutes; owner: SWT)

- **Players:** 2-3 who did not record the training data, first of all the two testers (HWT, SWT). All recognition
  numbers so far come from one player.
- **Set-up:** the Kinect and the Arduino box both connected (the chain test is the same weekend).
- **Do:** (1) each plays Act I twice; (2) each casts every gesture ten times in the practice arena (F2); (3) each
  plays Act I three times in a row without a pause (`-quest-victory-seconds 3`). That is 12 casts and three
  carries in about 5 1/2 min: the full quest's time and close to its arm work. After each of the three rounds
  the player rates the effort from 0 to 10 (Borg CR10), and a helper times how long the arm is raised.

| Take from `Player.log`, the status chip and a stopwatch | Used for |
|---|---|
| per gesture: successes against `fizzle NotRecognized` | the thresholds below |
| seconds per stage and per cast | `liveSeconds`, the times in section 0, decision 2, the budget (2.6) |
| frame rate with the sensor running (`-arena-fps-log`; the chip's Kinect rate) | the 50 fps budget, before more rooms are built |
| did each success light the right LED? | the chain; the research plan's physical feedback |
| effort after each round; seconds with the arm raised | decisions 2 and 7 |

| A gesture's first-try rate in the live test | Setting for its steps |
|---|---|
| 70 % or more | as in 2.2 |
| 50-70 % | help one miss earlier, like swipe up |
| under 50 % | near misses count from the first cast; a stage with several steps of this gesture gets one step |

Three steps at the thorns and the river (decision 7) only if every player rates the third round 4 or lower.

### 9.2 Automatic runs (laptop, no Kinect needed)

| Run | Expect | About |
|---|---|---|
| short: plain, mistakes, trouble, stuck | gate step 6 | 1:05-1:20, as today |
| medium, plain | nine `stage` lines in order; `result ... steps=11 firstTry=11` | 2:40 |
| full, plain | twelve `stage` lines in order; `result ... steps=16 firstTry=16` | 3:30 |
| full, mistakes | the mistakes of sections 4-5 give their fizzle lines; the rune door keeps its step; a right spell lands during a replay | 4:00 |
| full, trouble | player away during both carries, lost results, a sensor stall, a spell cast in a Warden's reaction: still `AUTOPILOT DONE` | 4:30 |
| full, stuck (help times x 0.2), with `-quest-budget off` | every help level by time and by misses, one self-solve, help carried forward; no stage lasts over 60 s | 5:30 |
| medium, plain, with `-quest-budget over` | the quick rules: a `budget over` line, then one rune at the door | 2:30 |
| `fake-quest`, both parts | the expected `[Quest]` lines | |
| level tour | every new shot saved, with its frame rate | |

Until the full length's stages exist, the full runs are medium runs. The times are estimates from the autopilot's
own timing (about 5 s per cast).

### 9.3 Done list for every new stage

1. It can be solved with the Kinect, in fake mode and by the autopilot.
2. N skips every one of its phases; R restarts from any of them.
3. With no input at all it ends by itself (time ladder), and with nobody there the quest restarts after 45 s.
4. Every beat writes its `[Quest]` line.
5. The target and its marker stay inside the view rule (7.3).
6. Arduino: at most 8 commands a second, nothing on a fizzle, `OFF` within 3 s of the last command.
7. It meets the frame-rate budget (7.5).

### 9.4 Hardware chain checklist (by Sun 22 Nov; owners: HWD and HWT, with one SWD for the laptop)

Book the slot today: place ______, time ______, who brings the board ______.

1. Arduino plugged into the game laptop, the Arduino IDE's Serial Monitor closed (only one program can hold the
   port).
2. Start the game with the launcher. `Player.log` says `[ArduinoLink] connected to the wizard Arduino on COM<n>`.
3. Play Act I with the Kinect. For each spell the LED and tone match: Ignite red, Levitation blue,
   Disintegration yellow, Restoration yellow pulsing six times. The log shows `[ArduinoLink] <- Spell cast: FIRE`
   and so on.
4. A fizzle lights nothing. R, and quitting, switch everything off.
5. Unplug and plug in again: the game reconnects by itself.
6. Film it: this video is M2's evidence. From session 1 on, repeat it with the rune door: the LEDs show the same
   order as the runes.

**If the log still says `no Arduino found`:** is the Serial Monitor closed? Does Device Manager show a COM port
(a clone board needs the CH340 driver)? Does the sketch answer `OFF` with "Spell cast: OFF" in the Serial
Monitor (7.6)? The player's API level is already .NET Framework, which the serial port needs.

**Fallback for M2,** if the board is still not found on the day: show each link by itself. The practice arena
(F2) sends every spell to the board directly; a filmed Serial Monitor session shows the sketch driving the LEDs
and the buzzer; and from step 0 on `Player.log` shows the quest's `[Quest] arduino` lines.

### 9.5 Second live test (Sat 28 Nov, daytime; owner: SWT)

The medium length (and the full, if built) with four or more players who have not played it.

- Take the `done` and `result` lines, where help was given, the effort rating and the time with the arm raised.
  Use them to set the default length and to tune the thresholds one last time.
- **Does the box help?** Half the players play with the box, half with it unplugged. The screen is the same by
  design. Compare the rune door's `done` line (time, misses) between the groups, and ask everyone "Did you notice
  the box?" and "Did it help you with the runes?". With so few players this is an observation for the report,
  not a result.
- **Do the attacks read right?** Watch the Warden's two attacks: does anyone try to dodge or block, cast in a
  hurry, or think they were hit or had failed? An observation for the report, like the box.
- The fix session that night changes data (counts, times, thresholds) and bugs only.

---

## 10. Risks

| Risk | Why it is real | What we do about it |
|---|---|---|
| **Recognition is worse with other players** | every number comes from one player: 78 of 104 casts; swipe up 13 of 25 | live test before the build; help by miss count that carries forward; thresholds are data; swipe up is never in the sequence |
| **The last beat needs the weakest gesture** | the story needs Restoration to burn the shadow out | at the heart a near miss counts from the first cast and any cast after one miss; a helped cast looks the same and gets a story line |
| **An attack reads as something to dodge** | a stone flies at the camera; a new player may flinch, cast in a hurry or think they were hit | attacks only in reactions, with a wind-up; the ward stops everything by itself; a cast during one is kept or `Busy`, never a miss; "Your ward holds."; watched in the second live test (9.5) |
| **The tone misses the room** | it changed on 20 Nov and no player has seen it | dark, not shocking (1); it lives in captions, props and effects, so it can be turned up or down without touching a stage |
| **Arm fatigue** | 11-16 casts where Act I has 4; no data | two steps where three were pitched; the wand cues; the shorter lengths; effort ratings in both live tests |
| **Too long for a queue** | about 4 min in medium, 5 1/2 in full | three lengths and F3; the run's time budget (2.6); the default is set after the live test |
| **Frame rate with the Kinect** | never measured with the sensor running; 1080p already starves it | measured in the live test; budgets per room; Act I's rooms and the moon are off in Acts II-III; three fallbacks |
| **Schedule and build capacity** | 11 days to M3, 4 to M2; three build sessions fit before M3, not more | hardware first; the medium length is the must and is built first; a gate per length; a cut order; freeze two days before M3 |
| **Step 0 breaks Act I** | it touches the contract, the director, the HUD and the effects | no change in behaviour allowed; proven by reference logs (gate step 6) and the frame-rate budget before anything builds on it |
| **Arduino surprises** | no saved log shows the quest with a board; the game finds the board only by its "Spell cast" answer; a show that waits would hold up `OFF` | chain test by Sun 22 with a fallback; the protocol of 7.6 as the test for sketch changes; gate step 7; the game is the same on screen without it |
| **The story drifts from the research plan** | the plan puts gestures and feedback before story | each stage is one gesture with immediate feedback on screen and on the box, and tries one named form of interaction; the `done` and `result` lines and the box comparison give data for the report; decision 1 goes to the staff now |
| **A carry fires swipe up** | moving up 22 cm quickly is a swipe up | casts in a carry are `Busy`, never a miss |
| **Long runs are slow to test** | 3:30 on autopilot where Act I takes 70 s | `-quest-start-act`, the effects reel, the tour shots |

---

## 11. Out of scope

- New gestures, or any change to the bridge, the recognizer or the protocol between bridge and Unity.
- A button on the wand or any other input from the Arduino, unless decision 8 picks it.
- A fail state, health, damage from the Warden's attacks, penalties, a rank, a best time or a leaderboard.
- Blood, gore and jump scares: the tone is dark, not shocking (1).
- Speech or recorded voice; languages other than English.
- Two players; saving progress between runs.
- Starting a test run at any stage: only at an act (`-quest-start-act`).
- Changes to the practice arena, `Assets/Arena` or `Assets/KinectWand`.
- Bringing the stale parts of `QUEST-SPEC.md` up to date (a list exists; it is a separate task).
