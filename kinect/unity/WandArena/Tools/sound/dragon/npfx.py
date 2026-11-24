# numpy effects on the toolkit's temp WAVs (float32): roughness (a jittered amplitude modulation: the pulses of a
# growl, which put subharmonic sidebands round every partial), a tremble (the jaw's shake), a swept band-pass, a
# ring modulation. Each reads a WAV and returns a new temp WAV, like dsp.chain.
import numpy as np
import scipy.io.wavfile as wf
import scipy.signal as ss
from dsp import tmp, SR


def _read(p):
    sr, x = wf.read(p)
    x = x.astype(np.float64)
    if x.ndim > 1: x = x.mean(axis=1)
    return x


def _write(x, tag="X"):
    out = tmp(tag)
    wf.write(out, SR, x.astype(np.float32))
    return out


def _lowpass_noise(n, hz, rng):
    """Smooth random wander (-1..1), about 'hz' changes a second."""
    k = max(2, int(n * hz / SR) + 2)
    pts = rng.uniform(-1, 1, k)
    return np.interp(np.arange(n), np.linspace(0, n - 1, k), pts)


def rough(path, rate=55.0, depth=0.55, jitter=0.3, shimmer=0.3, seed=1):
    """Growl pulses: the signal gated by a pulse train at 'rate' Hz whose period wanders by 'jitter' and whose
    pulses vary in strength by 'shimmer' (irregular, like vocal fry). depth 0 = no change."""
    x = _read(path); n = len(x); rng = np.random.default_rng(seed)
    f = rate * (1 + jitter * _lowpass_noise(n, 9.0, rng))
    ph = np.cumsum(2 * np.pi * f / SR)
    pulse = (0.5 + 0.5 * np.cos(ph)) ** 2.5                 # narrow pulses
    cyc = np.floor(ph / (2 * np.pi)).astype(int)
    amp = 1 + shimmer * rng.uniform(-1, 1, cyc.max() + 2)[cyc]
    m = (1 - depth) + depth * pulse * amp * 1.6
    return _write(x * m, "Ro")


def tremble(path, hz=6.9, depth=0.25, t0=0.0, t1=99.0, fade=0.15):
    """The jaw trembling: an amplitude wobble at 'hz' between t0 and t1 (faded in and out over 'fade')."""
    x = _read(path); t = np.arange(len(x)) / SR
    w = np.clip((t - t0) / fade, 0, 1) * np.clip((t1 - t) / fade, 0, 1)
    return _write(x * (1 - depth * w * (0.5 + 0.5 * np.sin(2 * np.pi * hz * t))), "Tr")


def sweep(path, points, q=1.2):
    """A band-pass whose centre moves along points [(t, hz)] (linear), in 256-sample blocks."""
    x = _read(path); n = len(x); y = np.zeros(n)
    ts = np.array([p[0] for p in points]); fs = np.array([p[1] for p in points])
    zi = np.zeros(2)
    for i in range(0, n, 256):
        fc = float(np.interp(i / SR, ts, fs))
        w0 = 2 * np.pi * fc / SR; al = np.sin(w0) / (2 * q)
        b = np.array([al, 0, -al]); a = np.array([1 + al, -2 * np.cos(w0), 1 - al])
        y[i:i + 256], zi = ss.lfilter(b / a[0], a / a[0], x[i:i + 256], zi=zi)
    return _write(y * 1.5, "Sw")


def ring(path, hz=90.0, mix=0.5, wander=0.15, seed=3):
    """Ring modulation by a wandering sine (inharmonic sidebands: a rasp), blended with the dry signal."""
    x = _read(path); n = len(x); rng = np.random.default_rng(seed)
    f = hz * (1 + wander * _lowpass_noise(n, 5.0, rng))
    c = np.sin(np.cumsum(2 * np.pi * f / SR))
    return _write(x * (1 - mix) + x * c * mix * 1.4, "Rg")


def rasp(path, smooth_hz=160.0, seed=5):
    """A cry turned into a rasp: its spectrum, frame by frame, smeared over 'smooth_hz' and given random phases, so
    every pitch line becomes a band of noise that still rises and falls with the cry (a hissed, breathy screech)."""
    x = _read(path); rng = np.random.default_rng(seed)
    n, hop = 1024, 256
    f, t, Z = ss.stft(x, SR, nperseg=n, noverlap=n - hop)
    mag = np.abs(Z)
    k = max(1, int(round(smooth_hz / (SR / n))))
    kern = np.ones(2 * k + 1) / (2 * k + 1)
    mag = np.apply_along_axis(lambda c: np.convolve(c, kern, mode="same"), 0, mag)
    Z2 = mag * np.exp(1j * rng.uniform(0, 2 * np.pi, mag.shape))
    _, y = ss.istft(Z2, SR, nperseg=n, noverlap=n - hop)
    y = y[:len(x)]
    if len(y) < len(x): y = np.pad(y, (0, len(x) - len(y)))
    e0 = np.sqrt(np.mean(x ** 2)) + 1e-12; e1 = np.sqrt(np.mean(y ** 2)) + 1e-12
    return _write(y * e0 / e1, "Ra")
