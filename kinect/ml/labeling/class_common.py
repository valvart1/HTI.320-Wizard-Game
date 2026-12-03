"""The class recordings (27 Nov 2026 and later): where they are, what each take is, and how their strokes are named.

Layout (kinect/CLASS-TRAINING.md; pulled to the Mac by kinect/tools/class-pull.sh):

    kinect/recordings/class/YYYYMMDD/           (the laptop's C:\\kinect\\class\\recordings\\class-YYYYMMDD)
        tapecheck-HHmmss.rec  empty-HHmmss.rec  session-level takes
        p01/ p02/ ...                           one folder per person (anonymous)
            raise.rec thrust-chest.rec thrust-hip.rec circle.rec zigzag.rec swipe_up.rec idle.rec
            play-HHmmss.rec                     free practice in the game
            thrust-hip-2.rec                    a take done again (the first one is kept)
        log.tsv

Each recording starts with metadata lines written by the guided console (WandBridge --meta):
    # person=p01  # take=thrust-hip  # gesture=thrust  # variant=hip  # hand=right  # session=class-20261127
    # ir_tip=on  # ir_mode=record|steer   (ir_tip/ir_mode only if the infrared tip was recorded)
The metadata wins; the folder and file names are the fallback, so a take without metadata still works.

In the dataset a class stroke is named by its path below the class folder, so two people's raise.rec never
collide: file "class-20261127/p01/raise.rec", id "class-20261127/p01/raise/3". Each person is one session of
the leave-one-session-out protocol (session number: see session_number below).
"""
import re
from pathlib import Path

# Gestures of the takes that become labeled strokes. tapecheck (the wand holder casting a few spells) and play
# (free practice in the game) have no known gesture per movement: they are exported for inspection only.
LABELED_GESTURES = ("raise", "thrust", "circle", "zigzag", "swipe_up", "idle", "empty")
SPELLS = ("thrust", "circle", "zigzag", "swipe_up")

# take name (file name without a redo suffix) -> (gesture, variant), for recordings without metadata
TAKES = {
    "raise": ("raise", ""),
    "thrust-chest": ("thrust", "chest"),
    "thrust-hip": ("thrust", "hip"),
    "circle": ("circle", ""),
    "zigzag": ("zigzag", ""),
    "swipe_up": ("swipe_up", "mixed"),
    "idle": ("idle", ""),
    "empty": ("empty", ""),
    "tapecheck": ("tapecheck", ""),
    "play": ("play", ""),
}

SESSION_RE = re.compile(r"^class-(\d{8})$")
PERSON_RE = re.compile(r"^p(\d{2,3})$")


def is_class_file(file):
    """True for a class stroke's file ('class-20261127/p01/raise.rec'), False for 'circle_162804.rec'."""
    return file.startswith("class-") and "/" in file


def read_metadata(path):
    """The '# key=value' lines at the top of a recording (up to the first frame), and whether it holds infrared
    tip records ('# ir_tip=on', or any '#ir ' record further down: WandBridge's IrTipSettings.HasTips)."""
    meta = {}
    has_tips = False
    with open(path, encoding="utf-8-sig", errors="replace") as f:
        first = f.readline().strip()
        if first != "# wandrec v1":
            raise ValueError(f"{path}: not a wand recording (first line '{first[:40]}')")
        in_header = True
        for line in f:
            s = line.strip()
            if not s:
                continue
            if in_header:
                if s.startswith("#"):
                    body = s[1:]
                    if "=" in body:
                        key, value = body.split("=", 1)
                        if key.strip():
                            meta[key.strip()] = value.strip()
                    continue
                in_header = False
                if meta.get("ir_tip", "").lower() == "on":
                    has_tips = True
                    break
            elif s.startswith("#ir ") or s.startswith("#ir\t"):
                has_tips = True
                break
    return meta, has_tips


def find_class_folder(path):
    """The folder that holds p01/, p02/ ... for a class session: the given folder itself, or its one class-*
    subfolder (kinect/recordings/class/20261127/ may hold the laptop's class-20261127/ folder as it is)."""
    path = Path(path)
    if not path.is_dir():
        raise SystemExit(f"{path}: no such folder")
    if any(PERSON_RE.match(p.name) for p in path.iterdir() if p.is_dir()) or list(path.glob("*.rec")):
        return path
    inner = [p for p in path.iterdir() if p.is_dir() and SESSION_RE.match(p.name)]
    if len(inner) == 1:
        return inner[0]
    raise SystemExit(f"{path}: no person folders (p01, p02 ...) and no single class-YYYYMMDD folder inside")


def session_name(folder, metas):
    """class-YYYYMMDD: from the recordings' '# session=' metadata, else from the folder name (class-YYYYMMDD or
    YYYYMMDD)."""
    names = {m["session"] for m in metas if m.get("session")}
    if len(names) == 1:
        return names.pop()
    if len(names) > 1:
        raise SystemExit(f"{folder}: recordings of several sessions in one folder: {sorted(names)}")
    name = Path(folder).name
    if SESSION_RE.match(name):
        return name
    if re.match(r"^\d{8}$", name):
        return "class-" + name
    raise SystemExit(f"{folder}: cannot tell the session (no '# session=' metadata, folder not named class-YYYYMMDD)")


def take_of(file_name):
    """'thrust-hip-2.rec' -> 'thrust-hip'; 'play-143015.rec' -> 'play'; 'swipe_up.rec' -> 'swipe_up'."""
    stem = file_name.rsplit(".", 1)[0]
    stem = re.sub(r"-\d{6}$", "", stem)   # play-HHmmss, empty-HHmmss, tapecheck-HHmmss
    stem = re.sub(r"-\d{1,2}$", "", stem)  # a redone take: thrust-hip-2
    return stem


def class_takes(path):
    """Every recording of one class session, sorted by person and file name: a list of dicts with
    rel (file name in the dataset), path, session, person ('' for session-level takes), take, gesture, variant,
    hand, wand ('tip' or 'none'), ir_mode ('' without the tip), has_tips, flat (a unique flat file name for copying to the laptop)."""
    folder = find_class_folder(path)
    files = sorted(folder.glob("*.rec")) + sorted(
        f for p in sorted(folder.iterdir()) if p.is_dir() and PERSON_RE.match(p.name) for f in sorted(p.glob("*.rec")))
    entries = []
    metas = []
    for f in files:
        meta, has_tips = read_metadata(f)
        metas.append(meta)
        entries.append((f, meta, has_tips))
    session = session_name(folder, metas)
    takes = []
    for f, meta, has_tips in entries:
        person = f.parent.name if f.parent != folder else ""
        if meta.get("person") and person and meta["person"] != person:
            raise SystemExit(f"{f}: '# person={meta['person']}' but the file is in {person}/")
        take = meta.get("take") or take_of(f.name)
        take = take_of(take + ".rec") if re.search(r"-\d{1,2}$", take) else take
        gesture, variant = TAKES.get(take, ("", ""))
        gesture = meta.get("gesture") or gesture or take
        variant = meta.get("variant", variant)
        hand = (meta.get("hand") or "right").lower()
        # '# wand=none': a hand-only take. The recorder still looked for the tape (ir_tip=on), but whatever it found
        # on a bare hand is not a wand tip, so such takes never go into the tip export.
        wand = (meta.get("wand") or "tip").lower()
        if wand == "none":
            has_tips = False
        rel = f"{session}/{person + '/' if person else ''}{f.name}"
        takes.append({
            "rel": rel, "path": str(f), "session": session, "person": person, "take": take, "gesture": gesture,
            "variant": variant, "hand": hand, "wand": wand,
            "ir_mode": (meta.get("ir_mode") or "record") if has_tips else "",
            "has_tips": has_tips,
            "flat": (person or "session") + "__" + f.name,
        })
    return takes


def session_number(session, person):
    """The session number of one class person, for the leave-one-session-out folds: MMDD * 100 + the person's
    number, so class-20261127/p01 is session 112701 (stable whoever else is in the dataset; the three sessions
    of the first student are 1, 2 and 3). The session-level takes (empty room) are person 00: 112700."""
    m = SESSION_RE.match(session)
    p = PERSON_RE.match(person)
    if not m or (person and not p):
        raise ValueError(f"not a class person: {session}/{person}")
    return int(m.group(1)[4:]) * 100 + (int(p.group(1)) if person else 0)


def person_of_file(file):
    """'class-20261127/p01/raise.rec' -> ('class-20261127', 'p01'); a session-level take -> (session, '')."""
    parts = file.split("/")
    return parts[0], (parts[1] if len(parts) == 3 else "")
