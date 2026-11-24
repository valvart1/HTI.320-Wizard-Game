#!/bin/bash
# Records a video of the game on the Mac: a windowed Mac player run (Tools/mac-run.sh --window, 960 x 540) that
# records itself (-quest-record <frames> -quest-record-fps <fps>, QuestRecorder: every frame as a JPG, the sound,
# the [Quest] lines on the same clock), then ffmpeg puts it into an H.264 MP4, and a contact sheet JPG shows one
# frame every 5 s with its time and the stage. INTEGRATOR tool (QUEST-README.md, "Recording a video").
#
# Usage: Tools/mac-video.sh <builder|real> [--out <file.mp4>] [--fps <n> [--any-fps]] [--every <s>] [--columns <n>]
#                           [--seconds <s>] [--mute | --loud] [--keep-frames] [--build | --scene] [--] [player arguments...]
#   <builder|real>  whose Mac player (Tools/mac-run.sh): a private copy of Tools/mac-check.sh, or the real project
#   --out <file>    the MP4 (default <scratch>/videos/<date>-<time>.mp4); the sheet is <file without .mp4>-sheet.jpg
#                   and the run's [Quest] lines <...>-events.txt beside it
#   --fps <n>       the recording's frame rate (-quest-record-fps; default 60). The game runs at it (real time).
#                   At least 30, so the recorded play is the log run's: the stand-in bridge sends at most one wand
#                   pose a frame (30 a second at 30 fps and more), and under 30 fps the casts land on other frames
#                   (a 15 fps recording of Build 1's mistakes run missed where its log run hit). The camera stays
#                   steady at any rate (QuestCameraSpringGuard sub-steps the arena's springs for frames over 20 ms).
#                   A video under about 24 fps also looks choppy. --any-fps allows less
#   --every <s>     the contact sheet's spacing (default 5 s); --columns its columns (default 6)
#   --seconds <s>   stop the player after this long (default 900)
#   --mute          no sound (-arena-mute). The default records the sound quietly: the game plays at -arena-volume
#                   0.05 (the recording is what the listener hears, after the master volume) and the MP4's sound is
#                   raised by 24 dB to the game's own level (0.8), with a limiter; --loud plays and records at the
#                   game's own volume (a cleaner sound; the Mac's speakers play it)
#   --keep-frames   keep the JPG frames (default: deleted once the MP4 is made; about 100 KB a frame)
#   (the run gets -arena-quality 0: the best quality, no automatic ladder, which would step down under 40 fps)
#   --build/--scene build the player first (as Tools/mac-run.sh)
#   player arguments  default -quest-autopilot; e.g. -- -quest-autopilot -quest-length medium -quest-start-act 3
# The window is 960 x 540 pixels (never full screen; the window guard of mac-run.sh keeps the screen's left quarter
# free). Prints the MP4, the sheet and their numbers; exit code 0 = both were made.
set -euo pipefail
# (the body is one block: bash reads it whole before it runs, so editing this file during a run is safe)
{

source "$(dirname "$0")/mac-common.sh"

usage() { sed -n '2,29p' "$0"; }
name=""
out=""
fps=60
every=5
columns=6
seconds=900
mute=0
loud=0
own_quality=0
keep=0
any_fps=0
build=()
player_args=()
while [ $# -gt 0 ]; do
    case "$1" in
        --out) out="${2:?--out needs a file}"; shift ;;
        --fps) fps="${2:?--fps needs a number}"; shift ;;
        --every) every="${2:?--every needs seconds}"; shift ;;
        --columns) columns="${2:?--columns needs a number}"; shift ;;
        --seconds) seconds="${2:?--seconds needs a number}"; shift ;;
        --mute) mute=1 ;;
        --loud) loud=1 ;;
        --keep-frames) keep=1 ;;
        --any-fps) any_fps=1 ;;
        --build|--scene) build=("$1") ;;
        -h|--help) usage; exit 0 ;;
        --) shift; player_args+=("$@"); break ;;
        -*) if [ -n "$name" ]; then player_args+=("$1"); else echo "unknown option: $1" >&2; exit 2; fi ;;
        *) if [ -z "$name" ]; then name="$1"; else player_args+=("$1"); fi ;;
    esac
    shift
done
[ -n "$name" ] || { usage >&2; exit 2; }
[[ "$fps" =~ ^[0-9]+$ ]] && [ "$fps" -ge 1 ] && [ "$fps" -le 120 ] || { echo "--fps: 1-120" >&2; exit 2; }
# Under 30 fps the autopilot's casts land on other frames than in a log run (fewer wand poses), so the recorded play
# may differ from the run it should show. The camera springs no longer matter (QuestCameraSpringGuard, see --fps).
[ "$fps" -ge 30 ] || [ "$any_fps" = 1 ] || { echo "--fps $fps: under 30 the recorded play may differ from a log run (fewer wand poses a second); --any-fps to record anyway" >&2; exit 2; }
command -v ffmpeg > /dev/null && command -v ffprobe > /dev/null || mac_die "ffmpeg and ffprobe are needed (brew install ffmpeg)"
[ ${#player_args[@]} -gt 0 ] || player_args=(-quest-autopilot)
for arg in "${player_args[@]}"; do
    case "$arg" in -quest-record|-quest-record-fps|-screen-fullscreen) mac_die "$arg is mac-video's own (it records windowed)" ;; esac
    [ "$arg" != -arena-volume ] || loud=1      # the caller sets the volume: record it as it is
    case "$arg" in -arena-quality|-arena-fps-log) own_quality=1 ;; esac
done

root="$(mac_scratch_root)"
stamp="$(date +%m%d-%H%M%S)"
[ -n "$out" ] || out="$root/videos/$stamp.mp4"
case "$out" in *.mp4) ;; *) out="$out.mp4" ;; esac
mkdir -p "$(dirname "$out")"
out="$(cd "$(dirname "$out")" && pwd)/$(basename "$out")"
base="${out%.mp4}"
sheet="$base-sheet.jpg"
work="$root/videos/work-$stamp-$$"
frames="$work/frames"
mkdir -p "$frames"
trap '[ "$keep" = 1 ] || rm -rf "$frames"' EXIT

echo "== recording '$name' at $fps fps into $frames"
echo "   player: ${player_args[*]}"
run_opts=(--window --seconds "$seconds" ${build[@]+"${build[@]}"})
[ "$mute" = 1 ] || run_opts+=(--sound)
quiet=()
boost=0
if [ "$mute" = 0 ] && [ "$loud" = 0 ]; then quiet=(-arena-volume 0.05); boost=1; fi
# The arena's automatic quality ladder steps down every 10 s below 40 fps, and a busy Mac may not hold --fps: without
# this the picture would lose quality step by step (to level 6) during the video. Level 0 = the best, and no ladder.
[ "$own_quality" = 1 ] || quiet+=(-arena-quality 0)
code=0
"$MAC_TOOLS/mac-run.sh" "$name" "${run_opts[@]}" -- "${player_args[@]}" -quest-record "$frames" -quest-record-fps "$fps" \
    ${quiet[@]+"${quiet[@]}"} > "$work/run.txt" 2>&1 || code=$?
grep -E '^== RESULT|^!!|\[QuestRecorder\]|RECORD' "$work/run.txt" | sed 's/^/   /' || true
log=$(sed -n 's/.*| log: //p' "$work/run.txt" | tail -n 1)
[ -n "$log" ] && [ -f "$log" ] && cp "$log" "$base-Player.log"
[ -f "$frames/frames.txt" ] || mac_die "no frames.txt in $frames (mac-run exit $code): see $work/run.txt"
# A run that --seconds stops (or that quits mid-write) can leave frames.txt with a cut-off last line ("frame_0123"
# with no time, or a time cut short): keep only whole lines (a file and a time that does not go back), and drop a last
# frame whose JPG was never finished. Everything below reads this cleaned list.
listed="$frames/frames.ok.txt"
awk 'NF == 2 && $2 ~ /^[0-9]+(\.[0-9]+)?$/ && ($2 + 0) >= t { print; t = $2 + 0 }' "$frames/frames.txt" > "$listed"
last_jpg=$(tail -n 1 "$listed" | cut -d' ' -f1)
if [ -n "$last_jpg" ] && [ ! -s "$frames/$last_jpg" ]; then sed -i '' '$d' "$listed"; fi
cut_lines=$(( $(awk 'END { print NR }' "$frames/frames.txt") - $(awk 'END { print NR }' "$listed") ))
[ "$cut_lines" -le 0 ] || echo "   frames.txt: $cut_lines cut-off line(s) left out"
count=$(awk 'END { print NR }' "$listed")
[ "$count" -ge 2 ] || mac_die "only $count frame(s) recorded"
[ ! -f "$frames/events.txt" ] || cp "$frames/events.txt" "$base-events.txt"

# ---- the MP4: each frame for as long as it was shown (frames.txt), at a constant frame rate, with the sound.
awk '{ if (NR > 1) printf "duration %.6f\n", $2 - t; print "file " $1; t = $2 } END { printf "duration %.6f\nfile %s\n", 1.0 / '"$fps"', $1 }' \
    "$listed" > "$frames/frames.ffconcat"
length=$(awk 'END { print $2 + 1.0 / '"$fps"' }' "$listed")
audio=()
if [ "$mute" = 0 ] && [ -s "$frames/audio.wav" ]; then
    audio=(-i "$frames/audio.wav" -c:a aac -b:a 160k)
    [ "$boost" = 0 ] || audio+=(-af "volume=16,alimiter=limit=0.95:level=false")
fi
echo "== encoding $count frames ($length s) into $out"
( cd "$frames" && ffmpeg -hide_banner -loglevel error -y -f concat -safe 0 -i frames.ffconcat ${audio[@]+"${audio[@]}"} \
    -t "$length" -fps_mode cfr -r "$fps" \
    -vf "scale=trunc(iw/2)*2:trunc(ih/2)*2:in_range=full:out_range=tv:out_color_matrix=bt709,format=yuv420p" \
    -c:v libx264 -preset medium -crf 20 -colorspace bt709 -color_primaries bt709 -color_trc bt709 \
    -movflags +faststart "$out" ) || mac_die "ffmpeg could not make the MP4"
duration=$(ffprobe -v error -show_entries format=duration -of default=nw=1:nk=1 "$out")
size=$(ffprobe -v error -select_streams v:0 -show_entries stream=width,height -of csv=s=x:p=0 "$out")

# ---- the contact sheet: a frame every <every> s, labelled with its time and the stage then (events.txt).
mkdir -p "$work/sheet"
ffmpeg -hide_banner -loglevel error -y -i "$out" -vf "fps=1/$every,scale=320:-2" -q:v 3 "$work/sheet/cell_%04d.jpg" \
    || mac_die "ffmpeg could not take the sheet's frames"
cells=$(ls "$work/sheet" | wc -l | tr -d ' ')
labelled=0
for py in /usr/bin/python3 python3; do
    if "$py" -c "import PIL" 2> /dev/null; then
        "$py" - "$work/sheet" "$frames/events.txt" "$every" "$columns" "$sheet" <<'EOF' && labelled=1 && break
import glob, os, sys
from PIL import Image, ImageDraw
folder, events, every, columns, out = sys.argv[1], sys.argv[2], float(sys.argv[3]), int(sys.argv[4]), sys.argv[5]
cells = sorted(glob.glob(os.path.join(folder, "cell_*.jpg")))
stages = []
if os.path.exists(events):
    for line in open(events, errors="replace"):
        t, _, text = line.strip().partition(" ")
        for key in ("[Quest] stage ", "[Quest] VICTORY", "[Quest] act "):
            if text.startswith(key):
                try:
                    stages.append((float(t), text.replace("[Quest] ", "")))
                except ValueError:
                    pass
first = Image.open(cells[0])
w, h = first.size
rows = (len(cells) + columns - 1) // columns
sheet = Image.new("RGB", (columns * w, rows * (h + 16)), (16, 16, 20))
draw = ImageDraw.Draw(sheet)
for i, path in enumerate(cells):
    t = i * every          # ffmpeg's fps filter takes the frame nearest each multiple
    x, y = (i % columns) * w, (i // columns) * (h + 16)
    sheet.paste(Image.open(path), (x, y + 16))
    now = [s for at, s in stages if at <= t]
    label = "%d:%02d  %s" % (t // 60, t % 60, now[-1] if now else "")
    draw.text((x + 4, y + 2), label[:52], fill=(235, 235, 235))
sheet.save(out, quality=88)
EOF
    fi
done
if [ "$labelled" = 0 ]; then
    rows=$(( (cells + columns - 1) / columns ))
    ffmpeg -hide_banner -loglevel error -y -pattern_type glob -i "$work/sheet/cell_*.jpg" \
        -vf "tile=${columns}x${rows}:padding=4:color=0x101014" -frames:v 1 -q:v 3 "$sheet" || mac_die "ffmpeg could not make the sheet"
fi
[ "$keep" = 1 ] && echo "   frames kept in $frames"
rm -rf "$work/sheet"

late=$(sed -n 's/.*RECORD done: .* \([0-9][0-9]*\) late .*/\1 late/p' "$work/run.txt" | tail -n 1 || true)
# Frames over 34.3 ms (under ~29 fps): a smoothness count. The camera no longer tumbles on them (QuestCameraSpringGuard),
# but a long streak shows as a stutter in the video.
slow=$(awk 'NR > 1 { g = $2 - t; if (g > 0.0343) { n++; s++; if (s > m) m = s } else s = 0 } { t = $2 } END { printf "%d %d", n, m }' "$listed")
slow_n=${slow% *}; slow_streak=${slow#* }
[ "$slow_streak" -lt 5 ] || echo "!! $slow_n frame(s) took over 34.3 ms, up to $slow_streak in a row: the video stutters there (record with fewer other programs running)"
echo "== RESULT: OK | $out | $size, $(printf '%.1f' "$duration") s, $count frames at $fps fps$([ "${#audio[@]}" -gt 0 ] && echo ", with sound" || echo ", no sound")${late:+, $late}, $slow_n over 34.3 ms | sheet: $sheet ($cells frames, every $every s$([ "$labelled" = 1 ] && echo ", labelled"))"
[ "$code" = 0 ] || echo "   (mac-run exit $code: $(grep -E '^== RESULT' "$work/run.txt" | tail -n 1))"
exit
}
