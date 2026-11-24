# usage: python3 -I loud.py FILE...  -> integrated loudness (LUFS), max momentary (400 ms), max short-term (3 s), true peak (dBTP), length
import sys, subprocess, re
def measure(f):
    r = subprocess.run(["ffmpeg", "-hide_banner", "-nostats", "-i", f, "-af", "apad=pad_dur=0.5,ebur128=peak=true:framelog=info", "-f", "null", "-"], capture_output=True, text=True).stderr
    M = [float(x) for x in re.findall(r"M:\s*(-?[\d.]+|-inf)", r) if x != "-inf"]
    St = [float(x) for x in re.findall(r"S:\s*(-?[\d.]+)", r)]
    I = re.findall(r"I:\s+(-?[\d.]+) LUFS", r); tp = re.findall(r"Peak:\s+(-?[\d.]+|-inf) dBFS", r)
    d = subprocess.run(["ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", f], capture_output=True, text=True).stdout.strip()
    return (float(I[-1]) if I else -99, max(M) if M else -99, max(St) if St else -99, float(tp[-1]) if tp and tp[-1] != "-inf" else -99, float(d or 0))
rows = []
for f in sys.argv[1:]:
    I, M, St, tp, d = measure(f); rows.append((M, f.split("/")[-1], I, St, tp, d))
for M, n, I, St, tp, d in sorted(rows, reverse=True):
    print("%-26s I %6.1f  Mmax %6.1f  Smax %6.1f  TP %5.1f  %5.2fs" % (n[:26], I, M, St, tp, d))
