# Shared helpers for the dragon builder: coordinates, curves, noise, PNG writer.
# Dragon space is (f, u, s): forward, up, side (the dragon's left is +s). In Blender: X = s, Y = -f, Z = u.
import math, struct, zlib
import numpy as np

SEED = 20261120          # the one seed; every random stream is derived from it
FPS = 30


def P(f, u, s=0.0):
    """Dragon space (forward, up, side) -> Blender coordinates."""
    return np.array((s, -f, u), dtype=float)


def fus(v):
    """Blender coordinates -> dragon space (f, u, s)."""
    return np.array((-v[1], v[2], v[0]), dtype=float)


def norm(v):
    v = np.asarray(v, dtype=float)
    n = np.linalg.norm(v)
    return v / n if n > 1e-12 else v


def lerp(a, b, t):
    return a + (b - a) * t


def smooth(x):
    x = np.clip(x, 0.0, 1.0)
    return x * x * (3.0 - 2.0 * x)


def sstep(e0, e1, x):
    return smooth((np.asarray(x, dtype=float) - e0) / (e1 - e0))


def gauss(x, sigma):
    return np.exp(-(np.asarray(x, dtype=float) / sigma) ** 2)


def catmull(pts, n_per):
    """Uniform Catmull-Rom through the control points (rows of any width). Returns a dense array."""
    pts = np.asarray(pts, dtype=float)
    ext = np.vstack([pts[0] * 2 - pts[1], pts, pts[-1] * 2 - pts[-2]])
    out = []
    for i in range(1, len(ext) - 2):
        p0, p1, p2, p3 = ext[i - 1], ext[i], ext[i + 1], ext[i + 2]
        for k in range(n_per):
            t = k / n_per
            out.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t
                              + (-p0 + 3 * p1 - 3 * p2 + p3) * t * t * t))
    out.append(pts[-1])
    return np.array(out)


def arclen(points):
    d = np.linalg.norm(np.diff(points, axis=0), axis=1)
    return np.concatenate([[0.0], np.cumsum(d)])


def sample_rows(xs, rows, x):
    """Linear interpolation of the rows of a table at positions x (xs increasing)."""
    rows = np.asarray(rows, dtype=float)
    x = np.atleast_1d(x)
    return np.stack([np.interp(x, xs, rows[:, j]) for j in range(rows.shape[1])], axis=1)


def rot_axis(axis, ang):
    """3x3 rotation about an axis by ang radians (right-handed)."""
    a = norm(axis)
    c, s = math.cos(ang), math.sin(ang)
    x, y, z = a
    return np.array([[c + x * x * (1 - c), x * y * (1 - c) - z * s, x * z * (1 - c) + y * s],
                     [y * x * (1 - c) + z * s, c + y * y * (1 - c), y * z * (1 - c) - x * s],
                     [z * x * (1 - c) - y * s, z * y * (1 - c) + x * s, c + z * z * (1 - c)]])


def rot_between(a, b):
    """Shortest-arc 3x3 rotation taking direction a to direction b."""
    a, b = norm(a), norm(b)
    c = float(np.dot(a, b))
    ax = np.cross(a, b)
    n = np.linalg.norm(ax)
    if n < 1e-9:
        if c > 0:
            return np.eye(3)
        o = np.cross(a, (1.0, 0, 0))
        if np.linalg.norm(o) < 1e-6:
            o = np.cross(a, (0, 1.0, 0))
        return rot_axis(o, math.pi)
    return rot_axis(ax / n, math.atan2(n, c))


def frame_from(direction, hint):
    """Orthonormal frame with columns (x, y, z): y = direction, z as close to hint as possible, x = y cross z."""
    y = norm(direction)
    z = np.asarray(hint, dtype=float) - y * float(np.dot(hint, y))
    if np.linalg.norm(z) < 1e-6:
        z = np.cross(y, (1.0, 0, 0))
        if np.linalg.norm(z) < 1e-6:
            z = np.cross(y, (0, 1.0, 0))
    z = norm(z)
    x = np.cross(y, z)
    return np.stack([x, y, z], axis=1)


# ---------------------------------------------------------------- noise

def _rng(seed):
    return np.random.default_rng((SEED * 1000003 + int(seed)) % (2 ** 63))


def hash2(i, j, seed=0):
    """Deterministic pseudo-random float in [0,1) per integer pair (vectorised)."""
    i = np.asarray(i).astype(np.int64)
    j = np.asarray(j).astype(np.int64)
    h = (i * 374761393 + j * 668265263 + (int(seed) + SEED) * 2147483647) & 0xFFFFFFFF
    h = (h ^ (h >> 13)) * 1274126177 & 0xFFFFFFFF
    h = h ^ (h >> 16)
    return (h & 0xFFFFFF) / float(0x1000000)


def value_noise(x, y, seed=0, period_x=0):
    """Smooth value noise at float coordinates (arrays). period_x > 0 makes it tile in x with that period."""
    x = np.asarray(x, dtype=float)
    y = np.asarray(y, dtype=float)
    xi = np.floor(x).astype(np.int64)
    yi = np.floor(y).astype(np.int64)
    fx = x - xi
    fy = y - yi
    fx = fx * fx * (3 - 2 * fx)
    fy = fy * fy * (3 - 2 * fy)
    x0, x1 = xi, xi + 1
    if period_x:
        x0 = np.mod(x0, period_x)
        x1 = np.mod(x1, period_x)
    a = hash2(x0, yi, seed)
    b = hash2(x1, yi, seed)
    c = hash2(x0, yi + 1, seed)
    d = hash2(x1, yi + 1, seed)
    return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy


def fbm(x, y, seed=0, octaves=4, period_x=0, gain=0.5):
    """Fractal value noise in [0,1]. x, y in 'cells' of the lowest octave."""
    tot = 0.0
    amp = 1.0
    acc = np.zeros(np.broadcast(x, y).shape)
    for o in range(octaves):
        acc = acc + amp * value_noise(x * (2 ** o), y * (2 ** o), seed + 17 * o, period_x * (2 ** o) if period_x else 0)
        tot += amp
        amp *= gain
    return acc / tot


# ---------------------------------------------------------------- colour

def srgb(hexstr):
    """'#RRGGBB' -> sRGB floats 0..1."""
    h = hexstr.lstrip('#')
    return np.array([int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4)])


def srgb_to_lin(c):
    c = np.asarray(c, dtype=float)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


# ---------------------------------------------------------------- PNG

def write_png(path, arr):
    """arr: uint8 array (H, W, 3 or 4), top row first. Deterministic output (own encoder, 'Sub' filter)."""
    arr = np.ascontiguousarray(arr)
    h, w, c = arr.shape
    filt = arr.copy()
    filt[:, 1:, :] = arr[:, 1:, :] - arr[:, :-1, :]          # uint8 wrap-around = PNG Sub filter
    raw = np.empty((h, w * c + 1), dtype=np.uint8)
    raw[:, 0] = 1
    raw[:, 1:] = filt.reshape(h, w * c)

    def chunk(tag, data):
        return struct.pack('>I', len(data)) + tag + data + struct.pack('>I', zlib.crc32(tag + data) & 0xFFFFFFFF)

    png = (b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, {3: 2, 4: 6}[c], 0, 0, 0))
           + chunk(b'IDAT', zlib.compress(raw.tobytes(), 6)) + chunk(b'IEND', b''))
    with open(path, 'wb') as fh:
        fh.write(png)


def to_u8(a):
    return (np.clip(a, 0.0, 1.0) * 255.0 + 0.5).astype(np.uint8)
