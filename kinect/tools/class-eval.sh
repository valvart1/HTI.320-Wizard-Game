#!/bin/bash
# During the class: should the infrared tip steer the wand? Runs the class recorder's offline eval ON THE LAPTOP
# (C:\kinect\class\recorder\KinectRecorder.exe eval, no Kinect needed, below-normal priority so a take being
# recorded is not disturbed) over the day's guided takes, once without and once with --ir-tip, and prints per
# person and take: spells of the asked gesture ("right"), other spells ("wrong") and failed casts ("fizzle"),
# against the ~6 each take asks for; and the spells that should not happen in raise, idle and empty.
# Per person it uses the latest file of each take (a redo replaces the first try), --left-handed when the files
# say "# hand=left", and --swipe-from-rest as the game does. The raw eval output is saved next to the pulled
# recordings: kinect/recordings/class/YYYYMMDD/eval/ (not in git).
#
# Usage: kinect/tools/class-eval.sh [pNN|all] [--date YYYYMMDD] [--no-swipe-from-rest] [--from FILE] [--dry-run]
#   pNN|all          one person (p01, p02, ...) or everybody (default; then also the session's empty takes)
#   --date YYYYMMDD  the session's day (default: today)
#   --from FILE      do not run anything: compare a raw output saved before (e.g. eval/eval-*.txt)
#   --no-swipe-from-rest  evaluate without --swipe-from-rest (the game's launcher and the console use it)
#   --dry-run        only print the commands
# Environment: CLASS_LAPTOP (ssh host, default kinect-laptop), CLASS_RECORDINGS (default kinect/recordings/class).
set -euo pipefail

kinect_dir="$(cd "$(dirname "$0")/.." && pwd)"
host="${CLASS_LAPTOP:-kinect-laptop}"
ssh_opts=(-o BatchMode=yes -o ConnectTimeout=10)
local_root="${CLASS_RECORDINGS:-$kinect_dir/recordings/class}"
helper="$kinect_dir/tools/class/class-eval.ps1"
stage_win='C:\kinect\tmp\class-eval'
stage_scp='C:/kinect/tmp/class-eval'

who="all"; day=""; from=""; dry=0; swipe=""
while [ $# -gt 0 ]; do
    case "$1" in
        all|p[0-9]*) who="$1" ;;
        --date) day="${2:-}"; shift ;;
        --date=*) day="${1#--date=}" ;;
        --from) from="${2:-}"; shift ;;
        --from=*) from="${1#--from=}" ;;
        --no-swipe-from-rest) swipe="-NoSwipeFromRest" ;;
        --dry-run) dry=1 ;;
        -h|--help) sed -n '2,17p' "$0"; exit 0 ;;
        *) echo "unknown argument: $1 (see --help)" >&2; exit 2 ;;
    esac
    shift
done
[ -n "$day" ] || day="$(date +%Y%m%d)"
case "$day" in [0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]) ;; *) echo "--date wants YYYYMMDD, not '$day'" >&2; exit 2 ;; esac
case "$who" in all|p[0-9][0-9]|p[0-9][0-9][0-9]) ;; *) echo "person must be like p01 (or all), not '$who'" >&2; exit 2 ;; esac

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
raw="$tmp/eval.txt"

if [ -n "$from" ]; then
    [ -f "$from" ] || { echo "no such file: $from" >&2; exit 2; }
    cp "$from" "$raw"
else
    session_win="C:\\kinect\\class\\recordings\\class-$day"
    run="powershell -NoProfile -ExecutionPolicy Bypass -File $stage_win\\class-eval.ps1 -Session $session_win -Person $who $swipe"
    if [ "$dry" = 1 ]; then
        printf '  [dry-run] ssh %s "%s"\n' "$host" "New-Item -ItemType Directory -Force $stage_win | Out-Null"
        printf '  [dry-run] scp -q "%s" %s:%s/\n' "$helper" "$host" "$stage_scp"
        printf '  [dry-run] ssh %s "%s"\n' "$host" "$run"
        printf '  [dry-run] raw output saved to %s/%s/eval/eval-<time>-%s.txt, then compared\n' "${local_root#"$kinect_dir/"}" "$day" "$who"
        exit 0
    fi
    echo "== eval on the laptop: class-$day, $who (without and with the infrared tip)"
    ssh "${ssh_opts[@]}" "$host" "New-Item -ItemType Directory -Force $stage_win | Out-Null" \
        || { echo "the laptop does not answer: is it on, on Wi-Fi with Tailscale running?" >&2; exit 1; }
    scp -q "${ssh_opts[@]}" "$helper" "$host:$stage_scp/" || { echo "copying class-eval.ps1 to the laptop failed" >&2; exit 1; }
    rc=0
    ssh "${ssh_opts[@]}" "$host" "$run" | tr -d '\r' | tee "$raw" \
        | { grep --line-buffered -E '^CLASSEVAL (progress|error)' || true; } | sed -u 's/^CLASSEVAL /  /' || rc=$?
    if [ "$rc" != 0 ] || grep -q '^CLASSEVAL error' "$raw"; then
        if ! grep -q '^CLASSEVAL begin' "$raw"; then echo "nothing was evaluated (exit code $rc)" >&2; exit 1; fi
    fi
    mkdir -p "$local_root/$day/eval"
    saved="$local_root/$day/eval/eval-$(date +%H%M%S)-$who.txt"
    cp "$raw" "$saved"
    echo "  raw output: ${saved#"$kinect_dir/"}"
fi

python3 - "$raw" <<'PY'
import re, sys
from collections import OrderedDict

raw = sys.argv[1]
TAKES = ["thrust-chest", "thrust-hip", "circle", "zigzag", "swipe_up", "raise", "idle", "empty"]
WANT = {"thrust-chest": "thrust", "thrust-hip": "thrust", "circle": "circle", "zigzag": "zigzag",
        "swipe_up": "swipe_up", "raise": None, "idle": None, "empty": None}
ASKED = 6   # each guided take asks for about 6 spells

def take_of(name):
    base = re.sub(r"\.rec$", "", name.replace("\\", "/").split("/")[-1])
    for t in sorted(WANT, key=len, reverse=True):
        if base == t or re.fullmatch(re.escape(t) + r"-\d+", base):
            return t
    return None

def groups(text):
    """'5x circle, 1x thrust' -> {'circle': 5, 'thrust': 1}; 'none' -> {}."""
    out = OrderedDict()
    text = text.strip()
    if text in ("", "none"):
        return out
    for part in text.split(", "):
        m = re.fullmatch(r"(\d+)x (.+)", part.strip())
        if m:
            out[m.group(2)] = out.get(m.group(2), 0) + int(m.group(1))
    return out

# blocks[(person, mode)] = {"hand":, "exit":, "files": {take: result}, "errors": [...]}
blocks = OrderedDict()
order = []
session_path = ""
cur = None
curfile = None
in_summary = False
RESULT = re.compile(r"^\s+(\d+) cast\(s\), spells: (.*?), fails: (.*?) -> (.*)$")
for line in open(raw, encoding="utf-8", errors="replace"):
    line = line.rstrip("\r\n")
    if line.startswith("CLASSEVAL session "):
        session_path = line[len("CLASSEVAL session "):]
        continue
    m = re.match(r"^CLASSEVAL begin (.*)$", line)
    if m:
        kv = dict(p.split("=", 1) for p in m.group(1).split() if "=" in p)
        key = (kv.get("person", "?"), kv.get("mode", "?"))
        cur = blocks[key] = {"hand": kv.get("hand", "right"), "exit": kv.get("exit", ""), "files": OrderedDict(),
                             "errors": [], "listed": kv.get("files", "").split(",")}
        if key[0] not in order:
            order.append(key[0])
        curfile, in_summary = None, False
        continue
    if line.startswith("CLASSEVAL end"):
        cur = None
        continue
    if cur is None:
        continue
    m = re.match(r"^== (\S+): label '([^']*)', (\d+) frames", line)
    if m:
        curfile = m.group(1)
        cur["files"][curfile] = {"casts": 0, "spells": {}, "fails": {}, "tape": None, "frames": int(m.group(3))}
        continue
    if line.startswith("Summary:"):
        in_summary, curfile = True, None
        continue
    m = re.match(r"^\s+ir tip: seen in (\d+)% of the player's frames", line)
    if m and curfile:
        cur["files"][curfile]["tape"] = int(m.group(1))
        continue
    if re.match(r"^\s+ir tip: no frame with the player", line) and curfile:
        cur["files"][curfile]["tape"] = "no player"
        continue
    m = RESULT.match(line)
    if m and curfile and not in_summary:
        f = cur["files"][curfile]
        f["casts"], f["spells"], f["fails"] = int(m.group(1)), groups(m.group(2)), groups(m.group(3))
        continue
    m = re.match(r"^\s+(\S+)\s+CHECK \(unreadable: (.*)\)\s*$", line)
    if m and in_summary:
        name = m.group(1).replace("\\", "/").split("/")[-1]
        cur["files"][name] = {"unreadable": m.group(2)}
        continue
    if line.startswith("stderr: ") and "error" in line:
        cur["errors"].append(line[len("stderr: "):])

if not blocks:
    print("no eval results in the output:")
    for line in open(raw, encoding="utf-8", errors="replace"):
        if line.startswith("CLASSEVAL error") or line.startswith("stderr:"):
            print("  " + line.rstrip())
    sys.exit(1)

def cell(f):
    """One take in one mode -> dict(right, wrong, fizzle, false, wrongnames, tape, status)."""
    if f is None:
        return {"status": "missing"}
    if "unreadable" in f:
        why = f["unreadable"]
        return {"status": "no tips" if "tip" in why.lower() or "infrared" in why.lower() else "unreadable", "why": why}
    return dict(f, status="ok")

def score(take, f):
    want = WANT[take]
    spells = f["spells"]
    fizzle = sum(f["fails"].values())
    if want is None:
        return {"right": 0, "wrong": 0, "fizzle": fizzle, "false": sum(spells.values()),
                "others": OrderedDict(spells)}
    others = OrderedDict((k, v) for k, v in spells.items() if k != want)
    return {"right": spells.get(want, 0), "wrong": sum(others.values()), "fizzle": fizzle, "false": 0, "others": others}

def names(d):
    return ", ".join("%dx %s" % (v, k) for k, v in d.items())

sess = re.sub(r".*[\\/]", "", session_path) or "?"
print()
print("Spell detection on the class takes (%s): without the tip vs with the tip (--ir-tip)" % sess)
print("  right = spells of the take's gesture, wrong = other spells, fizzle = failed casts; each take asks for ~%d." % ASKED)
print("  raise / idle / empty ask for none: there \"wrong\" counts the false spells (every spell is one).")

totals = {m: {"right": 0, "wrong": 0, "fizzle": 0, "false": 0, "asked": 0} for m in ("plain", "tip")}
per_take = {t: {m: {"right": 0, "wrong": 0, "fizzle": 0, "false": 0, "n": 0} for m in ("plain", "tip")} for t in TAKES}
left_out = []
row = "  %-13s %5s | %5s %5s %6s | %5s %5s %6s | %5s  %s"
group = "  %-13s %5s | %-18s | %-18s |"
for person in order:
    plain = blocks.get((person, "plain"))
    tip = blocks.get((person, "tip"))
    hand = (plain or tip)["hand"]
    print()
    print("%s%s" % (person if person != "session" else "session (empty room)", "" if person == "session" else ", %s hand" % hand))
    print(group % ("", "", "    without tip", " with tip --ir-tip"))
    print(row % ("take", "asked", "right", "wrong", "fizzle", "right", "wrong", "fizzle", "tape", "notes"))
    by_take = OrderedDict()   # take -> OrderedDict(file name -> {mode: result})
    for mode, b in (("plain", plain), ("tip", tip)):
        if not b:
            continue
        for name, f in b["files"].items():
            t = take_of(name)
            if t:
                by_take.setdefault(t, OrderedDict()).setdefault(name, {})[mode] = f
    for t in TAKES:
        for name, modes in by_take.get(t, OrderedDict()).items():
            got = {mode: cell(modes.get(mode)) for mode in ("plain", "tip")}
            label = t if t != "empty" else re.sub(r"\.rec$", "", name)
            notes = []
            cols = {}
            for mode in ("plain", "tip"):
                c = got[mode]
                if c["status"] != "ok":
                    cols[mode] = c["status"].center(18)
                    continue
                s = score(t, c)
                c["score"] = s
                if WANT[t] is None:
                    cols[mode] = "%5s %5s %6s" % ("-", s["false"], s["fizzle"])
                else:
                    cols[mode] = "%5s %5s %6s" % (s["right"], s["wrong"], s["fizzle"])
                if s["others"]:
                    notes.append("%s: %s" % ("no tip" if mode == "plain" else "tip", names(s["others"])))
            tape = got["tip"].get("tape") if got["tip"]["status"] == "ok" else None
            tape_txt = "%d%%" % tape if isinstance(tape, int) else ("-" if tape is None else "none")
            if got["tip"]["status"] == "no tips":
                notes.append("recorded without the infrared tip")
            asked = "~%d" % ASKED if WANT[t] else "0"
            print("  %-13s %5s | %s | %s | %5s  %s" % (label, asked, cols["plain"], cols["tip"], tape_txt, "; ".join(notes)))
            # totals only over takes that both modes could evaluate (a fair comparison)
            if got["plain"]["status"] == "ok" and got["tip"]["status"] == "ok":
                for mode in ("plain", "tip"):
                    s = got[mode]["score"]
                    for k in ("right", "wrong", "fizzle", "false"):
                        totals[mode][k] += s[k]
                        per_take[t][mode][k] += s[k]
                    per_take[t][mode]["n"] += 1
                    if WANT[t]:
                        totals[mode]["asked"] += ASKED
            elif got["plain"]["status"] == "ok" or got["tip"]["status"] == "ok":
                left_out.append("%s %s" % (person, label))
    for mode, b in (("plain", plain), ("tip", tip)):
        if b and b["errors"]:
            errors = [e for e in b["errors"] if "no infrared tip records" not in e]   # those are explained above
            for e in errors[:3]:
                print("  (%s) %s" % ("no tip" if mode == "plain" else "tip", e[:160]))

people = [p for p in order if p != "session"]
print()
print("ALL (%d %s), takes that both runs could evaluate" % (len(people), "person" if len(people) == 1 else "people"))
print(group % ("", "", "    without tip", " with tip --ir-tip"))
print(row % ("gesture", "asked", "right", "wrong", "fizzle", "right", "wrong", "fizzle", "", ""))
for t in TAKES:
    a, b = per_take[t]["plain"], per_take[t]["tip"]
    if not a["n"]:
        continue
    if WANT[t]:
        print(row % (t, "~%d" % (ASKED * a["n"]), a["right"], a["wrong"], a["fizzle"], b["right"], b["wrong"], b["fizzle"], "", ""))
    else:
        print(row % (t, "0", "-", a["false"], a["fizzle"], "-", b["false"], b["fizzle"], "", ""))
P, T = totals["plain"], totals["tip"]
def share(x, n):
    return "%d/%d (%d%%)" % (x, n, round(100.0 * x / n)) if n else "%d" % x
print()
print("  right spells:  %s without the tip  ->  %s with the tip" % (share(P["right"], P["asked"]), share(T["right"], T["asked"])))
print("  wrong spells:  %d -> %d    false spells (raise/idle/empty): %d -> %d    fizzles: %d -> %d"
      % (P["wrong"], T["wrong"], P["false"], T["false"], P["fizzle"], T["fizzle"]))
if left_out:
    print("  left out of the totals (only one run could read them): " + ", ".join(left_out))
gain = (T["right"] - P["right"]) - (T["wrong"] - P["wrong"]) - (T["false"] - P["false"])
if P["asked"] == 0:
    hint = "nothing to compare yet"
elif gain >= 3:
    hint = "the tip looks better (%+d right, %+d wrong, %+d false)" % (T["right"] - P["right"], T["wrong"] - P["wrong"], T["false"] - P["false"])
elif gain <= -3:
    hint = "the tip looks worse (%+d right, %+d wrong, %+d false)" % (T["right"] - P["right"], T["wrong"] - P["wrong"], T["false"] - P["false"])
else:
    hint = "no clear difference (%+d right, %+d wrong, %+d false)" % (T["right"] - P["right"], T["wrong"] - P["wrong"], T["false"] - P["false"])
print("  hint: " + hint + "; look at the per-person lines before deciding.")
print()
PY
