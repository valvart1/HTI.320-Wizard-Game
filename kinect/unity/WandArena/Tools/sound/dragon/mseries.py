# usage: python3 -I mseries.py FILE [STEP=0.5] -> momentary loudness (LUFS, 400 ms) every STEP seconds, and the top moments
import sys, subprocess, re
f = sys.argv[1]; step = float(sys.argv[2]) if len(sys.argv) > 2 else 0.5
r = subprocess.run(["ffmpeg", "-hide_banner", "-nostats", "-i", f, "-af", "ebur128=framelog=info", "-f", "null", "-"], capture_output=True, text=True).stderr
pts = [(float(t), float(m)) for t, m in re.findall(r"t:\s*([\d.]+)\s+TARGET:.*?M:\s*(-?[\d.]+)", r)]
I = re.findall(r"I:\s+(-?[\d.]+) LUFS", r)
print("integrated %s LUFS, %d frames" % (I[-1] if I else "?", len(pts)))
out, nxt = [], 0
for t, m in pts:
    if t >= nxt: out.append("%6.1f:%5.1f" % (t, m)); nxt = t + step
for i in range(0, len(out), 8): print("  ".join(out[i:i + 8]))
top = sorted(pts, key=lambda p: -p[1])
sel = []
for t, m in top:
    if all(abs(t - s) > 1.5 for s, _ in sel): sel.append((t, m))
    if len(sel) >= 12: break
print("loudest moments:", ", ".join("%.1fs %.1f" % p for p in sorted(sel)))
