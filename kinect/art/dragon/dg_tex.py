# Procedural textures, synthesised in UV space with numpy (no baking): atlas packing and one painter per island kind.
# Arrays are indexed [y, x] with y up (v = 0 at row 0); they are flipped when written as PNG.
import math, os
import numpy as np
from dg_common import (smooth, sstep, lerp, gauss, hash2, value_noise, fbm, srgb, write_png, to_u8)
import dg_spec as S
import dg_geom as G

PAD = 6
BODY_SIZE = 2048
WING_SIZE = 1024

C = {k: srgb(v) for k, v in dict(
    ash='#5E5450', ridge='#7A6E68', gap='#241E1E', belly='#A08A6E', belly_d='#4E3E30', bone='#D2C4A4', bone_tip='#5A4A3C',
    arm='#6A5E58', memb='#7A4038', memb_d='#4A2826', mouth='#5A1E1A', tongue='#7A2A26', plate='#2A2440', scar='#9A8478',
    ember='#FF7A1A', ember_core='#FFD9A0', ember_edge='#C23A0A', eye='#FFC850', eye_core='#FFF0C0', violet='#B48CFF',
    tooth='#E6DAC0', tooth_d='#A89878').items()}


# ---------------------------------------------------------------- packing

def pack(ctx, scale=1.0):
    """Assign every island a rectangle (core, without padding) in its atlas. Deterministic shelf packing."""
    body = [(n, i) for n, i in ctx.islands.items() if i['kind'] != 'wing']
    W = int(BODY_SIZE * scale)
    body.sort(key=lambda t: (-t[1]['h'], t[0]))
    x = y = shelf = 0
    for name, isl in body:
        w = max(8, int(isl['w'] * scale))
        h = max(8, int(isl['h'] * scale))
        pad = PAD
        if x + w + 2 * pad > W:
            x = 0
            y += shelf
            shelf = 0
        isl['rect'] = (x + pad, y + pad, w, h)
        isl['atlas'] = 'body'
        x += w + 2 * pad
        shelf = max(shelf, h + 2 * pad)
    if y + shelf > W:
        raise RuntimeError('body atlas overflow: %d > %d' % (y + shelf, W))
    ctx.info['atlas_used_rows'] = y + shelf
    WW = int(WING_SIZE * scale)
    for name, row in (('wing_L', 0), ('wing_R', 1)):
        isl = ctx.islands[name]
        w, h = WW - 2 * (PAD + 2), WW // 2 - 2 * (PAD + 2)
        isl['rect'] = (PAD + 2, row * (WW // 2) + PAD + 2, w, h)
        isl['atlas'] = 'wing'
    ctx.info['atlas_size'] = (W, WW)


def atlas_uv(ctx, island, a, l):
    isl = ctx.islands[island]
    x0, y0, w, h = isl['rect']
    size = ctx.info['atlas_size'][0 if isl['atlas'] == 'body' else 1]
    return ((x0 + a * w) / size, (y0 + l * h) / size)


# ---------------------------------------------------------------- pattern fields

def scales(cu, cv, seed, L=1.55, keel=0.22, point=2.6):
    """Overlapping keeled scales in staggered rows. cu = column coordinate, cv = row coordinate (free edge toward +cv).
    Returns height 0..1, rim mask, per-scale random id, position along the scale."""
    r0 = np.floor(cv)
    best = np.zeros(np.broadcast(cu, cv).shape)
    b_rim = np.zeros_like(best)
    b_id = np.zeros_like(best)
    b_t = np.zeros_like(best)
    for back in (0, 1):
        r = r0 - back
        t = (cv - r) / L
        stag = 0.5 * np.mod(r, 2)
        cc = np.floor(cu - stag)
        x = (cu - stag) - cc - 0.5
        tc = np.clip(t, 0, 1)
        halfw = 0.53 * np.sqrt(np.clip(1 - tc ** point, 0, 1))
        e = np.clip((halfw - np.abs(x)) / 0.17, 0, 1)
        prof = smooth(e) * (t <= 1.0)
        h = (0.28 + 0.72 * tc) * prof + keel * np.exp(-(x / 0.10) ** 2) * tc * prof
        rim = (1 - smooth(e / 0.55)) * sstep(0.35, 0.7, tc) * prof
        take = h > best
        best = np.where(take, h, best)
        b_rim = np.where(take, rim, b_rim)
        b_id = np.where(take, hash2(cc, r, seed), b_id)
        b_t = np.where(take, tc, b_t)
    return np.clip(best, 0, 1.15), b_rim, b_id, b_t


def pebbles(cu, cv, seed, period=0, jitter=0.72):
    """Voronoi cells (pebbly scales, skull plates). Returns domed height 0..1, cell id, distance to the cell border."""
    iu = np.floor(cu)
    iv = np.floor(cv)
    shape = np.broadcast(cu, cv).shape
    d1 = np.full(shape, 9.0)
    d2 = np.full(shape, 9.0)
    cid = np.zeros(shape)
    for du in (-1, 0, 1):
        for dv in (-1, 0, 1):
            ju = iu + du
            jv = iv + dv
            jw = np.mod(ju, period) if period else ju
            px = ju + 0.5 + jitter * (hash2(jw, jv, seed) - 0.5)
            py = jv + 0.5 + jitter * (hash2(jw, jv, seed + 1) - 0.5)
            d = np.hypot(cu - px, cv - py)
            closer = d < d1
            d2 = np.where(closer, d1, np.minimum(d2, d))
            cid = np.where(closer, hash2(jw, jv, seed + 2), cid)
            d1 = np.where(closer, d, d1)
    edge = d2 - d1
    h = smooth(edge / 0.30) * (1.0 - 0.35 * d1)
    return h, cid, edge


def cumrow(s_tab, dens):
    """Integral of a density over the arclength table (row coordinate of a pattern)."""
    s_tab = np.asarray(s_tab)
    return np.concatenate([[0.0], np.cumsum(0.5 * (dens[1:] + dens[:-1]) * np.diff(s_tab))])


def ember(I):
    """Emission colour ramp: black -> deep red edge -> orange body -> pale core. I in 0..1 is also the map value."""
    I = np.clip(I, 0, 1)[..., None]
    c = np.where(I < 0.35, C['ember_edge'] * (I / 0.35) * 0.45,
                 np.where(I < 0.7, lerp(C['ember_edge'] * 0.45, C['ember'] * 0.85, (I - 0.35) / 0.35),
                          lerp(C['ember'] * 0.85, C['ember_core'], (I - 0.7) / 0.3)))
    return c


def seg_dist(px, py, a, b):
    """Distance of grid points to the segment a-b and the parameter along it."""
    ax, ay = a
    bx, by = b
    dx, dy = bx - ax, by - ay
    t = np.clip(((px - ax) * dx + (py - ay) * dy) / (dx * dx + dy * dy), 0, 1)
    return np.hypot(px - (ax + t * dx), py - (ay + t * dy)), t


def out(base, height, smooth_, emis=None, ao=None, mpp_u=1.0, mpp_v=1.0, alpha=None):
    shape = height.shape
    return dict(base=np.clip(base, 0, 1), height=height, smooth=np.broadcast_to(smooth_, shape).astype(float),
                emis=np.zeros(shape + (3,)) if emis is None else np.clip(emis, 0, 1),
                ao=np.ones(shape) if ao is None else np.clip(ao, 0, 1), mpp_u=mpp_u, mpp_v=mpp_v, alpha=alpha)


def skin(c_body, hs, rim, sid, mot=0.28):
    """Scale colour: dark gaps, mottled faces, worn pale rims."""
    col = c_body[None, None, :] * (1.0 - mot / 2 + mot * sid[..., None])
    col = lerp(col, C['ridge'][None, None, :] * 1.08, (0.85 * rim)[..., None])
    return lerp(C['gap'][None, None, :] * np.ones_like(col), col, smooth(hs / 0.22)[..., None])


# ---------------------------------------------------------------- painters

def paint_trunk(isl, aa, ll):
    m = isl['meta']
    s_tab, r_tab, f_tab = (np.array(m[k]) for k in ('s_tab', 'r_tab', 'f_tab'))
    s = m['s0'] + ll * (m['s1'] - m['s0'])
    r = np.interp(s, s_tab, r_tab)
    f = np.interp(s, s_tab, f_tab)
    circ = 2 * math.pi * r * 0.97
    N, NPB = 40, 68
    cv = -np.interp(s, s_tab, cumrow(s_tab, N / (2 * math.pi * r_tab * 0.97)))
    cvp = np.interp(s, s_tab, cumrow(s_tab, NPB / (2 * math.pi * r_tab * 0.97)))
    slen_tab = np.clip(0.50 * r_tab, 0.045, 0.17)
    slen = np.interp(s, s_tab, slen_tab)
    cs = -np.interp(s, s_tab, cumrow(s_tab, 1.0 / slen_tab))
    hs, rim, sid, tt = scales(aa * N, cv + 0 * aa, 1)
    hp, pid, pedge = pebbles(aa * NPB, cvp + 0 * aa, 2, period=NPB)
    ts = cs - np.floor(cs) + 0 * aa
    srow = np.floor(cs) + 0 * aa
    dv = np.abs(aa - 0.5) * 360.0 + 0 * s                     # degrees from the belly line
    n1 = fbm(aa * 16, s * 2.2, 5, 3, period_x=16)
    n2 = fbm(aa * 10, s * 1.3, 6, 3, period_x=10)
    band = 35.0 + 7.0 * (n1 - 0.5)
    m_bel = 1 - sstep(band - 3, band + 3, dv)
    m_peb = (1 - m_bel) * (1 - sstep(72, 96, dv + 22 * (n2 - 0.5)))
    m_sc = np.clip(1 - m_bel - m_peb, 0, 1)
    h_scute = smooth(ts / 0.09) * (0.35 + 0.65 * ts)
    relief_sc = np.clip(0.16 * circ / N, 0.003, 0.016)
    relief_p = np.clip(0.11 * circ / NPB, 0.002, 0.008)
    folds = fbm(aa * 5, s * 2.5, 9, 2, period_x=5)
    height = m_sc * hs * relief_sc + m_peb * hp * relief_p + m_bel * h_scute * 0.013 + 0.004 * folds

    c_sc = skin(C['ash'], hs, rim, sid)
    c_pb = skin(lerp(C['ash'], C['belly'], 0.30), hp, 0 * hp, pid)
    c_bl = lerp(C['belly_d'][None, None, :] * 0.6, C['belly'][None, None, :] * (0.86 + 0.22 * hash2(srow, 0, 4))[..., None]
                * (0.80 + 0.26 * ts)[..., None], smooth(ts / 0.11)[..., None])
    col = m_sc[..., None] * c_sc + m_peb[..., None] * c_pb + m_bel[..., None] * c_bl
    col = col * lerp(1.06, 0.80, sstep(125, 178, dv))[..., None]
    col = col * (0.90 + 0.20 * n2)[..., None]
    soot = sstep(0.60, 0.80, fbm(aa * 26, s * 0.7, 7, 3, period_x=26))
    col = col * (1 - 0.28 * soot * sstep(60, 110, dv))[..., None]
    smo = m_sc * lerp(0.2, 0.52, smooth(hs / 0.3)) + m_peb * lerp(0.2, 0.46, smooth(hp / 0.3)) + m_bel * lerp(0.2, 0.5, smooth(ts / 0.1))

    # three claw scars on the left of the neck
    s_c = float(np.interp(2.92, f_tab, s_tab))
    xw = (aa - 0.27) * circ
    scar = np.zeros_like(height)
    for i in (-1, 0, 1):
        d = np.abs((s - (s_c + i * 0.115)) - 0.85 * xw) / math.sqrt(1 + 0.85 ** 2)
        wdt = 0.020 * (0.7 + 0.6 * fbm(aa * 60, s * 14, 20 + i, 2, period_x=60))
        ln = sstep(0.30 + 0.03 * i, 0.20, np.abs(xw + 0.02 * i))
        scar = np.maximum(scar, (1 - sstep(0.55 * wdt, wdt, d)) * ln)
    scar = scar * (np.abs(aa - 0.27) < 0.2)
    col = lerp(col, C['scar'][None, None, :] * np.ones_like(col), (0.9 * scar)[..., None])
    height = height * (1 - scar) + (0.004 - 0.003) * scar
    smo = lerp(smo, 0.35, scar)

    # the furnace line
    env = np.interp(f, [-4.2, -2.6, -0.8, 0.0, 0.8, 1.3, 1.9, 2.3, 2.9, 3.6], [0.0, 0.10, 0.20, 0.42, 0.50, 0.90, 1.0, 0.85, 0.70, 0.60])
    heart = gauss(f - 2.05, 0.42) * gauss(dv, 62.0)
    patch = fbm(aa * 9, s * 1.7, 11, 3, period_x=9)
    p2 = sstep(0.36, 0.62, patch)
    gw = np.clip(0.042 / slen, 0.05, 0.45)
    fis = (1 - sstep(0.5 * gw, gw, ts)) + (1 - sstep(0.0, 0.25 * gw, 1 - ts))
    lat = gauss(dv, 30.0)
    I_fis = np.clip(fis, 0, 1) * m_bel * lat * env * (0.40 + 0.60 * p2)
    xb = (aa - 0.5) * circ + 0.035 * (fbm(aa * 0 + 3.3, s * 9, 12, 2) - 0.5)
    I_mid = (1 - sstep(0.010, 0.028, np.abs(xb))) * env * (0.55 + 0.45 * p2)
    crack = 1 - smooth(pedge / (0.10 + 0.10 * heart))
    I_peb = crack * m_peb * sstep(80, 36, dv) * np.clip(env + 0.4 * heart, 0, 1) * (0.20 + 0.80 * p2) * 0.85
    gapm = 1 - smooth(hs / 0.18)
    I_fine = gapm * m_sc * sstep(150, 85, dv) * env * p2 * 0.42
    I = np.clip(np.maximum.reduce([I_fis, I_mid, I_peb, I_fine]) * (1 + 0.35 * heart), 0, 1)
    under = (gauss(dv, 42.0) * env * (0.10 + 0.14 * patch) + 0.20 * heart * (0.5 + 0.5 * patch))
    emis = ember(I) + C['ember_edge'][None, None, :] * under[..., None]
    emis = emis * (1 - scar)[..., None]
    col = col * (1 - 0.35 * np.clip(I * 2, 0, 1))[..., None]            # charred edges around the fissures
    ao = 0.55 + 0.45 * smooth((m_sc * hs + m_peb * hp + m_bel * h_scute) / 0.5)
    return out(col, height, smo, emis, ao, mpp_u=circ / aa.shape[1], mpp_v=(m['s1'] - m['s0']) / ll.shape[0])


def paint_limb(isl, aa, ll, front, body_col, seed, shield_from=0.33, toe=False):
    """Legs and wing arms: keeled scales, larger shield scales along the front of the lower limb."""
    m = isl['meta']
    total = m.get('total', 1.0)
    s = ll * total
    if 's_tab' in m:
        r = np.interp(s, np.array(m['s_tab']), np.array(m['r_tab']))
    else:
        r = np.interp(ll, [0, 0.3, 0.55, 1.0], [0.25, 0.17, 0.14, 0.11])
    circ = 2 * math.pi * r
    N = 22
    if 's_tab' in m:
        st = np.array(m['s_tab'])
        cv = np.interp(s, st, cumrow(st, N / (2 * math.pi * np.array(m['r_tab']))))
    else:
        cv = s * N / (2 * math.pi * 0.16)
    hs, rim, sid, tt = scales(aa * N, cv + 0 * aa, seed)
    da = np.abs(np.mod(aa - front + 0.5, 1.0) - 0.5) + 0 * s          # distance around from the front line
    lower = sstep(shield_from - 0.05, shield_from + 0.05, ll) + 0 * aa
    m_sh = lower * (1 - sstep(0.10, 0.14, da))
    rows = s / 0.085
    tsh = rows - np.floor(rows) + 0 * aa
    h_sh = smooth(tsh / 0.10) * (0.4 + 0.6 * tsh)
    height = (1 - m_sh) * hs * np.clip(0.16 * circ / N, 0.003, 0.014) + m_sh * h_sh * 0.012
    col = skin(body_col, hs, rim, sid)
    c_sh = lerp(C['gap'][None, None, :] * np.ones_like(col), lerp(body_col, C['belly'], 0.45)[None, None, :]
                * (0.85 + 0.2 * tsh)[..., None], smooth(tsh / 0.12)[..., None])
    col = lerp(col, c_sh, m_sh[..., None])
    n2 = fbm(aa * 6, s * 2.0, seed + 3, 3, period_x=6)
    col = col * (0.90 + 0.20 * n2)[..., None]
    smo = lerp(0.2, 0.5, smooth(np.maximum(hs * (1 - m_sh), h_sh * m_sh) / 0.3))
    ao = 0.6 + 0.4 * smooth(np.maximum(hs * (1 - m_sh), h_sh * m_sh) / 0.5)
    return out(col, height, smo, None, ao, mpp_u=circ / aa.shape[1], mpp_v=total / ll.shape[0])


def paint_toe(isl, aa, ll):
    rows = ll * 9.0
    t = rows - np.floor(rows) + 0 * aa
    top = 1 - sstep(0.17, 0.24, np.abs(aa - 0.25)) + 0 * ll
    hp, pid, pe = pebbles(aa * 10, ll * 12 + 0 * aa, 31, period=10)
    h = top * smooth(t / 0.12) * (0.4 + 0.6 * t) + (1 - top) * hp
    col = lerp(C['gap'][None, None, :], lerp(C['ash'], C['belly'], 0.25 + 0.2 * top[..., None]) * (0.85 + 0.2 * pid[..., None]), smooth(h / 0.25)[..., None])
    return out(col, h * 0.008, lerp(0.2, 0.5, smooth(h / 0.3)), None, 0.6 + 0.4 * smooth(h / 0.5), mpp_u=0.55 / aa.shape[1], mpp_v=0.8 / ll.shape[0])


def paint_finger(isl, aa, ll):
    wr = fbm(aa * 4, ll * 90, 41, 2, period_x=4)
    rings = np.exp(-((ll - S.FINGER_SPLIT[0]) / 0.012) ** 2) + np.exp(-((ll - S.FINGER_SPLIT[1]) / 0.012) ** 2)
    fine = 0.5 + 0.5 * np.sin(ll * 520 + 6 * wr)
    h = 0.0025 * fine * wr + 0.006 * rings + 0 * aa
    col = C['arm'][None, None, :] * (0.80 + 0.30 * wr)[..., None] * (1 - 0.25 * rings)[..., None] * lerp(1.0, 0.8, ll)[..., None]
    glow = (1 - sstep(0.0, 0.06, ll)) * (0.5 + 0.5 * wr) * 0.35 * (fine > 0.6)
    return out(col, h, 0.42 + 0 * h, ember(glow), 0.75 + 0.25 * wr, mpp_u=0.3 / aa.shape[1], mpp_v=3.4 / ll.shape[0])


def paint_shoulder(isl, aa, ll):
    hs, rim, sid, tt = scales(aa * 26, ll * 15 + 0 * aa, 51)
    col = skin(C['ash'], hs, rim, sid) * (0.92 + 0.16 * fbm(aa * 5, ll * 4, 52, 3, period_x=5))[..., None]
    return out(col, hs * 0.014, lerp(0.2, 0.52, smooth(hs / 0.3)), None, 0.55 + 0.45 * smooth(hs / 0.5), mpp_u=3.4 / aa.shape[1], mpp_v=1.6 / ll.shape[0])


def paint_bone(isl, aa, ll, ringed):
    n = fbm(aa * 6, ll * 30, 61 + ringed, 3, period_x=6)
    if ringed:
        ph = ll * 30 + 0.6 * n
        ring = (ph - np.floor(ph))
        h = 0.004 * smooth(ring / 0.25) * (1 - 0.6 * ring) + 0.0015 * np.sin(aa * 2 * math.pi * 14 + 3 * n)
        dark = 1 - 0.25 * (1 - smooth(ring / 0.18))
    else:
        h = 0.001 * np.sin(aa * 2 * math.pi * 10 + 5 * n) + 0.0015 * n
        dark = 1.0 + 0 * n
    grad = sstep(0.05, 1.0, ll) ** 1.3
    col = lerp(C['bone'][None, None, :], C['bone_tip'][None, None, :], grad[..., None] + 0 * aa[..., None]) * (0.88 + 0.22 * n)[..., None] * (dark if np.ndim(dark) else 1.0)[..., None]
    base_shadow = sstep(0.0, 0.07, ll)
    col = col * (0.55 + 0.45 * base_shadow)[..., None]
    glow = (1 - sstep(0.0, 0.05, ll)) * 0.30 * ringed + 0 * aa
    return out(col, h + 0 * aa, 0.6 + 0 * h, ember(glow * (0.6 + 0.4 * n)), 0.7 + 0.3 * base_shadow + 0 * aa, mpp_u=0.5 / aa.shape[1], mpp_v=1.0 / ll.shape[0])


def paint_tooth(isl, aa, ll):
    n = fbm(aa * 4, ll * 8, 71, 2, period_x=4)
    col = lerp(C['tooth_d'][None, None, :], C['tooth'][None, None, :], sstep(0.0, 0.5, ll)[..., None] + 0 * aa[..., None]) * (0.92 + 0.12 * n)[..., None]
    return out(col, 0.0005 * n, 0.7 + 0 * n, None, 0.75 + 0.25 * sstep(0, 0.3, ll) + 0 * aa, mpp_u=0.12 / aa.shape[1], mpp_v=0.1 / ll.shape[0])


def paint_mouth(isl, aa, ll):
    """Tongue (l 0.25-0.45), throat wall (l above 0.5: the hottest place of the mouth) and the corner webs (l below 0.22)."""
    n = fbm(aa * 10, ll * 10, 81, 3)
    hot = sstep(0.5, 0.95, ll) + 0 * aa
    tongue = ((ll < 0.5) & (ll > 0.22)) + 0 * (aa > 0)
    tl = np.clip((ll - 0.25) / 0.2, 0, 1) + 0 * aa                      # 0 root .. 1 tip
    papil = 0.5 + 0.5 * np.sin(aa * 150 + 3 * n) * np.sin(ll * 420 + 2 * n)
    col = lerp(C['mouth'] * 0.8, C['tongue'], tongue[..., None]) * (0.8 + 0.4 * n)[..., None]
    col = col * (1 - 0.25 * tongue * papil)[..., None]
    col = lerp(col, C['ember'][None, None, :] * 0.85, (0.8 * hot)[..., None])
    I = np.where(ll > 0.5, 0.55 + 0.45 * hot * (0.75 + 0.25 * n), np.where(ll > 0.22, 0.10 * (1 - tl) + 0.03 * n, 0.05)) + 0 * aa
    h = 0.002 * n + 0.004 * tongue * papil
    return out(col, h, 0.7 + 0 * n, ember(I), None, mpp_u=0.5 / aa.shape[1], mpp_v=0.5 / ll.shape[0])


def paint_eye(isl, aa, ll):
    x = (aa - 0.5) / 0.48 + 0 * ll
    y = (ll - 0.5) / 0.48 + 0 * aa
    r = np.hypot(x, y)
    n = fbm(np.arctan2(y, x) * 5 + 20, r * 3, 91, 2)
    iris = lerp(C['eye_core'][None, None, :], C['eye'][None, None, :], sstep(0.15, 0.6, r)[..., None])
    iris = lerp(iris, srgb('#E07A14')[None, None, :], sstep(0.70, 1.0, r)[..., None]) * (0.85 + 0.3 * n)[..., None]
    pup = 1 - sstep(0.75, 1.0, np.abs(x) / np.maximum(0.105 * np.sqrt(np.clip(1 - (y / 0.80) ** 2, 0, 1)), 1e-4))
    disc = 1 - sstep(0.96, 1.04, r)
    col = iris * (1 - pup)[..., None] * disc[..., None] + 0.02
    emis = col * disc[..., None]
    # the corner of the island is the skin of the upper lid
    lid = ((aa < 0.12) & (ll < 0.12)) + 0 * r
    col = np.where(lid[..., None] > 0, lerp(C['gap'], C['ash'], 0.55)[None, None, :] * (0.9 + 0.2 * n)[..., None], col * 0.8)
    emis = emis * (1 - lid)[..., None]
    return out(col, 0 * r, lerp(0.9, 0.35, lid), emis, None, mpp_u=0.15 / aa.shape[1], mpp_v=0.15 / ll.shape[0])


RUNES = [  # strokes on a grid x -1..1, y -1.4..1.4 (angular, like the game's runes)
    [((0, 1.3), (0, -1.3)), ((0, 0.9), (0.8, 0.3)), ((0, 0.1), (0.8, -0.5))],
    [((-0.6, 1.3), (-0.6, -1.3)), ((-0.6, 1.3), (0.6, 0.5)), ((0.6, 0.5), (-0.6, -0.2))],
    [((-0.7, -1.3), (0, 1.3)), ((0, 1.3), (0.7, -1.3)), ((-0.35, 0), (0.35, 0))],
    [((0, 1.3), (0, -1.3)), ((-0.7, 0.6), (0, 0)), ((0.7, 0.6), (0, 0))],
    [((-0.6, 1.3), (0.6, 0)), ((0.6, 0), (-0.6, -1.3)), ((-0.6, 0), (0.1, 0.65))],
    [((-0.6, 1.3), (-0.6, -1.3)), ((0.6, 1.3), (0.6, -1.3)), ((-0.6, 0.5), (0.6, -0.5))],
]


def paint_plate(isl, aa, ll):
    R = S.PLATE_R
    x = (aa - 0.5) * 2.3 * R + 0 * ll
    y = (ll - 0.5) * 2.3 * R + 0 * aa
    apo = R * math.cos(math.radians(30))
    dh = np.maximum.reduce([np.abs(x), np.abs(0.5 * x + 0.8660254 * y), np.abs(0.5 * x - 0.8660254 * y)])      # pointy-top hexagon
    inside = dh < apo
    line = gauss(dh - (apo - 0.045), 0.0085)
    rune = np.zeros_like(x)
    for a, b in RUNES[(isl['meta']['num'] - 1) % 6]:
        d, _ = seg_dist(x, y, (a[0] * 0.075, a[1] * 0.075), (b[0] * 0.075, b[1] * 0.075))
        rune = np.maximum(rune, gauss(d, 0.0085))
    n = fbm(aa * 9, ll * 9, 100 + isl['meta']['num'], 4)
    haze = 0.10 * np.clip(1 - dh / apo, 0, 1) ** 0.6 * (0.6 + 0.8 * n)
    I = np.clip(0.85 * np.maximum(line, rune) + haze, 0, 1) * inside
    col = C['plate'][None, None, :] * (0.75 + 0.5 * n)[..., None] + 0.10 * sstep(apo - 0.035, apo, dh)[..., None]
    col = lerp(col, C['violet'][None, None, :] * 0.6, (0.5 * np.maximum(line, rune) * inside)[..., None])
    emis = C['violet'][None, None, :] * I[..., None]
    h = -0.004 * np.maximum(line, rune) + 0.0015 * n
    return out(col, h, 0.8 - 0.15 * n, emis, None, mpp_u=2.3 * R / aa.shape[1], mpp_v=2.3 * R / ll.shape[0])


def paint_head(isl, aa, ll, marks):
    m = isl['meta']
    fa = m['na'] / m['n']                        # the outer arch occupies aa in [0, fa)
    d = m['d0'] + ll * (m['d1'] - m['d0']) + 0 * aa
    arch = np.clip(aa / ((m['na'] - 1) / m['n']), 0, 1) + 0 * ll        # 0 left lip .. 0.5 roof .. 1 right lip
    outer = (aa < (m['na'] - 0.5) / m['n']) + 0 * ll
    top = 1 - np.abs(arch - 0.5) * 2                                    # 0 lip .. 1 mid roof
    hw = np.interp(d, [-0.12, 0.22, 0.5, 0.72, 1.0, 1.25, 1.45], [0.21, 0.40, 0.37, 0.28, 0.22, 0.19, 0.06])
    circ = 2.9 * hw + 0.5
    cu, cvv = arch * 19, d / 0.085
    hpl, pid, pedge = pebbles(cu, cvv * 0.8, 111, jitter=0.8)                       # skull plates
    hsm, sid2, e2 = pebbles(cu * 1.8, cvv * 1.5, 112)                                # small cheek scales
    m_roof = sstep(0.45, 0.62, top)
    lip = 1 - sstep(0.035, 0.06, top)
    lr = d / 0.055
    lt = lr - np.floor(lr)
    h_lip = smooth(np.minimum(lt, 1 - lt) / 0.12)
    hgt = m_roof * hpl + (1 - m_roof) * hsm
    hgt = lerp(hgt, h_lip, lip)
    n2 = fbm(arch * 7, d * 5, 113, 3)
    col = lerp(C['gap'][None, None, :] * np.ones(hgt.shape + (3,)), C['ash'][None, None, :] * (0.86 + 0.26 * lerp(sid2, pid, m_roof))[..., None],
               smooth(hgt / 0.22)[..., None])
    col = col * (0.92 + 0.16 * n2)[..., None]
    # worn, bonier brow and nasal ridges; a dark horny beak at the snout tip
    browz = gauss(top - 0.60, 0.10) * sstep(1.1, 0.7, d) * sstep(-0.05, 0.15, d)
    col = lerp(col, C['ridge'][None, None, :] * 1.15, (0.55 * browz * smooth(hgt / 0.3))[..., None])
    # the plates run on to the snout tip, darker and hornier there; a worn, bony ridge along the middle of the snout
    beak = sstep(1.36, 1.44, d)
    horn = sstep(1.12, 1.36, d)
    gr = d / 0.034 + 0.35 * n2
    grow = smooth((gr - np.floor(gr)) / 0.3)                           # growth rings round the beak, plates fade out
    hgt = lerp(hgt, 0.35 + 0.5 * grow, sstep(1.22, 1.36, d))
    col = lerp(col, C['bone_tip'][None, None, :] * (0.70 + 0.5 * smooth(hgt / 0.3))[..., None], (0.6 * horn)[..., None])
    nridge = gauss(top - 1.0, 0.085) * sstep(0.74, 0.95, d) * outer
    col = lerp(col, C['ridge'][None, None, :] * 1.2, (0.6 * nridge * smooth(hgt / 0.3))[..., None])
    col = col * lerp(1.0, 0.84, sstep(0.75, 1.0, top) * sstep(0.6, 0.0, d))[..., None]
    height = hgt * lerp(0.007, 0.011, m_roof) * (1 - 0.5 * beak) + 0.006 * nridge
    smo = lerp(0.2, 0.5, smooth(hgt / 0.3))
    emis_I = np.zeros_like(hgt)
    # marks: (aa, ll) of geometric landmarks found on the mesh
    W_, H_ = aa.shape[1], ll.shape[0]
    for key in ('nostrilL', 'nostrilR'):
        ma, ml = marks[key]
        dd = np.hypot((aa - ma) * W_ / 9.0, (ll - ml) * H_ / 13.0)
        nos = 1 - sstep(0.6, 1.1, dd)
        col = col * (1 - 0.85 * nos)[..., None]
        height = height - 0.012 * nos
    for key in ('eyeL', 'eyeR'):
        ma, ml = marks[key]
        dd = np.hypot((aa - ma) * W_ / 34.0, (ll - ml) * H_ / 30.0)
        col = col * (1 - 0.55 * (1 - sstep(0.5, 1.2, dd)))[..., None]
    for key in ('hornL', 'hornR'):
        ma, ml = marks[key]
        dd = np.hypot((aa - ma) * W_ / 30.0, (ll - ml) * H_ / 30.0)
        emis_I = np.maximum(emis_I, 0.35 * (1 - sstep(0.55, 1.25, dd)) * (1 - smooth(hgt / 0.3)))
    # the scar from the broken horn across the right brow
    (a0, l0), (a1, l1), (a2, l2) = marks['hornR'], marks['browR'], marks['scarEnd']
    dsc = np.minimum(seg_dist(aa * W_, ll * H_, (a0 * W_, l0 * H_), (a1 * W_, l1 * H_))[0],
                     seg_dist(aa * W_, ll * H_, (a1 * W_, l1 * H_), (a2 * W_, l2 * H_))[0])
    wsc = 4.5 * (0.7 + 0.6 * fbm(arch * 40, d * 30, 114, 2))
    scar = (1 - sstep(0.5 * wsc, wsc, dsc)) * outer
    col = lerp(col, C['scar'][None, None, :] * np.ones_like(col), (0.9 * scar)[..., None])
    height = height * (1 - scar)
    smo = lerp(smo, 0.35, scar)
    # palate: dark red, ridged, glowing toward the throat
    pal = 1 - outer
    # transverse ridges (chevrons that point to the throat), deep enough to read in the normal map; dark at the lips,
    # hottest in the throat
    pa = np.clip((aa - fa) / (1 - fa), 0, 1) + 0 * ll                  # 0..1 across the palate
    rph = d * 62 + 5.0 * np.abs(pa - 0.5) + 2.5 * n2
    rug = smooth((0.5 + 0.5 * np.sin(rph)) * 1.4 - 0.2)
    heat = sstep(1.15, 0.08, d) ** 1.6
    pcol = C['mouth'][None, None, :] * (0.45 + 0.55 * rug)[..., None] * (0.6 + 0.4 * heat)[..., None]
    pcol = lerp(pcol, C['ember'][None, None, :] * 0.8, (0.65 * heat)[..., None])
    col = lerp(col, pcol, pal[..., None])
    height = lerp(height, 0.011 * rug, pal)
    smo = lerp(smo, 0.7, pal)
    emis_I = lerp(emis_I, 0.04 + 0.86 * heat * (0.6 + 0.4 * rug), pal)
    ao = lerp(0.6 + 0.4 * smooth(hgt / 0.5), 0.8, pal)
    tipz = sstep(1.39, 1.43, d)                       # the horny tip is beak all the way round
    col = lerp(col, C['bone_tip'][None, None, :] * 0.9 * np.ones_like(col), tipz[..., None])
    emis_I = emis_I * (1 - tipz)
    return out(col, height, smo, ember(emis_I), ao, mpp_u=circ / aa.shape[1], mpp_v=(m['d1'] - m['d0']) / ll.shape[0])


def paint_jaw(isl, aa, ll):
    m = isl['meta']
    d = m['d0'] + ll * (m['d1'] - m['d0']) + 0 * aa
    fo = (m['nu'] - 1) / m['n']
    arch = np.clip(aa / fo, 0, 1) + 0 * ll          # 0 left lip .. 0.5 chin line .. 1 right lip
    outer = (aa < (m['nu'] - 0.5) / m['n']) + 0 * ll
    und = 1 - np.abs(arch - 0.5) * 2                # 1 on the underside midline
    jw = np.interp(d, [0.04, 0.18, 0.5, 0.95, 1.28, 1.385], [0.30, 0.36, 0.325, 0.20, 0.13, 0.05])
    circ = 2.6 * jw + 0.25
    hp, pid, pe = pebbles(arch * 22, d / 0.055, 121)
    rows = d / 0.105
    t = rows - np.floor(rows)
    m_sc = sstep(0.52, 0.66, und)
    h_sc = smooth(t / 0.10) * (0.4 + 0.6 * t)
    lip = 1 - sstep(0.04, 0.075, und)
    lr = d / 0.055
    lt = lr - np.floor(lr)
    hgt = lerp(lerp(hp, h_sc, m_sc), smooth(np.minimum(lt, 1 - lt) / 0.12), lip)
    n2 = fbm(arch * 7, d * 5, 122, 3)
    body = lerp(C['ash'], C['belly'], 0.15)[None, None, :] * (0.86 + 0.26 * pid)[..., None]
    scu = C['belly'][None, None, :] * (0.80 + 0.26 * t)[..., None]
    col = lerp(C['gap'][None, None, :] * np.ones(hgt.shape + (3,)), lerp(body, scu, m_sc[..., None]), smooth(hgt / 0.22)[..., None])
    col = col * (0.92 + 0.16 * n2)[..., None]
    beak = sstep(1.28, 1.38, d)
    col = lerp(col, C['bone_tip'][None, None, :], (0.8 * beak)[..., None])
    # furnace line under the jaw
    patch = sstep(0.36, 0.62, fbm(arch * 5, d * 3, 123, 3))
    env = np.interp(d, [0.05, 0.3, 0.9, 1.3], [0.75, 0.7, 0.5, 0.15])
    I_fis = (1 - sstep(0.10, 0.22, t)) * m_sc * gauss(und - 1, 0.42) * env * (0.4 + 0.6 * patch)
    I_peb = (1 - smooth(pe / 0.12)) * (1 - m_sc) * sstep(0.25, 0.6, und) * env * patch * 0.6
    I = np.maximum(I_fis, I_peb) * outer
    under = gauss(und - 1, 0.5) * env * 0.16
    emis = ember(I) + C['ember_edge'][None, None, :] * (under * outer)[..., None]
    # mouth floor
    pal = 1 - outer
    heat = sstep(1.15, 0.08, d) ** 1.6
    pcol = lerp(C['mouth'][None, None, :] * (0.5 + 0.4 * n2)[..., None] * (0.6 + 0.4 * heat)[..., None], C['ember'][None, None, :] * 0.8,
                (0.6 * heat)[..., None])
    col = lerp(col, pcol, pal[..., None])
    emis = lerp(emis, ember(0.04 + 0.80 * heat), pal[..., None])
    height = lerp(hgt * 0.009 * (1 - 0.8 * beak), 0.003 * n2, pal)
    smo = lerp(lerp(0.2, 0.5, smooth(hgt / 0.3)), 0.7, pal)
    return out(col, height, smo, emis, lerp(0.6 + 0.4 * smooth(hgt / 0.5), 0.8, pal), mpp_u=circ / aa.shape[1],
               mpp_v=(m['d1'] - m['d0']) / ll.shape[0])


def wing_edges():
    """Trailing-edge polylines of the left wing in (s, f), as built by the membrane panels."""
    wp = {k: np.array((getattr(S, k)[2], getattr(S, k)[0])) for k in ('SHOULDER', 'ELBOW', 'WRIST', 'F1', 'F2', 'F3', 'FLANK_SH', 'FLANK_HIP', 'TAILROOT')}
    W = wp['WRIST']
    edges = []
    for a, b, sc in ((wp['F1'], wp['F2'], 0.11), (wp['F2'], wp['F3'], 0.15)):
        xs = np.linspace(0, 1, 40)
        edges.append(np.array([W + (lerp(a, b, x) - W) * (1 - sc * math.sin(math.pi * x)) for x in xs]))
    tr = wp['TAILROOT'] * np.array((0.9, 1.0))
    fs = wp['FLANK_SH'] * np.array((0.9, 1.0))
    xs = np.linspace(0, 1, 40)
    edges.append(np.array([lerp(lerp(tr, wp['F3'], x), lerp(fs, wp['SHOULDER'], x), 0.13 * math.sin(math.pi * x)) for x in xs]))
    return wp, edges


def paint_wing(isl, aa, ll):
    side = isl['meta']['side']
    u = G.WING_UV
    s = u['s0'] + aa * (u['s1'] - u['s0']) + 0 * ll
    f = u['f0'] + ll * (u['f1'] - u['f0']) + 0 * aa
    wp, edges = wing_edges()
    W = wp['WRIST']
    seed = 200 if side > 0 else 300
    # distance to the bones and to the body line
    dbone = np.full(s.shape, 9.0)
    for a, b in ((W, wp['F1']), (W, wp['F2']), (W, wp['F3']), (wp['SHOULDER'], wp['ELBOW']), (wp['ELBOW'], W),
                 (wp['FLANK_SH'], wp['FLANK_HIP']), (wp['FLANK_HIP'], wp['TAILROOT'])):
        dbone = np.minimum(dbone, seg_dist(s, f, a, b)[0])
    dedge = np.full(s.shape, 9.0)
    for e in edges:
        for i in range(0, len(e) - 1):
            dedge = np.minimum(dedge, seg_dist(s, f, e[i], e[i + 1])[0])
    rad = np.hypot(s - W[0], f - W[1])
    ang = np.arctan2(f - W[1], s - W[0])
    n1 = fbm(s * 1.3, f * 1.3, seed + 1, 4)
    n2 = fbm(s * 7, f * 7, seed + 2, 3)
    # veins: branches leaving the fingers at an angle, plus finer ones
    vein = np.zeros_like(s)
    for i, tip in enumerate((wp['F1'], wp['F2'], wp['F3'])):
        d, t = seg_dist(s, f, W, tip)
        dirv = (tip - W) / np.linalg.norm(tip - W)
        along = (s - W[0]) * dirv[0] + (f - W[1]) * dirv[1]
        ph = (along - 0.55 * d) / 0.42 + 0.3 * n1
        br = np.abs(ph - np.floor(ph) - 0.5) * 0.42
        fade = np.clip(1 - d / 1.3, 0, 1)
        vein = np.maximum(vein, gauss(br, 0.012 + 0.012 * fade) * fade * (d > 0.04))
    fine = 0.5 + 0.5 * np.sin(rad * 46 + 5 * n1 + 3 * np.sin(ang * 9))
    inner = s < W[0] - 0.3
    fine = np.where(inner, 0.5 + 0.5 * np.sin(f * 40 + 5 * n1 + s * 6), fine)
    near = np.clip(1 - dbone / 0.30, 0, 1)
    edge_d = np.clip(1 - dedge / 0.16, 0, 1)
    col = lerp(C['memb'][None, None, :], C['memb_d'][None, None, :], np.clip(0.9 * near ** 1.5 + 0.8 * edge_d, 0, 1)[..., None])
    col = col * (0.80 + 0.36 * n1)[..., None] * (0.93 + 0.10 * fine)[..., None]
    col = col * (1 - 0.55 * vein)[..., None]
    # the leading panel (in front of the arm) is thick, dark skin like the membrane beside the bones, not a pale sail
    f_arm = np.interp(s, [wp['SHOULDER'][0], wp['ELBOW'][0], W[0]], [wp['SHOULDER'][1], wp['ELBOW'][1], W[1]])
    lead = sstep(-0.04, 0.05, f - f_arm) * (s < W[0] + 0.12)
    col = lerp(col, C['memb_d'][None, None, :] * 0.74 * (0.85 + 0.3 * n1)[..., None], (0.9 * lead)[..., None])
    height = 0.004 * vein + 0.0018 * fine * (1 - near) + 0.002 * n2
    # holes, notch and the frayed trailing edge
    alpha = np.ones_like(s)
    fray = 0.008 + 0.034 * fbm(s * 9, f * 9, seed + 3, 3) ** 1.5
    alpha = alpha * (dedge > fray)
    rim = np.zeros_like(s)

    def hole(cs_, cf_, r0, sd):
        nonlocal alpha, rim
        a = np.arctan2(f - cf_, s - cs_)
        rr = r0 * (0.75 + 0.5 * fbm(a * 2.2 + 9, 0 * a + sd, seed + sd, 3))
        dd = np.hypot(s - cs_, (f - cf_) * 1.25)
        alpha = alpha * (dd > rr)
        rim = np.maximum(rim, np.clip(1 - (dd - rr) / 0.07, 0, 1) * (dd > rr))

    if side > 0:
        # torn left wing: one large notch in the trailing edge and two holes
        e = edges[0]
        c = e[18]
        tow = (W - c) / np.linalg.norm(W - c)
        for k in range(6):
            q = c + tow * (0.06 + 0.085 * k)
            hole(q[0], q[1], 0.19 - 0.022 * k, 10 + k)
        hole(4.55, -0.35, 0.115, 20)
        hole(2.45, 0.30, 0.095, 21)
    else:
        for i, (ei, k, r0) in enumerate(((0, 9, 0.07), (1, 26, 0.09), (2, 22, 0.06))):
            q = edges[ei][k]
            hole(q[0], q[1], r0, 30 + i)
    col = col * (1 - 0.5 * rim)[..., None]
    base = np.concatenate([np.clip(col, 0, 1), alpha[..., None]], axis=-1)
    mpp_u = (u['s1'] - u['s0']) / aa.shape[1]
    mpp_v = (u['f1'] - u['f0']) / ll.shape[0]
    return dict(base=base, height=height, mpp_u=mpp_u, mpp_v=mpp_v)


# ---------------------------------------------------------------- assembling the atlases

def normal_from_height(h, mpp_u, mpp_v, wrap, strength=1.0):
    if wrap:
        dhu = (np.roll(h, -1, axis=1) - np.roll(h, 1, axis=1)) * 0.5
    else:
        dhu = np.gradient(h, axis=1)
    dhv = np.gradient(h, axis=0)
    nx = -dhu / mpp_u * strength
    ny = -dhv / mpp_v * strength
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + 1.0)
    return np.stack([nx * inv * 0.5 + 0.5, ny * inv * 0.5 + 0.5, inv * 0.5 + 0.5], axis=-1)


def place(atlas, core, rect, wrap):
    x0, y0, w, h = rect
    if wrap:
        core = np.concatenate([core[:, -PAD:], core, core[:, :PAD]], axis=1)
        core = np.pad(core, ((PAD, PAD), (0, 0)) + ((0, 0),) * (core.ndim - 2), mode='edge')
    else:
        core = np.pad(core, ((PAD, PAD), (PAD, PAD)) + ((0, 0),) * (core.ndim - 2), mode='edge')
    atlas[y0 - PAD:y0 + h + PAD, x0 - PAD:x0 + w + PAD] = core


def paint_all(ctx, outdir, log=print):
    """Paint every island and write the six PNG files. Returns {name: path}."""
    W, WW = ctx.info['atlas_size']
    base = np.empty((W, W, 3))
    base[:] = C['ash']
    nrm = np.empty((W, W, 3))
    nrm[:] = (0.5, 0.5, 1.0)
    emis = np.zeros((W, W, 3))
    smo = np.full((W, W), 0.4)
    ao = np.ones((W, W))
    wbase = np.empty((WW, WW, 4))
    wbase[:] = tuple(C['memb']) + (1.0,)
    wnrm = np.empty((WW, WW, 3))
    wnrm[:] = (0.5, 0.5, 1.0)
    marks = ctx.info.get('head_marks', {})
    for name in sorted(ctx.islands):
        isl = ctx.islands[name]
        x0, y0, w, h = isl['rect']
        aa = ((np.arange(w) + 0.5) / w)[None, :]
        ll = ((np.arange(h) + 0.5) / h)[:, None]
        k = isl['kind']
        if k == 'wing':
            r = paint_wing(isl, aa, ll)
            place(wbase, r['base'], isl['rect'], False)
            place(wnrm, normal_from_height(r['height'], r['mpp_u'], r['mpp_v'], False), isl['rect'], False)
            continue
        if k == 'trunk':
            r = paint_trunk(isl, aa, ll)
        elif k == 'leg':
            r = paint_limb(isl, aa, ll, 0.25, C['ash'], 131, 0.38)
        elif k == 'wingarm':
            r = paint_limb(isl, aa, ll, 0.0, C['arm'], 141, 0.42)
        elif k == 'toe':
            r = paint_toe(isl, aa, ll)
        elif k == 'finger':
            r = paint_finger(isl, aa, ll)
        elif k == 'shoulder':
            r = paint_shoulder(isl, aa, ll)
        elif k == 'bone_r':
            r = paint_bone(isl, aa, ll, 1)
        elif k == 'bone_s':
            r = paint_bone(isl, aa, ll, 0)
        elif k == 'tooth':
            r = paint_tooth(isl, aa, ll)
        elif k == 'mouth':
            r = paint_mouth(isl, aa, ll)
        elif k == 'eye':
            r = paint_eye(isl, aa, ll)
        elif k == 'plate':
            r = paint_plate(isl, aa, ll)
        elif k == 'head':
            r = paint_head(isl, aa, ll, marks)
        elif k == 'jaw':
            r = paint_jaw(isl, aa, ll)
        else:
            raise KeyError(k)
        wrap = isl['wrap']
        shape = (h, w)
        place(base, np.broadcast_to(r['base'], shape + (3,)), isl['rect'], wrap)
        place(emis, np.broadcast_to(r['emis'], shape + (3,)), isl['rect'], wrap)
        place(smo, np.broadcast_to(r['smooth'], shape), isl['rect'], wrap)
        place(ao, np.broadcast_to(r['ao'], shape), isl['rect'], wrap)
        hh = np.broadcast_to(r['height'], shape)
        place(nrm, normal_from_height(hh, r['mpp_u'], r['mpp_v'], wrap), isl['rect'], wrap)
    os.makedirs(outdir, exist_ok=True)
    paths = {}

    def save(name, arr):
        p = os.path.join(outdir, name)
        write_png(p, to_u8(arr[::-1]))
        paths[name[:-4]] = p

    save('Dragon_Body_BaseColor.png', base)
    save('Dragon_Body_Normal.png', nrm)
    save('Dragon_Body_Emission.png', emis)
    half = W // 2
    mask = np.zeros((half, half, 4))
    mask[..., 1] = ao.reshape(half, 2, half, 2).mean(axis=(1, 3))
    mask[..., 2] = 0.0
    mask[..., 3] = smo.reshape(half, 2, half, 2).mean(axis=(1, 3))
    save('Dragon_Body_Mask.png', mask)
    save('Dragon_Wing_BaseColor.png', wbase)
    save('Dragon_Wing_Normal.png', wnrm)
    return paths
