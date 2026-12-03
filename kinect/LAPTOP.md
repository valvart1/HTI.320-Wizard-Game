# The Kinect laptop

The Kinect laptop has its own copy of this course project in `C:\Users\Magnus\Desktop\wizard_game`, with
the same layout as on the Mac. The Mac copy is the source of truth for code and docs; the laptop copy is
where the Unity projects, the built programs and the game launcher live.

## Folders

| On the laptop | What it is |
|---|---|
| `wizard_game\Start Wizard Game.cmd` | **double-click to play**: starts the bridge (if it is not running yet), then the game in a 1280x720 window |
| `wizard_game\builds\WandArena\WandArena.exe` | the game (built by `ArenaBuild` in the WandArena project) |
| `wizard_game\builds\WandDemo\WandDemo.exe` | the simple demo (built by `DemoBuild`) |
| `wizard_game\builds\WandBridge\WandBridge.exe` | the Kinect bridge, with its `templates\gestures.txt` and `models\` (the trained veto model and classifier) |
| `C:\kinect\recorder\KinectRecorder.exe` | a renamed copy of the bridge (with its `templates\` and `models\`) for `tools\record-more.ps1`, so tools that stop "WandBridge" cannot interrupt a take |
| `wizard_game\kinect\unity\WandArena`, `...\WandDemo` | the complete Unity projects (with `Library`); open them with Unity Hub > Add > Add project from disk |
| `wizard_game\kinect\src`, `tools`, `recordings`, `unity\KinectWand`, `*.md` | copies of the Mac's `kinect` folder, kept up to date by `tools/sync-laptop.sh` |
| `wizard_game\Research Plan - Chill group.pdf`, `wizard_game.code-workspace` | the plan and the VS Code workspace |
| `C:\kinect` | scratch area for the scripts: `tmp\` (logs, staging), `build\<workspace>\` (`remote-build.sh`), `tools\` (helper scripts that other scripts run by path, such as `run-in-desktop.ps1`), `recordings\real\` (raw takes from `record-session.ps1`), `installers\` |

`C:\kinect\tools\start-game.cmd` is the launcher's old name; it just calls `Start Wizard Game.cmd`.

## Keeping the laptop up to date (from the Mac)

| You changed on the Mac | Run |
|---|---|
| `src`, docs, `tools`, `recordings`, `unity/KinectWand` | `kinect/tools/sync-laptop.sh` (add `--dry-run` to only list what it would do) |
| WandArena code | `kinect/unity/WandArena/Tools/push-arena.sh --method ArenaBuild.Scene` (copies and rebuilds the game) |
| WandDemo code | `kinect/tools/push-demo.sh --build` |
| the bridge | `kinect/tools/remote-build.sh bridge build WandBridge/WandBridge.csproj -c Release`, stop the bridge, then copy everything in `C:\kinect\build\bridge\src\WandBridge\bin\Release\net48` (with `templates\` and `models\`) to `wizard_game\builds\WandBridge`; refresh `C:\kinect\recorder` too (`kinect/ml/README.md`, step 9) |

What `sync-laptop.sh` does:

- `KinectCheck`, `src`, `tools` and `unity/KinectWand` are mirrored: changed files are copied and files
  deleted on the Mac are deleted on the laptop too. `bin`, `obj` and `.vs` folders on the laptop are left alone.
- `kinect/*.md`, `.gitignore` and `recordings` are only copied, never deleted, so recordings made on the
  laptop stay.
- Of the Unity projects it copies only `README.md`, `CREDITS.md`, `.gitignore` and WandArena's `Tools`. It
  never touches their `Assets`, `Packages`, `ProjectSettings` or `Library`, because Unity generates part of
  those on the laptop: `push-arena.sh` / `push-demo.sh` copy code into them, and `pull-arena.sh` /
  `pull-demo.sh` bring the generated files back to the Mac.
- It also copies `kinect/tools/*.ps1` and `*.cmd` to `C:\kinect\tools` and `Start Wizard Game.cmd` (next
  to the Mac's `kinect` folder) to `wizard_game`. It never touches `wizard_game\builds`.

## Tied to the exe paths

Windows remembers two settings per exe path. Both were moved to the `builds` paths on 2026-11-11:

- the firewall "allow" rules of `WandArena.exe` and `WandDemo.exe` (otherwise Windows asks again on the
  first start), and
- the NVIDIA GPU preference of `WandArena.exe`
  (`kinect\unity\WandArena\Tools\set-gpu-preference.ps1 -Exe <path>` sets it again).

If the builds ever move again, set the GPU preference for the new path and answer the firewall question
with "Allow" (Private networks).
