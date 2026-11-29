#!/bin/bash
# Copies one day of the class wand-training session from the Kinect laptop to the Mac and prints the session
# table (kinect/CLASS-TRAINING.md):
#   laptop  C:\kinect\class\recordings\class-YYYYMMDD\   (tapecheck-*, empty-*, p01\ p02\ ..., log.tsv)
#   Mac     kinect/recordings/class/YYYYMMDD/             (not in git: kinect/.gitignore)
# Files already on the Mac are overwritten by the laptop's copy, nothing is deleted, so it can run again any time
# during the class (a take that is being recorded right then comes over half; the next pull completes it).
# The table has one line per person from log.tsv: guided takes done, tracked %, tape seen %, spells, fizzles,
# practice runs, and which takes are missing or look bad.
#
# Usage: kinect/tools/class-pull.sh [YYYYMMDD] [--no-pull] [--dry-run]
#   YYYYMMDD   the day (default: today)
#   --no-pull  only print the table of the copy already on the Mac
#   --dry-run  only print the commands
# Environment: CLASS_LAPTOP (ssh host, default kinect-laptop), CLASS_RECORDINGS (default kinect/recordings/class).
set -euo pipefail

kinect_dir="$(cd "$(dirname "$0")/.." && pwd)"
host="${CLASS_LAPTOP:-kinect-laptop}"
ssh_opts=(-o BatchMode=yes -o ConnectTimeout=10)
local_root="${CLASS_RECORDINGS:-$kinect_dir/recordings/class}"

day=""; pull=1; dry=0
for arg in "$@"; do
    case "$arg" in
        --no-pull) pull=0 ;;
        --dry-run) dry=1 ;;
        -h|--help) sed -n '2,15p' "$0"; exit 0 ;;
        [0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]) day="$arg" ;;
        *) echo "unknown argument: $arg (expected YYYYMMDD, --no-pull or --dry-run)" >&2; exit 2 ;;
    esac
done
[ -n "$day" ] || day="$(date +%Y%m%d)"
remote_win="C:\\kinect\\class\\recordings\\class-$day"
remote_scp="C:/kinect/class/recordings/class-$day"
dest="$local_root/$day"

if [ "$pull" = 1 ]; then
    echo "== pulling $host:$remote_win -> ${dest#"$kinect_dir/"}"
    if [ "$dry" = 1 ]; then
        printf '  [dry-run] ssh %s "%s"\n' "$host" "if (Test-Path $remote_win) { 'yes' } else { 'no' }"
        printf '  [dry-run] scp -C -p -r -q %s:%s <temp folder>/\n' "$host" "$remote_scp"
        printf '  [dry-run] cp -Rp <temp folder>/class-%s/. "%s/"\n' "$day" "$dest"
        exit 0
    fi
    exists="$(ssh "${ssh_opts[@]}" "$host" "if (Test-Path $remote_win) { 'yes' } else { 'no' }" | tr -d '\r')" \
        || { echo "the laptop does not answer: is it on, on Wi-Fi with Tailscale running?" >&2; exit 1; }
    if [ "$exists" != yes ]; then
        echo "no session class-$day on the laptop. Sessions there:" >&2
        ssh "${ssh_opts[@]}" "$host" "Get-ChildItem C:\\kinect\\class\\recordings -Directory -Filter class-* -ErrorAction SilentlyContinue | ForEach-Object { '  ' + \$_.Name }" | tr -d '\r' >&2 || true
        exit 1
    fi
    tmp="$(mktemp -d)"
    trap 'rm -rf "$tmp"' EXIT
    scp_rc=0
    scp -C -p -r -q "${ssh_opts[@]}" "$host:$remote_scp" "$tmp/" || scp_rc=$?
    if [ ! -d "$tmp/class-$day" ]; then echo "copying from the laptop failed (scp exit code $scp_rc)" >&2; exit 1; fi
    mkdir -p "$dest"
    cp -Rp "$tmp/class-$day/." "$dest/"
    count="$(find "$tmp/class-$day" -type f | wc -l | tr -d ' ')"
    size="$(du -sh "$tmp/class-$day" | cut -f1 | tr -d ' ')"
    echo "  $count files, $size"
    if [ "$scp_rc" != 0 ]; then
        echo "  WARNING: scp ended with exit code $scp_rc: some files may be missing. Run this again in a moment." >&2
    fi
fi

log="$dest/log.tsv"
if [ ! -f "$log" ]; then
    echo "no log.tsv in ${dest#"$kinect_dir/"} (nothing recorded yet, or not pulled: run without --no-pull)" >&2
    exit 1
fi

python3 - "$log" "$day" "$dest" <<'PY'
import os, re, sys
from collections import OrderedDict

log, day, dest = sys.argv[1], sys.argv[2], sys.argv[3]
GUIDED = ["raise", "thrust-chest", "thrust-hip", "circle", "zigzag", "swipe_up", "idle"]
SESSION_TAKES = ("tapecheck", "empty")

def num(v):
    try:
        return int(float(v))
    except (TypeError, ValueError):
        return None

def spell_counts(cell):
    """The spells cell: a count ("5") or a list ("thrust x5, circle x1" / "5x thrust"). -> (total, {name: n})."""
    cell = (cell or "").strip()
    if cell in ("", "-", "none"):
        return 0, {}
    n = num(cell)
    if n is not None and re.fullmatch(r"-?\d+(\.0+)?", cell):
        return n, {}
    names = OrderedDict()
    for part in re.split(r"[,;]\s*", cell):
        part = part.strip()
        if not part:
            continue
        m = re.fullmatch(r"(\S+)\s*[x*]\s*(\d+)", part) or None
        if m:
            names[m.group(1)] = names.get(m.group(1), 0) + int(m.group(2)); continue
        m = re.fullmatch(r"(\d+)\s*x\s*(\S+)", part)
        if m:
            names[m.group(2)] = names.get(m.group(2), 0) + int(m.group(1)); continue
        if part.lower().startswith("fizzle"):
            continue
        names[part] = names.get(part, 0) + 1
    names.pop("fizzle", None)
    return sum(names.values()), names

def base_take(take):
    """thrust-hip-2 -> thrust-hip; tapecheck-101500 -> tapecheck; play-104512 -> play."""
    for t in GUIDED + list(SESSION_TAKES) + ["play"]:
        if take == t or re.fullmatch(re.escape(t) + r"-\d+", take):
            return t
    return take

def wand_of(r):
    """tip or none: the log's wand column, else the take's '# wand=' line (a log written without that column)."""
    w = (r.get("wand", "") or "").strip().lower()
    if w or not r.get("file"):
        return w or "tip"
    path = os.path.join(dest, r["file"].replace("\\", "/"))
    try:
        with open(path, encoding="utf-8", errors="replace") as f:
            for i, line in enumerate(f):
                if i > 60 or not line.startswith("#"):
                    break
                m = re.match(r"#\s*wand=\s*(\S+)", line)
                if m:
                    return m.group(1).lower()
    except OSError:
        pass
    return "tip"

def pct(a, b):
    return "-" if not b else "%d%%" % round(100.0 * a / b)

with open(log, encoding="utf-8", errors="replace") as f:
    lines = [l.rstrip("\r\n") for l in f if l.strip()]
if not lines:
    print("log.tsv is empty"); sys.exit(0)
header = [h.strip().lower() for h in lines[0].split("\t")]
rows = []
for l in lines[1:]:
    cells = l.split("\t")
    if cells and cells[0].strip().lower() == "time":   # a repeated header (console restarted)
        continue
    rows.append({h: (cells[i].strip() if i < len(cells) else "") for i, h in enumerate(header)})

people = OrderedDict()
session = []
for r in rows:
    person = r.get("person", "")
    file_take = os.path.splitext(os.path.basename(r.get("file", "").replace("\\", "/")))[0]
    take = r.get("take", "")
    r["_take"] = file_take or take                  # thrust-hip-2 for a redo
    r["_base"] = base_take(take or file_take)       # thrust-hip
    if re.fullmatch(r"p\d+", person or ""):
        people.setdefault(person, []).append(r)
    else:
        session.append(r)

def recorded(r):
    """A run that produced a take: frames > 0 (an exit code 4 run was repeated without IR, a failed run has none)."""
    f = num(r.get("frames"))
    return (f or 0) > 0 or (f is None and r.get("exit", "") in ("", "0"))

guided_total = sum(1 for rs in people.values() for r in rs if r["_base"] != "play" and recorded(r))
play_total = sum(1 for rs in people.values() for r in rs if r["_base"] == "play" and recorded(r))
print()
print("Session class-%s (%s): %d people, %d guided takes, %d practice runs, %d session takes"
      % (day, dest, len(people), guided_total, play_total, len(session)))
print()
fmt = "%-6s %-5s %6s %8s %6s %7s %8s %10s  %s"
print(fmt % ("person", "hand", "takes", "tracked", "tape", "spells", "fizzles", "practice", "notes"))
warnings = []
for person, rs in sorted(people.items()):
    failed_runs = [r for r in rs if r["_base"] != "play" and not recorded(r)]
    guided = [r for r in rs if r["_base"] != "play" and recorded(r)]
    play = [r for r in rs if r["_base"] == "play"]
    hands = sorted(set(r.get("hand", "") for r in rs if r.get("hand")))
    latest = OrderedDict()
    for r in guided:
        latest[r["_base"]] = r            # log order: a redo comes after the first try and replaces it
    kept = list(latest.values())          # the numbers describe the takes that will be used
    frames = sum(num(r.get("frames")) or 0 for r in kept)
    player = sum(num(r.get("player_frames")) or 0 for r in kept)
    tipped = [r for r in kept if wand_of(r) != "none"]   # hand-only takes (no wand) have no tape to see
    seen = sum(num(r.get("tape_seen")) or 0 for r in tipped)
    looked = sum(num(r.get("tape_looked")) or 0 for r in tipped)
    spells = 0
    by_name = OrderedDict()
    for r in kept:
        n, names = spell_counts(r.get("spells"))
        spells += n
        for k, v in names.items():
            by_name[k] = by_name.get(k, 0) + v
    fizzles = sum(num(r.get("fizzles")) or 0 for r in kept)
    done = [t for t in GUIDED if any(r["_base"] == t for r in guided)]
    missing = [t for t in GUIDED if t not in done]
    redone = sorted(set(r["_base"] for r in guided if r["_take"] != r["_base"]))
    notes = []
    if any(wand_of(r) == "none" for r in guided):
        notes.append("no wand" if all(wand_of(r) == "none" for r in guided) else "wand + no wand")
    if any(r.get("exit") == "4" for r in failed_runs):
        notes.append("IR failed, went on without")
    if missing:
        notes.append("missing: " + " ".join(missing))
    if redone:
        notes.append("redone: " + " ".join(redone))
    irmodes = sorted(set(r.get("ir_mode", "") or "-" for r in guided))
    if irmodes and all(m in ("off", "none", "-", "") for m in irmodes):
        notes.append("no IR")
    elif any(m in ("off", "none") for m in irmodes):
        notes.append("IR only in part")
    for r in kept:
        f, p = num(r.get("frames")) or 0, num(r.get("player_frames")) or 0
        code = r.get("exit", "")
        if code not in ("", "0"):
            warnings.append("%s %s: exit code %s" % (person, r["_take"], code))
        if f and p < 0.5 * f:
            warnings.append("%s %s: tracked only %s of the frames" % (person, r["_take"], pct(p, f)))
        secs = num(r.get("seconds")) or 0
        if f and secs and f < 18 * secs:  # under 60 % of 30 frames a second: the Kinect stalled
            warnings.append("%s %s: the Kinect stalled (frames for about %d of %d s)" % (person, r["_take"], round(f / 30.0), secs))
    for r in failed_runs:
        if r.get("exit") != "4":
            warnings.append("%s %s: nothing recorded (exit code %s)" % (person, r["_take"], r.get("exit", "") or "?"))
    play_secs = sum(float(r.get("seconds") or 0) if re.fullmatch(r"[\d.]+", r.get("seconds") or "") else 0 for r in play)
    practice = "%d" % len(play) + (", %.0f min" % (play_secs / 60.0) if play_secs >= 30 else "")
    spells_txt = str(spells)
    print(fmt % (person, "/".join(hands) or "-", "%d/%d" % (len(done), len(GUIDED)), pct(player, frames),
                 pct(seen, looked), spells_txt, fizzles, practice, "; ".join(notes)))
    if by_name:
        print("%-6s %s" % ("", "spells: " + ", ".join("%s %d" % (k, v) for k, v in by_name.items())))

if session:
    print()
    print("session takes:")
    for r in session:
        f = num(r.get("frames")) or 0
        p = num(r.get("player_frames")) or 0
        n, names = spell_counts(r.get("spells"))
        extra = []
        if r["_base"] == "tapecheck":
            extra.append("tape seen %s" % pct(num(r.get("tape_seen")) or 0, num(r.get("tape_looked")) or 0))
        if r["_base"] == "empty":
            extra.append("player in %d frames" % p)
            if n:
                warnings.append("%s: %d spell(s) with nobody casting" % (r["_take"], n))
        extra.append("%d spells" % n)
        code = r.get("exit", "")
        if code not in ("", "0"):
            extra.append("exit code %s" % code)
        print("  %-22s %6s s  %s" % (r["_take"], r.get("seconds", "") or "-", ", ".join(extra)))

if warnings:
    print()
    print("check:")
    for w in warnings:
        print("  " + w)
print()
PY
