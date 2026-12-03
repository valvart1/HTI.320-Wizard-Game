# usage: python3 -I events.py FILE [THR_DB=10] [MIN_DUR=0.25] [MERGE=0.15]
# finds the loud events in FILE: start, end, peak/mean dB, brightness (zero crossings/s), a pitch guess (autocorrelation)
import sys, subprocess, array, math
f = sys.argv[1]; thr = float(sys.argv[2]) if len(sys.argv) > 2 else 10; mind = float(sys.argv[3]) if len(sys.argv) > 3 else 0.25
merge = float(sys.argv[4]) if len(sys.argv) > 4 else 0.15
R = 16000
raw = subprocess.run(["ffmpeg", "-v", "error", "-i", f, "-ac", "1", "-ar", str(R), "-f", "s16le", "-"], capture_output=True).stdout
a = array.array("h"); a.frombytes(raw[: len(raw) // 2 * 2]); x = [v / 32768.0 for v in a]
H = int(0.02 * R); db = []
for i in range(0, len(x) - H, H):
    s = x[i:i + H]; ms = sum(v * v for v in s) / H; db.append(10 * math.log10(ms + 1e-12))
srt = sorted(db); floor = srt[int(len(srt) * 0.15)]; peak = srt[-1]
print("file %s  %.1fs  floor %.1f dB  peak %.1f dB" % (f.split("/")[-1], len(x) / R, floor, peak))
on = [d > floor + thr for d in db]; segs = []; i = 0
while i < len(on):
    if on[i]:
        j = i
        while j < len(on) and on[j]: j += 1
        segs.append([i, j]); i = j
    else: i += 1
m = []
for s in segs:
    if m and (s[0] - m[-1][1]) * 0.02 < merge: m[-1][1] = s[1]
    else: m.append(s)
def pitch(seg):
    # decimate to 8 kHz, autocorrelation 60..900 Hz
    y = seg[::2]; n = len(y); best, bl = 0, 0
    e = sum(v * v for v in y) + 1e-12
    for lag in range(int(8000 / 900), int(8000 / 60)):
        c = sum(y[k] * y[k + lag] for k in range(0, n - lag, 2)) * 2 / e
        if c > best: best, bl = c, lag
    return (8000.0 / bl if bl else 0), best
for s, e in m:
    dur = (e - s) * 0.02
    if dur < mind: continue
    seg = db[s:e]; k = s + max(range(len(seg)), key=lambda q: seg[q])
    w = x[k * H: k * H + int(0.1 * R)]
    zc = sum(1 for q in range(1, len(w)) if (w[q] > 0) != (w[q - 1] > 0)) / 0.1
    p, conf = pitch(w)
    print("  %7.2f - %7.2f  (%5.2fs)  peak %6.1f  mean %6.1f  zcr %5.0f/s  pitch %5.0f Hz (r=%.2f) at %.2f" % (s * 0.02, e * 0.02, dur, max(seg), sum(seg) / len(seg), zc, p, conf, k * 0.02))
