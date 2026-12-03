# Reference logs: Act I, the gate step 6 of QUEST-SPEC-ACTS-2-3.md (11.4)

## Since 23 Nov 2026: the Act I part of the medium runs (decision 48, one gesture, one spell)

**The gate moved from short to medium.** The demo plays the full story and short is a hidden test mode (still in the
game; not in `Tools/b2-runs.sh`'s `all`), so gate step 6 now compares **the Act I part of the four medium runs**
(plain, mistakes, trouble, stuck): a medium or full log's `[Quest]` lines from its start up to its `[Quest] act 1
ended` line, with the same line filter as before (the kinds of the dragon storyline ignored, the same
normalisations; `compare-act1.py`'s header). Two additions to the filter, both for medium: `rage` is a new kind (the
rage's order, `[Quest] rage order: ...`, is random per run and logged at the start; a fight plan without the rage logs
none), and the stuck autopilot's `the code door still waits after T s` is normalised (its own clock: 11.1 or 11.2 s).
Since 25 Nov 2026 `fight` is a new kind too: the fight plan in force, `[Quest] fight plan: ...`, logged once at boot
(and `[Quest] fight spec ... refused` for a bad `-quest-fight`; `QuestFightPlan`). A medium log without `[Quest] act 1
ended` fails (it never finished Act I), and a short reference is never compared with a medium log or the other way
round. Medium's Act I has the code door and the young dragon; their own lines (`code`, `keypad`, `dragon`, `attack`,
`ward`) are new kinds and stay ignored, but their `stage`, `spell`, `fizzle`, `hint`, `help`, aim-widened, `skip`,
`camera` and autopilot lines are compared.

**The rule:** the Act I reference changes **only by a team decision, re-recorded deliberately with the substitution
check** below. (It replaces "short's plain and mistakes runs must never change".)

| Folder or file | What it is |
|---|---|
| `act1-medium/` | **the gate's reference**: the four medium runs after decision 48, recorded on 24 Nov 2026 with the substitution check ("Recorded on 24 Nov 2026" below). Gate step 6 of `b2-check.py` compares each medium run's Act I with it (`--strict`); a project without this folder reports the step as `skip` |
| `act1-medium-v0/` | the **before set**: the four medium runs of 23 Nov 2026 before decision 48 (the INTEGRATOR's `b2-runs.sh` "all" in its private copy `integrator`, 20:25-20:44, Mac player, 960 x 540 window; home folders shortened to `~/`, the private copies' folder to `<scratch>`). An earlier integration's recording that day (12:29-12:48) agrees with it line for line after the cut (`--strict`: 33/33, 43/43, 48/48, 64/64), and so do the older medium runs of 22-23 Nov, so it is a stable base |
| `act1-medium-decision-48.txt` | the exact line substitutions of decision 48 per run, the rules of `compare-act1.py --expect` |
| `act1/`, `act1-v0/` | short's references (below): `act1/` from 21 Nov, before decision 48, so short runs no longer match it (the plank and the crystal changed); short has no gate step 6 now, and `act1/` is not re-recorded |

### What decision 48 changes in medium's Act I (`act1-medium-decision-48.txt`)

Lines of the compared kinds only; the ignored ones change too (the crystal's six `arduino LIGHT` become `arduino
FIRE`, on the basic box) but are never read. Checked on 23 Nov 2026 on the decision's code before its integration
(the contract and the gameplay package, in two private copies): seven medium runs (plain, mistakes, trouble and stuck,
then plain, mistakes and stuck again) all pass `--strict` against the expected set, 33/33, 43/43, 48/48 and 64/64.

| Run (Act I lines) | Before (`act1-medium-v0/`) | After decision 48 |
|---|---|---|
| plain (2 of 33) | `spell Levitation on Plank (circle, 0.92)` | `spell Levitation on Plank (swipe_up, 0.92)` |
| | `spell Restoration on Crystal (swipe_up, 0.92)` | `spell Ignite on Crystal (thrust, 0.92)` |
| mistakes (2 of 43) | the same two lines | the same two lines; `fizzle WrongSpell (circle) at Lantern` **stays** (the mistakes autopilot is pinned to the Shield's circle, as `fake-quest.ps1`'s key 2) |
| trouble (2 of 48) | the same two lines | the same two lines |
| stuck (5 of 64: 3 changed, 1 new, 1 gone) | `spell Levitation on Plank (circle, 1.00)` | `spell Levitation on Plank (swipe_up, 1.00)` |
| | `help carried forward: CorridorDragon step 1 starts at Hint (its gesture needed help earlier in the run)` | `hint at CorridorDragon step 1: after 2 s: the hints stay on screen and the attacks come slower` |
| | (none: the crystal's step started at no help) | `help carried forward: Crystal step 1 starts at Hint (its gesture needed help earlier in the run)`, right after the step goes live |
| | `hint at Crystal: after 1 miss: the hints stay on screen and the target pulses` | (gone) |
| | `spell Restoration on Crystal (swipe_up, 1.00)` | `spell Ignite on Crystal (thrust, 1.00)` |

**Why the stuck run's help lines move (help carried forward, per gesture).** `QuestDirector.StartStep` starts a step
at `Hint` when its gesture needed `AimAnywhere` earlier in the run, and the operator's skip at `AimAnywhere` still
counts (StepSolved adds the gesture before it checks the skip). Before decision 48 the chasm was a circle, so the
young dragon's Shield (circle) started at `Hint` ("help carried forward: CorridorDragon step 1 ..."); now the chasm is
a swipe up, the circle needs no help before the young dragon, and its `Hint` comes by time (10 s x the stuck run's
0.2 = "after 2 s"). The sanctum crystal is now a thrust, like the lantern that ended at `AimAnywhere`, so it starts at
`Hint`: `LogHint` prints the carried line once the step is live and no later "hint at Crystal" line. (Its
`AimAnywhere` still comes after 1 miss, so the operator's Enter keeps its 4.2 s.) The young dragon's second step is
unchanged (its circle needed help in step 1).

### Recording `act1-medium/` (the INTEGRATOR, once, after the integration build)

From `kinect/unity/WandArena`, after the contract and packages A-D (and C) of decision 48 have merged, the scene is
built once and `QuestGameplaySelfTest.Run` passes with the four spells:

```bash
X=<scratch>/act1-medium-new                      # any new folder outside the project
# 1. The expected set: the before set with the decision's substitutions. Every rule must say "ok" (each one is
#    counted: it must match exactly as often as it says, inside Act I only).
python3 Tools/reference/compare-act1.py --expect Tools/reference/act1-medium-v0 \
        Tools/reference/act1-medium-decision-48.txt $X/expected
# 2. The four medium runs from the new build, windowed (960 x 540, never --batch: the plank's timing needs 16:9).
#    (add --build if the real project's Mac player is not yet built from the merged code)
Tools/b2-runs.sh real --out $X/runs medium
# 3. THE SUBSTITUTION CHECK: each new run's Act I against the expected set, line for line, nothing extra.
python3 Tools/reference/compare-act1.py --dir $X/runs --reference $X/expected --strict
#    (one pair with both sequences: compare-act1.py $X/expected/stuck.log $X/runs/medium-stuck.log --show)
```

- **Step 3 must say OK for all four.** The expected set differs from the before set in exactly the lines of the
  table (step 1 counted them), so a pass means the new Act I differs from the old one in those lines and in nothing
  else. **If any other line differs, stop:** that is a regression (or a change nobody decided), not part of decision
  48. Find it; do not re-record, and do not widen a substitution to make it pass.
- **Help carried forward is the line to watch:** if a package changed which gesture a stage uses before the
  sanctum, the stuck run's carried lines move again (the table's explanation).
- Then copy the new runs into the reference with the usual path shortening, and check the gate itself:

```bash
mkdir -p Tools/reference/act1-medium
for run in plain mistakes trouble stuck; do
  sed -e "s#$(head -n 1 Tools/.mac-scratch-root)#<scratch>#g" -e "s#$HOME#~#g" $X/runs/medium-$run.log \
      > Tools/reference/act1-medium/$run.log
done
grep -l "$USER" Tools/reference/act1-medium/*.log      # nothing: no home folder left
python3 Tools/reference/compare-act1.py --selftest     # now also runs its cut cases on act1-medium/
python3 Tools/reference/compare-act1.py --dir $X/runs --strict   # OK x 4, against act1-medium/
python3 Tools/b2-check.py medium-stuck $X/runs/medium-stuck.log --timed $X/runs/medium-stuck.timed.log \
        | grep 'gate step 6'                           # ok, no longer skip (and the same for the other three)
```

- Last, write here when and from what the reference was recorded (date, the build, the copy), as for `act1/` below.

### Recorded on 24 Nov 2026 (decision 48, the integration of its contract and packages)

`act1-medium/plain.log`, `mistakes.log`, `trouble.log` and `stuck.log` are the `Player.log` files of the four medium
runs of `Tools/b2-runs.sh <copy> --build all`, recorded on 24 Nov 2026 between 00:19 and 00:44 on the Mac (Mac player,
960 x 540 window, the code 4721), in the integration's private copy `spell-integ`. Its player was built (`--build`:
the scene, then the player) from the decision's whole code: the contract, the gameplay, FX, level (the visible chain)
and tools packages, and the integration's fixes. Before the runs, `Tools/mac-check.sh` on the same code passed
`QuestBuild.SceneOnly`, `QuestShaderCheck.Run`, `QuestGameplaySelfTest.Run` (589 checks, the asset's four spells
among them) and `QuestGameplaySelfTest.RunDragon` (114). Home folders are shortened to `~/`, the private copies' folder
to `<scratch>`. All four runs passed every other check of `b2-check.py` before the copy.

**The substitution check** (the procedure above, step by step):

1. `--expect` on `act1-medium-v0/` with `act1-medium-decision-48.txt`: every rule matched exactly its count (plain 2,
   mistakes 3 (one of them the kept `fizzle WrongSpell (circle) at Lantern`), trouble 2, stuck 5).
2. `compare-act1.py --dir <runs> --reference <expected> --strict`: OK x 4, **33/33, 43/43, 48/48 and 64/64** lines,
   no extra line of a known kind and no line of another old kind.
3. The same lines side by side (the gate's filter, before against new): the new runs differ from `act1-medium-v0/`
   in exactly the lines of the table above and in nothing else: plain 2 lines changed, mistakes 2, trouble 2,
   stuck 5 (3 changed, the carried line at the crystal added, `hint at Crystal: after 1 miss` gone). Each line's
   count is unchanged (33, 43, 48, 64).

**Then the gate itself**, against the installed `act1-medium/`: `compare-act1.py --selftest` OK (124 cases: short's
28, and the 48 cut cases on both `act1-medium-v0/` and `act1-medium/`), `compare-act1.py --dir <runs> --strict` OK x 4,
and `b2-check.py` on each run says `ok gate step 6, Act I against act1-medium/<run>.log (--strict)` (plain 71/71,
mistakes 74/74, trouble 80/80, stuck 76/76 checks).
- A later re-recording after another team decision works the same way: `act1-medium/` becomes the before set (keep
  it as `act1-medium-v1/`), and a new rules file lists that decision's lines.

## Before 23 Nov 2026: short's references (`act1/`, `act1-v0/`; short is a hidden test mode now)

**From 21 to 23 Nov 2026 ("the player does it"):** `act1/` was the gate's reference, `act1-v0/` the four logs as first
recorded (below). Three of them did not change and are byte-identical in both folders: `plain.log`, `mistakes.log`
and `trouble.log` (the short runs of the new rule still passed `--strict` against them: 23/23, 27/27 and 28/28 lines; the
rule "short's plain and mistakes runs must never change" was replaced on 23 Nov 2026, see the top). **`act1/stuck.log` was re-recorded**, because the team decision
"the player does it" changed what a stuck player sees. The differences from `act1-v0/stuck.log`:

| `act1-v0/stuck.log` (the old rule) | `act1/stuck.log` (the player does it) |
|---|---|
| (no line for the Hint level) | each stage's Hint level now has its line: `hint at Lantern: after 4 s: the hints stay on screen and the target pulses` (20 s x 0.2; a new line of an Act I kind, so the old reference could not hold it) |
| Lantern: `help: Lantern solved by a near miss (best thrust) after 9 s` | the stuck player's casts are no near misses now (they cannot do the gesture); after the highest help (the whole screen as aim, 45 s x 0.2 = 9 s) the autopilot waits 15 s x 0.2 = 3 s and presses Enter as the operator: `AUTOPILOT stuck: Lantern still waits after 12.0 s at help AimAnywhere (nothing solved it): Enter as the operator`, `skip Lantern Aiming (operator)`, then the success line |
| Chasm: `help: Chasm solved by any gesture after 15 s: zigzag` (AnyCast) | AnyCast is gone: the same Enter at 12 s (`skip Chasm Aiming (operator)`); the plank is then steered into the zone as before (it never places itself) |
| Barrier: `help: Barrier solved by itself after 21 s` | nothing solves itself: Enter at 12 s (`skip Barrier Aiming (operator)`) |
| Crystal: `AUTOPILOT stuck: casting swipe_up 1.1 s before arriving` and the kept cast's success | the stuck player no longer casts before arriving (nor at all): Hint at 4 s, the whole screen at 9 s, Enter at 12 s |
| `AUTOPILOT stuck: <stage> solved by the help` | `AUTOPILOT stuck: ... Enter as the operator` (the lines of the new autopilot) |

The new log was recorded on 21 Nov 2026 (about 12:00) from everyone's Build 2 files in the INTEGRATOR's private copy
(Mac player, 960 x 540 window), `Tools/b2-runs.sh b2w-integrator short`; home folders shortened to `~/`, the private copy's folder
to `<scratch>`. It also holds lines of the new kinds (`length`, `act`, `step`, `done`, ...), which the comparison
ignores on both sides. Its last `camera arrived 4` races with the quit (below); `compare-act1.py` accepts a new log with or without it,
and a reference without it too. To re-record a reference after a rule change: run `Tools/b2-runs.sh <copy>
short` (windowed), check that the unchanged runs still pass against both folders, copy the changed run's
`short-<run>.log` here with the same path shortening, and write the difference into this table.

`act1/plain.log`, `mistakes.log`, `trouble.log` and `stuck.log` are the `Player.log` files of the autopilot's four
runs of Act I, recorded on 21 Nov 2026 on the Mac from the code of commit `29769dd` (branch `wizard-game`), before
step 0 of `QUEST-SPEC-ACTS-2-3.md` changed anything (section 11.1). Home folders are shortened to `~/`.

They were recorded with a Mac player of the real project, in a 960 x 540 window (16:9, as the laptop's 1280 x 720;
`-batchmode`'s 640 x 480 screen moves the plank's drop zone, see `Tools/mac-run.sh --help`):

```bash
cd kinect/unity/WandArena
Tools/mac-setup.sh --import                    # once: Library, the receiver scripts and their GUIDs
Tools/mac-run.sh real --build --window -- -quest-autopilot    # builds BuildMac/WandArena.app, then the plain run
for run in plain mistakes trouble stuck; do
  extra=""; [ "$run" = plain ] || extra="-quest-autopilot-$run"
  Tools/mac-run.sh real --window --log /tmp/act1-new/$run.log -- -quest-autopilot $extra
done
```

**Gate step 6 as it was until 23 Nov 2026** (11.4, "Act I is unchanged"; since then the medium runs, above): record the same four runs from the new code (in the short length once it
exists: add `-quest-length short`) into a folder and compare:

```bash
mkdir -p /tmp/act1-new    # then the loop above, from the new build
Tools/reference/compare-act1.py --dir /tmp/act1-new --strict # the gate: exit 0 = every reference line is there, in
                                                             # order, and no other line but of the new kinds
Tools/reference/compare-act1.py act1/trouble.log /tmp/act1-new/trouble.log --show   # one pair, both sequences
Tools/reference/compare-act1.py --selftest                   # the tool's own check (injected lines must fail)
```

Use `--strict` for the gate: without it, extra lines (a second `spell`, a `help:` gift in a plain run, an aim widened,
a `skip`, `no path ...`) are only listed. The new kinds (`act`, `length`, `step`, `done`, `carry`, `placed`, `rage`,
`fight`, ...) are ignored either way.

What the comparison ignores and normalises is in the header of `compare-act1.py`. These logs agree line for line
with the laptop's final round-2 logs (`Screenshots/quest/logs/autopilot-mistakes-Player.log` and
`autopilot-trouble-Player.log`, Windows, 1280 x 720). The laptop's older captures of 20 Nov in
`Screenshots/capture/quest-r2*` differ in two ways that came later in round 2: no `test run: listening on 127.0.0.1
only` line yet, and `camera 2 -> 3 (5.5 s)` before the barrier's station moved back to the far ledge (6.2 s now).
The camera's last arrival (`camera arrived 4`) may be missing from any run: it races with the autopilot's quit.
