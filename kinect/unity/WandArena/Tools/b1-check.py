#!/usr/bin/env python3
"""Checks one run of Tools/b1-runs.sh (the Build 1 runs of QUEST-SPEC-ACTS-2-3.md 12.2) against what the spec says
it must show. INTEGRATOR tool; b1-runs.sh calls it, and it can be run alone on kept logs.

Usage: Tools/b1-check.py <run> <Player.log> [--timed <Player.timed.log>] [--box <fake-box.log>] [--code dddd]
       Tools/b1-check.py follow <Player.log> <out>      (b1-runs.sh: writes "<seconds>\\t<line>" while the log grows)
       Tools/b1-check.py --list                         the runs and what each checks
Prints one line per check ("ok" / "FAIL" / "skip") and a last line "RUN <run>: PASS|FAIL (n of m)". Exit 0 = pass.

The lines it reads are the contract's (QuestEvents' "[Quest] ..." lines, 8.1), ArduinoLink's ("[ArduinoLink] ...")
and the fake box's log. Short runs are gate step 6 (Tools/reference/compare-act1.py --strict); medium runs end after
the sanctum until Build 2 (the stair and the yard are not built), so they end with today's VICTORY.
"""
import os
import re
import subprocess
import sys
import time

HERE = os.path.dirname(os.path.abspath(__file__))
COMPARE = os.path.join(HERE, "reference", "compare-act1.py")
REFERENCE = os.path.join(HERE, "reference", "act1")

MEDIUM_STAGES = ["Lantern", "CodeDoor", "Chasm", "Barrier", "CorridorDragon", "Crystal"]
# The keys of the "[Quest] result" line, in this order (7.1).
RESULT_KEYS = ["length", "time", "steps", "asked", "firstTry", "helped", "autoSolved", "skipped", "wardHits", "wardStrikes",
               "notRecognized", "wrongSpell", "offTarget", "code", "wrongCodes", "keypad", "shield", "budget", "arduino"]
DONE = r"^\[Quest\] done %s time=\d+(\.\d+)? misses=\d+ helped=\d+ wardHits=\d+$"


def quest_lines(path):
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
    def __init__(self, run, log, timed, box, code):
        self.run = run
        self.lines = quest_lines(log)
        self.log = log
        self.timed = timed_lines(timed)
        self.box = quest_lines(box) if box and os.path.exists(box) else None
        self.code = code
        self.results = []

    # ---- reporting

    def report(self, ok, what):
        self.results.append(ok)
        state = "skip" if ok is None else ("ok  " if ok else "FAIL")
        print("   %s %s" % (state, what))

    # ---- primitives

    def find(self, pattern, start=0):
        rx = re.compile(pattern)
        for i in range(start, len(self.lines)):
            if rx.search(self.lines[i]):
                return i
        return -1

    def count(self, pattern):
        rx = re.compile(pattern)
        return sum(1 for line in self.lines if rx.search(line))

    def seq(self, patterns, what):
        at = 0
        for pattern in patterns:
            i = self.find(pattern, at)
            if i < 0:
                self.report(False, "%s: missing (in order) '%s'" % (what, pattern))
                return False
            at = i + 1
        self.report(True, what)
        return True

    def has(self, pattern, what):
        self.report(self.find(pattern) >= 0, what + ("" if self.find(pattern) >= 0 else ": no line '%s'" % pattern))

    def absent(self, pattern, what, until=None):
        end = self.find(until) if until else len(self.lines)
        end = len(self.lines) if end < 0 else end
        rx = re.compile(pattern)
        bad = [line for line in self.lines[:end] if rx.search(line)]
        self.report(not bad, what + ("" if not bad else ": found '%s'" % bad[0]))

    def at_least(self, pattern, n, what):
        c = self.count(pattern)
        self.report(c >= n, "%s (%d)" % (what, c))

    def result(self):
        i = self.find(r"^\[Quest\] result ")
        if i < 0:
            return None
        return dict(kv.split("=", 1) for kv in self.lines[i].split()[2:] if "=" in kv)

    def result_is(self, wanted, what):
        r = self.result()
        if r is None:
            self.report(False, what + ": no '[Quest] result' line")
            return
        bad = []
        for key, test in wanted.items():
            value = r.get(key)
            ok = test(value) if callable(test) else value == test
            if not ok:
                bad.append("%s=%s" % (key, value))
        self.report(not bad, what + ("" if not bad else ": " + ", ".join(bad)))

    def gap(self, first, second, low, high, what):
        """Seconds between the first line matching `first` and the next matching `second` (the timed log)."""
        if not self.timed:
            self.report(None, what + ": no timed log")
            return
        a = next(((t, line) for t, line in self.timed if re.search(first, line)), None)
        if a is None:
            self.report(False, what + ": no '%s' in the timed log" % first)
            return
        b = next(((t, line) for t, line in self.timed if t >= a[0] and re.search(second, line)), None)
        if b is None:
            self.report(False, what + ": no '%s' after it" % second)
            return
        seconds = b[0] - a[0]
        self.report(low <= seconds <= high, "%s: %.1f s (want %g-%g)" % (what, seconds, low, high))

    # ---- shared checks

    def basics(self):
        self.has(r"^\[Quest\] AUTOPILOT DONE", "AUTOPILOT DONE")
        exceptions = [line for line in self.lines if re.search(r"[A-Za-z]Exception(:| )|^Crash!!!|Received signal", line)]
        self.report(not exceptions, "no exception" + ("" if not exceptions else ": " + exceptions[0][:120]))

    def gate6(self, kind):
        reference = os.path.join(REFERENCE, kind + ".log")
        proc = subprocess.run([sys.executable, COMPARE, reference, self.log, "--strict"], capture_output=True, text=True)
        last = (proc.stdout.strip().splitlines() or ["(no output)"])[-1]
        self.report(proc.returncode == 0, "gate step 6 against act1/%s.log (--strict): %s" % (kind, last.strip()))
        if proc.returncode != 0:
            for line in proc.stdout.strip().splitlines()[-12:]:
                print("        " + line)

    def medium_story(self):
        self.has(r"^\[Quest\] length medium", "[Quest] length medium")
        self.seq([r"^\[Quest\] stage " + s + "$" for s in MEDIUM_STAGES], "the six stages up to the sanctum, in order")
        self.seq([r"^\[Quest\] stage Lantern$", r"^\[Quest\] code \d{4}$", r"^\[Quest\] stage CodeDoor$",
                  r"^\[Quest\] code door opens \(", r"^\[Quest\] stage Chasm$"],
                 "the code shows in the hall, the door opens before the chasm")
        self.at_least(r"^\[Quest\] spell Shield on Fireball", 1, "the young dragon: Shield on a Fireball")
        self.seq([r"^\[Quest\] stage CorridorDragon$", r"^\[Quest\] done CorridorDragon "], "done CorridorDragon")
        self.seq([r"^\[Quest\] stage Crystal$", r"^\[Quest\] VICTORY$", r"^\[Quest\] result "],
                 "medium ends after the sanctum (Build 1: today's victory), then its result line")
        self.absent(r"^\[Quest\] restart$", "no restart before AUTOPILOT DONE", until=r"^\[Quest\] AUTOPILOT DONE")
        if self.code:
            self.has(r"^\[Quest\] code %s$" % self.code, "the forced code %s" % self.code)
        self.seq([r"^\[Quest\] act 1$", r"^\[Quest\] stage Lantern$", r"^\[Quest\] act 1 ended$", r"^\[Quest\] VICTORY$"],
                 "act 1 at the start, act 1 ended before the victory")
        self.seq([r"^\[Quest\] code \d{4}$", r"^\[Quest\] code door: keypad (sim|box|none)"], "the code door's keypad mode line")
        self.seq([DONE % stage for stage in MEDIUM_STAGES], "a done line for each of the six stages, in order")
        self.seq([r"^\[Quest\] stage CorridorDragon$", r"^\[Quest\] dragon Arriving$", r"^\[Quest\] dragon Idle$",
                  r"^\[Quest\] step CorridorDragon 1/2$", r"^\[Quest\] dragon WindUp$", r"^\[Quest\] dragon Attacking$",
                  r"^\[Quest\] attack Fireball \(\d+\.\d s\)$", r"^\[Quest\] attack Fireball (answered|unanswered)$",
                  r"^\[Quest\] done CorridorDragon ", r"^\[Quest\] dragon Fleeing$", r"^\[Quest\] dragon Hidden$",
                  r"^\[Quest\] stage Crystal$"],
                 "the young dragon: arrives, step 1/2, wind-up, attack, answered or not, done, flees, hidden")
        self.has(r"^\[Quest\] attack Fireball \(4\.5 s\)$", "the first fireball at the Hint speed (4.5 s)")
        r = self.result()
        keys = [kv.split("=", 1)[0] for kv in self.lines[self.find(r"^\[Quest\] result ")].split()[2:]] if r is not None else []
        self.report(keys == RESULT_KEYS, "the result line has the keys of 7.1 in order" + ("" if keys == RESULT_KEYS else ": " + " ".join(keys)))
        self.result_is({"length": "medium", "steps": "6"}, "result: length=medium steps=6 (Build 1 plays 6 of medium's stages)")

    def two_reflections(self):
        """Two steps, each ended by a reflection: step 1/2, Shield, answered, Hit; step 2/2, Shield, answered, Hit."""
        self.seq([r"^\[Quest\] step CorridorDragon 1/2$", r"^\[Quest\] spell Shield on Fireball \(circle, ",
                  r"^\[Quest\] dragon Hit$", r"^\[Quest\] step CorridorDragon 2/2$",
                  r"^\[Quest\] spell Shield on Fireball \(circle, ", r"^\[Quest\] done CorridorDragon ",
                  r"^\[Quest\] dragon Hit$", r"^\[Quest\] dragon Fleeing$"],
                 "steps 1/2 and 2/2 each ended by a Shield, the dragon hit twice, then it flees")
        self.at_least(r"^\[Quest\] attack Fireball answered$", 2, "two attacks answered")

    def keypad_typed(self, code):
        entries = []
        for i in range(1, 5):
            shown = code[:i] + "_" * (4 - i)
            entries.append(r"^\[Quest\] keypad %s \(%s\)$" % (code[i - 1], re.escape(shown)))
        self.seq(entries + [r"^\[Quest\] code right$", r"^\[Quest\] code door opens \(keypad\)$"],
                 "keypad %s typed, code right, the door opens (keypad)" % code)

    def pairing(self):
        """Every [Quest] arduino X sent while connected has its -> X and <- Spell cast: X, in order (8.7)."""
        connected = False
        pending = []            # commands logged by the game while connected, waiting for their answer
        unanswered = []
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
                    answered += 1 if "Spell cast" in line else 0
                    if "Unknown command" in line:
                        unanswered.append(command + " (Unknown command)")
                elif command in pending:
                    # an answer out of order: count the skipped ones as unanswered
                    while pending and pending[0] != command:
                        unanswered.append(pending.pop(0))
                    pending.pop(0)
                    answered += 1
        # The last few may still be on their way when the player quits.
        trailing = pending[-3:] if pending else []
        unanswered += [c for c in pending if c not in trailing]
        self.report(sent > 0 and not unanswered,
                    "every [Quest] arduino X while connected answered 'Spell cast: X' in order (%d sent, %d answered%s)"
                    % (sent, answered, "" if not unanswered else "; not: " + ", ".join(unanswered[:6])))

    def box_summary(self, want):
        if self.box is None:
            self.report(False, "the fake box's log is missing")
            return
        line = next((line for line in reversed(self.box) if "SUMMARY commands=" in line), None)
        if line is None:
            self.report(False, "the fake box's log has no SUMMARY")
            return
        values = dict(kv.split("=", 1) for kv in line.split("SUMMARY", 1)[1].split() if "=" in kv)
        bad = []
        for key, test in want.items():
            ok = test(values.get(key)) if callable(test) else values.get(key) == test
            if not ok:
                bad.append("%s=%s" % (key, values.get(key)))
        self.report(not bad, "the fake box: " + line.split("SUMMARY", 1)[1].strip() + ("" if not bad else "  (wrong: " + ", ".join(bad) + ")"))

    # ---- the runs

    def check(self):
        run = self.run
        print("== %s (%s)" % (run, self.log))
        self.basics()
        if run.startswith("short-"):
            self.gate6(run.split("-", 1)[1])
            self.has(r"^\[Quest\] length short", "[Quest] length short")
            self.absent(r"^\[Quest\] (code|keypad|dragon|attack|ward) ", "short has no code door and no dragon")
            self.result_is({"length": "short"}, "result: length=short")
        elif run == "medium-plain":
            self.medium_story()
            if self.code:
                self.keypad_typed(self.code)
            else:
                self.seq([r"^\[Quest\] keypad \d \(\d___\)$", r"^\[Quest\] code right$", r"^\[Quest\] code door opens \(keypad\)$"],
                         "keypad (sim) typed the code, code right, the door opens (keypad)")
            self.absent(r"^\[Quest\] (fizzle|ward hit|code wrong)", "no fizzle, no ward hit, no wrong code")
            self.two_reflections()
            self.absent(r"^\[Quest\] attack Fireball unanswered$", "no unanswered attack")
            self.result_is({"length": "medium", "code": "right", "keypad": "sim", "wardHits": "0", "wrongCodes": "0",
                            "firstTry": lambda v: v is not None and v == (self.result() or {}).get("asked")},
                           "result: medium, code=right, keypad=sim, wardHits=0, firstTry=asked")
        elif run == "medium-mistakes":
            self.medium_story()
            self.seq([r"^\[Quest\] code wrong 1$", r"^\[Quest\] keypad \* \(____\)$", r"^\[Quest\] code right$"],
                     "a wrong code, then a cleared entry (*), then the right code")
            self.seq([r"^\[Quest\] stage CorridorDragon$", r"^\[Quest\] attack Fireball \(", r"^\[Quest\] ward hit Fireball \(1\)$",
                      r"^\[Quest\] attack Fireball unanswered$"], "a ward hit from the first fireball (unanswered)")
            self.seq([r"^\[Quest\] ward hit Fireball \(1\)$", r"^\[Quest\] fizzle WrongSpell \(zigzag\) at CorridorDragon$",
                      r"^\[Quest\] spell Shield on Fireball "], "a zigzag in the second fireball's window (a wrong spell), then a Shield")
            self.two_reflections()
            self.at_least(r"^\[Quest\] fizzle ", 1, "fizzle lines")
            self.result_is({"code": "right", "wrongCodes": lambda v: v not in (None, "0"),
                            "wardHits": lambda v: v not in (None, "0")}, "result: code=right, wrongCodes and wardHits counted")
        elif run == "medium-trouble":
            self.medium_story()
            self.seq([r"^\[Quest\] keypad \d", r"^\[Quest\] stage CodeDoor$"], "keys typed during the walk count (a keypad line before stage CodeDoor)")
            self.absent(r"^\[Quest\] restart$", "no restart while away at the code door", until=r"^\[Quest\] stage Chasm$")
            self.seq([r"^\[Quest\] code right$", r"^\[Quest\] code door opens \(keypad\)$"], "the door opens on the 4th key")
            self.gap(r"^\[Quest\] code \d{4}$", r"^\[Quest\] code help after ", 38, 46,
                     "the code's help 40 s after the code shows, round trips or not")
            self.seq([r"^\[Quest\] dragon: a gesture is under way, the fireball holds before the ward$",
                      r"^\[Quest\] spell Shield on Fireball "], "a held fireball, then reflected")
            self.seq([r"^\[Quest\] keeping the circle cast for the next wind-up$", r"^\[Quest\] dragon WindUp$",
                      r"^\[Quest\] judging the circle cast kept from before the wind-up$", r"^\[Quest\] spell Shield on Fireball "],
                     "a kept circle, judged at the next wind-up")
            self.two_reflections()
            self.absent(r"^\[Quest\] ward hit ", "no ward hit (held and kept casts both answer)")
        elif run == "medium-stuck":
            self.medium_story()
            self.seq([r"^\[Quest\] code wrong 1$", r"^\[Quest\] code wrong 2$"], "two wrong codes")
            # The help comes after 2 wrong codes or 40 s x 0.2 (the stuck autopilot's help times), whichever is first.
            self.has(r"^\[Quest\] code help after ", "the code's help line")
            self.seq([r"^\[Quest\] code wrong 2$", r"^\[Quest\] code door opens \((itself|keypad)\)$"],
                     "then the door opens (by itself at 90 s x 0.2, or on the right code)")
            self.has(r"^\[Quest\] done CorridorDragon .*helped=[1-9]", "the young dragon's stage ends helped (the time ladder)")
            self.seq([r"^\[Quest\] stage CorridorDragon$", r"^\[Quest\] help: CorridorDragon solved by itself ",
                      r"^\[Quest\] done CorridorDragon "], "the young dragon's stage ends by itself (52 s x 0.2)")
            self.result_is({"budget": lambda v: v is not None and v.startswith("off")}, "result: budget=off (-quest-budget off)")
        elif run == "medium-nokeypad":
            self.medium_story()
            self.has(r"^\[Quest\] code door opens \(no keypad\)$", "code door opens (no keypad)")
            self.absent(r"^\[Quest\] keypad ", "no keypad line (no autopilot keys)")
            self.has(r"^\[Quest\] code door: keypad none", "code door: keypad none")
            self.gap(r"^\[Quest\] code \d{4}$", r"^\[Quest\] code door opens \(no keypad\)$", 7.0, 9.5,
                     "the door opens by itself 8 s after the code shows")
            self.result_is({"keypad": "none"}, "result: keypad=none")
        elif run == "medium-fakebox":
            self.medium_story()
            self.has(r"^\[ArduinoLink\] connected to the wizard Arduino on ", "the probe connects to the fake box")
            code = self.code or "4721"
            self.seq([r"^\[ArduinoLink\] <- KEY %s$" % k for k in code], "real KEY lines %s from the box" % " ".join(code))
            self.keypad_typed(code)
            self.seq([r"^\[Quest\] arduino SHOW CODE ____$", r"^\[ArduinoLink\] <- Spell cast: SHOW CODE ____$"],
                     "SHOW CODE ____ sent at the code and answered")
            self.pairing()
            self.result_is({"keypad": "box", "arduino": "connected", "code": "right"}, "result: keypad=box, arduino=connected")
            self.box_summary({"unknown": "0", "keys_sent": lambda v: v is not None and int(v) >= 4})
        elif run == "medium-unplug":
            self.medium_story()
            self.has(r"^\[ArduinoLink\] connected to the wizard Arduino on ", "the probe connects to the fake box")
            self.seq([r"^\[Quest\] code \d{4}$", r"^\[ArduinoLink\] lost the Arduino ", r"^\[Quest\] code door opens \(no keypad\)$"],
                     "the box is pulled mid-stage, the door opens by itself (no keypad)")
            self.gap(r"^\[ArduinoLink\] lost the Arduino ", r"^\[Quest\] code door opens \(no keypad\)$", 6.0, 10.0,
                     "the self-opening comes about 8 s after the board drops")
            self.absent(r"^\[Quest\] code right$", "no code right (nothing was typed)")
            self.box_summary({"unplugged": "1"})
        else:
            self.report(False, "unknown run name")
        passed = sum(1 for r in self.results if r)
        counted = sum(1 for r in self.results if r is not None)
        ok = all(r is not False for r in self.results)
        print("RUN %s: %s (%d of %d checks)" % (run, "PASS" if ok else "FAIL", passed, counted))
        return 0 if ok else 1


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
                    if line.startswith(b"[Quest] AUTOPILOT DONE"):
                        stop_after = min(stop_after, now + 10)
            time.sleep(0.05)
    return 0


def main(argv):
    if argv[:1] == ["--list"]:
        print(__doc__)
        return 0
    if argv[:1] == ["follow"] and len(argv) >= 3:
        return follow(argv[1], argv[2], float(argv[3]) if len(argv) > 3 else 1800)
    if len(argv) < 2:
        print(__doc__)
        return 2
    run, log = argv[0], argv[1]
    opts = {"--timed": None, "--box": None, "--code": None}
    i = 2
    while i < len(argv):
        if argv[i] in opts and i + 1 < len(argv):
            opts[argv[i]] = argv[i + 1]
            i += 2
        else:
            print("unknown argument: " + argv[i])
            return 2
    return Checker(run, log, opts["--timed"], opts["--box"], opts["--code"]).check()


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
