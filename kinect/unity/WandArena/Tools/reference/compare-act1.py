#!/usr/bin/env python3
"""Gate step 6 of QUEST-SPEC-ACTS-2-3.md (11.4), "Act I is unchanged": every [Quest] line of a reference log
appears in the new log, in the same order. The new kinds of the dragon storyline are ignored (act, rooms, step,
done, code, keypad, dragon, attack, ward, carry, arduino, result; and placed, the twin of carry, length, the
run's length, rage, the rage's random order logged at the start, and fight, the fight plan logged at boot or a
refused -quest-fight spec; a run without the rage has no rage line). INTEGRATOR tool.

Since 23 Nov 2026 (decision 48, one gesture, one spell) the gate is the ACT I PART OF THE MEDIUM RUNS: a log of a
medium or full run (its "[Quest] length medium (...)" line) is compared from its start up to its "[Quest] act 1
ended" line, against Tools/reference/act1-medium/<run>.log, a medium run cut the same way. Short is a hidden test
mode; Tools/reference/act1/ keeps its old reference (from before decision 48), and a short log is compared whole.

Usage: Tools/reference/compare-act1.py <reference.log> <new.log> [--strict] [--show]
       Tools/reference/compare-act1.py --dir <folder> [--reference <folder>] [--strict] [--show]
           compares every run found in <folder>, for plain, mistakes, trouble and stuck: medium-<run>.log,
           short-<run>.log or <run>.log (the names of Tools/b2-runs.sh and of a hand-made folder). The reference
           is chosen by the new log's length: Tools/reference/act1-medium/<run>.log for medium and full,
           Tools/reference/act1/<run>.log for short; --reference <folder> takes <folder>/<run>.log instead (an
           expected set made by --expect; the logs of the other length are then left out)
       Tools/reference/compare-act1.py --expect <before> <rules> <out>
           builds an expected set for a deliberate re-recording: copies <before>/<run>.log (or medium-<run>.log)
           to <out>/<run>.log with the exact line substitutions of <rules> (Tools/reference/act1-medium-decision-48.txt
           has the format), and fails if any rule does not match the number of times it says
       Tools/reference/compare-act1.py --selftest
           checks the tool itself: each reference passes against itself, and logs with an extra line of an Act I
           kind (an aim widened, a help gift, a skip, "no path") must fail under --strict; the medium cut (lines
           after the end of Act I do not count, a missing end of Act I fails, a short reference against a medium log
           fails, the random rage order and the code door's seconds are no difference, nor are the fight plan's boot
           line and a log without a rage order line); --expect's rules
  --strict  fail on every extra line that is not of a new kind: an extra line of a kind the reference has (e.g. a
            second "spell" line), and a line of any other kind the reference lacks (e.g. "help:" in a plain run, an
            aim widened, "skip", "no path"). By default they are listed but allowed, as the gate's wording allows
            them. Use --strict for the gate.
  --show    print both normalised sequences (after the cut)

The kind of a line is its first word after "[Quest] " ("stage", "spell", "camera", "fizzle", "plank", "the",
"autopilot", "victory", "help", ...); "N s at X without success ..." and "N miss(es) at X: ..." (the aim widened)
are of kind "assist". Before comparing, these vary legitimately and are normalised:
  - the private UDP port ("127.0.0.1:5066" -> "127.0.0.1:<port>"; the autopilot takes the first free one)
  - "the receiver got N message(s) while the player was gone" (N depends on frame timing) -> <n>
  - "rough steering, ... the zone T s after the grab" (frame timing) -> <s>; this autopilot report must be in the
    new log but may stand anywhere (it is logged on the autopilot's clock, so the plank may snap just before or after)
  - the stuck autopilot's "the code door still waits after T s" (its own clock: 11.1 or 11.2 s) -> <s>
a reference "camera arrived N" right before "AUTOPILOT DONE" may be missing (it races with the autopilot's quit), and
such a line in the new log is not an extra line when the reference lacks it,
and these lines are left out of both logs: options of the run, not of the game ("shot", "RECORD",
"AUTOPILOT: screenshot", "-arena-quit-after"), and a diagnostic that only a hiccup writes ("AUTOPILOT: WandInput
lost the stand-in bridge"). Everything else must match exactly: spell, gesture and confidence, stage names,
fizzle kinds, camera stations and the path's seconds (they come from the layout, not from the clock).
Exit code 0 = the gate holds for every compared pair, 1 = it does not, 2 = usage.
"""
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
SHORT_REFERENCE = os.path.join(HERE, "act1")             # short's runs (a hidden test mode since 23 Nov)
MEDIUM_REFERENCE = os.path.join(HERE, "act1-medium")     # the gate: the Act I part of the medium runs
RUNS = ("plain", "mistakes", "trouble", "stuck")

NEW_KINDS = {"act", "rooms", "step", "done", "code", "keypad", "dragon", "attack", "ward", "carry", "placed",
             "arduino", "result", "length", "rage", "fight"}
# The aim widened by the help: its first word is a number (seconds or misses), so it gets a kind of its own.
ASSIST = re.compile(r"^\d+(\.\d+)? (s|miss|misses) at ")
DROP = [
    re.compile(r"^shot "),
    re.compile(r"^RECORD"),
    re.compile(r"^AUTOPILOT: screenshot"),
    re.compile(r"^AUTOPILOT: no screenshots"),
    re.compile(r"^-arena-quit-after "),
    re.compile(r"^AUTOPILOT: WandInput lost the stand-in bridge"),
]
# Autopilot reports logged on the autopilot's own clock: they must be there, but their place among the game's lines
# depends on frame timing (the plank can snap in just before or after the 3 s report).
UNORDERED = [
    re.compile(r"^AUTOPILOT: rough steering"),
]
NORMALISE = [
    (re.compile(r"127\.0\.0\.1:\d+"), "127.0.0.1:<port>"),
    (re.compile(r"listening on UDP \d+"), "listening on UDP <port>"),
    (re.compile(r"the receiver got \d+ message\(s\)"), "the receiver got <n> message(s)"),
    (re.compile(r"the zone -?\d+(\.\d+)? s after the grab"), "the zone <s> s after the grab"),
    (re.compile(r"the code door still waits after \d+(\.\d+)? s"), "the code door still waits after <s> s"),
]
# The run's length ("[Quest] length medium (13 stage(s): ...)"); a log from before the lengths (act1-v0) has none.
LENGTH = re.compile(r"^length (\w+) \(")
# The end of Act I in a medium or full run: the cut. (A short run logs it too, right before its VICTORY, but a short
# log is compared whole.)
ACT1_END = "act 1 ended"
CUT_LENGTHS = ("medium", "full")


class CutError(Exception):
    """A medium or full log without the end of Act I: there is nothing safe to compare."""


def quest_lines(path):
    """The normalised [Quest] lines of a Player.log, without the dropped ones, each with its kind."""
    lines = []
    with open(path, "r", encoding="utf-8", errors="replace") as handle:
        for raw in handle:
            line = raw.rstrip("\r\n")
            if not line.startswith("[Quest] "):
                continue
            text = line[len("[Quest] "):].strip()
            if any(pattern.search(text) for pattern in DROP):
                continue
            for pattern, replacement in NORMALISE:
                text = pattern.sub(replacement, text)
            kind = "assist" if ASSIST.search(text) else text.split(" ", 1)[0].rstrip(":").lower()
            lines.append((kind, text))
    return lines


def length_of(lines):
    """The run's length from its length line: short, medium or full; None for a log from before the lengths."""
    for kind, text in lines:
        if kind == "length":
            m = LENGTH.match(text)
            if m:
                return m.group(1)
    return None


def act1_lines(path):
    """(length, lines): the log's [Quest] lines as quest_lines gives them, cut at "act 1 ended" for a medium or
    full run (the lines from the start to the end of Act I; the end's own line is of a new kind). A medium or
    full log without that line raises CutError: it never finished Act I, or the marker's words changed."""
    lines = quest_lines(path)
    length = length_of(lines)
    if length not in CUT_LENGTHS:
        return length, lines
    for index, (_, text) in enumerate(lines):
        if text == ACT1_END:
            return length, lines[:index]
    raise CutError("%s is a %s run without '[Quest] %s': the Act I gate compares a medium or full run up to that "
                   "line, and this one never got there" % (path, length, ACT1_END))


def optional(reference, index):
    """The camera's arrival at the victory station, right before AUTOPILOT DONE: the 6 s push-in and the autopilot's
    quit 6 s after VICTORY race, so a slow frame can end the run first (the laptop's quest-r2run log has no such line)."""
    text = reference[index][1]
    following = reference[index + 1][1] if index + 1 < len(reference) else ""
    return text.startswith("camera arrived ") and following == "AUTOPILOT DONE"


def compare(reference_path, new_path, strict=False, show=False, label=None):
    label = label or os.path.basename(new_path)
    try:
        ref_length, ref_lines = act1_lines(reference_path)
        new_length, new = act1_lines(new_path)
    except CutError as error:
        print("!! %s: %s" % (label, error))
        return False
    # Like with like: a cut medium run against a whole short run (or the other way round) can only fail, and loudly
    # in the wrong place, so it is refused (the reference folder is chosen by the new log's length).
    if (ref_length in CUT_LENGTHS) != (new_length in CUT_LENGTHS):
        print("!! %s: the reference is a %s run and the new log a %s run: compare like with like (act1-medium/ holds "
              "the medium runs, act1/ the short ones)" % (label, ref_length or "short (no length line)",
                                                         new_length or "short (no length line)"))
        return False
    # The new kinds are ignored on both sides: a reference recorded after step 0 (act1/stuck.log, re-recorded for
    # THE PLAYER DOES IT, and every medium reference) has them too.
    reference = [(kind, text) for kind, text in ref_lines if kind not in NEW_KINDS]
    kinds = {kind for kind, _ in reference}
    ignored = [text for kind, text in new if kind in NEW_KINDS]
    # Lines of a kind this reference lacks that is not a new kind (a help gift in a plain run, an aim widened,
    # a skip, "no path"): Act I behaviour the reference never had. Listed always; a failure under --strict.
    unknown = [text for kind, text in new if kind not in kinds and kind not in NEW_KINDS]
    considered = [text for kind, text in new if kind in kinds and kind not in NEW_KINDS]
    cut = " (Act I of a %s run)" % new_length if new_length in CUT_LENGTHS else ""
    if show:
        print("-- reference (%s)%s" % (reference_path, cut))
        for _, text in reference:
            print("   " + text)
        print("-- new, the kinds the reference has (%s)%s" % (new_path, cut))
        for text in considered:
            print("   " + text)

    loose = [text for _, text in reference if any(p.search(text) for p in UNORDERED)]
    for text in loose:
        if text not in considered:
            print("!! %s: reference line missing from the new log (anywhere): [Quest] %s" % (label, text))
            return False
    considered = [text for text in considered if not any(p.search(text) for p in UNORDERED)]
    reference = [(kind, text) for kind, text in reference if not any(p.search(text) for p in UNORDERED)]

    position = 0
    matched = []
    for index, (_, text) in enumerate(reference):
        found = -1
        for j in range(position, len(considered)):
            if considered[j] == text:
                found = j
                break
        if found < 0 and optional(reference, index):
            print("   %s: optional line missing: [Quest] %s (the camera's last arrival races with the autopilot's quit, "
                  "6 s after VICTORY)" % (label, text))
            continue
        if found < 0:
            print("!! %s: reference line %d of %d is missing (or out of order) in the new log%s:" % (
                label, index + 1, len(reference), cut))
            print("     [Quest] " + text)
            print("   last line matched in order: %s" % ("[Quest] " + considered[position - 1] if position else "(none)"))
            print("   the new log goes on with:")
            for extra in considered[position:position + 6]:
                print("     [Quest] " + extra)
            return False
        matched.append(found)
        position = found + 1
    # The same race the other way round: a reference recorded without the last arrival, a new log with it.
    extras = [considered[j] for j in range(len(considered)) if j not in set(matched)
              and not (considered[j].startswith("camera arrived ") and j + 1 < len(considered) and considered[j + 1] == "AUTOPILOT DONE")]
    for text in extras[:12]:
        print("   %s: extra line of a known kind: [Quest] %s" % (label, text))
    for text in unknown[:12]:
        print("   %s: line of a kind the reference lacks (not a new kind): [Quest] %s" % (label, text))
    ok = not (strict and (extras or unknown))
    print("== %s: %s | %d of %d reference line(s) in order%s, %d extra line(s) of known kinds, %d of other old kinds%s, %d line(s) of new kinds ignored" % (
        label, "OK" if ok else "FAILED (--strict: extra lines)", len(matched) + len(loose), len(reference) + len(loose), cut,
        len(extras), len(unknown), "" if not (extras or unknown) else " (allowed)" if not strict else "", len(ignored)))
    return ok


# ---- an expected set for a deliberate re-recording (--expect)

def read_rules(path):
    """The rules of a substitution file: (run, times, old line, [new lines]) per line '<run>|<times>|<old>|<new>...'.
    <run> is plain, mistakes, trouble, stuck or *; <times> how often <old> (a whole log line) must be found in the
    Act I part of the before log, exactly; the new lines replace it in place (none: it is dropped)."""
    rules = []
    with open(path, "r", encoding="utf-8") as handle:
        for number, raw in enumerate(handle, 1):
            line = raw.rstrip("\r\n")
            if not line.strip() or line.lstrip().startswith("#"):
                continue
            parts = line.split("|")
            if len(parts) < 3 or (parts[0] not in RUNS and parts[0] != "*") or not parts[1].isdigit() or not parts[2].startswith("[Quest] "):
                raise ValueError("%s:%d: not '<run>|<times>|[Quest] <old line>|<new line>...': %s" % (path, number, line))
            news = [p for p in parts[3:] if p != ""]
            bad = [p for p in news if not p.startswith("[Quest] ")]
            if bad:
                raise ValueError("%s:%d: a new line must be a whole '[Quest] ...' line: %s" % (path, number, bad[0]))
            rules.append((parts[0], int(parts[1]), parts[2], news))
    return rules


def before_log(folder, run):
    for name in ("medium-%s.log" % run, "%s.log" % run):
        path = os.path.join(folder, name)
        if os.path.isfile(path):
            return path
    return None


def expect(before, rules_path, out):
    """Writes <out>/<run>.log: the before log with the rules' substitutions, each counted in the Act I part (a
    medium or full log: up to "[Quest] act 1 ended"; the lines after it are kept but never substituted)."""
    try:
        rules = read_rules(rules_path)
    except (OSError, ValueError) as error:
        print("!! " + str(error))
        return False
    os.makedirs(out, exist_ok=True)
    good, done = True, 0
    for run in RUNS:
        source = before_log(before, run)
        mine = [r for r in rules if r[0] in (run, "*")]
        if source is None:
            if mine:
                print("!! %s: no medium-%s.log or %s.log in %s" % (run, run, run, before))
                good = False
            continue
        with open(source, "r", encoding="utf-8", errors="replace") as handle:
            lines = handle.read().splitlines()
        try:
            length, _ = act1_lines(source)
        except CutError as error:
            print("!! %s: %s" % (run, error))
            good = False
            continue
        end = len(lines)
        if length in CUT_LENGTHS:
            end = next(i for i, l in enumerate(lines) if l.strip() == "[Quest] " + ACT1_END)
        result, counts = [], [0] * len(mine)
        for i, line in enumerate(lines):
            hit = next((k for k, rule in enumerate(mine) if i < end and line == rule[2]), -1)
            if hit < 0:
                result.append(line)
                continue
            counts[hit] += 1
            result.extend(mine[hit][3])
        for (rule_run, times, old, news), count in zip(mine, counts):
            ok = count == times
            good &= ok
            print("   %s %s: %d of %d x  %s  ->  %s" % ("ok  " if ok else "FAIL", run, count, times, old,
                                                       " + ".join(news) if news else "(dropped)"))
        target = os.path.join(out, run + ".log")
        with open(target, "w", encoding="utf-8") as handle:
            handle.write("\n".join(result) + "\n")
        done += 1
        print("   %s: %s -> %s" % (run, source, target))
    good &= done > 0
    print("== expected set: %s (%d run(s) in %s)" % ("OK" if good else "FAILED", done, out))
    return good


# ---- the tool's own check

def selftest():
    """The tool's own check: every reference passes against itself (with a new-kind line added), and an injected
    Act I line of a kind the reference lacks, or an extra line of a kind it has, fails under --strict. Then the
    medium cut, on act1-medium/ (or, until it is recorded, the before set act1-medium-v0/), and --expect."""
    import shutil
    import tempfile
    work = tempfile.mkdtemp(prefix="compare-act1-")
    good = True

    def write(name, lines):
        path = os.path.join(work, name)
        with open(path, "w", encoding="utf-8") as handle:
            handle.write("\n".join(lines) + "\n")
        return path

    def expect_result(name, reference, lines, passes):
        nonlocal good
        print("-- case %s (must %s)" % (name, "pass" if passes else "fail"))
        result = compare(reference, write(name.replace(" ", "-").replace("/", "-") + ".log", lines), strict=True, label=name)
        if result != passes:
            print("!! selftest: %s should %s under --strict" % (name, "pass" if passes else "fail"))
            good = False

    try:
        # Short (act1/): the injected lines of an Act I kind fail, the new kinds do not.
        for run in RUNS:
            reference = os.path.join(SHORT_REFERENCE, run + ".log")
            with open(reference, "r", encoding="utf-8", errors="replace") as handle:
                lines = handle.read().splitlines()
            at = next(i for i, l in enumerate(lines) if l.startswith("[Quest] stage Crystal"))
            cases = [
                ("same plus new kinds", ["[Quest] act 1", "[Quest] length short (4 stage(s): Lantern, Chasm, Barrier, Crystal)",
                                         "[Quest] step Crystal 1/1",
                                         "[Quest] fight spec 'fire=x' refused (fire: 'x' is not a move of the fire (b, s)): the demo plan instead"], True),
                ("an aim widened by time", ["[Quest] 4 s at Crystal without success: the aim now covers the whole screen"], False),
                ("an aim widened by misses", ["[Quest] 1 miss at Crystal: the aim now covers the whole screen"], False),
                ("a help gift", ["[Quest] help: Crystal solved by a near miss (best thrust) after 1 miss"], False),
                ("a skip", ["[Quest] skip Crystal"], False),
                ("no path", ["[Quest] no path from station 3 to 4: the camera stays"], False),
                ("a second spell", ["[Quest] spell Ignite on Crystal (thrust, 0.90)"], False),
            ]
            for name, extra, passes in cases:
                expect_result("%s/%s" % (run, name), reference, lines[:at + 1] + extra + lines[at + 1:], passes)

        # Medium (the gate since 23 Nov): the cut at the end of Act I.
        folders = [f for f in (MEDIUM_REFERENCE, MEDIUM_REFERENCE + "-v0") if os.path.isdir(f)]
        if not folders:
            print("!! selftest: neither %s nor %s-v0 exists: the medium cut is not checked" % (MEDIUM_REFERENCE, MEDIUM_REFERENCE))
            good = False
        short_plain = os.path.join(SHORT_REFERENCE, "plain.log")
        for folder in folders:
            tag = os.path.basename(folder)
            for run in RUNS:
                reference = os.path.join(folder, run + ".log")
                if not os.path.isfile(reference):
                    print("!! selftest: %s is missing" % reference)
                    good = False
                    continue
                with open(reference, "r", encoding="utf-8", errors="replace") as handle:
                    lines = handle.read().splitlines()
                end = next((i for i, l in enumerate(lines) if l == "[Quest] " + ACT1_END), -1)
                crystal = next((i for i, l in enumerate(lines) if l == "[Quest] stage Crystal"), -1)
                gatekey = next((i for i, l in enumerate(lines) if l.startswith("[Quest] spell ") and " on GateKey " in l), -1)
                rage = next((i for i, l in enumerate(lines) if l.startswith("[Quest] rage order: ")), -1)
                if min(end, crystal, gatekey, rage) < 0 or not crystal < end < gatekey:
                    print("!! selftest: %s lacks the lines the cut's cases need (stage Crystal, act 1 ended, the key's spell, "
                          "the rage order)" % reference)
                    good = False
                    continue
                name = "%s/%s" % (tag, run)
                expect_result(name + "/itself", reference, lines, True)
                # After the end of Act I nothing counts: Act II and III may change (and do, with decision 48).
                after = list(lines)
                after[gatekey] = "[Quest] spell Disintegration on GateKey (zigzag, 0.50)"
                expect_result(name + "/a changed spell after the end of Act I", reference,
                              after[:end + 1] + ["[Quest] skip GateKey Aiming (operator)", "[Quest] fizzle WrongSpell (thrust) at GateKey"] + after[end + 1:], True)
                expect_result(name + "/the log ends right after Act I", reference, lines[:end + 1], True)
                # Frame timing and chance are no difference: another rage order, the code door's seconds.
                varied = list(lines)
                varied[rage] = "[Quest] rage order: Dive, Dive, Dive, Dive, Dive"
                varied = [re.sub(r"the code door still waits after \d+(\.\d+)? s", "the code door still waits after 99.9 s", l) for l in varied]
                expect_result(name + "/another rage order and code-door seconds", reference, varied, True)
                # The fight plan (25 Nov 2026): its boot line is a new kind, and a plan without the rage logs no rage order.
                length = next((i for i, l in enumerate(lines) if l.startswith("[Quest] length ")), 0)
                plan_line = ("[Quest] fight plan: demo (demo,fire=bb,armour=psp,dive=d,rage=bsd,portcullis=c,variants=ab/cda) "
                             "steps 10 health 1.00/0.82/0.61/0.47/0.20")
                expect_result(name + "/a fight plan line", reference, lines[:length] + [plan_line] + lines[length:], True)
                expect_result(name + "/no rage order line", reference, lines[:rage] + lines[rage + 1:], True)
                # Inside Act I every line counts.
                expect_result(name + "/a second spell in the sanctum", reference,
                              lines[:crystal + 1] + ["[Quest] spell Ignite on Crystal (thrust, 0.90)"] + lines[crystal + 1:], False)
                expect_result(name + "/a skip in the sanctum", reference,
                              lines[:crystal + 1] + ["[Quest] skip Crystal Aiming (operator)"] + lines[crystal + 1:], False)
                expect_result(name + "/no path in Act I", reference,
                              lines[:crystal] + ["[Quest] no path from station 6 to 3: the camera stays"] + lines[crystal:], False)
                spells = [i for i in range(end) if lines[i].startswith("[Quest] spell ")]
                expect_result(name + "/an Act I spell line missing", reference, lines[:spells[-1]] + lines[spells[-1] + 1:], False)
                # A medium log that never reaches the end of Act I, or whose end line changed, fails.
                expect_result(name + "/no end of Act I", reference, lines[:end] + lines[end + 1:], False)
                expect_result(name + "/cut off in the sanctum", reference, lines[:crystal + 1], False)
                # Like with like: a short reference against a medium log, a medium reference against a short log.
                expect_result(name + "/against the short reference", short_plain, lines, False)
                with open(short_plain, "r", encoding="utf-8", errors="replace") as handle:
                    expect_result(name + "/a short log against it", reference, handle.read().splitlines(), False)

        # --expect: the rules apply the stated number of times inside Act I only, and a rule that misses fails.
        source = next((f for f in folders if os.path.isfile(os.path.join(f, "plain.log"))), None)
        if source:
            before = os.path.join(work, "before")
            os.makedirs(before)
            shutil.copy(os.path.join(source, "plain.log"), os.path.join(before, "plain.log"))
            with open(os.path.join(before, "plain.log"), encoding="utf-8", errors="replace") as handle:
                text = handle.read().splitlines()
            lantern = next(l for l in text if l.startswith("[Quest] spell ") and " on Lantern " in l)
            key = next(l for l in text if l.startswith("[Quest] spell ") and " on GateKey " in l)
            rules = write("rules.txt", ["# a comment", "plain|1|%s|[Quest] spell Ignite on Lantern (zigzag, 0.10)" % lantern,
                                        "plain|0|%s|[Quest] never" % key])
            out = os.path.join(work, "expected")
            if not expect(before, rules, out):
                print("!! selftest: --expect with matching rules should pass")
                good = False
            else:
                with open(os.path.join(out, "plain.log"), encoding="utf-8") as handle:
                    made = handle.read().splitlines()
                if "[Quest] spell Ignite on Lantern (zigzag, 0.10)" not in made or lantern in made or key not in made:
                    print("!! selftest: --expect did not substitute inside Act I only")
                    good = False
            if expect(before, write("rules2.txt", ["plain|1|[Quest] a line that is not there|"]), os.path.join(work, "x")):
                print("!! selftest: --expect with a rule that matches nothing should fail")
                good = False
            if expect(before, write("rules3.txt", ["plain|1|%s|[Quest] after Act I" % key]), os.path.join(work, "y")):
                print("!! selftest: --expect must not substitute after the end of Act I")
                good = False
            rules48 = os.path.join(HERE, "act1-medium-decision-48.txt")
            if os.path.isfile(rules48):
                try:
                    read_rules(rules48)
                except ValueError as error:
                    print("!! selftest: %s" % error)
                    good = False
    finally:
        shutil.rmtree(work, ignore_errors=True)
    print("== compare-act1 selftest: %s" % ("OK" if good else "FAILED"))
    return good


def cut_class(path):
    """"medium" for a medium or full log (compared up to the end of Act I), "short" for any other."""
    lines = quest_lines(path)
    return "medium" if length_of(lines) in CUT_LENGTHS else "short"


def run_logs(folder):
    """(run, path) of every run log in a folder: medium-<run>.log, short-<run>.log or <run>.log."""
    found = []
    for run in RUNS:
        for name in ("medium-%s.log" % run, "short-%s.log" % run, "%s.log" % run):
            path = os.path.join(folder, name)
            if os.path.isfile(path):
                found.append((run, path))
    return found


def main(argv):
    if argv == ["--selftest"]:
        return 0 if selftest() else 1
    if argv[:1] == ["--expect"]:
        if len(argv) != 4:
            print(__doc__)
            return 2
        return 0 if expect(argv[1], argv[2], argv[3]) else 1
    strict = "--strict" in argv
    show = "--show" in argv
    rest = [a for a in argv if a not in ("--strict", "--show")]
    reference_dir = None
    if "--reference" in rest:
        i = rest.index("--reference")
        if i + 1 >= len(rest):
            print(__doc__)
            return 2
        reference_dir = rest[i + 1]
        rest = rest[:i] + rest[i + 2:]
    if len(rest) == 2 and rest[0] == "--dir":
        pairs = []
        for run, new in run_logs(rest[1]):
            if reference_dir:
                folder = reference_dir
            else:
                try:
                    length, _ = act1_lines(new)
                except CutError:
                    length = "medium"       # the comparison says why
                folder = MEDIUM_REFERENCE if length in CUT_LENGTHS else SHORT_REFERENCE
            pairs.append((os.path.join(folder, run + ".log"), new, "%s (%s)" % (os.path.basename(new), os.path.basename(folder))))
        if not pairs:
            print("no medium-<run>.log, short-<run>.log or <run>.log for plain/mistakes/trouble/stuck in " + rest[1], file=sys.stderr)
            return 2
        results = []
        for reference, new, label in pairs:
            if not os.path.isfile(reference):
                print("!! %s: no reference %s (act1-medium/ is recorded by the integrator: Tools/reference/README.md)" % (label, reference))
                results.append(False)
                continue
            if reference_dir and cut_class(reference) != cut_class(new):
                # A folder of Tools/b2-runs.sh may hold short and medium runs: --reference compares like with like.
                print("   %s: left out (a %s log; the reference %s is a %s run)" % (
                    label, cut_class(new), reference, cut_class(reference)))
                continue
            results.append(compare(reference, new, strict, show, label))
        if not results:
            print("no log in %s is of the reference's length" % rest[1], file=sys.stderr)
            return 2
        print("== gate 6 (Act I unchanged): %s (%d run(s))" % ("OK" if all(results) else "FAILED", len(results)))
        return 0 if all(results) else 1
    if len(rest) != 2 or rest[0].startswith("-") or reference_dir:
        print(__doc__)
        return 2
    return 0 if compare(rest[0], rest[1], strict, show) else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
