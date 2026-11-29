#!/usr/bin/env python3
"""Checks one run of Tools/b2-runs.sh (the Build 2 runs of QUEST-SPEC-ACTS-2-3.md 12.2, under THE PLAYER DOES IT)
against what the spec says it must show. INTEGRATOR tool; b2-runs.sh calls it, and it can be run alone on kept logs.

Usage: Tools/b2-check.py <run> <log> [--timed <timed.log>] [--box <fake-box.log>] [--code dddd] [--built]
                         (without --code: the code the log shows, "[Quest] code dddd")
                         [--tour-dir <folder>] [--scale <help scale>] [--any-plan]
       Tools/b2-check.py follow <Player.log> <out> [seconds]   (b2-runs.sh: writes "<seconds>\\t<line>" as the log grows)
       Tools/b2-check.py --selftest                             checks this tool's own plan reading (no log needed)
       Tools/b2-check.py --list                                 this text
Prints one line per check ("ok" / "FAIL" / "skip") and a last line "RUN <run>: PASS|FAIL (n of m checks)".
Exit code 0 = pass.

Runs (the log is the player's Player.log unless named):
  short-plain short-mistakes short-trouble short-stuck
      a hidden test mode since 23 Nov 2026 (not in b2-runs.sh's "all"): short has no code door and no dragon;
      nothing solves itself; stuck: Enter as the operator. No gate step 6: the gate moved to the medium runs (below);
      Tools/reference/act1/ is short's reference from before decision 48.
  medium-plain medium-mistakes medium-trouble medium-stuck medium-budget medium-nokeypad medium-fake
  medium-stuck-nokeypad medium-unplug medium-fakebox
      gate step 6 (plain, mistakes, trouble, stuck): Tools/reference/compare-act1.py --strict compares the run's
      Act I part (its [Quest] lines from the start to "[Quest] act 1 ended") with Tools/reference/act1-medium/<kind>.log
      (recorded by the INTEGRATOR after decision 48, Tools/reference/README.md; "skip" until it exists).
      medium's story: the thirteen stages in order (Lantern, CodeDoor, Chasm, Barrier, CorridorDragon, Crystal,
      GateKey, DragonFire, DragonArmour, DragonDive, DragonRage, DragonPortcullis, FinalCrystal; less any fight phase
      the plan switches off), the acts (act 1, act 1 ended, act 2, rooms act 2, act 3, act 3 ended), a done line per
      stage, each stage's beats (the young dragon, the key, the fight's phases as the logged plan says (below), the
      dawn), VICTORY only at the end, the result line of 7.1 (steps = 8 + the plan's steps: 15 with the demo plan, 24
      with the classic one); nothing solves itself anywhere (no "solved by itself", no "any gesture", the door never
      opens "itself" or "no keypad", no "quick rules", no keypad "**" skip, autoSolved=0); the Arduino at most 8
      commands a second and OFF within 3 s of an effect. Per run:
        plain     keypad (sim) types the code; no fizzle, ward hit or wrong code; firstTry = asked = all steps; wardHits=0
        mistakes  a wrong code and a cleared entry; a ward hit from the first fireball and from the fire's first attack;
                  the zigzag in the young dragon's window; with the dive phase on, its off-target thrust and its rake
                  (a ward hit) and pull-up; with a dive in the rage, a circle at its first dive (a wrong spell), then
                  the thrust
        trouble   keys during the walk, no restart while away, the code's help 40 s after the code; a held and a
                  kept shield; the player away during the key's carry (the key waits: no auto-place); a lost result
                  in the armour; with a slash in the armour, the slash let through until the ward breaks (the
                  knockback, the armour again from step 1); with the dive phase on, a circle in the dive (the brief
                  shield) and a kept thrust; the sensor stall
        stuck     (help times x 0.2, -quest-budget off) help by time and by misses; the code's help; every skip is
                  the operator's Enter, never before the stage's highest help level (Tools: TopHelpSeconds x scale)
        budget    (-quest-budget over) a "[Quest] budget" line for the operator, and nothing else changes
        nokeypad  (-quest-keypad off) the door stays shut 30 s past the code, then the code typed on the keyboard
        fake      (-quest-autopilot-fake -quest-keypad off, 8.7) fake mode: a virtual mouse and the keys 1-4 play all
                  thirteen stages; the code typed on the keyboard at once, no fizzle at the door; code=keyboard
        stuck-nokeypad  (stuck, -quest-keypad off) two wrong codes typed on the keyboard, the code's help, then the
                  operator's Enter (code=skip, keypad=none); the rest as stuck
        unplug    (the fake box pulled mid-stage and plugged back 6 s later) the door stays shut, the box is back and
                  shows the code again, then the keyboard
        fakebox   (the fake box types the code) the probe, real KEY lines, every [Quest] arduino X answered
                  "Spell cast: X" in order (HEAL, WIN, HIT and SHOW X too), the box's "**" skips nothing
  full-plain  -quest-length full plays as medium (thirteen stages) and says once that the Shades are not built
  act2 act3   -quest-start-act 2|3: the jump, then the stages from GateKey (act2) or DragonFire (act3) to the dawn
  act3-classic act3-norage act3-noarmourdive act3-minimal act3-groundveer act3-armourlast act3-firelast
              (b2-runs.sh's "fight" group, 25 Nov 2026) act3 with -quest-fight: the logged plan must be the run's own
              (FIGHT_RUNS below: classic; the rage off; the armour and the dive off; every phase one step, a 1-step
              rage too; a fixed rage s,b,b,s without a dive, which a shuffle could not play; the armour last; the fire
              last): the same base, the phases the run names as written, the others on (so a change of the demo
              preset needs no change here); a run logging classic must log the long fight's spec and health. Then
              the same plan-derived checks
  tour        the level tour (-quest-level-tour): every view saved with its fps, every render check OK
  selftest    the editor log of QuestGameplaySelfTest.Run and QuestDragonCheck.RunSelfTest (mac-check's output)
--built     check only the stages this build plays (the "[Quest] length medium (N stage(s): ...)" line), not all
            thirteen: for the days while Build 2's stages arrive one by one.
--scale     the run's help-time factor for the stuck checks (default 0.2, the stuck autopilot's).
--any-plan  accept any logged fight plan (b2-runs.sh --fight <spec>); without it every run but the act3-* fight runs
            expects the default plan, demo.

The fight (25 Nov 2026: QuestFightPlan, README "Changing the fight"): every count and sequence of the dragon fight comes
from the ONE boot line "[Quest] fight plan: <name> (<canonical spec>) steps <n> health <h1>/<h2>/..", which must come
once, before the length line, in every run that plays the fight (none in short), with no "[Quest] fight spec ...
refused" line. A log without it (from before the fight plan) is checked as the classic plan (3 breaths, 3 plates and 2
slashes, 2 dives, 5 rage attacks, the chain; health 1.00/0.82/0.61/0.43/0.13), so kept logs still check. From the plan:
the stages played (a phase that is off has no stage line), "step X 1/N" (and N/N unless skipped; no other /M), the
answers per letter (b "attack Breath answered", s "attack Swipe answered", p "spell Disintegration on DragonChest", d
"attack Dive answered"), the armour's "plate k of P shatters" then "its last plates shatter", the fire's first wind-up
at the Hint speed (2.4 s a breath, 1.8 s a slash), "attack Dive (4.5 s)" when the plan has a dive, the rage's order
line (the plan's attacks; as written when fixed; a dive last when it has one; none when the rage is off), the health
when each phase begins (the last "[Boss] health" before its first step, within 0.01 of the plan line's), and each
phase's end: "[Quest] dragon: X ends (next Y): <move>" once, its move from the next phase played (before the
portcullis into the gatehouse: veer from the air, take-off-veer from the ground; before the dive: take-off; before the
armour or the rage: stun from the ground, crash-land from the air; a skipped phase may take either of its exit's two),
then that move's lines; a gatehouse exit crashes before the portcullis' stage, is pinned only after its Crashing (no
teleport), and from the ground the walk waits for it under 12 s (QuestDragon.GroundExitHoldSeconds).

Every run: ONE GESTURE, ONE SPELL (decision 48, 23 Nov 2026): every "[Quest] spell <S> on <T> (<g>, " has the one
gesture of <S> (Ignite thrust, Levitation swipe_up, Disintegration zigzag, Shield circle, or the result line's
"shield=" with -quest-shield swipe_side), no "spell Restoration " (retired) and no "[Quest] spell table: two spells
share the gesture" (a stale QuestSpells.asset); the box's command after each spell of the decision (the basic box:
Levitation SHIELD, the crystals FIRE six times; the wizard box, fakebox and unplug: Levitation HEAL and SHOW HEAL).
Every run (phase 3): the title before the quest ("[Title] shown", the start, the prologue's five beats each with the
Keeper's line k02..k06, "[Title] prologue end", "[Title] ended"); medium, full and the acts also the Keeper's holds:
k07 over before "act 2" (the far wall), k08 over before "stage DragonFire" (the dragon waits), k09 over before "stage
FinalCrystal", k10 between "act 3 ended" and "VICTORY"; no Keeper line skipped (nobody pressed Enter at a hold).
The lines it reads are the contract's (QuestEvents' "[Quest] ..." lines, 8.1; "[Title] ..." and "[Narrator] ..." of
phase 3), the gameplay scripts', the autopilot's, ArduinoLink's ("[ArduinoLink] ...") and the fake box's log. Where a line's exact words belong to another
workstream the pattern is loose (named in the check).
"""
import glob
import os
import re
import subprocess
import sys
import tempfile
import time

HERE = os.path.dirname(os.path.abspath(__file__))
COMPARE = os.path.join(HERE, "reference", "compare-act1.py")
REFERENCE = os.path.join(HERE, "reference", "act1-medium")     # gate step 6: the Act I part of the medium runs (23 Nov)

MEDIUM = ["Lantern", "CodeDoor", "Chasm", "Barrier", "CorridorDragon", "Crystal",
          "GateKey", "DragonFire", "DragonArmour", "DragonDive", "DragonRage", "DragonPortcullis", "FinalCrystal"]
SHORT = ["Lantern", "Chasm", "Barrier", "Crystal"]
# The steps of the stages outside the fight (the fight's come from the logged plan: FightPlan below).
STEPS = {"Lantern": 1, "CodeDoor": 0, "Chasm": 1, "Barrier": 1, "CorridorDragon": 2, "Crystal": 1, "GateKey": 1, "FinalCrystal": 1}

# ---- the fight plan (25 Nov 2026: QuestFightPlan.cs, the one place to change the dragon fight; README "Changing the fight")
FIGHT = ["DragonFire", "DragonArmour", "DragonDive", "DragonRage", "DragonPortcullis"]
FIGHT_KEYS = {"fire": "DragonFire", "armour": "DragonArmour", "armor": "DragonArmour", "dive": "DragonDive", "rage": "DragonRage",
              "portcullis": "DragonPortcullis"}
# The classic preset's canonical spec and health at each phase's start (QuestFightPlan.Classic: the long fight of
# 22-24 Nov, frozen: a log without a plan line is checked as it, and a run that logs "classic" must log exactly these).
# The demo's entry only lets a spec name it as its base: what the demo holds is read from each log's plan line, so an
# edit of QuestFightPlan.Demo() needs no change here.
PRESETS = {"demo": "demo,fire=bb,armour=p,dive=d,rage=sd,portcullis=c,variants=ab/cda",
           "classic": "classic,fire=bbb,armour=pspsp,dive=dd,rage=bsdbd,portcullis=c,variants=abdc"}
PRESET_HEALTH = {"classic": [1.00, 0.82, 0.61, 0.43, 0.13]}
DEFAULT_PLAN = "demo"           # QuestFightPlan.DefaultPreset: what a run without -quest-fight plays
# The boot line (QuestFightPlan.LogLine, logged by QuestDirector.Awake when the run plays the fight).
PLAN_LINE = re.compile(r"^\[Quest\] fight plan: (\w+) \(([a-z0-9,.:=_+/-]+)\) steps (\d+) health ([0-9./]+)$")
# b2-runs.sh's "fight" group: each run's own -quest-fight spec, as b2-runs.sh passes it. The plan line must log the
# same base, each phase the run names as written, every phase it does not name on (the presets play all five), and
# a run that names no phase the preset itself (run_spec_problems).
FIGHT_RUNS = {
    "act3-classic": "classic",
    "act3-norage": "demo,rage=off",
    "act3-noarmourdive": "demo,armour=off,dive=off",
    "act3-minimal": "fire=b,armour=off,dive=d,rage=d",
    "act3-groundveer": "demo,dive=off,rage=sbbs.fixed",
    "act3-armourlast": "demo,dive=off,rage=off",
    "act3-firelast": "demo,armour=off,dive=off,rage=off",
}
KIND_OF = {"b": "Breath", "s": "Swipe", "d": "Dive"}
LETTER_OF = {"Breath": "b", "Swipe": "s", "Dive": "d"}
GROUND_WALK_CAP = 12.0          # QuestDragon.GroundExitHoldSeconds: the walk waits at most this long for a gatehouse exit from the ground


class FightPlan:
    """A fight plan as its boot line logs it: the name, the canonical spec, the letters of each phase ("" when it is
    off), the rage's shuffle, the dives' variants, the steps and the health at each played phase's start."""

    def __init__(self, name, spec, steps=None, health=None, logged=True):
        self.name, self.spec, self.logged = name, spec, logged
        self.moves, self.shuffle, self.variants = {}, {}, ""
        items = spec.split(",")
        base = items[0] if items[0] in PRESETS else DEFAULT_PLAN
        self.base = base
        # The base preset's phases first (a canonical spec names every phase anyway), then the spec's items.
        for item in PRESETS[base].split(",")[1:] + [i for i in items if i not in PRESETS]:
            key, _, value = item.partition("=")
            stage = FIGHT_KEYS.get(key)
            if stage:
                letters, _, mode = value.partition(".")
                self.moves[stage] = "" if letters == "off" else letters
                self.shuffle[stage] = letters != "off" and ((mode == "shuffle") if mode else stage == "DragonRage")
            elif key == "variants":
                self.variants = value
            # The knobs (fire.rest, armour.rest, rage.pace, react) change no count or sequence.
        self.played = [s for s in FIGHT if self.moves.get(s)]
        self.steps = sum(len(self.moves[s]) for s in self.played)
        self.logged_steps = self.steps if steps is None else steps
        self.health = list(health) if health is not None else []

    def plays(self, stage):
        return stage in self.played

    def letters(self, stage):
        return self.moves.get(stage, "")

    def count(self, stage):
        return len(self.letters(stage))

    def next_played(self, stage):
        """The next fight phase played after 'stage' ("" = none: QuestFightPlan.NextPlayed's Victory)."""
        later = FIGHT[FIGHT.index(stage) + 1:] if stage in FIGHT else []
        return next((s for s in later if self.plays(s)), "")

    def previous_played(self, stage):
        earlier = FIGHT[:FIGHT.index(stage)] if stage in FIGHT else []
        return next((s for s in reversed(earlier) if self.plays(s)), "")

    def health_at(self, stage):
        i = self.played.index(stage) if stage in self.played else -1
        return self.health[i] if 0 <= i < len(self.health) else None

    def has_dive(self):
        return "d" in self.letters("DragonDive") + self.letters("DragonRage")

    def ends_in_air(self, stage):
        """The dragon is in the air when this phase's last answer lands: the dive phase, a rage whose last is a dive."""
        return stage == "DragonDive" or (stage == "DragonRage" and self.letters(stage).endswith("d"))


def plan_from_line(line):
    m = PLAN_LINE.match(line)
    if not m:
        return None
    name, spec, steps, health = m.groups()
    return FightPlan(name, spec, int(steps), [float(h) for h in health.split("/") if h])


def classic_fallback():
    """The plan of a log from before the fight plan (no boot line): the classic fight, today's numbers."""
    return FightPlan("classic", PRESETS["classic"], 16, PRESET_HEALTH["classic"], logged=False)


def plan_of(lines):
    """(plan, problems): the run's fight plan from its ONE boot line (before the length line), or the classic plan
    when the log has none (a log from before 25 Nov 2026)."""
    found = [(i, line) for i, line in enumerate(lines) if line.startswith("[Quest] fight plan: ")]
    if not found:
        return classic_fallback(), []
    problems = []
    plan = plan_from_line(found[0][1])
    if plan is None:
        return classic_fallback(), ["the plan line does not read: '%s'" % found[0][1][:160]]
    if len(found) > 1:
        problems.append("%d plan lines (want one)" % len(found))
    length = next((i for i, line in enumerate(lines) if line.startswith("[Quest] length ")), -1)
    if length >= 0 and found[0][0] > length:
        problems.append("the plan line comes after the length line")
    if plan.logged_steps != plan.steps:
        problems.append("it says steps %d, its letters make %d" % (plan.logged_steps, plan.steps))
    if len(plan.health) != len(plan.played):
        problems.append("%d health value(s) for %d phase(s) played" % (len(plan.health), len(plan.played)))
    elif plan.health and (abs(plan.health[0] - 1.0) > 1e-6 or any(b >= a for a, b in zip(plan.health, plan.health[1:])) or plan.health[-1] <= 0):
        problems.append("the health does not start at 1.00 and fall strictly above 0")
    return plan, problems


def phase_item(stage, value):
    """A phase's value as the canonical spec writes it: letters, the mode only when it is not the phase's default
    (the rage shuffled, every other phase fixed), or 'off'."""
    letters, _, mode = value.partition(".")
    if letters == "off" or not mode:
        return letters
    default = "shuffle" if stage == "DragonRage" else "fixed"
    return letters if mode == default else letters + "." + mode


def run_spec_problems(run_spec, plan):
    """Why the logged plan is not a run's own -quest-fight spec ([] = it is): the same base, each phase the run names
    as written, every phase it does not name on, any other item of the run in the logged spec, and a run that names
    nothing but its preset plays that preset (by content: the plan's name)."""
    items = run_spec.split(",")
    base = items[0] if items[0] in PRESETS else DEFAULT_PLAN
    logged = plan.spec.split(",")
    problems = []
    if logged[0] != base:
        problems.append("its base is %s, not %s" % (logged[0], base))
    named = {}
    for item in items:
        key, _, value = item.partition("=")
        if key in FIGHT_KEYS:
            named[FIGHT_KEYS[key]] = phase_item(FIGHT_KEYS[key], value)
        elif item not in PRESETS and item not in logged:
            problems.append("no '%s' in it" % item)
    shown = {}
    for item in logged[1:]:
        key, _, value = item.partition("=")
        if key in FIGHT_KEYS:
            shown[FIGHT_KEYS[key]] = phase_item(FIGHT_KEYS[key], value)
    for stage in FIGHT:
        want, got = named.get(stage), shown.get(stage, "off")
        if want is not None and got != want:
            problems.append("%s=%s, not %s" % (stage, got, want))
        elif want is None and got == "off":
            problems.append("%s is off (the run leaves it on)" % stage)
    if len(items) == 1 and items[0] in PRESETS and plan.name != items[0]:
        problems.append("named %s, not the preset %s" % (plan.name, items[0]))
    return problems


def exit_before(nxt):
    """QuestFightPlan.ExitBefore: before the portcullis into the gatehouse, before the dive into the air, else on the ground."""
    return "Gatehouse" if nxt == "DragonPortcullis" else "Air" if nxt == "DragonDive" else "Ground"


EXIT_MOVES = {"Ground": ("stun", "crash-land"), "Air": ("take-off", "circle"), "Gatehouse": ("take-off-veer", "veer")}   # (from the ground, from the air): QuestFightPlan.ExitMove


def rage_order_ok(order):
    """QuestDragon.RageOrderOk over a whole order (its last kept last): no dive first, no attack twice in a row."""
    head, last = order[:-1], order[-1:]
    if not head:
        return True
    if head[0] == "d":
        return False
    if any(a == b for a, b in zip(head, head[1:])):
        return False
    return head[-1] != last[0]


# The one gesture of each story spell (decision 48); the Shield's is the result line's "shield=" (circle by default,
# swipe_side with the test switch -quest-shield swipe_side).
GESTURE_OF = {"Ignite": "thrust", "Levitation": "swipe_up", "Disintegration": "zigzag", "Shield": "circle"}
SPELL_LINE = re.compile(r"^\[Quest\] spell (\S+) on (\S+) \(([^,]*), ")
# The box's command right after a success of the decision's spells ([Quest] arduino X; QuestArduino.SuccessCommand):
# (the spell line, the basic box's, the wizard box's). The key's turn in the lock after "placed GateKey" too.
BOX_AFTER = [(r"^\[Quest\] spell Levitation on Plank ", "SHIELD", "HEAL"),
             (r"^\[Quest\] spell Levitation on GateKey ", "SHIELD", "HEAL"),
             (r"^\[Quest\] placed GateKey$", "SHIELD", "HEAL"),
             (r"^\[Quest\] spell Ignite on Crystal ", "FIRE", "FIRE"),
             (r"^\[Quest\] spell Disintegration on Portcullis ", "LIGHT", "LIGHT"),
             (r"^\[Quest\] spell Ignite on FinalCrystal ", "FIRE", "FIRE")]
# The wizard box's matrix when these stages go live (the spell's SHOW: Levitation's rising arrow is SHOW HEAL).
BOX_SHOW = {"Chasm": "SHOW HEAL", "GateKey": "SHOW HEAL", "Crystal": "SHOW FIRE", "DragonPortcullis": "SHOW LIGHT",
            "FinalCrystal": "SHOW FIRE"}
# The time of each stage's highest help level by time (QuestStageRows.TopHelpSeconds of the row's help set in that
# length; the code door: its code help). THE PLAYER DOES IT: AimAnywhere is the highest level.
TOP_HELP = {"medium": {"Lantern": 45, "CodeDoor": 40, "Chasm": 45, "Barrier": 45, "CorridorDragon": 22, "Crystal": 22,
                       "GateKey": 22, "DragonFire": 22, "DragonArmour": 22, "DragonDive": 22, "DragonRage": 22, "DragonPortcullis": 22,
                       "FinalCrystal": 20},
            "short": {"Lantern": 45, "Chasm": 45, "Barrier": 45, "Crystal": 45}}
STUCK_ENTER = 15.0          # QuestStageRows.StuckEnterSeconds
# The keys of the "[Quest] result" line, in this order (7.1).
RESULT_KEYS = ["length", "time", "steps", "asked", "firstTry", "helped", "autoSolved", "skipped", "wardHits", "wardStrikes",
               "notRecognized", "wrongSpell", "offTarget", "code", "wrongCodes", "keypad", "shield", "budget", "arduino"]
DONE = r"^\[Quest\] done %s time=\d+(\.\d+)? misses=\d+ helped=\d+ wardHits=\d+$"
# THE PLAYER DOES IT: lines that would mean something completed an action for the player.
SELF_SOLVING = [
    (r"^\[Quest\] help: .* solved by itself", "a step solved by itself"),
    (r"^\[Quest\] help: .* solved by any gesture", "AnyCast"),
    (r"^\[Quest\] code door opens \((itself|no keypad)\)", "the code door opening by itself"),
    (r"^\[Quest\] code door: .*opens by itself", "the code door's self-opening clock"),
    (r"^\[Quest\] .*(goes|slips|glides) into (place|the lock) by itself", "a carry placing itself"),
    (r"^\[Quest\] .*places itself", "a carry placing itself"),
    (r"^\[Quest\] .*pulled (in|toward|towards) ", "a carry pulled toward its slot"),
    (r"quick rules", "the budget's quick rules"),
    (r"^\[Quest\] keypad \*\*: skip", "the keypad's ** skip"),
]
EFFECTS = {"FIRE", "SHIELD", "LIGHT", "HEAL"}      # the box's effects that the game ends with OFF (HIT and WIN end themselves)


def read_lines(path):
    with open(path, errors="replace") as f:
        return [line.rstrip("\r\n") for line in f]


def timed_lines(path):
    out = []
    if not path or not os.path.exists(path):
        return out
    with open(path, errors="replace") as f:
        for line in f:
            stamp, _, text = line.rstrip("\r\n").partition("\t")
            try:
                out.append((float(stamp), text))
            except ValueError:
                pass
    return out


class Checker:
    def __init__(self, run, log, timed=None, box=None, code=None, built=False, tour_dir=None, scale=0.2, any_plan=False):
        self.run = run
        self.log = log
        self.lines = read_lines(log)
        self.timed = timed_lines(timed)
        self.box = read_lines(box) if box and os.path.exists(box) else None
        # Without --code: the code this run showed ("[Quest] code dddd"), so a run without -quest-code checks too.
        shown = next((m.group(1) for m in (re.match(r"^\[Quest\] code (\d{4})$", line) for line in self.lines) if m), None)
        self.code = code or shown
        self.built = built
        self.tour_dir = tour_dir
        self.scale = scale
        self.results = []
        # The fight plan in force (its boot line; the classic plan for a log from before it) and what follows from it.
        self.any_plan = any_plan
        self.plan, self.plan_problems = plan_of(self.lines)
        self.medium = [s for s in MEDIUM if s not in FIGHT or self.plan.plays(s)]
        self.medium_steps = sum(self.steps_of(s) for s in self.medium)

    def steps_of(self, stage):
        """A stage's steps: the plan's letters for a fight phase, else STEPS."""
        return self.plan.count(stage) if stage in FIGHT else STEPS.get(stage, 0)

    # ---- reporting

    def report(self, ok, what):
        self.results.append(ok)
        state = "skip" if ok is None else ("ok  " if ok else "FAIL")
        print("   %s %s" % (state, what))
        return ok

    # ---- primitives

    def find(self, pattern, start=0, end=None):
        rx = re.compile(pattern)
        end = len(self.lines) if end is None else end
        for i in range(start, end):
            if rx.search(self.lines[i]):
                return i
        return -1

    def find_all(self, pattern):
        rx = re.compile(pattern)
        return [i for i, line in enumerate(self.lines) if rx.search(line)]

    def count(self, pattern, start=0, end=None):
        rx = re.compile(pattern)
        end = len(self.lines) if end is None else end
        return sum(1 for line in self.lines[start:end] if rx.search(line))

    def seq(self, patterns, what, start=0):
        at = start
        for pattern in patterns:
            i = self.find(pattern, at)
            if i < 0:
                return self.report(False, "%s: missing (in order) '%s'" % (what, pattern))
            at = i + 1
        return self.report(True, what)

    def has(self, pattern, what):
        i = self.find(pattern)
        return self.report(i >= 0, what + ("" if i >= 0 else ": no line '%s'" % pattern))

    def absent(self, pattern, what, until=None, start=0):
        end = self.find(until) if until else len(self.lines)
        end = len(self.lines) if end < 0 else end
        rx = re.compile(pattern)
        bad = [line for line in self.lines[start:end] if rx.search(line)]
        return self.report(not bad, what + ("" if not bad else ": found '%s'" % bad[0][:160]))

    def at_least(self, pattern, n, what):
        c = self.count(pattern)
        return self.report(c >= n, "%s (%d)" % (what, c))

    def result(self):
        i = self.find(r"^\[Quest\] result ")
        if i < 0:
            return None
        return dict(kv.split("=", 1) for kv in self.lines[i].split()[2:] if "=" in kv)

    def result_is(self, wanted, what):
        r = self.result()
        if r is None:
            return self.report(False, what + ": no '[Quest] result' line")
        bad = []
        for key, test in wanted.items():
            value = r.get(key)
            ok = test(value) if callable(test) else value == test
            if not ok:
                bad.append("%s=%s" % (key, value))
        return self.report(not bad, what + ("" if not bad else ": " + ", ".join(bad)))

    def stamp(self, pattern, after=-1.0):
        """(seconds, line) of the first timed line matching pattern at or after 'after' seconds; None if none."""
        rx = re.compile(pattern)
        return next(((t, line) for t, line in self.timed if t >= after and rx.search(line)), None)

    def gap(self, first, second, low, high, what):
        """Seconds between the first line matching `first` and the next matching `second` (the timed log)."""
        if not self.timed:
            return self.report(None, what + ": no timed log")
        a = self.stamp(first)
        if a is None:
            return self.report(False, what + ": no '%s' in the timed log" % first)
        b = self.stamp(second, a[0])
        if b is None:
            return self.report(False, what + ": no '%s' after it" % second)
        seconds = b[0] - a[0]
        return self.report(low <= seconds <= high, "%s: %.1f s (want %g-%g)" % (what, seconds, low, high))

    def stage_span(self, stage):
        """(first, end) line indices of a stage: from its "stage X" line to the next "stage" line (or the end)."""
        i = self.find(r"^\[Quest\] stage %s$" % stage)
        if i < 0:
            return -1, -1
        j = self.find(r"^\[Quest\] stage \w+$", i + 1)
        return i, (len(self.lines) if j < 0 else j)

    # ---- the run's stages

    def run_stages(self):
        """The stages of the length line "[Quest] length medium (12 stage(s): Lantern, CodeDoor, ...)"."""
        i = self.find(r"^\[Quest\] length \w+ \(\d+ stage\(s\): ")
        if i < 0:
            return []
        return [s.strip() for s in self.lines[i].split(": ", 1)[1].rstrip(")").split(",") if s.strip()]

    def expected(self, length="medium"):
        """The stages this check expects, in order: all of the length's, or with --built the ones the log says it plays."""
        full = self.medium if length in ("medium", "full") else SHORT
        if not self.built:
            return list(full)
        played = self.run_stages()
        return [s for s in full if s in played] or list(full)

    # ---- shared checks

    def basics(self):
        self.has(r"^\[Quest\] AUTOPILOT DONE", "AUTOPILOT DONE")
        exceptions = [line for line in self.lines if re.search(r"[A-Za-z]Exception(:| )|^Crash!!!|Received signal", line)]
        self.report(not exceptions, "no exception" + ("" if not exceptions else ": " + exceptions[0][:140]))
        self.one_gesture_one_spell()

    def one_gesture_one_spell(self):
        """Decision 48 (23 Nov 2026): every spell line has its spell's one gesture. An old QuestSpells.asset (the circle
        as Levitation, the swipe up as Restoration) fails here even when the autopilot plays it to the end, because the
        autopilot plays from the same table."""
        shield = (self.result() or {}).get("shield") or "circle"
        wants = dict(GESTURE_OF, Shield=shield)
        spells, bad = 0, []
        for line in self.lines:
            m = SPELL_LINE.match(line)
            if not m:
                continue
            spells += 1
            spell, target, gesture = m.groups()
            if wants.get(spell) != gesture:
                bad.append("%s on %s (%s; want %s)" % (spell, target, gesture, wants.get(spell, "no such spell since decision 48")))
        self.report(not bad if spells else None,
                    "one gesture, one spell: every '[Quest] spell <S> on <T> (<g>, ' has the gesture of <S> (%d spell line(s); "
                    "Ignite thrust, Levitation swipe_up, Disintegration zigzag, Shield %s)" % (spells, shield) +
                    ("" if not bad else ": " + "; ".join(bad[:6])))
        self.absent(r"^\[Quest\] spell table: two spells share", "no '[Quest] spell table: two spells share the gesture' (a stale spell table)")
        self.absent(r"spell Restoration ", "no 'spell Restoration ' (retired by decision 48)")

    def spell_box(self, wizard):
        """The box after the decision's spells (decision 48): the command right after each success, and on the wizard
        box the stage's SHOW when it goes live; on the basic box each crystal pulses FIRE six times (arduinoPulses)."""
        box = "wizard" if wizard else "basic"
        seen, bad = [], []
        for pattern, basic, wiz in BOX_AFTER:
            want = wiz if wizard else basic
            for i in self.find_all(pattern):
                j = self.find(r"^\[Quest\] arduino [A-Z]", i + 1)
                got = self.lines[j][len("[Quest] arduino "):].strip() if j >= 0 else "nothing"
                what = self.lines[i].replace("[Quest] ", "").split(" (")[0]
                seen.append(what)
                if got != want:
                    bad.append("after '%s' %s (want %s)" % (what, got, want))
        if wizard:
            for stage, show in BOX_SHOW.items():
                i = self.find(r"^\[Quest\] stage %s$" % stage)
                if i < 0:
                    continue
                j = self.find(r"^\[Quest\] arduino SHOW ", i + 1)
                got = self.lines[j][len("[Quest] arduino "):].strip() if j >= 0 else "no SHOW"
                seen.append("stage " + stage)
                if got != show:
                    bad.append("stage %s shows %s (want %s)" % (stage, got, show))
        else:
            for spell, end in ((r"^\[Quest\] spell Ignite on Crystal ", r"^\[Quest\] act 1 ended$"),
                               (r"^\[Quest\] spell Ignite on FinalCrystal ", r"^\[Quest\] act 3 ended$")):
                i = self.find(spell)
                j = self.find(end, i + 1) if i >= 0 else -1
                if i < 0 or j < 0:
                    continue
                pulses = self.count(r"^\[Quest\] arduino FIRE$", i, j)
                if pulses != 6:
                    bad.append("%d FIRE pulse(s) after '%s' (want 6)" % (pulses, self.lines[i].replace("[Quest] ", "").split(" (")[0]))
        self.report(not bad if seen else None, "the %s box after the decision's spells (%s)" % (box, "Levitation %s, the crystals FIRE%s, the portcullis LIGHT" % (
            "HEAL and SHOW HEAL" if wizard else "SHIELD", "" if wizard else " x6")) + ("" if seen else ": none of them in this run") +
                    ("" if not bad else ": " + "; ".join(bad[:6])))

    def player_does_it(self):
        """THE PLAYER DOES IT (21 Nov): nothing completes an action for the player, in every length."""
        bad = []
        for pattern, what in SELF_SOLVING:
            for line in self.lines:
                if re.search(pattern, line):
                    bad.append("%s ('%s')" % (what, line[:120]))
                    break
        self.report(not bad, "THE PLAYER DOES IT: nothing solves itself" + ("" if not bad else ": " + "; ".join(bad)))
        r = self.result()
        if r is not None and "autoSolved" in r:
            self.report(r.get("autoSolved") == "0", "result: autoSolved=0 (got %s)" % r.get("autoSolved"))

    def no_autopilot_skip(self):
        self.absent(r"^\[Quest\] AUTOPILOT: (four casts did not solve|six tries did not end) ", "the autopilot never gave up on a stage")
        self.absent(r"^\[Quest\] skip ", "no skip (only the stuck run has the operator's Enter)")

    def gate6(self, kind):
        """Gate step 6 (since 23 Nov 2026): the run's Act I part against Tools/reference/act1-medium/<kind>.log."""
        reference = os.path.join(REFERENCE, kind + ".log")
        if not os.path.isfile(reference):
            self.report(None, "gate step 6 against act1-medium/%s.log: not recorded yet (the INTEGRATOR records it after "
                              "decision 48: Tools/reference/README.md)" % kind)
            return
        proc = subprocess.run([sys.executable, COMPARE, reference, self.log, "--strict"], capture_output=True, text=True)
        last = (proc.stdout.strip().splitlines() or ["(no output)"])[-1]
        self.report(proc.returncode == 0, "gate step 6, Act I against act1-medium/%s.log (--strict): %s" % (kind, last.strip()))
        if proc.returncode != 0:
            for line in proc.stdout.strip().splitlines()[-12:]:
                print("        " + line)

    def arduino_rules(self):
        """12.3.6: at most 8 commands a second; an effect (FIRE, SHIELD, LIGHT, HEAL) ends with OFF within 3 s."""
        if not self.timed:
            self.report(None, "the Arduino's rate and OFF: no timed log")
            return
        sent = [(t, line[len("[Quest] arduino "):].strip()) for t, line in self.timed if line.startswith("[Quest] arduino ")]
        if not sent:
            self.report(None, "the Arduino's rate and OFF: no [Quest] arduino line")
            return
        worst, at = 0, 0.0
        j = 0
        for i in range(len(sent)):
            while sent[i][0] - sent[j][0] > 1.0:
                j += 1
            if i - j + 1 > worst:
                worst, at = i - j + 1, sent[j][0]
        # The follow tool reads the log every 50 ms: a burst may share one stamp, so allow one read's slack.
        self.report(worst <= 8, "the Arduino: at most 8 commands in any second (most: %d, at %.1f s)" % (worst, at))
        end = self.timed[-1][0]
        late = []
        for i, (t, command) in enumerate(sent):
            if command not in EFFECTS or t + 3.3 > end:
                continue
            off = next((u for u, c in sent[i + 1:] if c == "OFF"), None)
            if off is None or off - t > 3.3:
                late.append("%s at %.1f s" % (command, t))
        self.report(not late, "the Arduino: OFF within 3 s of every effect" + ("" if not late else ": not after " + ", ".join(late[:5])))

    def basic_box(self):
        """-quest-box basic (the default): the box gets only FIRE, SHIELD, LIGHT and OFF (2.8)."""
        self.absent(r"^\[Quest\] arduino (HEAL|WIN|HIT|SHOW)", "-quest-box basic: only FIRE, SHIELD, LIGHT and OFF are sent")

    def result_keys(self, length, steps):
        r = self.result()
        keys = [kv.split("=", 1)[0] for kv in self.lines[self.find(r"^\[Quest\] result ")].split()[2:]] if r is not None else []
        self.report(keys == RESULT_KEYS, "the result line has the keys of 7.1 in order" + ("" if keys == RESULT_KEYS else ": " + " ".join(keys)))
        self.result_is({"length": length, "steps": str(steps)}, "result: length=%s steps=%d" % (length, steps))

    # ---- medium's story

    def story(self, length="medium", first=None):
        """The storyline's lines for the stages expected (from 'first' on for -quest-start-act)."""
        stages = self.expected(length)
        if first:
            stages = stages[stages.index(first):] if first in stages else stages
        played = self.run_stages()
        if length in ("medium", "full"):
            self.has(r"^\[Quest\] length %s \(" % length, "[Quest] length %s" % length)
            if not self.built and not first:
                self.report(played == self.medium, "%s plays the plan's %d stages (%s)" % (length, len(self.medium), ", ".join(played) or "no length line") +
                            ("" if played == self.medium else " (want %s)" % ", ".join(self.medium)))
        stage_lines = [self.lines[i][len("[Quest] stage "):] for i in self.find_all(r"^\[Quest\] stage \w+$")]
        self.report(stage_lines == stages, "the stage lines, in order: %s" % ", ".join(stage_lines) +
                    ("" if stage_lines == stages else " (want %s)" % ", ".join(stages)))
        self.seq([DONE % s for s in stages], "a done line for each stage, in order")
        last = stages[-1]
        self.absent(r"^\[Quest\] restart$", "no restart before AUTOPILOT DONE", until=r"^\[Quest\] AUTOPILOT DONE")
        self.seq([DONE % last, r"^\[Quest\] VICTORY$", r"^\[Quest\] result "], "VICTORY after the last stage (%s), then the result line" % last)
        self.report(self.count(r"^\[Quest\] VICTORY$") == 1, "one VICTORY (none after the first crystal)")
        # -quest-start-act cuts the run to the act's stages (the result counts only them); otherwise every step of the length.
        self.result_keys(length, sum(self.steps_of(s) for s in (stages if first or self.built else self.medium)))
        self.player_does_it()
        self.arduino_rules()
        self.title_prologue()
        self.keeper_holds(stages)
        if self.code and "CodeDoor" in stages:
            self.has(r"^\[Quest\] code %s$" % self.code, "the forced code %s" % self.code)
        if "CodeDoor" in stages:
            self.seq([r"^\[Quest\] stage Lantern$", r"^\[Quest\] code \d{4}$", r"^\[Quest\] stage CodeDoor$",
                      r"^\[Quest\] code door opens \(", r"^\[Quest\] stage Chasm$"],
                     "the code shows in the hall, the door opens before the chasm")
            self.seq([r"^\[Quest\] code \d{4}$", r"^\[Quest\] code door: keypad (sim|box|none)"], "the code door's keypad mode line")
        if not first:
            self.seq([r"^\[Quest\] act 1$", r"^\[Quest\] stage Lantern$"], "act 1 at the start")
        if "CorridorDragon" in stages:
            self.young_dragon()
        if "Crystal" in stages and "GateKey" in stages:
            self.seq([r"^\[Quest\] stage Crystal$", r"^\[Quest\] (spell Ignite on Crystal |skip Crystal )", r"^\[Quest\] done Crystal ",
                      r"^\[Quest\] act 1 ended$", r"^\[Quest\] act 2$", r"^\[Quest\] rooms act 2$", r"^\[Quest\] stage GateKey$"],
                     "the sanctum's new ending (3.5): act 1 ended, act 2 (the far wall), the room swap on the climb, then GateKey")
            i, j = self.find(r"^\[Quest\] stage Crystal$"), self.find(r"^\[Quest\] stage GateKey$")
            self.absent(r"^\[Quest\] VICTORY$", "no VICTORY after the first crystal", start=max(i, 0), until=r"^\[Quest\] stage GateKey$")
        if "GateKey" in stages:
            self.gate_key(stages)
        if "DragonFire" in stages:
            self.fight(stages)
        if "FinalCrystal" in stages:
            self.final_crystal()

    def young_dragon(self):
        self.seq([r"^\[Quest\] stage CorridorDragon$", r"^\[Quest\] dragon Arriving$", r"^\[Quest\] dragon Idle$",
                  r"^\[Quest\] step CorridorDragon 1/2$", r"^\[Quest\] dragon WindUp$", r"^\[Quest\] dragon Attacking$",
                  r"^\[Quest\] attack Fireball \(\d+\.\d s\)$", r"^\[Quest\] attack Fireball (answered|unanswered)$",
                  r"^\[Quest\] done CorridorDragon ", r"^\[Quest\] dragon Fleeing$", r"^\[Quest\] dragon Hidden$"],
                 "the young dragon: arrives, step 1/2, wind-up, attack, answered or not, done, flees, hidden")
        self.has(r"^\[Quest\] attack Fireball \(4\.5 s\)$", "the first fireball at the Hint speed (4.5 s)")

    def two_reflections(self):
        self.seq([r"^\[Quest\] step CorridorDragon 1/2$", r"^\[Quest\] spell Shield on Fireball \(circle, ",
                  r"^\[Quest\] dragon Hit$", r"^\[Quest\] step CorridorDragon 2/2$",
                  r"^\[Quest\] spell Shield on Fireball \(circle, ", r"^\[Quest\] done CorridorDragon ",
                  r"^\[Quest\] dragon Hit$", r"^\[Quest\] dragon Fleeing$"],
                 "the young dragon: steps 1/2 and 2/2 each ended by a Shield, hit twice, then it flees")

    def gate_key(self, stages):
        i, end = self.stage_span("GateKey")
        self.seq([r"^\[Quest\] stage GateKey$", r"^\[Quest\] step GateKey 1/1$", r"^\[Quest\] (spell Levitation on GateKey |skip GateKey)",
                  r"^\[Quest\] carry GateKey$", r"^\[Quest\] placed GateKey$", r"^\[Quest\] done GateKey "],
                 "the gate key (4.2): Levitation on the key, carried, placed, done")
        if "DragonFire" in stages:
            self.seq([r"^\[Quest\] done GateKey ", r"^\[Quest\] act 3$", r"^\[Quest\] stage DragonFire$"],
                     "the gate opens: act 3, then the yard")

    def phase_skipped(self, stage):
        """The operator's Enter skipped this boss phase (the stuck run): its own beats need not show."""
        i, end = self.stage_span(stage)
        return i >= 0 and self.count(r"^\[Quest\] skip %s " % stage, i, end) > 0

    def phase_span(self, stage):
        """A boss phase's lines: its stage span, up to its end line "dragon: X ends (next Y)" when that comes later (an
        answer kept for the last attack lands after the next stage's line: the turn-back comes after the stage change)."""
        i, end = self.stage_span(stage)
        if i >= 0:
            ends = self.find(r"^\[Quest\] dragon: %s ends \(next " % stage, i)
            end = max(end, ends + 1)
        return i, end

    def phase_answers(self, stage, pattern, want, what):
        """A boss phase (phase 3): at least 'want' answers in its span, or the operator's skip of the whole phase."""
        i, end = self.phase_span(stage)
        if i < 0:
            return self.report(None, what + ": no stage %s" % stage)
        skipped = self.count(r"^\[Quest\] skip %s " % stage, i, end) > 0
        n = self.count(pattern, i, end)
        return self.report(n >= want or skipped, "%s: %d of %d%s" % (what, n, want, " (the operator skipped the phase)" if skipped else ""))

    # ---- the dragon fight (phase 3): every count and sequence from the logged plan (25 Nov 2026, QuestFightPlan)

    def fight_plan_line(self):
        """The ONE boot line of the plan in force, before the length line; the run's own plan; no refused spec."""
        plan = self.plan
        if not plan.logged:
            self.report(None, "no '[Quest] fight plan' line: a log from before the fight plan (25 Nov 2026), checked as the classic fight")
        else:
            self.report(not self.plan_problems, "one '[Quest] fight plan' line before the length line: %s (%s) steps %d health %s" % (
                plan.name, plan.spec, plan.logged_steps, "/".join("%.2f" % h for h in plan.health)) +
                ("" if not self.plan_problems else ": " + "; ".join(self.plan_problems)))
        if self.run in FIGHT_RUNS:
            want = FIGHT_RUNS[self.run]
            why = run_spec_problems(want, plan) if plan.logged else ["no plan line"]
            self.report(not why, "%s plays its own plan (-quest-fight %s: logged %s)" % (self.run, want, plan.spec if plan.logged else "none") +
                        ("" if not why else ": " + "; ".join(why)))
        elif self.any_plan:
            self.report(None if not plan.logged else True, "--any-plan: the run plays %s (%s)" % (plan.name, plan.spec))
        elif plan.logged:
            self.report(plan.name == DEFAULT_PLAN, "the default fight plan (%s), no -quest-fight: %s" % (DEFAULT_PLAN, plan.name))
        if plan.logged and plan.name == "classic":
            want = PRESET_HEALTH["classic"]
            same = plan.spec == PRESETS["classic"] and len(plan.health) == len(want) and all(abs(a - b) <= 0.01 + 1e-9 for a, b in zip(plan.health, want))
            self.report(same, "the classic plan is the long fight of 22-24 Nov: %s, health %s" % (PRESETS["classic"], "/".join("%.2f" % h for h in want)) +
                        ("" if same else ": logged %s, health %s" % (plan.spec, "/".join("%.2f" % h for h in plan.health))))
        self.absent(r"^\[Quest\] fight spec .* refused", "no '[Quest] fight spec ... refused' line (a bad -quest-fight)")

    def fight(self, stages):
        """The fight's phases (as the plan plays them) and what lies between them."""
        plan = self.plan
        self.fight_plan_line()
        beats = {"DragonFire": self.dragon_fire, "DragonArmour": self.dragon_armour, "DragonDive": self.dragon_dive,
                 "DragonRage": self.dragon_rage, "DragonPortcullis": self.dragon_portcullis}
        for stage in FIGHT:
            if not plan.plays(stage):
                continue
            if stage not in stages:
                continue
            beats[stage]()
            self.step_counts(stage)
            if stage != "DragonPortcullis":
                self.phase_exit(stage)
            if plan.played and stage != plan.played[0]:
                self.phase_health(stage)
        if plan.has_dive():
            self.has(r"^\[Quest\] attack Dive \(4\.5 s\)$", "the run's first dive at the Hint speed (4.5 s)")
        else:
            self.absent(r"^\[Quest\] attack Dive ", "no dive (the plan has none)")
        if not plan.plays("DragonRage"):
            self.absent(r"^\[Quest\] rage order", "no rage order line (the plan switches the rage off)")

    def step_counts(self, stage):
        """'step X 1/N', N/N unless the operator skipped the phase, and no step line of another count (N = the plan's)."""
        n = self.plan.count(stage)
        self.has(r"^\[Quest\] step %s 1/%d$" % (stage, n), "%s: step 1/%d (the plan's %s)" % (stage, n, self.plan.letters(stage)))
        if not self.phase_skipped(stage) and n > 1:
            self.has(r"^\[Quest\] step %s %d/%d$" % (stage, n, n), "%s: step %d/%d" % (stage, n, n))
        self.absent(r"^\[Quest\] step %s \d+/(?!%d$)\d+$" % (stage, n), "%s: every step line counts %d steps" % (stage, n))

    def letter_answers(self, stage, what):
        """At least the plan's count of each letter's answer in the phase (or the operator's skip)."""
        letters = self.plan.letters(stage)
        answers = {"b": (r"^\[Quest\] attack Breath answered$", "breath(s) turned back"),
                   "s": (r"^\[Quest\] attack Swipe answered$", "fire slash(es) thrown back"),
                   "p": (r"^\[Quest\] spell Disintegration on DragonChest ", "plate(s) shattered"),
                   "d": (r"^\[Quest\] attack Dive answered$", "dive(s) blinded")}
        for letter in "bspd":
            n = letters.count(letter)
            if n:
                pattern, words = answers[letter]
                self.phase_answers(stage, pattern, n, "%s: %d %s" % (what, n, words))

    def dragon_fire(self):
        f = self.plan.letters("DragonFire")
        n, first = len(f), KIND_OF[f[0]]
        self.seq([r"^\[Quest\] stage DragonFire$", r"^\[Quest\] dragon Arriving$", r"^\[Quest\] step DragonFire 1/%d$" % n,
                  r"^\[Quest\] dragon WindUp$", r"^\[Quest\] attack %s \(\d+\.\d s\)$" % first,
                  r"^\[Quest\] (spell Shield on DragonBreath |skip DragonFire)", r"^\[Quest\] done DragonFire "],
                 "phase 1 (5.1): the arrival, the wind-up, the %s, the Shield, done" % ("breath" if first == "Breath" else "fire slash"))
        hint = "2\\.4" if first == "Breath" else "1\\.8"
        self.seq([r"^\[Quest\] stage DragonFire$", r"^\[Quest\] dragon WindUp$", r"^\[Quest\] dragon wind-up %s s" % hint],
                 "the fire's first wind-up at the Hint speed (%s s)" % hint.replace("\\", ""))
        self.letter_answers("DragonFire", "phase 1")
        if not self.phase_skipped("DragonFire") and n >= 2:
            self.seq([r"^\[Quest\] step DragonFire 1/%d$" % n, r"^\[Quest\] spell Shield on DragonBreath ", r"^\[Quest\] dragon Hit$",
                      r"^\[Quest\] step DragonFire 2/%d$" % n], "an attack turned back: it chokes (Hit), then the next step")
        self.seq([r"^\[Quest\] stage DragonFire$", r"^\[Boss\] health 1\.00$", r"^\[Boss\] ward 1\.00$"], "the fight's bars: health 1.00, ward 1.00")

    def dragon_armour(self):
        a = self.plan.letters("DragonArmour")
        n, plates = len(a), a.count("p")
        self.seq([r"^\[Quest\] stage DragonArmour$", r"^\[Quest\] step DragonArmour 1/%d$" % n,
                  r"^\[Quest\] (spell Disintegration on DragonChest |skip DragonArmour)", r"^\[Quest\] done DragonArmour "],
                 "phase 2 (5.2): Disintegration on the chest, done")
        self.letter_answers("DragonArmour", "phase 2")
        skipped = self.phase_skipped("DragonArmour")
        if "s" in a and not skipped:
            self.seq([r"^\[Quest\] stage DragonArmour$", r"^\[Quest\] dragon wind-up \d+\.\d s: it raises a wing to slash", r"^\[Quest\] attack Swipe \(\d+\.\d s\)$"],
                     "a slash: the wing raised (the wind-up), then the crescent of fire flies")
        numbered = [] if skipped else [r"^\[Quest\] dragon: plate %d of %d shatters$" % (k, plates) for k in range(1, plates)]
        self.seq([r"^\[Quest\] stage DragonArmour$"] + numbered + [r"^\[Quest\] dragon: its last plates shatter; it shrieks"],
                 "the plates: %s'its last plates shatter'" % ("".join("'plate %d of %d', " % (k, plates) for k in range(1, plates)) if not skipped else "(skipped) "))
        self.absent(r"^\[Quest\] dragon: plate \d+ of (?!%d shatters$)\d+ shatters$" % plates, "every plate line counts the plan's %d plate(s)" % plates)

    def dragon_dive(self):
        self.seq([r"^\[Quest\] stage DragonDive$", r"^\[Quest\] dragon TakingOff$|^\[Quest\] dragon Circling$", r"^\[Quest\] dragon WindUp$",
                  r"^\[Quest\] dragon Diving$", r"^\[Quest\] attack Dive \(\d+\.\d s\)$",
                  r"^\[Quest\] (spell Ignite on DragonHead |skip DragonDive)", r"^\[Quest\] done DragonDive "],
                 "phase 3 (5.3): circling, wind-up, the dive, Ignite on the head, done")
        self.letter_answers("DragonDive", "phase 3")
        i, end = self.phase_span("DragonDive")
        if i >= 0:
            missed, raked = self.count(r"^\[Quest\] attack Dive unanswered$", i, end), self.count(r"^\[Quest\] ward hit Dive ", i, end)
            self.report(missed == raked, "every unanswered dive rakes the ward (%d unanswered, %d ward hits)" % (missed, raked))

    def dragon_rage(self):
        r = self.plan.letters("DragonRage")
        n = len(r)
        orders = self.find_all(r"^\[Quest\] rage order: ")
        stage_at = self.find(r"^\[Quest\] stage DragonRage$")
        if not orders:
            self.report(False, "the rage's order line: none")
        else:
            words = [w.strip() for w in self.lines[orders[0]].split(": ", 1)[1].split(",")]
            order = "".join(LETTER_OF.get(w, "?") for w in words)
            bad = []
            if sorted(order) != sorted(r):
                bad.append("its attacks %s are not the plan's %s" % (order, r))
            if not self.plan.shuffle.get("DragonRage") and order != r:
                bad.append("a fixed rage plays %s as written, not %s" % (r, order))
            if "d" in r and not order.endswith("d"):
                bad.append("the last is not a dive")
            if self.plan.shuffle.get("DragonRage") and n >= 3 and not rage_order_ok(order):
                bad.append("%s breaks the rage's rules (no dive first, no attack twice in a row)" % order)
            if stage_at >= 0 and orders[0] > stage_at:
                bad.append("it comes after the rage's stage line")
            self.report(not bad, "the rage's order for this run: %s (the plan's %s, %s)" % (", ".join(words), r, "shuffled" if self.plan.shuffle.get("DragonRage") else "fixed") +
                        ("" if not bad else ": " + "; ".join(bad)))
        answer = r"^\[Quest\] spell Ignite on DragonHead " if r.endswith("d") else r"^\[Quest\] spell Shield on DragonBreath "
        if self.phase_skipped("DragonRage"):
            self.seq([r"^\[Quest\] stage DragonRage$", r"^\[Quest\] step DragonRage 1/%d$" % n, r"^\[Quest\] skip DragonRage ", r"^\[Quest\] done DragonRage "],
                     "phase 4 (the rage), skipped by the operator")
        else:
            # (a 1-step rage logs its one step line once: 1/1 is also its n/n)
            steps = [r"^\[Quest\] step DragonRage 1/%d$" % n] + ([r"^\[Quest\] step DragonRage %d/%d$" % (n, n)] if n > 1 else [])
            self.seq([r"^\[Quest\] stage DragonRage$", r"^\[Quest\] dragon: wounded, it rises in fury"] + steps + [answer, r"^\[Quest\] done DragonRage "],
                     "phase 4 (the rage): it rises in fury, %d attack(s), the last %s" % (n, "dive blinded" if r.endswith("d") else "turned back"))
        self.phase_answers("DragonRage", r"^\[Quest\] attack (Breath|Swipe|Dive) answered$", n, "phase 4: %d attack(s) answered" % n)

    def dragon_portcullis(self):
        before = self.plan.previous_played("DragonPortcullis")
        start = max(self.find(r"^\[Quest\] done %s " % before), 0) if before else 0
        self.seq([r"^\[Quest\] dragon Pinned$", r"^\[Quest\] dragon Dying$"], "pinned under the arch before it dies", start=start)
        self.seq([r"^\[Quest\] stage DragonPortcullis$", r"^\[Quest\] step DragonPortcullis 1/1$",
                  r"^\[Quest\] (spell Disintegration on Portcullis |skip DragonPortcullis)", r"^\[Quest\] done DragonPortcullis ",
                  r"^\[Quest\] dragon Dying$", r"^\[Quest\] dragon Dead$"],
                 "the portcullis (5.4): Disintegration breaks the chain, done, it dies", start=start)
        i, end = self.stage_span("DragonPortcullis")
        self.report(self.count(r"^\[Quest\] (attack|ward hit) ", i, end) == 0 if i >= 0 else None,
                    "the portcullis has no attack and no ward hit (only tension)")

    def phase_health(self, stage):
        """The dragon's health when a phase begins: the last '[Boss] health' before its first step, within 0.01 of the
        plan line's (the boot line and the game's PhaseEnd are two arithmetic paths of the same sums)."""
        want = self.plan.health_at(stage)
        i = self.find(r"^\[Quest\] stage %s$" % stage)
        j = self.find(r"^\[Quest\] step %s 1/" % stage, max(i, 0))
        if want is None or i < 0 or j < 0:
            self.report(False, "the dragon's health when %s begins: %s" % (stage, "no plan value" if want is None else "no stage or step line"))
            return
        got = None
        for k in range(j - 1, -1, -1):
            m = re.match(r"^\[Boss\] health ([0-9.]+)$", self.lines[k])
            if m:
                got = float(m.group(1))
                break
        self.report(got is not None and abs(got - want) <= 0.01 + 1e-9,
                    "the dragon's health when %s begins: %s (the plan: %.2f, within 0.01)" % (stage, "none" if got is None else "%.2f" % got, want))

    def phase_exit(self, stage):
        """A yard phase's end (QuestDragon.Exit.cs): its move from the next phase played, logged once, then its lines."""
        plan = self.plan
        nxt = plan.next_played(stage)
        exit_kind = exit_before(nxt)
        ground, air = EXIT_MOVES[exit_kind]
        skipped = self.phase_skipped(stage)
        want = (ground, air) if skipped else ((air,) if plan.ends_in_air(stage) else (ground,))
        ends = self.find_all(r"^\[Quest\] dragon: %s ends \(next " % stage)
        if not plan.logged:
            self.report(None, "%s's end: no exit lines in a log from before the fight plan" % stage)
        else:
            moves = [self.lines[i].rsplit(": ", 1)[1] for i in ends]
            good = len(ends) == 1 and self.lines[ends[0]].startswith("[Quest] dragon: %s ends (next %s): " % (stage, nxt)) and moves[0] in want
            self.report(good, "%s ends once (next %s): %s" % (stage, nxt, " or ".join(want)) +
                        ("" if good else ": logged %s" % ("; ".join(self.lines[i][len("[Quest] dragon: "):] for i in ends) or "none")))
        anchor = ends[0] if ends else max(self.find(r"^\[Quest\] stage %s$" % stage), 0)
        move = self.lines[ends[0]].rsplit(": ", 1)[1] if ends else want[0]
        if skipped:
            lines = {"Ground": [r"^\[Quest\] dragon Stunned$"], "Air": [r"^\[Quest\] dragon (TakingOff|Circling)$"],
                     "Gatehouse": [r"^\[Quest\] dragon Crashing$", r"^\[Quest\] dragon Pinned$"]}[exit_kind]
            what = "%s skipped by the operator, then %s" % (stage, " or ".join(want))
        else:
            reel = ([r"^\[Quest\] dragon: its last plates shatter; it shrieks$", r"^\[Quest\] dragon Raging$"] if stage == "DragonArmour"
                    else [r"^\[Quest\] dragon Hit$", r"^\[Quest\] dragon Raging$"])
            lines = {
                "stun": ([r"^\[Quest\] dragon: its last plates shatter; it shrieks$"] if stage == "DragonArmour" else []) + [r"^\[Quest\] dragon Stunned$"],
                "take-off": ([r"^\[Quest\] dragon: its last plates shatter; it shrieks and takes to the air$"] if stage == "DragonArmour"
                             else [r"^\[Quest\] dragon Hit$", r"^\[Quest\] dragon Raging$"]) + [r"^\[Quest\] dragon TakingOff$"],
                "crash-land": [r"^\[Quest\] dragon: blinded, it falls out of the sky$", r"^\[Quest\] dragon: blinded, it slams into the yard$",
                               r"^\[Quest\] dragon Stunned$"],
                "veer": [r"^\[Quest\] dragon: blinded, it veers into the gatehouse$", r"^\[Quest\] dragon Crashing$", r"^\[Quest\] dragon Pinned$"],
                "take-off-veer": reel + [r"^\[Quest\] dragon: it takes to the air and veers into the gatehouse$", r"^\[Quest\] dragon TakingOff$",
                                         r"^\[Quest\] dragon Diving$", r"^\[Quest\] dragon Crashing$", r"^\[Quest\] dragon Pinned$"],
                "circle": [r"^\[Quest\] dragon Circling$"],
            }.get(move, [])
            what = "%s's end (%s): %s" % (stage, move, ", ".join(re.sub(r"^\^\\\[Quest\\\] (dragon: )?|\$$", "", p).replace("\\", "") for p in lines))
        self.seq(lines, what, start=anchor)
        if exit_kind == "Gatehouse":
            self.gatehouse_exit(stage, anchor, move if not skipped else None)

    def gatehouse_exit(self, stage, anchor, move):
        """Into the gatehouse: it crashes before the portcullis' stage, is pinned only after its Crashing (no teleport),
        and the walk waits for the crash (from the ground: under GROUND_WALK_CAP s)."""
        self.seq([r"^\[Quest\] stage %s$" % stage, r"^\[Quest\] dragon Crashing$", r"^\[Quest\] stage DragonPortcullis$"],
                 "%s: it crashes into the gatehouse before the portcullis goes live" % stage)
        crash = self.find(r"^\[Quest\] dragon Crashing$", anchor)
        if crash >= 0:
            early = self.count(r"^\[Quest\] dragon Pinned$", anchor, crash)
            self.report(early == 0, "%s: pinned under the arch only after its crash (no teleport)" % stage)
        start = max(self.find(r"^\[Quest\] stage %s$" % stage), 0)
        held = self.find(r"^\[Quest\] the crash has landed: the walk starts \((\d+(\.\d+)?) s held\)$", start)
        if held < 0:
            self.report(False if move in ("take-off-veer", None) else None,
                        "%s: the walk to the gatehouse waits for the crash%s" % (stage, "" if move in ("take-off-veer", None) else " (it had crashed already)"))
            return
        seconds = float(re.search(r"\((\d+(\.\d+)?) s held\)", self.lines[held]).group(1))
        self.seq([r"^\[Quest\] the walk waits for the crash \(%s done " % stage, r"^\[Quest\] the crash has landed: the walk starts "],
                 "%s: the walk waits for the crash, then starts" % stage, start=start)
        self.report(seconds < GROUND_WALK_CAP, "%s: the walk held %.1f s (under %g s)" % (stage, seconds, GROUND_WALK_CAP))

    def final_crystal(self):
        self.seq([r"^\[Quest\] stage FinalCrystal$", r"^\[Quest\] step FinalCrystal 1/1$",
                  r"^\[Quest\] (spell Ignite on FinalCrystal |skip FinalCrystal)", r"^\[Quest\] done FinalCrystal ",
                  r"^\[Quest\] act 3 ended$", r"^\[Quest\] VICTORY$", r"^\[Quest\] result "],
                 "the cave and the dawn (5.5, 5.6): Ignite wakes the crystal, done, act 3 ended, VICTORY, the result")
        # Phase 3: the victory waits for the Keeper's k10 (about 8.2 s) as well as the dawn's 6 s.
        self.gap(r"^\[Quest\] act 3 ended$", r"^\[Quest\] VICTORY$", 4.5, 11.0, "the dawn: VICTORY after the dawn's 6 s and the Keeper's k10")

    # ---- phase 3: the title, the prologue and the Keeper's holds

    def title_prologue(self):
        """The title before the quest: shown, started, the prologue's five beats each with its line, then ended."""
        seq = [r"^\[Title\] shown$", r"^\[Title\] start \((circle|operator)\)$", r"^\[Title\] prologue start$"]
        for beat in range(1, 6):
            key = "k0%d-prologue-%d" % (beat + 1, beat)
            seq += [r"^\[Title\] prologue beat %d$" % beat, r"^\[Narrator\] say %s " % key, r"^\[Narrator\] done %s$" % key]
        seq += [r"^\[Title\] prologue end$", r"^\[Title\] ended$"]
        self.seq(seq, "the title: shown, started, the prologue's five beats each with the Keeper's line (k02..k06), then the dive")
        self.seq([r"^\[Title\] ended$", r"^\[Quest\] stage "], "the quest's first stage after the title")

    def keeper_holds(self, stages):
        """The Keeper's holds (phase 3): each line over before what waits for it."""
        if "Crystal" in stages and "GateKey" in stages:
            self.seq([r"^\[Quest\] ending: the vision", r"^\[Narrator\] say k07-vision ", r"^\[Narrator\] done k07-vision$", r"^\[Quest\] act 2$"],
                     "the vision: the Keeper's k07, then the far wall opens (act 2)")
        if "DragonFire" in stages:
            self.seq([r"^\[Narrator\] say k08-yard ", r"^\[Narrator\] done k08-yard$", r"^\[Quest\] stage DragonFire$"],
                     "the yard: the dragon waits for the Keeper's k08")
            say = self.find(r"^\[Narrator\] say k08-yard ")
            if say >= 0:
                self.absent(r"^\[Quest\] (stage DragonFire|dragon Arriving)$", "no dragon while the Keeper speaks k08",
                            until=r"^\[Narrator\] done k08-yard$", start=say)
        if "FinalCrystal" in stages:
            self.seq([r"^\[Narrator\] say k09-final-crystal ", r"^\[Narrator\] done k09-final-crystal$", r"^\[Quest\] stage FinalCrystal$"],
                     "the cave: the final crystal goes live after the Keeper's k09")
            self.seq([r"^\[Quest\] act 3 ended$", r"^\[Narrator\] say k10-dawn ", r"^\[Narrator\] done k10-dawn$", r"^\[Quest\] VICTORY$"],
                     "the dawn: the Keeper's k10, then the victory")
        self.absent(r"^\[Narrator\] done .*\(skipped\)$", "no Keeper line skipped (nobody pressed Enter at a hold)")

    # ---- the code door's keypad

    def keypad_typed(self, code, how="keypad"):
        entries = []
        for i in range(1, 5):
            shown = code[:i] + "_" * (4 - i)
            entries.append(r"^\[Quest\] %s %s \(%s\)$" % (how, code[i - 1], re.escape(shown)))
        self.seq(entries + [r"^\[Quest\] code right$", r"^\[Quest\] code door opens \(%s\)$" % how],
                 "%s %s typed, code right, the door opens (%s)" % (how, code, how))

    def door_waits_then_keyboard(self, start_pattern, low, what):
        """The door stays shut, then the code is typed on the keyboard and the door opens (keyboard)."""
        self.absent(r"^\[Quest\] code door opens \((itself|no keypad)\)$", "the door never opens by itself")
        code = self.code or "4721"
        self.keypad_typed(code, "keyboard")
        self.gap(start_pattern, r"^\[Quest\] code door opens \(keyboard\)$", low, low + 25, what)

    # ---- pairing with the fake box

    def pairing(self):
        """Every [Quest] arduino X sent while connected has its <- Spell cast: X, in order (8.7)."""
        connected = False
        pending, unanswered, kinds = [], [], set()
        sent = answered = 0
        for line in self.lines:
            if line.startswith("[ArduinoLink] connected to"):
                connected = True
            elif line.startswith("[ArduinoLink] lost the Arduino"):
                connected = False
                pending.clear()
            elif line.startswith("[Quest] arduino ") and connected:
                pending.append(line[len("[Quest] arduino "):].strip().upper())
                sent += 1
            elif line.startswith("[ArduinoLink] dropped "):
                command = line[len("[ArduinoLink] dropped "):].split(" (")[0]
                if command in pending:
                    pending.remove(command)
            elif line.startswith("[ArduinoLink] <- Spell cast: ") or line.startswith("[ArduinoLink] <- Unknown command: "):
                command = line.split(": ", 1)[1].strip()
                if pending and pending[0] == command:
                    pending.pop(0)
                    if "Unknown command" in line:
                        unanswered.append(command + " (Unknown command)")
                    else:
                        answered += 1
                        kinds.add(command.split()[0] if not command.startswith("SHOW") else "SHOW")
                elif command in pending:
                    while pending and pending[0] != command:
                        unanswered.append(pending.pop(0))
                    pending.pop(0)
                    answered += 1
        trailing = pending[-3:] if pending else []
        unanswered += [c for c in pending if c not in trailing]
        self.report(sent > 0 and not unanswered,
                    "every [Quest] arduino X while connected answered 'Spell cast: X' in order (%d sent, %d answered%s)"
                    % (sent, answered, "" if not unanswered else "; not: " + ", ".join(unanswered[:6])))
        return kinds

    def box_summary(self, want):
        if self.box is None:
            return self.report(False, "the fake box's log is missing")
        line = next((line for line in reversed(self.box) if "SUMMARY commands=" in line), None)
        if line is None:
            return self.report(False, "the fake box's log has no SUMMARY")
        values = dict(kv.split("=", 1) for kv in line.split("SUMMARY", 1)[1].split() if "=" in kv)
        bad = []
        for key, test in want.items():
            ok = test(values.get(key)) if callable(test) else values.get(key) == test
            if not ok:
                bad.append("%s=%s" % (key, values.get(key)))
        return self.report(not bad, "the fake box: " + line.split("SUMMARY", 1)[1].strip() + ("" if not bad else "  (wrong: " + ", ".join(bad) + ")"))

    # ---- stuck: the help levels and the operator's Enter

    def stuck(self, length):
        """
        Rule 7: a player who cannot do the gestures. Help by time and by misses shows; nothing solves itself; each step
        that stays stuck ends with the operator's Enter, which the autopilot presses only once the step's highest help
        level has shown (its line "AUTOPILOT stuck: ... at help <level> ...: Enter as the operator") and
        QuestStageRows.StuckEnterSeconds x scale after the stage went live at the earliest.
        """
        self.at_least(r"^\[Quest\] \d+(\.\d+)? s at \w+ without success: the aim now covers the whole screen$", 1,
                      "help by time: AimAnywhere by time")
        if length != "short":
            # 12.2: the sanctum crystal's help by misses in medium (by time only in short), and misses on attacks.
            self.has(r"^\[Quest\] \d+ miss(es)? at Crystal: the aim now covers the whole screen$",
                     "help by misses: the sanctum crystal's AimAnywhere after 1 miss (medium)")
            self.at_least(r"^\[Quest\] attack missed: \d+ miss\(es\) on \w+ step \d+$", 1, "help by misses: unanswered attacks count as misses")
            self.has(r"^\[Quest\] help carried forward: ", "help carried forward")
        hints = self.find_all(r"^\[Quest\] hint ")
        skips = self.find_all(r"^\[Quest\] skip \w+ .*\(operator\)$")
        self.report(len(skips) >= 1, "Enter as the operator: %d skip line(s) '[Quest] skip <stage> <phase> (operator)'" % len(skips))
        self.absent(r"^\[Quest\] skip (?!.*\(operator\)$)", "every skip is the operator's")
        bad, levels = [], []
        floor = STUCK_ENTER * self.scale - 0.5
        for i in skips:
            words = self.lines[i].split()
            stage, phase = words[2], (words[3] if len(words) > 4 else "?")
            start, _ = self.stage_span(stage)
            start = max(start, 0)
            enter = [j for j in range(start, i) if re.search(r"^\[Quest\] AUTOPILOT stuck: .*Enter as the operator", self.lines[j])]
            if not enter:
                bad.append("%s %s: no 'AUTOPILOT stuck: ... Enter as the operator' line before the skip" % (stage, phase))
                continue
            m = re.search(r"at help (\w+)", self.lines[enter[-1]])
            level = m.group(1) if m else "?"
            levels.append("%s %s at %s" % (stage, phase, level))
            if stage == "CodeDoor":
                if self.count(r"^\[Quest\] code help after ", start if start else 0, i) == 0 and self.count(r"^\[Quest\] code help after ") == 0:
                    bad.append("CodeDoor: skipped before the code's help showed")
            elif phase in ("Aiming", "Window", "Waiting") and level != "AimAnywhere":
                bad.append("%s %s: Enter at help %s, before AimAnywhere (the highest level)" % (stage, phase, level))
            if hints and stage != "CodeDoor" and phase in ("Aiming", "Window") and \
                    self.count(r"^\[Quest\] (hint .*%s|help carried forward: %s)" % (stage, stage), start, i) == 0:
                bad.append("%s: no Hint line before the skip" % stage)
            if self.timed:
                live = self.stamp(r"^\[Quest\] code \d{4}$" if stage == "CodeDoor" else r"^\[Quest\] step %s 1/" % stage)
                at = self.stamp(re.escape(self.lines[i]) + "$")
                if live and at and at[0] - live[0] < floor:
                    bad.append("%s: Enter %.1f s after it went live (at least %.1f s after the highest help)" % (stage, at[0] - live[0], floor + 0.5))
        self.report(not bad, "every Enter comes after the step's highest help level (%s)" % ("; ".join(levels) or "none") +
                    ("" if not bad else ": " + "; ".join(bad)))
        self.report(None if not hints else True, "Hint lines ('[Quest] hint ...'): %d" % len(hints) if hints else
                    "Hint lines: this build logs none (the Hint level shows on screen only)")
        # A step the operator skipped is not helped: its stage's done line says helped=0 (unless a near miss helped first).
        helped = []
        for i in skips:
            stage = self.lines[i].split()[2]
            d = self.find(r"^\[Quest\] done %s " % stage, i) if stage != "CodeDoor" else -1
            if d < 0 or self.count(r"^\[Quest\] help: %s solved by a near miss" % stage, max(self.stage_span(stage)[0], 0), d):
                continue
            if " helped=0 " not in self.lines[d]:
                helped.append(self.lines[d].replace("[Quest] ", ""))
        self.report(not helped, "the skipped steps' done lines say helped=0" + ("" if not helped else ": " + "; ".join(helped)))
        r = self.result()
        if r is not None:
            self.report(r.get("skipped", "0") != "0", "result: skipped=%s (the operator's skips are counted)" % r.get("skipped"))

    # ---- the runs

    def check(self):
        run = self.run
        print("== %s (%s)%s" % (run, self.log, " [--built]" if self.built else ""))
        if run == "tour":
            self.tour()
        elif run == "selftest":
            self.selftest()
        else:
            self.basics()
            self.runs(run)
        passed = sum(1 for r in self.results if r)
        counted = sum(1 for r in self.results if r is not None)
        ok = all(r is not False for r in self.results) and counted > 0
        print("RUN %s: %s (%d of %d checks)" % (run, "PASS" if ok else "FAIL", passed, counted))
        return 0 if ok else 1

    def runs(self, run):
        if run.startswith("short-"):
            # A hidden test mode since 23 Nov 2026: gate step 6 moved to the medium runs (act1/ is from before decision 48).
            kind = run.split("-", 1)[1]
            self.spell_box(False)
            self.has(r"^\[Quest\] length short", "[Quest] length short")
            self.absent(r"^\[Quest\] (code|keypad|keyboard|dragon|attack|ward) ", "short has no code door and no dragon")
            self.absent(r"^\[Quest\] act 2$", "short has no act 2 (today's victory after the crystal)")
            self.result_is({"length": "short", "steps": "4"}, "result: length=short steps=4")
            self.player_does_it()
            self.title_prologue()
            self.absent(r"^\[Narrator\] say k(07|08|09|10)-", "short has none of the Keeper's holds (no vision, yard, cave or dawn)")
            self.absent(r"^\[Quest\] (fight plan|rage order): ", "short logs no fight plan and no rage order (it plays no fight)")
            if kind == "stuck":
                self.stuck("short")
            else:
                self.no_autopilot_skip()
            return
        if run == "full-plain":
            self.spell_box(False)
            self.story("full")
            self.report(self.count(r"^\[Quest\] .*Shades not built") == 1, "full logs once that the Shades are not built (Build 3)")
            self.absent(r"^\[Quest\] stage (GateShades|CaveShades)$", "no Shade stage")
            self.no_autopilot_skip()
            return
        if run in ("act2", "act3") or run in FIGHT_RUNS:
            first = "GateKey" if run == "act2" else "DragonFire"
            act = "2" if run == "act2" else "3"
            self.seq([r"^\[Quest\] act %s$" % act, r"^\[Quest\] stage %s$" % first], "-quest-start-act %s: act %s, then %s first" % (act, act, first))
            self.absent(r"^\[Quest\] stage (Lantern|CodeDoor|Chasm|Barrier|CorridorDragon|Crystal)$", "no Act I stage")
            if act == "3":
                self.seq([r"^\[Quest\] rooms act 2$", r"^\[Quest\] stage DragonFire$"], "the jump swaps the rooms (rooms act 2) before the yard")
                self.absent(r"^\[Quest\] stage GateKey$", "no GateKey (the gate is open)")
            self.story("medium", first=first)
            self.spell_box(False)
            self.no_autopilot_skip()
            return
        if not run.startswith("medium-"):
            self.report(False, "unknown run name")
            return
        self.story("medium")
        if run in ("medium-plain", "medium-mistakes", "medium-trouble", "medium-stuck"):
            self.gate6(run.split("-", 1)[1])
        self.spell_box(run in ("medium-fakebox", "medium-unplug"))
        if not run.startswith("medium-stuck"):
            self.no_autopilot_skip()
        if run not in ("medium-fakebox", "medium-unplug"):
            self.basic_box()
        if run == "medium-plain":
            self.keypad_typed(self.code or "4721")
            self.absent(r"^\[Quest\] (fizzle|ward hit|code wrong)", "no fizzle, no ward hit, no wrong code")
            self.two_reflections()
            self.absent(r"^\[Quest\] attack \w+ unanswered$", "no unanswered attack")
            self.result_is({"code": "right", "keypad": "sim", "wardHits": "0", "wrongCodes": "0", "helped": "0", "skipped": "0",
                            "asked": str(self.medium_steps) if not self.built else (lambda v: v is not None),
                            "firstTry": lambda v: v is not None and v == (self.result() or {}).get("asked")},
                           "result: code=right, keypad=sim, wardHits=0, helped=0, skipped=0, firstTry=asked")
        elif run == "medium-mistakes":
            self.seq([r"^\[Quest\] code wrong 1$", r"^\[Quest\] keypad \* \(____\)$", r"^\[Quest\] code right$"],
                     "a wrong code, then a cleared entry (*), then the right code")
            self.seq([r"^\[Quest\] stage CorridorDragon$", r"^\[Quest\] attack Fireball \(", r"^\[Quest\] ward hit Fireball \(1\)$",
                      r"^\[Quest\] attack Fireball unanswered$"], "a ward hit from the first fireball (unanswered)")
            self.seq([r"^\[Quest\] ward hit Fireball \(1\)$", r"^\[Quest\] fizzle WrongSpell \(zigzag\) at CorridorDragon$",
                      r"^\[Quest\] spell Shield on Fireball "], "a zigzag in the second fireball's window (a wrong spell), then a Shield")
            self.two_reflections()
            if "DragonFire" in self.expected():
                first = KIND_OF[self.plan.letters("DragonFire")[0]]
                self.seq([r"^\[Quest\] stage DragonFire$", r"^\[Quest\] attack %s \(" % first, r"^\[Quest\] ward hit %s \(1\)$" % first,
                          r"^\[Quest\] attack %s unanswered$" % first, r"^\[Quest\] spell Shield on DragonBreath "],
                         "a ward hit from the fire's first attack (%s), then the Shield turns the next one back" % first)
            if "DragonDive" in self.expected():
                self.seq([r"^\[Quest\] stage DragonDive$", r"^\[Quest\] fizzle OffTarget \(thrust\) at DragonDive$",
                          r"^\[Quest\] attack Dive unanswered$", r"^\[Quest\] dragon PullingUp$", r"^\[Quest\] attack Dive \(",
                          r"^\[Quest\] spell Ignite on DragonHead "],
                         "the dive: a thrust beside it (OffTarget), unanswered, the pull-up, then a thrust into its eyes")
            if "DragonRage" in self.expected() and "d" in self.plan.letters("DragonRage"):
                self.seq([r"^\[Quest\] stage DragonRage$", r"^\[Quest\] fizzle WrongSpell \(circle\) at DragonRage$", r"^\[Quest\] attack Dive unanswered$",
                          r"^\[Quest\] spell Ignite on DragonHead "], "the rage: a circle at its leaping dive (a wrong spell), the rake, then the thrust")
            self.result_is({"code": "right", "wrongCodes": lambda v: v not in (None, "0"),
                            "wardHits": lambda v: v is not None and int(v) >= (2 if "DragonFire" in self.expected() else 1)},
                           "result: code=right, wrongCodes and the ward hits counted")
        elif run == "medium-trouble":
            self.seq([r"^\[Quest\] keypad \d", r"^\[Quest\] stage CodeDoor$"], "keys typed during the walk count (a keypad line before stage CodeDoor)")
            self.absent(r"^\[Quest\] restart$", "no restart while away at the code door", until=r"^\[Quest\] stage Chasm$")
            self.seq([r"^\[Quest\] code right$", r"^\[Quest\] code door opens \(keypad\)$"], "the door opens on the 4th key")
            self.gap(r"^\[Quest\] code \d{4}$", r"^\[Quest\] code help after ", 38, 46, "the code's help 40 s after the code shows, round trips or not")
            self.seq([r"^\[Quest\] dragon: a gesture is under way, the fireball holds before the ward$",
                      r"^\[Quest\] spell Shield on Fireball "], "a held fireball, then reflected")
            self.seq([r"^\[Quest\] keeping the circle cast for the next wind-up$", r"^\[Quest\] dragon WindUp$",
                      r"^\[Quest\] judging the circle cast kept from before the wind-up$", r"^\[Quest\] spell Shield on Fireball "],
                     "a kept circle, judged at the next wind-up")
            self.two_reflections()
            self.absent(r"^\[Quest\] ward hit Fireball", "no ward hit from the young dragon (held and kept casts both answer)")
            if "GateKey" in self.expected():
                self.seq([r"^\[Quest\] carry GateKey$", r"^\[Quest\] AUTOPILOT trouble: the player is gone for \d+ s$",
                          r"^\[Quest\] placed GateKey$"], "the player away during the key's carry: the key waits, then is placed by the player")
            if "DragonArmour" in self.expected():
                self.seq([r"^\[Quest\] stage DragonArmour$", r"^\[Quest\] fizzle NotRecognized \(lost_tracking\) at DragonArmour$",
                          r"^\[Quest\] spell Disintegration on DragonChest "], "a lost result in phase 2, then the zigzag")
                n = self.plan.count("DragonArmour")
                if "s" in self.plan.letters("DragonArmour"):
                    self.seq([r"^\[Quest\] stage DragonArmour$", r"^\[Boss\] ward 0\.00$", r"^\[Quest\] dragon: the ward breaks: the player is knocked back",
                              r"^\[Quest\] DragonArmour starts again from step 1 of %d" % n, r"^\[Quest\] step DragonArmour 1/%d$" % n, r"^\[Boss\] ward 1\.00$",
                              r"^\[Quest\] done DragonArmour "],
                             "the ward broken by the slashes: the knockback, the armour again from step 1 of %d (the ward whole again), then done" % n)
                else:
                    self.report(None, "the ward broken by the armour's slashes: the plan's armour (%s) has no slash" % self.plan.letters("DragonArmour"))
            if "DragonDive" in self.expected():
                self.seq([r"^\[Quest\] stage DragonDive$", r"^\[Quest\] fizzle WrongSpell \(circle\) at DragonDive$",
                          r"^\[Quest\] spell Ignite on DragonHead "], "a circle in the dive (the brief shield, a wrong spell), then the thrust")
                self.seq([r"^\[Quest\] fizzle WrongSpell \(circle\) at DragonDive$", r"^\[Quest\] .*(keep|kept).*thrust",
                          r"^\[Quest\] spell Ignite on DragonHead "], "a thrust kept from the end of the next circling, judged in the dive")
            self.has(r"^\[Quest\] AUTOPILOT trouble: the sensor stalls", "a sensor stall")
        elif run in ("medium-stuck", "medium-stuck-nokeypad"):
            if run == "medium-stuck-nokeypad":
                self.has(r"^\[Quest\] code door: keypad none", "code door: keypad none (type the code on the keyboard)")
                self.absent(r"^\[Quest\] keypad ", "no keypad line (the codes are typed on the keyboard)")
                self.seq([r"^\[Quest\] keyboard \d \(\d{4}\)$", r"^\[Quest\] code wrong 1$", r"^\[Quest\] keyboard \d \(\d{4}\)$",
                          r"^\[Quest\] code wrong 2$", r"^\[Quest\] skip CodeDoor \w+ \(operator\)$", r"^\[Quest\] code door opens \(skip\)$"],
                         "two wrong codes typed on the keyboard, then the operator's Enter opens the door")
                self.result_is({"keypad": "none", "code": "skip", "wrongCodes": "2"}, "result: keypad=none, code=skip, wrongCodes=2")
            self.seq([r"^\[Quest\] code wrong 1$", r"^\[Quest\] code wrong 2$"], "two wrong codes")
            self.has(r"^\[Quest\] code help after ", "the code's help line")
            self.seq([r"^\[Quest\] code wrong 2$", r"^\[Quest\] code door opens \((keypad|skip|keyboard)\)$"],
                     "then the door opens on the right code or the operator's Enter, never by itself")
            self.stuck("medium")
            self.result_is({"budget": lambda v: v is not None and v.startswith("off")}, "result: budget=off (-quest-budget off)")
        elif run == "medium-budget":
            self.has(r"^\[Quest\] budget ", "a '[Quest] budget ...' line for the operator")
            self.two_reflections()
            self.result_is({"asked": str(self.medium_steps) if not self.built else (lambda v: v is not None), "skipped": "0", "helped": "0",
                            "budget": lambda v: v is not None and v != "ok"},
                           "result: nothing skipped or helped by the budget (asked=%d, skipped=0, helped=0), budget not ok" % self.medium_steps)
        elif run == "medium-nokeypad":
            self.has(r"^\[Quest\] code door: keypad none", "code door: keypad none")
            self.absent(r"^\[Quest\] keypad ", "no keypad line (no autopilot keys)")
            self.door_waits_then_keyboard(r"^\[Quest\] code \d{4}$", 30, "the door stays shut 30 s past the code, then the keyboard")
            self.result_is({"keypad": "none"}, "result: keypad=none")
        elif run == "medium-fake":
            # 8.7: fake mode as a tester plays it (QuestAutopilot.Fake: a virtual mouse is the wand, the keys 1-4 cast);
            # the code is typed on the keyboard, whose digits reach the code entry and not fake mode's gestures.
            self.has(r"^\[Quest\] AUTOPILOT fake mode: ", "the autopilot plays fake mode (a virtual mouse, the keys 1-4)")
            self.has(r"^\[WandInput\] Fake input ON ", "[WandInput] Fake input ON")
            self.absent(r"^\[Quest\] AUTOPILOT fake mode (needs|has no key)", "fake mode had every input it needed")
            self.has(r"^\[Quest\] code door: keypad none", "code door: keypad none (type the code on the keyboard)")
            self.keypad_typed(self.code or "4721", "keyboard")
            self.absent(r"^\[Quest\] fizzle ", "no fizzle at the code door (its digits are not gestures)",
                        until=r"^\[Quest\] stage Chasm$", start=max(self.find(r"^\[Quest\] code door: keypad none"), 0))
            self.result_is({"code": "keyboard", "keypad": "none", "skipped": "0",
                            "asked": str(self.medium_steps) if not self.built else (lambda v: v is not None)},
                           "result: code=keyboard, keypad=none, skipped=0")
        elif run == "medium-unplug":
            self.has(r"^\[ArduinoLink\] connected to the wizard Arduino on ", "the probe connects to the fake box")
            self.seq([r"^\[Quest\] code \d{4}$", r"^\[ArduinoLink\] lost the Arduino ", r"^\[Quest\] code door opens \(keyboard\)$"],
                     "the box is pulled mid-stage, the door stays shut, then the keyboard")
            self.door_waits_then_keyboard(r"^\[ArduinoLink\] lost the Arduino ", 26, "the door stays shut after the unplug, then the keyboard")
            # The box plugged back 6 s later (b2-runs.sh's script): the door takes the box's keys again and the box
            # shows the code again; the keyboard still works (the autopilot types there 30 s after the code).
            self.seq([r"^\[ArduinoLink\] lost the Arduino ", r"^\[Quest\] code door: the box is back",
                      r"^\[Quest\] arduino: the box is (connected|back), SHOW CODE ____ again$", r"^\[Quest\] code door opens \(keyboard\)$"],
                     "plugged back: the door takes the box again, the box shows the code again, then the keyboard opens it")
            self.box_summary({"unplugged": "1"})
        elif run == "medium-fakebox":
            self.has(r"^\[ArduinoLink\] connected to the wizard Arduino on ", "the probe connects to the fake box")
            code = self.code or "4721"
            self.seq([r"^\[ArduinoLink\] <- KEY %s$" % k for k in code], "real KEY lines %s from the box" % " ".join(code))
            self.keypad_typed(code)
            self.seq([r"^\[Quest\] arduino SHOW CODE ____$", r"^\[ArduinoLink\] <- Spell cast: SHOW CODE ____$"],
                     "SHOW CODE ____ sent at the code and answered")
            kinds = self.pairing()
            want = {"HEAL", "SHOW", "SHIELD", "FIRE", "LIGHT", "OFF"} | ({"WIN"} if "FinalCrystal" in self.expected() else set())
            self.report(want <= kinds, "the box answered every kind of command: %s" % ", ".join(sorted(kinds)) +
                        ("" if want <= kinds else " (missing %s)" % ", ".join(sorted(want - kinds))))
            if "FinalCrystal" in self.expected():
                self.seq([r"^\[Quest\] act 3 ended$", r"^\[Quest\] arduino WIN$", r"^\[ArduinoLink\] <- Spell cast: WIN$"], "WIN at the dawn, answered")
            # The box's ** outside the code door (the fake box presses it at the chasm): it skips nothing.
            stars = [i for i, line in enumerate(self.lines) if line == "[ArduinoLink] <- KEY *"]
            door = self.find(r"^\[Quest\] code door opens ")
            late = [i for i in stars if i > door >= 0]
            if len(late) >= 2:
                self.report(self.find(r"^\[Quest\] skip ") < 0, "the box's ** after the door skips nothing (no skip line)")
            else:
                self.report(False, "the fake box pressed ** after the door (%d KEY * line(s) after it)" % len(late))
            self.result_is({"keypad": "box", "arduino": "connected", "code": "right"}, "result: keypad=box, arduino=connected")
            self.box_summary({"unknown": "0", "keys_sent": lambda v: v is not None and int(v) >= 6})
        else:
            self.report(False, "unknown run name")

    # ---- the level tour

    def tour(self):
        shots = [m.group(1) for m in (re.match(r"^\[QuestLevelTour\] \d+-(\S+) fps=", line) for line in self.lines) if m]
        checks = [line for line in self.lines if line.startswith("[QuestLevelTour] render check ")]
        done = self.find(r"^\[QuestLevelTour\] DONE ")
        exceptions = [line for line in self.lines if re.search(r"[A-Za-z]Exception(:| )|^Crash!!!|Received signal", line)]
        self.report(not exceptions, "no exception" + ("" if not exceptions else ": " + exceptions[0][:140]))
        self.report(done >= 0 and "FAILED" not in self.lines[done], "the tour ends: " + (self.lines[done] if done >= 0 else "no DONE line"))
        self.report(len(shots) > 0, "%d view(s) saved with their fps: %s" % (len(shots), ", ".join(shots[:60])))
        bad = [c for c in checks if not c.rstrip().endswith(": OK")]
        self.report(len(checks) > 0 and not bad, "%d render check(s), all OK" % len(checks) + ("" if not bad else ": " + bad[0][:200]))
        if not self.built:
            for word in ("stair", "gate", "yard", "gatehouse", "cave", "dawn"):
                self.report(any(word in s for s in shots), "a view of the %s" % word)
        if self.tour_dir:
            pictures = glob.glob(os.path.join(self.tour_dir, "*.png")) + glob.glob(os.path.join(self.tour_dir, "*.jpg"))
            self.report(len(pictures) >= len(shots) > 0, "%d picture(s) in %s" % (len(pictures), self.tour_dir))

    # ---- the editor self tests

    def selftest(self):
        text = "\n".join(self.lines)
        m = re.search(r"(\d+) check\(s\) passed, (\d+) failed", text)
        self.report(m is not None and m.group(2) == "0", "QuestGameplaySelfTest: " + (m.group(0) if m else "no '[QuestSelfTest] N check(s) passed, M failed' line"))
        self.report("[QuestDragonCheck] self test: the grey-box dragon and Dragon.fbx pass" in text,
                    "QuestDragonCheck.RunSelfTest: the grey-box dragon and Dragon.fbx pass")
        result = next((line for line in self.lines if "== RESULT:" in line), None)
        self.report(result is not None and "RESULT: OK" in result, "the editor run: " + (result.strip() if result else "no RESULT line"))


def selftest():
    """Tools/b2-check.py --selftest: the plan reading and the plan-derived rules on made-up lines (no log needed)."""
    failures = []

    def check(ok, what):
        print("   %s %s" % ("ok  " if ok else "FAIL", what))
        if not ok:
            failures.append(what)

    demo_line = "[Quest] fight plan: demo (%s) steps 7 health 1.00/0.77/0.64/0.47/0.25" % PRESETS["demo"]
    length = "[Quest] length medium (6 stage(s): DragonFire, DragonArmour, DragonDive, DragonRage, DragonPortcullis, FinalCrystal)"
    plan, problems = plan_of(["x", demo_line, length])
    check(plan.logged and plan.name == "demo" and plan.steps == 7 and not problems and plan.played == FIGHT and
          [plan.count(s) for s in FIGHT] == [2, 1, 1, 2, 1] and plan.health == [1.00, 0.77, 0.64, 0.47, 0.25] and plan.shuffle["DragonRage"] and
          plan.letters("DragonArmour") == "p" and plan.letters("DragonRage") == "sd" and plan.ends_in_air("DragonRage"),
          "the demo line (29 Nov 2026): 2/1/1/2/1 steps, all five phases, health 1.00/0.77/0.64/0.47/0.25, one plate, the rage s then d")
    plan, problems = plan_of(["x", length])
    check(not plan.logged and plan.name == "classic" and plan.steps == 16 and not problems and [plan.count(s) for s in FIGHT] == [3, 5, 2, 5, 1] and
          plan.health == PRESET_HEALTH["classic"], "no plan line (a log from before 25 Nov 2026): the classic plan, 3/5/2/5/1, health to 0.13")
    plan, problems = plan_of(["x", demo_line, demo_line, length])
    check(any("2 plan lines" in p for p in problems), "two plan lines: a problem (%s)" % "; ".join(problems))
    plan, problems = plan_of(["x", length, demo_line])
    check(any("after the length line" in p for p in problems), "a plan line after the length line: a problem")
    plan, problems = plan_of(["[Quest] fight plan: demo (%s) steps 8 health 1.00/0.77/0.64/0.47/0.25" % PRESETS["demo"]])
    check(any("its letters make 7" in p for p in problems), "a step count that is not the letters': a problem")
    # the 10-spell demo of 25-29 Nov as a custom plan (its armour psp, its rage bsd): still read right
    plan, problems = plan_of(["[Quest] fight plan: custom (demo,fire=bb,armour=psp,dive=d,rage=bsd,portcullis=c,variants=ab/cda) steps 10 health 1.00/0.82/0.61/0.47/0.20"])
    check(not problems and plan.steps == 10 and [plan.count(s) for s in FIGHT] == [2, 3, 1, 3, 1] and plan.health == [1.00, 0.82, 0.61, 0.47, 0.20],
          "the old 10-spell demo, logged as a custom plan: 2/3/1/3/1 steps, health 1.00/0.82/0.61/0.47/0.20")
    plan, problems = plan_of(["[Quest] fight plan: custom (demo,fire=bb,armour=psp,dive=d,rage=off,portcullis=c,variants=ab/cda) steps 7 health 1.00/0.75/0.46/0.27"])
    check(not problems and plan.played == ["DragonFire", "DragonArmour", "DragonDive", "DragonPortcullis"] and plan.steps == 7 and
          plan.next_played("DragonDive") == "DragonPortcullis" and plan.previous_played("DragonPortcullis") == "DragonDive" and
          plan.health_at("DragonPortcullis") == 0.27 and not plan.plays("DragonRage"), "the rage off: four phases, the dive's next is the portcullis")
    plan, problems = plan_of(["[Quest] fight plan: custom (demo,fire=bb,armour=psp,dive=off,rage=bs.fixed,portcullis=c,variants=ab/cda) steps 8 health 1.00/0.76/0.49/0.25"])
    check(not problems and not plan.shuffle["DragonRage"] and plan.letters("DragonRage") == "bs" and not plan.ends_in_air("DragonRage") and
          not plan.has_dive(), "a fixed rage without a dive: not shuffled, it ends on the ground, no dive in the plan")
    plan, problems = plan_of(["[Quest] fight plan: custom (demo,fire=bb,armour=psp,dive=d,rage=off,portcullis=c,variants=ab/cda) steps 7 health 1.00/0.75/0.27/0.46"])
    check(any("fall strictly" in p for p in problems), "a health that does not fall: a problem")
    # the medium list and its steps follow the plan
    handle, tmp = tempfile.mkstemp(suffix=".log", prefix="b2-check-selftest-")
    os.close(handle)
    try:
        with open(tmp, "w") as f:
            f.write("[Quest] fight plan: custom (demo,fire=b,armour=off,dive=d,rage=off,portcullis=c,variants=ab/cda) steps 3 health 1.00/0.79/0.46\n")
            f.write("[Quest] stage DragonDive\n[Boss] health 0.795\n[Quest] step DragonDive 1/1\n")
        c = Checker("medium-plain", tmp)
        check(c.medium == [s for s in MEDIUM if s not in ("DragonArmour", "DragonRage")] and c.medium_steps == 11,
              "medium without the armour and the rage: %d stages, 8 + 3 = %d steps" % (len(c.medium), c.medium_steps))
        print("   (the numeric health check on a made-up log:)")
        c.phase_health("DragonDive")
        check(c.results[-1] is True, "the health 0.795 when the dive begins matches the plan's 0.79 (within 0.01)")
        with open(tmp, "w") as f:
            f.write("[Quest] fight plan: custom (demo,fire=b,armour=off,dive=d,rage=off,portcullis=c,variants=ab/cda) steps 3 health 1.00/0.79/0.46\n")
            f.write("[Quest] stage DragonDive\n[Boss] health 0.81\n[Quest] step DragonDive 1/1\n")
        c = Checker("medium-plain", tmp)
        print("   (the next line must say FAIL:)")
        c.phase_health("DragonDive")
        check(c.results[-1] is False, "the health 0.81 does not match the plan's 0.79")
    finally:
        if os.path.exists(tmp):
            os.remove(tmp)
    check(exit_before("DragonPortcullis") == "Gatehouse" and exit_before("DragonDive") == "Air" and exit_before("DragonArmour") == "Ground" and
          exit_before("DragonRage") == "Ground" and EXIT_MOVES["Gatehouse"] == ("take-off-veer", "veer"), "the exits by the next phase (QuestFightPlan.ExitBefore)")
    check(rage_order_ok("bsdbd") and rage_order_ok("sbd") and not rage_order_ok("dbsbd") and not rage_order_ok("bbsd") and not rage_order_ok("bsdd") and
          rage_order_ok("bs") and rage_order_ok("d"), "the rage's rules (QuestDragon.RageOrderOk)")
    def canonical(spec):
        """A made-up canonical spec for a run's short spec (as QuestFightPlan.ToSpec writes it, on this file's PRESETS)."""
        p = FightPlan("x", spec)
        items = [p.base] + ["%s=%s" % (k, phase_item(FIGHT_KEYS[k], (p.moves[FIGHT_KEYS[k]] or "off") +
                                                     ("" if not p.moves[FIGHT_KEYS[k]] or p.shuffle[FIGHT_KEYS[k]] == (k == "rage") else
                                                      ".shuffle" if p.shuffle[FIGHT_KEYS[k]] else ".fixed")))
                            for k in ("fire", "armour", "dive", "rage", "portcullis")]
        return ",".join(items + ["variants=" + p.variants])

    for run, spec in sorted(FIGHT_RUNS.items()):
        p = FightPlan("classic" if spec == "classic" else "custom", canonical(spec))
        check(p.played[0] == "DragonFire" and p.played[-1] == "DragonPortcullis" and not run_spec_problems(spec, p),
              "%s: its spec reads (%s), the fire first and the portcullis last; its own plan line passes (%s)" % (run, spec, p.spec))
    wrong = FightPlan("custom", "demo,fire=bb,armour=psp,dive=d,rage=bsd,portcullis=c,variants=ab/cda")
    check(any("DragonRage=bsd, not off" in w for w in run_spec_problems("demo,rage=off", wrong)) and
          run_spec_problems("classic", wrong) and run_spec_problems("demo,dive=off,rage=sbbs.fixed", wrong),
          "a run whose plan line is not its own spec: a problem (%s)" % "; ".join(run_spec_problems("demo,rage=off", wrong)))
    check(any("DragonDive is off" in w for w in run_spec_problems("demo,rage=off", FightPlan("custom", canonical("demo,dive=off,rage=off")))),
          "a phase the run leaves on, off in the log: a problem")
    shuffled = FightPlan("custom", canonical("demo,dive=off,rage=sbbs"))
    check(run_spec_problems("demo,dive=off,rage=sbbs.fixed", shuffled) == ["DragonRage=sbbs, not sbbs.fixed"] and phase_item("DragonRage", "bsd.shuffle") == "bsd" and
          phase_item("DragonFire", "bb.fixed") == "bb", "a shuffled rage where the run fixes it: a problem; a phase's default mode is not written")
    # a 1-step rage: its one step line is its first and its last (one '1/1' line)
    handle, tmp = tempfile.mkstemp(suffix=".log", prefix="b2-check-selftest-")
    os.close(handle)
    try:
        with open(tmp, "w") as f:
            f.write("[Quest] fight plan: custom (demo,fire=b,armour=off,dive=d,rage=d,portcullis=c,variants=ab/cda) steps 4 health 1.00/0.82/0.56/0.38\n"
                    "[Quest] rage order: Dive\n[Quest] stage DragonRage\n[Quest] dragon: wounded, it rises in fury\n[Quest] step DragonRage 1/1\n"
                    "[Quest] attack Dive (4.5 s)\n[Quest] attack Dive answered\n[Quest] spell Ignite on DragonHead (thrust, 0.90, 1.2 s)\n"
                    "[Quest] done DragonRage time=9.0 misses=0 helped=0 wardHits=0\n")
        c = Checker("act3-minimal", tmp)
        print("   (a 1-step rage on a made-up log:)")
        c.dragon_rage()
        check(c.results and all(r is True for r in c.results), "a 1-step rage (rage=d): its order, its one step line, its answer")
    finally:
        if os.path.exists(tmp):
            os.remove(tmp)
    print("SELFTEST: %s (%d failed)" % ("PASS" if not failures else "FAIL", len(failures)))
    return 0 if not failures else 1


def follow(path, out, stop_after=1800):
    """Writes '<seconds since start>\\t<line>' for every line appended to path (waits for it to appear)."""
    start = time.monotonic()
    while not os.path.exists(path):
        if time.monotonic() - start > 120:
            return 1
        time.sleep(0.05)
    position = 0
    rest = b""
    with open(out, "w", buffering=1) as o:
        while time.monotonic() - start < stop_after:
            try:
                with open(path, "rb") as f:
                    f.seek(position)
                    data = f.read()
                    position = f.tell()
            except FileNotFoundError:
                data = b""
            if data:
                now = time.monotonic() - start
                rest += data
                *lines, rest = rest.split(b"\n")
                for line in lines:
                    o.write("%.2f\t%s\n" % (now, line.decode("utf-8", "replace").rstrip("\r")))
                    if line.startswith(b"[Quest] AUTOPILOT DONE") or line.startswith(b"[QuestLevelTour] DONE"):
                        stop_after = min(stop_after, now + 10)
            time.sleep(0.05)
    return 0


def main(argv):
    if argv[:1] in (["--list"], ["-h"], ["--help"]):
        print(__doc__)
        return 0
    if argv[:1] == ["--selftest"]:
        return selftest()
    if argv[:1] == ["follow"] and len(argv) >= 3:
        return follow(argv[1], argv[2], float(argv[3]) if len(argv) > 3 else 1800)
    if len(argv) < 2:
        print(__doc__)
        return 2
    run, log = argv[0], argv[1]
    opts = {"--timed": None, "--box": None, "--code": None, "--tour-dir": None, "--scale": "0.2"}
    built = any_plan = False
    i = 2
    while i < len(argv):
        if argv[i] == "--built":
            built = True
            i += 1
        elif argv[i] == "--any-plan":
            any_plan = True
            i += 1
        elif argv[i] in opts and i + 1 < len(argv):
            opts[argv[i]] = argv[i + 1]
            i += 2
        else:
            print("unknown argument: " + argv[i])
            return 2
    if not os.path.exists(log):
        print("no such log: " + log)
        return 2
    return Checker(run, log, opts["--timed"], opts["--box"], opts["--code"], built, opts["--tour-dir"], float(opts["--scale"]), any_plan).check()


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
