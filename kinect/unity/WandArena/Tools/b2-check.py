#!/usr/bin/env python3
"""Checks one run of Tools/b2-runs.sh (the Build 2 runs of QUEST-SPEC-ACTS-2-3.md 12.2, under THE PLAYER DOES IT)
against what the spec says it must show. INTEGRATOR tool; b2-runs.sh calls it, and it can be run alone on kept logs.

Usage: Tools/b2-check.py <run> <log> [--timed <timed.log>] [--box <fake-box.log>] [--code dddd] [--built]
                         (without --code: the code the log shows, "[Quest] code dddd")
                         [--tour-dir <folder>] [--scale <help scale>]
       Tools/b2-check.py follow <Player.log> <out> [seconds]   (b2-runs.sh: writes "<seconds>\\t<line>" as the log grows)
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
      GateKey, DragonFire, DragonArmour, DragonDive, DragonRage, DragonPortcullis, FinalCrystal), the acts (act 1, act 1
      ended, act 2, rooms act 2, act 3, act 3 ended), a done line per stage, each stage's beats (the young dragon, the
      key, the long fight's five phases (phase 3): 3 breaths, 3 plates and 2 slashes, 2 dives, the rage's 5 attacks
      ending in the crash, the portcullis; the dawn), VICTORY only at the end, the result line of 7.1 (steps=24); nothing solves itself
      anywhere (no "solved by itself", no "any gesture", the door never opens "itself" or "no keypad", no "quick
      rules", no keypad "**" skip, autoSolved=0); the Arduino at most 8 commands a second and OFF within 3 s of an
      effect. Per run:
        plain     keypad (sim) types the code; no fizzle, ward hit or wrong code; firstTry = asked = 24; wardHits=0
        mistakes  a wrong code and a cleared entry; a ward hit from the first fireball and from the first breath;
                  the zigzag in the young dragon's window; the dive's off-target thrust and its rake (a ward hit) and
                  pull-up; a circle at the rage's first dive (a wrong spell), then the thrust
        trouble   keys during the walk, no restart while away, the code's help 40 s after the code; a held and a
                  kept shield; the player away during the key's carry (the key waits: no auto-place); a lost result;
                  the armour's slash let through until the ward breaks (the knockback, the armour again from step 1);
                  a circle in the dive (the brief shield) and a kept thrust; the sensor stall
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
  tour        the level tour (-quest-level-tour): every view saved with its fps, every render check OK
  selftest    the editor log of QuestGameplaySelfTest.Run and QuestDragonCheck.RunSelfTest (mac-check's output)
--built     check only the stages this build plays (the "[Quest] length medium (N stage(s): ...)" line), not all
            thirteen: for the days while Build 2's stages arrive one by one.
--scale     the run's help-time factor for the stuck checks (default 0.2, the stuck autopilot's).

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
import time

HERE = os.path.dirname(os.path.abspath(__file__))
COMPARE = os.path.join(HERE, "reference", "compare-act1.py")
REFERENCE = os.path.join(HERE, "reference", "act1-medium")     # gate step 6: the Act I part of the medium runs (23 Nov)

MEDIUM = ["Lantern", "CodeDoor", "Chasm", "Barrier", "CorridorDragon", "Crystal",
          "GateKey", "DragonFire", "DragonArmour", "DragonDive", "DragonRage", "DragonPortcullis", "FinalCrystal"]
SHORT = ["Lantern", "Chasm", "Barrier", "Crystal"]
STEPS = {"Lantern": 1, "CodeDoor": 0, "Chasm": 1, "Barrier": 1, "CorridorDragon": 2, "Crystal": 1, "GateKey": 1,
         "DragonFire": 3, "DragonArmour": 5, "DragonDive": 2, "DragonRage": 5, "DragonPortcullis": 1, "FinalCrystal": 1}
MEDIUM_STEPS = sum(STEPS[s] for s in MEDIUM)     # 24 (phase 3's long fight: 16 of them the dragon's)
# The spell and the target's name of each stage's success line "[Quest] spell <Spell> on <Target> (...)".
# Decision 48 (23 Nov 2026, one gesture, one spell): the crystals are Ignite, the portcullis Disintegration (the
# zigzag breaks the chain that holds it), the chasm and the key Levitation (swipe up); Restoration is retired.
SPELL_ON = {"Lantern": ("Ignite", "Lantern"), "Chasm": ("Levitation", "Plank"), "Barrier": ("Disintegration", "Barrier"),
            "CorridorDragon": ("Shield", "Fireball"), "Crystal": ("Ignite", "Crystal"), "GateKey": ("Levitation", "GateKey"),
            "DragonFire": ("Shield", "DragonBreath"), "DragonArmour": ("Disintegration", "DragonChest"),
            "DragonDive": ("Ignite", "DragonHead"), "DragonRage": ("(Shield|Ignite)", "(DragonBreath|DragonHead)"),
            "DragonPortcullis": ("Disintegration", "Portcullis"),
            "FinalCrystal": ("Ignite", "FinalCrystal")}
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
    def __init__(self, run, log, timed=None, box=None, code=None, built=False, tour_dir=None, scale=0.2):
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
        full = MEDIUM if length in ("medium", "full") else SHORT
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
                self.report(played == MEDIUM, "%s plays all thirteen stages (%s)" % (length, ", ".join(played) or "no length line"))
        stage_lines = [self.lines[i][len("[Quest] stage "):] for i in self.find_all(r"^\[Quest\] stage \w+$")]
        self.report(stage_lines == stages, "the stage lines, in order: %s" % ", ".join(stage_lines) +
                    ("" if stage_lines == stages else " (want %s)" % ", ".join(stages)))
        self.seq([DONE % s for s in stages], "a done line for each stage, in order")
        last = stages[-1]
        self.absent(r"^\[Quest\] restart$", "no restart before AUTOPILOT DONE", until=r"^\[Quest\] AUTOPILOT DONE")
        self.seq([DONE % last, r"^\[Quest\] VICTORY$", r"^\[Quest\] result "], "VICTORY after the last stage (%s), then the result line" % last)
        self.report(self.count(r"^\[Quest\] VICTORY$") == 1, "one VICTORY (none after the first crystal)")
        # -quest-start-act cuts the run to the act's stages (the result counts only them); otherwise every step of the length.
        self.result_keys(length, sum(STEPS[s] for s in (stages if first or self.built else MEDIUM)))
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
            self.dragon_fire()
        if "DragonArmour" in stages:
            self.dragon_armour()
        if "DragonDive" in stages:
            self.dragon_dive()
        if "DragonRage" in stages:
            self.dragon_rage()
        if "DragonPortcullis" in stages:
            self.dragon_portcullis()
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

    def phase_answers(self, stage, pattern, want, what):
        """A boss phase (phase 3): at least 'want' answers in its span, or the operator's skip of the whole phase."""
        i, end = self.stage_span(stage)
        if i < 0:
            return self.report(None, what + ": no stage %s" % stage)
        skipped = self.count(r"^\[Quest\] skip %s " % stage, i, end) > 0
        n = self.count(pattern, i, end)
        return self.report(n >= want or skipped, "%s: %d of %d%s" % (what, n, want, " (the operator skipped the phase)" if skipped else ""))

    def dragon_fire(self):
        self.seq([r"^\[Quest\] stage DragonFire$", r"^\[Quest\] dragon Arriving$", r"^\[Quest\] step DragonFire 1/3$",
                  r"^\[Quest\] dragon WindUp$", r"^\[Quest\] attack Breath \(\d+\.\d s\)$",
                  r"^\[Quest\] (spell Shield on DragonBreath |skip DragonFire)", r"^\[Quest\] done DragonFire "],
                 "phase 1 (5.1): the arrival, the wind-up, the breath, the Shield, done")
        self.seq([r"^\[Quest\] stage DragonFire$", r"^\[Quest\] dragon WindUp$", r"^\[Quest\] dragon wind-up 2\.4 s"],
                 "the first breath's wind-up at the Hint speed (2.4 s)")
        self.phase_answers("DragonFire", r"^\[Quest\] attack Breath answered$", 3, "phase 1: three breaths turned back")
        if not self.phase_skipped("DragonFire"):
            self.seq([r"^\[Quest\] step DragonFire 1/3$", r"^\[Quest\] spell Shield on DragonBreath ", r"^\[Quest\] dragon Hit$",
                      r"^\[Quest\] step DragonFire 2/3$"], "a breath turned back: it chokes (Hit), then the next breath's step")
        self.seq([r"^\[Quest\] stage DragonFire$", r"^\[Quest\] done DragonFire ", r"^\[Quest\] dragon Stunned$"],
                 "stunned after the third breath")
        self.seq([r"^\[Quest\] stage DragonFire$", r"^\[Boss\] health 1\.00$", r"^\[Boss\] ward 1\.00$"], "the fight's bars: health 1.00, ward 1.00")

    def dragon_armour(self):
        self.seq([r"^\[Quest\] stage DragonArmour$", r"^\[Quest\] step DragonArmour 1/5$",
                  r"^\[Quest\] (spell Disintegration on DragonChest |skip DragonArmour)", r"^\[Quest\] done DragonArmour "],
                 "phase 2 (5.2): Disintegration on the chest, done")
        self.phase_answers("DragonArmour", r"^\[Quest\] spell Disintegration on DragonChest ", 3, "phase 2: three plates shattered")
        self.phase_answers("DragonArmour", r"^\[Quest\] attack Swipe answered$", 2, "phase 2: two fire slashes thrown back")
        if not self.phase_skipped("DragonArmour"):
            self.seq([r"^\[Quest\] stage DragonArmour$", r"^\[Quest\] dragon wind-up \d+\.\d s: it raises a wing to slash", r"^\[Quest\] attack Swipe \(\d+\.\d s\)$"],
                     "a slash: the wing raised (the wind-up), then the crescent of fire flies")
        self.seq([r"^\[Quest\] stage DragonArmour$", r"^\[Quest\] done DragonArmour ", r"^\[Quest\] dragon TakingOff$"], "after the last plate it takes to the air")

    def dragon_dive(self):
        self.seq([r"^\[Quest\] stage DragonDive$", r"^\[Quest\] dragon TakingOff$|^\[Quest\] dragon Circling$", r"^\[Quest\] dragon WindUp$",
                  r"^\[Quest\] dragon Diving$", r"^\[Quest\] attack Dive \(\d+\.\d s\)$",
                  r"^\[Quest\] (spell Ignite on DragonHead |skip DragonDive)", r"^\[Quest\] done DragonDive "],
                 "phase 3 (5.3): circling, wind-up, the dive, Ignite on the head, done")
        self.has(r"^\[Quest\] attack Dive \(4\.5 s\)$", "the first dive at the Hint speed (4.5 s)")
        self.phase_answers("DragonDive", r"^\[Quest\] attack Dive answered$", 2, "phase 3: two dives blinded")
        self.seq([r"^\[Quest\] stage DragonDive$", r"^\[Quest\] dragon: blinded, it falls out of the sky", r"^\[Quest\] done DragonDive ",
                  r"^\[Quest\] stage DragonRage$", r"^\[Quest\] dragon: blinded, it slams into the yard", r"^\[Quest\] dragon: wounded, it rises in fury"],
                 "after the second flare it falls out of the sky and slams into the yard in the rage's breather, then rises in fury")
        i, end = self.stage_span("DragonDive")
        if i >= 0:
            missed, raked = self.count(r"^\[Quest\] attack Dive unanswered$", i, end), self.count(r"^\[Quest\] ward hit Dive ", i, end)
            self.report(missed == raked, "every unanswered dive rakes the ward (%d unanswered, %d ward hits)" % (missed, raked))

    def dragon_rage(self):
        self.seq([r"^\[Quest\] rage order: (Breath|Swipe|Dive)(, (Breath|Swipe|Dive)){3}, Dive$", r"^\[Quest\] stage DragonRage$"],
                 "the rage's order for this run (five attacks, the last a dive)")
        if self.phase_skipped("DragonRage"):
            self.seq([r"^\[Quest\] stage DragonRage$", r"^\[Quest\] step DragonRage 1/5$", r"^\[Quest\] skip DragonRage ", r"^\[Quest\] done DragonRage ",
                      r"^\[Quest\] dragon Crashing$", r"^\[Quest\] stage DragonPortcullis$"],
                     "phase 4 (the rage), skipped by the operator: it still crashes into the gatehouse, then the portcullis")
        else:
            self.seq([r"^\[Quest\] stage DragonRage$", r"^\[Quest\] dragon: wounded, it rises in fury", r"^\[Quest\] step DragonRage 1/5$",
                      r"^\[Quest\] step DragonRage 5/5$", r"^\[Quest\] spell Ignite on DragonHead ", r"^\[Quest\] done DragonRage ",
                      r"^\[Quest\] dragon Crashing$", r"^\[Quest\] stage DragonPortcullis$"],
                     "phase 4 (the rage): it rises in fury, five attacks, the last dive blinded, the crash into the gatehouse, then the portcullis")
        self.phase_answers("DragonRage", r"^\[Quest\] attack (Breath|Swipe|Dive) answered$", 5, "phase 4: five attacks answered")
        self.seq([r"^\[Boss\] health 0\.43$", r"^\[Quest\] stage DragonRage$"], "the dragon's health when the rage begins: 0.43")

    def dragon_portcullis(self):
        start = max(self.find(r"^\[Quest\] done DragonRage "), 0)
        self.seq([r"^\[Quest\] dragon Pinned$", r"^\[Quest\] dragon Dying$"], "pinned under the arch before it dies", start=start)
        self.seq([r"^\[Quest\] stage DragonPortcullis$", r"^\[Quest\] step DragonPortcullis 1/1$",
                  r"^\[Quest\] (spell Disintegration on Portcullis |skip DragonPortcullis)", r"^\[Quest\] done DragonPortcullis ",
                  r"^\[Quest\] dragon Dying$", r"^\[Quest\] dragon Dead$"],
                 "phase 4 (5.4): Disintegration breaks the chain, done, it dies", start=start)
        i, end = self.stage_span("DragonPortcullis")
        self.report(self.count(r"^\[Quest\] (attack|ward hit) ", i, end) == 0 if i >= 0 else None,
                    "phase 4 has no attack and no ward hit (only tension)")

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
        if run in ("act2", "act3"):
            first = "GateKey" if run == "act2" else "DragonFire"
            act = run[-1]
            self.seq([r"^\[Quest\] act %s$" % act, r"^\[Quest\] stage %s$" % first], "-quest-start-act %s: act %s, then %s first" % (act, act, first))
            self.absent(r"^\[Quest\] stage (Lantern|CodeDoor|Chasm|Barrier|CorridorDragon|Crystal)$", "no Act I stage")
            if run == "act3":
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
                            "asked": str(MEDIUM_STEPS) if not self.built else (lambda v: v is not None),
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
                self.seq([r"^\[Quest\] stage DragonFire$", r"^\[Quest\] attack Breath \(", r"^\[Quest\] ward hit Breath \(1\)$",
                          r"^\[Quest\] attack Breath unanswered$", r"^\[Quest\] spell Shield on DragonBreath "],
                         "a ward hit from the first breath, then the Shield turns the next one back")
            if "DragonDive" in self.expected():
                self.seq([r"^\[Quest\] stage DragonDive$", r"^\[Quest\] fizzle OffTarget \(thrust\) at DragonDive$",
                          r"^\[Quest\] attack Dive unanswered$", r"^\[Quest\] dragon PullingUp$", r"^\[Quest\] attack Dive \(",
                          r"^\[Quest\] spell Ignite on DragonHead "],
                         "the dive: a thrust beside it (OffTarget), unanswered, the pull-up, then a thrust into its eyes")
            if "DragonRage" in self.expected():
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
                self.seq([r"^\[Quest\] stage DragonArmour$", r"^\[Boss\] ward 0\.00$", r"^\[Quest\] dragon: the ward breaks: the player is knocked back",
                          r"^\[Quest\] DragonArmour starts again from step 1 of 5", r"^\[Quest\] step DragonArmour 1/5$", r"^\[Boss\] ward 1\.00$",
                          r"^\[Quest\] done DragonArmour "],
                         "the ward broken by the slashes: the knockback, the armour again from step 1 (the ward whole again), then done")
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
            self.result_is({"asked": str(MEDIUM_STEPS) if not self.built else (lambda v: v is not None), "skipped": "0", "helped": "0",
                            "budget": lambda v: v is not None and v != "ok"},
                           "result: nothing skipped or helped by the budget (asked=%d, skipped=0, helped=0), budget not ok" % MEDIUM_STEPS)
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
                            "asked": str(MEDIUM_STEPS) if not self.built else (lambda v: v is not None)},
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
    if argv[:1] == ["follow"] and len(argv) >= 3:
        return follow(argv[1], argv[2], float(argv[3]) if len(argv) > 3 else 1800)
    if len(argv) < 2:
        print(__doc__)
        return 2
    run, log = argv[0], argv[1]
    opts = {"--timed": None, "--box": None, "--code": None, "--tour-dir": None, "--scale": "0.2"}
    built = False
    i = 2
    while i < len(argv):
        if argv[i] == "--built":
            built = True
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
    return Checker(run, log, opts["--timed"], opts["--box"], opts["--code"], built, opts["--tour-dir"], float(opts["--scale"])).check()


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
