#!/usr/bin/env python3
"""Checks that every script a committed scene uses can be found (INTEGRATOR tool, called by mac-setup.sh).

Each MonoBehaviour in a scene names its script by GUID (m_Script: {fileID: 11500000, guid: ..., type: 3}).
The GUID must be in a .meta file: under Assets (the project's own scripts and Assets/KinectWand), or under
Library/PackageCache (URP, uGUI, ... once Unity has imported the project). A GUID without a .meta becomes a
"missing script" in the editor and in every player built from that project: the arena's WandInput and
ArduinoLink would silently be gone (QUEST-SPEC-ACTS-2-3.md section 10, "Their GUIDs, first").

Usage: Tools/mac-guid-check.py <project> [--editor-packages <BuiltInPackages folder>] [--quiet]
  --editor-packages  before the first import there is no Library/PackageCache: resolve the editor's built-in
                     packages (URP, uGUI, core) from the editor's own folder instead. They are marked as such.
Exit code 0 = every GUID resolves, 1 = at least one does not (each one is listed).
"""
import os
import re
import sys

SCENES = ["Assets/Quest/Scenes/Quest.unity", "Assets/Arena/Scenes/Arena.unity"]
SCRIPT_REF = re.compile(r"m_Script: \{fileID: (-?\d+), guid: ([0-9a-f]{32}), type: 3\}")


def meta_index(root, label, index):
    """Adds guid -> (label, path of the asset) for every .meta under root."""
    if not os.path.isdir(root):
        return 0
    count = 0
    for folder, dirs, files in os.walk(root):
        dirs[:] = [d for d in dirs if not d.startswith(".")]
        for name in files:
            if not name.endswith(".meta"):
                continue
            path = os.path.join(folder, name)
            try:
                with open(path, "r", encoding="utf-8", errors="replace") as handle:
                    for _ in range(4):
                        line = handle.readline()
                        if line.startswith("guid: "):
                            guid = line[6:].strip()
                            index.setdefault(guid, []).append((label, os.path.relpath(path[:-5], root)))
                            count += 1
                            break
            except OSError:
                pass
    return count


def objects_using(text, guid):
    """Names of the GameObjects whose MonoBehaviour uses this script GUID (at most three, for the report)."""
    names = {}
    for block in text.split("\n--- "):
        if block.startswith("!u!1 &"):
            anchor = block.split("\n", 1)[0].split("&")[1].strip()
            match = re.search(r"\n  m_Name: (.*)", block)
            names[anchor] = match.group(1) if match else "?"
    used = []
    for block in text.split("\n--- "):
        if block.startswith("!u!114 ") and ("guid: " + guid) in block:
            match = re.search(r"m_GameObject: \{fileID: (\d+)\}", block)
            if match:
                used.append(names.get(match.group(1), "?"))
    unique = sorted(set(used))
    return ", ".join(unique[:3]) + (" ..." if len(unique) > 3 else "")


def main(argv):
    if not argv or argv[0] in ("-h", "--help"):
        print(__doc__)
        return 2
    project = os.path.abspath(argv[0])
    editor_packages = None
    quiet = False
    i = 1
    while i < len(argv):
        if argv[i] == "--editor-packages" and i + 1 < len(argv):
            editor_packages = argv[i + 1]
            i += 1
        elif argv[i] == "--quiet":
            quiet = True
        else:
            print("unknown argument: " + argv[i], file=sys.stderr)
            return 2
        i += 1

    index = {}
    n_assets = meta_index(os.path.join(project, "Assets"), "Assets", index)
    cache = os.path.join(project, "Library", "PackageCache")
    n_cache = meta_index(cache, "Library/PackageCache", index)
    n_editor = 0
    if editor_packages:
        n_editor = meta_index(editor_packages, "editor built-in package", index)
    print("== GUID check of %s: %d .meta under Assets, %d under Library/PackageCache%s" % (
        project, n_assets, n_cache, ", %d in the editor's built-in packages" % n_editor if editor_packages else ""))
    if n_cache == 0:
        print("   (no Library/PackageCache yet: run the first import, Tools/mac-setup.sh --import)")

    failed = 0
    for scene in SCENES:
        path = os.path.join(project, scene)
        if not os.path.isfile(path):
            print("!! %s is missing" % scene)
            failed += 1
            continue
        with open(path, "r", encoding="utf-8", errors="replace") as handle:
            text = handle.read()
        uses = {}
        for match in SCRIPT_REF.finditer(text):
            uses[match.group(2)] = uses.get(match.group(2), 0) + 1
        bad = 0
        own = []
        from_editor = 0
        for guid, count in sorted(uses.items(), key=lambda item: -item[1]):
            hits = index.get(guid, [])
            scripts = [h for h in hits if h[1].endswith(".cs")]
            if not scripts:
                bad += 1
                where = "a .meta that is not a script: " + hits[0][1] if hits else "no .meta under Assets or Library/PackageCache"
                print("!! %s: script guid %s (used %d time(s), on %s) has %s" % (
                    os.path.basename(scene), guid, count, objects_using(text, guid), where))
                continue
            if len([h for h in scripts if h[0] == "Assets"]) > 1:
                print("!! %s: guid %s is in more than one .meta under Assets: %s" % (
                    os.path.basename(scene), guid, ", ".join(h[1] for h in scripts)))
                bad += 1
            label, asset = scripts[0]
            if label == "Assets" and asset.startswith("KinectWand/"):
                own.append("   %-12s %-16s %s  %s/%s.meta  (%d use(s))" % (
                    os.path.basename(scene), os.path.basename(asset)[:-3], guid, label, asset, count))
            elif label == "editor built-in package":
                from_editor += 1
        failed += bad
        print("   %-12s %d script GUID(s), %d unresolved%s" % (os.path.basename(scene), len(uses), bad,
              "; %d package script(s) found in the editor's built-in packages (not imported yet)" % from_editor
              if from_editor else ""))
        if not quiet:
            for line in own:
                print(line)
    if failed:
        print("!! GUID CHECK FAILED: %d problem(s). A missing KinectWand GUID means kinect/unity/KinectWand lacks the "
              ".meta the scenes use (QUEST-SPEC-ACTS-2-3.md section 10)." % failed)
        return 1
    print("== GUID CHECK OK")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
