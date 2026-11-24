#!/bin/bash
# render.sh <src-dir-with-QuestSynth.cs-and-World.cs> <outdir> Names...
set -e
H="$(cd "$(dirname "$0")" && pwd)"
M=/Applications/Unity/Hub/Editor/6000.3.28f1/Unity.app/Contents/Resources/Scripting/MonoBleedingEdge/bin
SRC="$1"; OUT="$2"; shift 2; PROBE=""; [ -n "$WITH_PROBE" ] && PROBE="$H/Probe.cs"
ARENA="$(cd "$H/../../.." && pwd)/Assets/Arena/Scripts/Feedback/SynthClips.cs"     # this folder is WandArena/Tools/sound/ambience-harness
"$M/mcs" -nologo -warn:0 -optimize+ -out:"$H/render.exe" "$H/UnityStub.cs" "$H/Main.cs" "$ARENA" "$SRC/QuestSynth.cs" "$SRC/QuestSynth.World.cs" $PROBE
"$M/mono" "$H/render.exe" "$OUT" "$@"
