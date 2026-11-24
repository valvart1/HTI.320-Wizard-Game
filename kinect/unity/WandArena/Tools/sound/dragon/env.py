# usage: python3 -I env.py FILE START DUR WIN [FILTER] [OFFSET]
# prints the RMS (dBFS) per window of FILE between START and START+DUR (mono mix, 8 kHz unless filter says)
import sys, subprocess, array, math
f, start, dur, win = sys.argv[1], float(sys.argv[2]), float(sys.argv[3]), float(sys.argv[4])
filt = sys.argv[5] if len(sys.argv) > 5 and sys.argv[5] else "anull"
off = float(sys.argv[6]) if len(sys.argv) > 6 else start
rate = 16000
raw = subprocess.run(["ffmpeg", "-v", "error", "-ss", str(start), "-t", str(dur), "-i", f, "-af", filt, "-ac", "1", "-ar", str(rate), "-f", "s16le", "-"], capture_output=True).stdout
a = array.array("h"); a.frombytes(raw[: len(raw) // 2 * 2])
n = int(win * rate); out = []
for i in range(0, len(a), n):
    seg = a[i:i + n]
    if not seg: break
    ms = sum(x * x for x in seg) / len(seg)
    pk = max(abs(x) for x in seg)
    db = 10 * math.log10(ms / 32768.0 ** 2) if ms > 0 else -120
    out.append("%7.2f %6.1f %6.1f" % (off + i / rate, db, 20 * math.log10(pk / 32768.0) if pk else -120))
print("\n".join(out))
