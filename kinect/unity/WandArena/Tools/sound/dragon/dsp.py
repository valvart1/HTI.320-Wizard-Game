# Creature sound design helpers around ffmpeg (no sox, no numpy): layers cut from source recordings, pitched
# (varispeed: asetrate + aresample), filtered, faded, delayed and mixed; then a bus chain (EQ, saturation,
# compression, convolution reverb with a generated impulse response) and loudness normalisation.
# Run with python3 -I. Sources are read only, by path.
import os, subprocess, json, re, math, random, struct, array

SR = 44100
HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)                    # .../sd
SRC = os.path.join(ROOT, "work", "src")          # mono 44.1 kHz copies of the downloads
TMP = os.path.join(ROOT, "work", "tmp")
OUT = os.path.join(ROOT, "out")
IR = os.path.join(ROOT, "work", "ir")
for d in (TMP, OUT, IR):
    os.makedirs(d, exist_ok=True)
_n = [0]


def ff(args):
    r = subprocess.run(["ffmpeg", "-v", "error", "-y"] + args, capture_output=True, text=True)
    if r.returncode != 0:
        raise RuntimeError("ffmpeg failed: " + " ".join(args)[:600] + "\n" + r.stderr[-1500:])
    return r


def tmp(tag="t"):
    _n[0] += 1
    return os.path.join(TMP, "%s_%04d.wav" % (tag, _n[0]))


def src(name):
    p = os.path.join(SRC, name if name.endswith(".wav") else name + ".wav")
    if not os.path.exists(p):
        raise FileNotFoundError(p)
    return p


def duration(path):
    r = subprocess.run(["ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", path], capture_output=True, text=True)
    return float(r.stdout.strip() or 0)


def layer(name, start, dur, semis=0.0, tempo=1.0, gain=0.0, hp=None, lp=None, fin=0.01, fout=0.08, chain=None, reverse=False):
    """A cut of a source: 'dur' seconds from 'start', pitched by 'semis' (varispeed: slower when lower), then
    time-stretched by 'tempo' (atempo, 1 = none), filtered, faded, 'gain' dB. Returns a temp WAV."""
    out = tmp("L")
    r = 2.0 ** (semis / 12.0)
    f = []
    if reverse:
        f.append("areverse")
    if abs(r - 1) > 1e-4:
        f.append("asetrate=%d,aresample=%d" % (round(SR * r), SR))
    t = tempo
    while t < 0.5 - 1e-6:
        f.append("atempo=0.5"); t /= 0.5
    while t > 2.0 + 1e-6:
        f.append("atempo=2.0"); t /= 2.0
    if abs(t - 1) > 1e-4:
        f.append("atempo=%.5f" % t)
    if hp:
        f.append("highpass=f=%g:p=2" % hp)
    if lp:
        f.append("lowpass=f=%g:p=2" % lp)
    if chain:
        f.append(chain)
    newdur = dur / r / tempo
    if fin > 0:
        f.append("afade=t=in:st=0:d=%g:curve=tri" % fin)
    if fout > 0:
        f.append("afade=t=out:st=%g:d=%g:curve=qsin" % (max(0.0, newdur - fout), fout))
    f.append("volume=%gdB" % gain)
    ff(["-ss", "%g" % start, "-t", "%g" % dur, "-i", src(name), "-ac", "1", "-af", ",".join(f), "-ar", str(SR), "-c:a", "pcm_f32le", out])
    return out


def gen(expr, dur, gain=0.0, chain=None):
    """A generated layer (aevalsrc expression in t), e.g. a sub thump."""
    out = tmp("G")
    f = ["volume=%gdB" % gain]
    if chain:
        f.insert(0, chain)
    ff(["-f", "lavfi", "-i", "aevalsrc='%s':s=%d:d=%g" % (expr, SR, dur), "-ac", "1", "-af", ",".join(f), "-c:a", "pcm_f32le", out])
    return out


def noise(dur, color="pink", gain=0.0, chain=None, seed=None):
    out = tmp("N")
    f = ["volume=%gdB" % gain]
    if chain:
        f.insert(0, chain)
    s = seed if seed is not None else random.randint(1, 99999)
    ff(["-f", "lavfi", "-i", "anoisesrc=c=%s:r=%d:d=%g:a=0.5:s=%d" % (color, SR, dur, s), "-af", ",".join(f), "-c:a", "pcm_f32le", out])
    return out


def mix(parts, length=None):
    """parts: [(path, delay_s, gain_db)] summed (no normalisation). Returns a temp WAV."""
    out = tmp("M")
    args, fl = [], []
    for i, (p, d, g) in enumerate(parts):
        args += ["-i", p]
        fl.append("[%d:a]adelay=%d:all=1,volume=%gdB[a%d]" % (i, round(d * 1000), g, i))
    fl.append("".join("[a%d]" % i for i in range(len(parts))) + "amix=inputs=%d:normalize=0:duration=longest[m]" % len(parts))
    tail = "[m]anull[o]" if not length else "[m]apad=whole_dur=%g,atrim=0:%g[o]" % (length, length)
    fl.append(tail)
    ff(args + ["-filter_complex", ";".join(fl), "-map", "[o]", "-ac", "1", "-c:a", "pcm_f32le", out])
    return out


def chain(path, filters):
    out = tmp("C")
    ff(["-i", path, "-af", filters, "-c:a", "pcm_f32le", out])
    return out


def envelope(path, points):
    """Volume automation: points [(t, gain_linear)], linear between them (volume with eval=frame)."""
    expr = "%g" % points[-1][1]
    for (t0, g0), (t1, g1) in reversed(list(zip(points, points[1:]))):
        expr = "if(lt(t,%g),%g+(%g)*(t-%g)/%g,%s)" % (t1, g0, g1 - g0, t0, max(1e-6, t1 - t0), expr)
    expr = "if(lt(t,%g),%g,%s)" % (points[0][0], points[0][1], expr)
    return chain(path, "volume='%s':eval=frame" % expr)


def saturate(path, drive=6.0, kind="tanh", mixwet=0.6):
    """Soft saturation (harmonics for small speakers), blended with the dry signal."""
    out = tmp("S")
    ff(["-i", path, "-filter_complex",
        "[0:a]asplit[d][w];[w]volume=%gdB,asoftclip=type=%s,volume=%gdB[ws];[d][ws]amix=inputs=2:weights='%g %g':normalize=0[o]" % (drive, kind, -drive * 0.5, 1 - mixwet, mixwet),
        "-map", "[o]", "-c:a", "pcm_f32le", out])
    return out


# ---------------------------------------------------------------- impulse responses

def write_wav(path, samples, rate=SR):
    a = array.array("h", [max(-32767, min(32767, int(round(s * 32767)))) for s in samples])
    with open(path, "wb") as f:
        f.write(b"RIFF" + struct.pack("<I", 36 + len(a) * 2) + b"WAVEfmt " + struct.pack("<IHHIIHH", 16, 1, 1, rate, rate * 2, 2, 16))
        f.write(b"data" + struct.pack("<I", len(a) * 2)); f.write(a.tobytes())


def make_ir(name, rt60, predelay, reflections, damp_start, damp_end, flutter=None, seed=7):
    """A room's impulse response: discrete early reflections [(ms, gain)], then a noise tail decaying by rt60,
    darkening over time (a one-pole low-pass sweeping from damp_start to damp_end Hz). flutter = (ms, gain, decay)
    adds a repeating slap (parallel walls). Normalised to unit energy."""
    path = os.path.join(IR, name + ".wav")
    rnd = random.Random(seed)
    n = int((predelay + rt60 * 1.1) * SR)
    ir = [0.0] * n
    for ms, g in reflections:
        i = int((predelay + ms / 1000.0) * SR)
        if i < n:
            ir[i] += g * (1 if rnd.random() < 0.5 else -1)
    if flutter:
        ms, g, dec = flutter
        k = 1
        while True:
            i = int((predelay + k * ms / 1000.0) * SR)
            if i >= n or g * dec ** k < 0.01: break
            ir[i] += g * dec ** k * (1 if k % 2 else -0.8)
            k += 1
    lp = 0.0
    start = int(predelay * SR) + int(0.008 * SR)
    for i in range(start, n):
        t = (i - start) / SR
        amp = 10 ** (-3 * t / rt60) * 0.35
        fc = damp_start * (damp_end / damp_start) ** min(1.0, t / rt60)
        a = 1 - math.exp(-2 * math.pi * fc / SR)
        lp += a * (rnd.uniform(-1, 1) - lp)
        ir[i] += lp * amp * (1 + 3 * (1 - a))      # keep the level as the filter darkens
    ir[0] = 0.0
    e = math.sqrt(sum(v * v for v in ir)) or 1
    write_wav(path, [v / e * 0.5 for v in ir])
    return path


def irs():
    court = make_ir("courtyard", rt60=1.5, predelay=0.012,
                    reflections=[(9, 0.5), (17, 0.42), (29, 0.38), (41, 0.3), (58, 0.26), (77, 0.2), (96, 0.16), (131, 0.12)],
                    damp_start=6500, damp_end=1500)
    corridor = make_ir("corridor", rt60=0.9, predelay=0.004,
                       reflections=[(3, 0.6), (7, 0.55), (11, 0.45), (16, 0.4), (23, 0.32), (31, 0.25)],
                       damp_start=5000, damp_end=1800, flutter=(7.4, 0.45, 0.82))
    return court, corridor


def reverb(path, ir, wet_db=-10.0, dry_db=0.0, tail=1.2):
    """Convolution reverb: dry plus 'wet_db' of the signal through 'ir'; 'tail' seconds of room after the end."""
    out = tmp("R")
    ff(["-i", path, "-i", ir, "-filter_complex",
        "[0:a]apad=pad_dur=%g,asplit[d][w];[w][1:a]afir=gtype=none:dry=1:wet=1[r];[d]volume=%gdB[dd];[r]volume=%gdB[rr];[dd][rr]amix=inputs=2:normalize=0:duration=first[o]" % (tail, dry_db, wet_db),
        "-map", "[o]", "-ac", "1", "-c:a", "pcm_f32le", out])
    return out


# ---------------------------------------------------------------- measuring and finishing

def loudness(path):
    r = subprocess.run(["ffmpeg", "-hide_banner", "-nostats", "-i", path, "-af", "apad=pad_dur=0.5,ebur128=peak=true:framelog=info", "-f", "null", "-"],
                       capture_output=True, text=True).stderr
    M = [float(x) for x in re.findall(r"M:\s*(-?[\d.]+)", r)]
    I = re.findall(r"I:\s+(-?[\d.]+) LUFS", r)
    tp = re.findall(r"Peak:\s+(-?[\d.]+|-inf) dBFS", r)
    return (float(I[-1]) if I else -70.0), (max(M) if M else -70.0), (float(tp[-1]) if tp and tp[-1] != "-inf" else -99.0)


def finish(path, name, lufs=-16.0, tp=-1.0, trim_db=-55.0, fade_out=0.15, max_len=None, mmax=None):
    """Loudness to 'lufs' integrated (or less if the momentary maximum would pass 'mmax'), true peak at most 'tp'
    dBTP (a limiter, then a check), the silent tail trimmed, a short fade at the end; writes OUT/name.wav
    (mono 44.1 kHz 16-bit) and returns (path, I, Mmax, TP, seconds)."""
    I, M, _ = loudness(path)
    g = lufs - I
    if mmax is not None and M + g > mmax:
        g = mmax - M
    work = tmp("F")
    lim = 10 ** ((tp - 0.6) / 20)
    trim = ("silenceremove=start_periods=1:start_threshold=-50dB:start_silence=0.01,"
            "areverse,silenceremove=start_periods=1:start_threshold=%gdB:start_silence=0.05,areverse" % trim_db)
    filters = "volume=%gdB,alimiter=limit=%g:level=disabled:attack=1:release=60:asc=1,%s" % (g, lim, trim)
    ff(["-i", path, "-af", filters, "-c:a", "pcm_f32le", work])
    d = duration(work)
    if max_len and d > max_len:
        d = max_len
    final = os.path.join(OUT, name + ".wav")
    ff(["-i", work, "-af", "atrim=0:%g,afade=t=out:st=%g:d=%g,aresample=%d:osf=s16:dither_method=triangular" % (d, max(0, d - fade_out), fade_out, SR),
        "-ac", "1", "-c:a", "pcm_s16le", final])
    I2, M2, T2 = loudness(final)
    if T2 > tp:
        fix = tp - T2 - 0.2
        work2 = tmp("F")
        ff(["-i", final, "-af", "volume=%gdB" % fix, "-c:a", "pcm_f32le", work2])
        ff(["-i", work2, "-c:a", "pcm_s16le", final])
        I2, M2, T2 = loudness(final)
    return final, I2, M2, T2, duration(final)


def finish_loop(path, name, seconds, xfade, lufs=-18.0, tp=-1.5):
    """A seamless loop of 'seconds': the source must be at least seconds + xfade long. Its level is set first (gain
    and a limiter on the whole source), then its last 'xfade' seconds are cross-faded (equal power) into its start,
    so the end runs into the beginning without a click."""
    I, M, _ = loudness(path)
    lim = 10 ** ((tp - 0.6) / 20)
    lev = tmp("Lv")
    ff(["-i", path, "-af", "volume=%gdB,alimiter=limit=%g:level=disabled:attack=2:release=80:latency=1" % (lufs - I, lim), "-c:a", "pcm_f32le", lev])
    work = tmp("Lp")
    # head = [0, xfade), body = [xfade, seconds), tail = [seconds, seconds + xfade): loop = (tail x-> head) + body
    ff(["-i", lev, "-filter_complex",
        "[0:a]asplit=3[a][b][c];[a]atrim=0:%g,asetpts=PTS-STARTPTS,afade=t=in:d=%g:curve=qsin[h];"
        "[b]atrim=%g:%g,asetpts=PTS-STARTPTS,afade=t=out:d=%g:curve=qsin[t];"
        "[c]atrim=%g:%g,asetpts=PTS-STARTPTS[body];[h][t]amix=inputs=2:normalize=0[x];[x][body]concat=n=2:v=0:a=1[o]"
        % (xfade, xfade, seconds, seconds + xfade, xfade, xfade, seconds),
        "-map", "[o]", "-c:a", "pcm_f32le", work])
    final = os.path.join(OUT, name + ".wav")
    ff(["-i", work, "-af", "aresample=%d:osf=s16:dither_method=triangular" % SR, "-ac", "1", "-c:a", "pcm_s16le", final])
    I2, M2, T2 = loudness(final)
    return final, I2, M2, T2, duration(final)
