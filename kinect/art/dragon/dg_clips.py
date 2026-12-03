# The clips of DESIGN 12: key poses blended with eased curves plus small sine layers, sampled on every frame.
# Secondary motion comes from sampling the tail and the wing tips a little in the past (they arrive last).
import math
import numpy as np
import bpy
from dg_common import P, lerp, smooth, FPS
import dg_spec as S
from dg_anim import Rig, base_pose, mix, mod, wing_gen, basis_to_channels, REST_TAIL_ELEV

TAU = 2 * math.pi

EASE = {
    'io': lambda x: x * x * (3 - 2 * x),
    'io2': lambda x: x * x * x * (x * (6 * x - 15) + 10),
    'in': lambda x: x * x,
    'out': lambda x: 1 - (1 - x) * (1 - x),
    'snap': lambda x: 1 - (1 - x) ** 3,
    'lin': lambda x: x,
    'over': lambda x: 1 + 2.2 * (x - 1) ** 3 + 1.2 * (x - 1) ** 2,
    # a strike: eases in (about two frames of a six-frame move), fast in the middle, overshoots 5 % and comes back
    'strike': lambda x: 1 + 2.2 * (x ** 1.7 - 1) ** 3 + 1.2 * (x ** 1.7 - 1) ** 2,
}

X0_HIP = (0.40, -0.93, 0.0)         # the prone pose: the hips drop this far from the standing rest pose and lie 0.4 m
                                    # further forward, so the shoulder humps (rest f 1.5) lie on the portcullis line (f 1.9)
X0_SAG = 0.13                       # and how far the ribcage sags onto the ground

WING = ('wingL', 'wingR', 'curlL', 'curlR', 'shrugL', 'shrugR')
TAIL = ('tail_elev', 'tail_yaw', 'tail_free')
LEGS = tuple(k + s for k in ('footw', 'footh', 'legfree', 'foot_pitch', 'foot_yaw', 'toe_pitch', 'knee') for s in ('_L', '_R'))


def seq(t, keys):
    """keys: [(time, pose[, ease])] in time order. Eased blend, clamped at both ends."""
    if t <= keys[0][0]:
        return keys[0][1]
    for i in range(1, len(keys)):
        if t <= keys[i][0]:
            t0, p0 = keys[i - 1][0], keys[i - 1][1]
            t1, p1 = keys[i][0], keys[i][1]
            e = keys[i][2] if len(keys[i]) > 2 else 'io'
            return mix(p0, p1, EASE[e]((t - t0) / (t1 - t0)))
    return keys[-1][1]


def spline(t, keys, loop_T=None):
    """Catmull-Rom through key poses [(time, pose)], for continuous motion without stops (wing beats).
    With loop_T the keys wrap (the last key must repeat the first one at time loop_T)."""
    n = len(keys)
    if loop_T:
        t = t % loop_T
    t = min(max(t, keys[0][0]), keys[-1][0])
    i = 0
    while i < n - 2 and t > keys[i + 1][0]:
        i += 1
    t0, t1 = keys[i][0], keys[i + 1][0]
    x = (t - t0) / (t1 - t0)
    if loop_T:
        pm = keys[i - 1][1] if i > 0 else keys[n - 2][1]
        pn = keys[i + 2][1] if i + 2 < n else keys[1][1]
    else:
        pm = keys[i - 1][1] if i > 0 else keys[i][1]
        pn = keys[i + 2][1] if i + 2 < n else keys[i + 1][1]
    p1, p2 = keys[i][1], keys[i + 1][1]
    x2, x3 = x * x, x * x * x
    w0 = -0.5 * x3 + x2 - 0.5 * x
    w1 = 1.5 * x3 - 2.5 * x2 + 1.0
    w2 = -1.5 * x3 + 2.0 * x2 + 0.5 * x
    w3 = 0.5 * x3 - 0.5 * x2
    return {k: w0 * pm[k] + w1 * p1[k] + w2 * p2[k] + w3 * pn[k] for k in p1}


def spline_t(t, keys):
    """Hermite spline through key poses [(time, pose)] with Catmull-Rom tangents taken over time, so the speed is
    continuous across keys that are unevenly spaced (a body that keeps moving through its keys: the landing)."""
    n = len(keys)
    t = min(max(t, keys[0][0]), keys[-1][0])
    i = 0
    while i < n - 2 and t > keys[i + 1][0]:
        i += 1
    t1, p1 = keys[i][0], keys[i][1]
    t2, p2 = keys[i + 1][0], keys[i + 1][1]
    h = t2 - t1
    x = (t - t1) / h
    x2, x3 = x * x, x * x * x
    h00, h10, h01, h11 = 2 * x3 - 3 * x2 + 1, x3 - 2 * x2 + x, -2 * x3 + 3 * x2, x3 - x2
    out = {}
    for k in p1:
        m1 = (p2[k] - keys[i - 1][1][k]) / (t2 - keys[i - 1][0]) if i > 0 else 0.0 * p1[k]
        m2 = (keys[i + 2][1][k] - p1[k]) / (keys[i + 2][0] - t1) if i + 2 < n else 0.0 * p1[k]
        out[k] = h00 * p1[k] + h10 * h * m1 + h01 * p2[k] + h11 * h * m2
    return out


def tracks(t, body, wing=None, legs=None, tail=None):
    """Separate key lists for groups of parameters, so wings, legs and tail can have their own timing."""
    p = dict(body if isinstance(body, dict) else seq(t, body))
    for keys, names in ((wing, WING), (legs, LEGS), (tail, TAIL)):
        if keys:
            q = keys if isinstance(keys, dict) else seq(t, keys)
            for k in names:
                p[k] = q[k]
    return p


def bump(t, t0, t1, t2):
    """0 -> 1 -> 0 over t0..t1..t2, smooth."""
    if t <= t0 or t >= t2:
        return 0.0
    return float(smooth((t - t0) / (t1 - t0))) if t < t1 else float(smooth((t2 - t) / (t2 - t1)))


class Clip:
    def __init__(self, name, frames, loop, fn, tail_lag=0.03, wing_lag=0.12):
        self.name, self.frames, self.loop, self.fn = name, frames, loop, fn
        self.tail_lag, self.wing_lag = tail_lag, wing_lag
        self.T = frames / FPS

    def raw(self, t):
        t = t % self.T if self.loop else min(max(t, 0.0), self.T)
        return self.fn(t)

    def sample(self, t):
        """Pose parameters at time t with the lagged tail and wing tips mixed in."""
        p = dict(self.raw(t))
        # in a clip that is not a loop the lag shrinks to nothing over the last 0.3 s: the tail and the wing tips catch
        # up, and the last frame is the chain pose exactly
        fade = 1.0 if self.loop else float(smooth((self.T - t) / 0.3))
        if self.tail_lag:
            te, ty = np.array(p['tail_elev']), np.array(p['tail_yaw'])
            for i in range(8):
                q = self.raw(t - self.tail_lag * fade * (i + 1))
                te[i], ty[i] = q['tail_elev'][i], q['tail_yaw'][i]
            p['tail_elev'], p['tail_yaw'] = te, ty
        if self.wing_lag:
            qw, qt = self.raw(t - self.wing_lag * fade * 0.35), self.raw(t - self.wing_lag * fade)
            for k in ('wingL', 'wingR'):
                a = np.array(p[k])
                a[1] = qw[k][1]
                a[2:] = qt[k][2:]
                p[k] = a
            p['curlL'], p['curlR'] = qt['curlL'], qt['curlR']
        return p


def wing_set(p, w, curl=0.0, wr=None, curl_r=None):
    q = dict(p)
    q['wingL'] = np.array(w)
    q['wingR'] = np.array(w if wr is None else wr)
    q['curlL'] = np.array(float(curl))
    q['curlR'] = np.array(float(curl if curl_r is None else curl_r))
    return q


def wing_shift(p, d_fus_w=(0, 0, 0), d_fus_t=(0, 0, 0), d_fus_e=(0, 0, 0)):
    """Move the wrists / finger tips / elbows of both wings (chest-space offsets given as f, u, s)."""
    q = dict(p)
    for k in ('wingL', 'wingR'):
        a = np.array(q[k])
        a[0] = a[0] + P(*d_fus_e)
        a[1] = a[1] + P(*d_fus_w)
        a[2:] = a[2:] + P(*d_fus_t)
        q[k] = a
    return q


LR = [('wingL', 'wingR'), ('curlL', 'curlR'), ('shrugL', 'shrugR')] + [(k + '_L', k + '_R') for k in
                                                                         ('footw', 'footh', 'legfree', 'foot_pitch', 'foot_yaw', 'toe_pitch', 'knee')]
LR_SIDE = ('footw', 'footh', 'knee')        # (f, u, s) points: the side component flips as well


def mirror(p):
    """The pose mirrored left to right (the plane s = 0): the side component of every point flips, so do the yaw and the
    roll of the hips, the spine, the head and the tail, and the left and right wings, curls, shrugs and legs swap. The
    wing points are kept in the left wing's convention for both wings (the solver mirrors the right one), so swapping
    the two mirrors them. Unity cannot mirror a Generic clip at run time: the variants are baked."""
    q = dict(p)
    for k in ('hip_pos', 'head_pos'):
        v = np.array(p[k], dtype=float)
        v[2] = -v[2]
        q[k] = v
    for k in ('hip_rot', 'spine', 'head_rot'):
        v = np.array(p[k], dtype=float)
        v[1], v[2] = -v[1], -v[2]
        q[k] = v
    q['tail_yaw'] = -np.array(p['tail_yaw'], dtype=float)
    for a, b in LR:
        va, vb = np.array(p[a], dtype=float), np.array(p[b], dtype=float)
        if a[:-2] in LR_SIDE:
            va[2], vb[2] = -va[2], -vb[2]
        q[a], q[b] = vb, va
    return q


def mirror_about(p, ref):
    """The motion away from 'ref' mirrored, 'ref' itself kept: ref + mirror(p) - mirror(ref). A clip that starts and
    ends in I0 (whose tail lies out to the dragon's left) then starts and ends in I0 too, while its strike, recoil or
    sweep goes to the other side. The parameters are blended linearly everywhere, so this is a plain linear map."""
    mp, mr = mirror(p), mirror(ref)
    return {k: np.asarray(ref[k], dtype=float) + np.asarray(mp[k], dtype=float) - np.asarray(mr[k], dtype=float) for k in p}


def alive(p, t, T, k=1.0, ph=0.0):
    """The always-on layer: breathing in the chest, a slow sway of the hips and a drifting tail, so that nothing stands
    at exactly zero while a pose is held. T is the period (use the loop's length in a loop); k scales it."""
    if k <= 1e-6:
        return p
    q = dict(p)
    w = TAU * t / T
    q['hip_pos'] = p['hip_pos'] + k * np.array((0.008 * math.sin(2 * w + ph), 0.012 * math.sin(2 * w + 1.1 + ph), 0.012 * math.sin(w + ph)))
    q['hip_rot'] = p['hip_rot'] + k * np.array((0.5 * math.sin(2 * w + 0.4 + ph), 0.6 * math.sin(w + 2.0 + ph), 1.0 * math.sin(w + 0.3 + ph)))
    q['spine'] = p['spine'] + k * np.array((0.9 * math.sin(2 * w + 1.9 + ph), 0.5 * math.sin(w + 1.0 + ph), 0.0))
    i = np.arange(8)
    q['tail_yaw'] = p['tail_yaw'] + k * 2.2 * np.sin(w - i * 0.45 + ph)
    q['tail_elev'] = p['tail_elev'] + k * 1.0 * np.sin(2 * w - i * 0.4 + 0.7 + ph)
    return q


def make_clips(rig):
    B = base_pose()
    C = {}
    zero8 = np.zeros(8)

    # ------------------------------------------------------------ I0: the mantle (DESIGN 5.4)
    # the tail sweeps out to the dragon's left past the leg, so its spiked end shows beside the foot from the front
    I = mod(B, hip_rot=(17, 0, 0), spine=(8, 0, 0), head_pos=(3.42, 3.84, 0), neck_arch=56, head_rot=(-35, 0, 0), jaw=4,
            tail_elev=[-19, -24, -25, -22, -13, -4, 6, 16], tail_yaw=[8, 20, 34, 48, 60, 70, 76, 78])
    mantle = rig.chest_space(I, [(0.72, 3.95, 1.95), (1.67, 5.10, 2.97), (0.87, 2.50, 4.87), (0.07, 2.00, 3.72), (-0.23, 2.27, 2.57)])
    I = wing_set(I, mantle, 6)

    def idle(t):
        w = TAU * t / 4.0
        b = 0.5 - 0.5 * math.cos(w)                       # one deep breath per loop
        p = mod(I, ribs=1 + 0.05 * b, jaw=3 + 3 * b)
        p['spine'] = p['spine'] + np.array((1.5 * b, 1.2 * math.sin(w + 0.5), 0))
        p['hip_pos'] = p['hip_pos'] + np.array((0, 0.03 * b, 0.04 * math.sin(w + 0.5)))
        p['hip_rot'] = p['hip_rot'] + np.array((0, 0, 1.0 * math.sin(w + 0.5)))
        p['head_rot'] = p['head_rot'] + np.array((3 * math.sin(2 * w + 0.4), 7 * math.sin(w), 2.0 * math.sin(w - 0.6)))
        p['head_pos'] = p['head_pos'] + np.array((0.03 * math.sin(2 * w), 0.04 * math.sin(2 * w + 1.0), 0.22 * math.sin(w - 0.25)))
        wr = 0.12 * math.sin(w + 1.0)
        p = wing_shift(p, (0, wr, 0), (0, wr * 0.8, 0.10 * math.sin(w + 1.0)), (0, wr * 0.5, 0))
        ty = np.array(p['tail_yaw'])
        acc = 0.0
        for i in range(8):
            acc += 5.0 * math.sin(w - 0.1 * (i + 1) * TAU / 4.0 * 3 - 0.8)
            ty[i] += acc * 0.55
        p['tail_yaw'] = ty
        p["tail_elev"] = p["tail_elev"] + 2.0 * np.sin(2 * w + np.arange(8) * 0.5)
        return p
    C['Idle'] = Clip('Idle', 120, True, idle, tail_lag=0.0, wing_lag=0.2)
    I0 = C['Idle'].sample(0.0)

    # ------------------------------------------------------------ FireBreath
    inh = mod(I0, hip_rot=(24, 0, 0), spine=(11, 0, 0), hip_pos=(-0.10, 0.04, 0), head_pos=(2.46, 4.56, 0), neck_arch=70,
              head_rot=(-22, 0, 0), ribs=1.09, throat=0.09, jaw=0, tail_elev=[-22, -27, -27, -22, -12, -2, 8, 16])
    inh = wing_shift(inh, (-0.1, 0.45, 0.1), (-0.1, 0.32, 0.22), (0, 0.22, 0))
    # the last three frames of the inhale: a little further back and up, the counter-move before the strike
    inh2 = mod(inh, hip_rot=(25, 0, 0), hip_pos=(-0.13, 0.05, 0), head_pos=(2.38, 4.62, 0), head_rot=(-20, 0, 0), ribs=1.10, throat=0.10)
    inh2 = wing_shift(inh2, (0, 0.05, 0.0), (0, 0.04, 0.03), (0, 0.03, 0))
    strike = mod(I0, hip_rot=(9, -2, 0), spine=(6, -3, 0), hip_pos=(0.12, -0.10, -0.03), head_pos=(3.80, 3.42, -0.28), neck_arch=10,
                 head_rot=(-15, -10, 0), ribs=1.09, throat=0.04, jaw=40, tail_elev=[-10, -8, -5, 0, 5, 8, 10, 12],
                 tail_yaw=[2, 4, 6, 7, 7, 6, 4, 2])
    strike = wing_shift(strike, (0.15, -0.10, 0.25), (0.25, 0.15, 0.45), (0, 0, 0.1))
    # through the two seconds of fire the whole body leans after the sweeping head and the tail swings the other way
    sus_end = mod(strike, head_pos=(3.80, 3.40, 0.28), head_rot=(-15, 10, 0), ribs=0.97, throat=0.0, hip_rot=(10, 2, 0), spine=(6.5, 3, 0), hip_pos=(0.10, -0.12, 0.03),
                  tail_yaw=[-2, -4, -6, -7, -7, -6, -4, -2], tail_elev=[-11, -10, -7, -3, 2, 5, 7, 9])
    snap1 = mod(sus_end, jaw=4, head_pos=(3.7, 3.55, 0), head_rot=(-18, 6, 0))
    snap2 = mod(sus_end, jaw=15, head_pos=(3.55, 3.8, 0), head_rot=(-24, 3, 0), hip_rot=(13, 0, 0), spine=(7, 0, 0), hip_pos=(0.05, -0.04, 0))
    snap2 = wing_set(snap2, I0['wingL'], 6)
    over_i = mix(I0, snap2, -0.07)

    def firebreath(t):
        p = seq(t, [(0, I0), (0.9, inh, 'io'), (1.0, inh2, 'io'), (1.2, strike, 'strike'), (3.2, sus_end, 'io'), (3.38, snap1, 'io'),
                    (3.52, snap2, 'io'), (3.74, over_i, 'io'), (3.97, I0, 'io'), (4.0, I0)])
        if 1.15 < t < 3.3:
            k = bump(t, 1.15, 1.35, 3.3) if t < 1.35 else (1.0 if t < 3.1 else bump(t, 1.0, 3.1, 3.3))
            tr = math.sin(TAU * 8 * t)
            p = dict(p)
            p['head_rot'] = p['head_rot'] + np.array((0.6 * tr * k, 0.4 * math.sin(TAU * 8 * t + 1.3) * k, 0))
            p['jaw'] = p['jaw'] + 0.8 * tr * k
            p = wing_shift(p, (0, 0.02 * tr * k, 0), (0, 0.05 * math.sin(TAU * 8 * t + 0.8) * k, 0))
            p['spine'] = p['spine'] + np.array((0.3 * tr * k, 0, 0))
            p = alive(p, t - 1.2, 2.0, 1.3 * k)
        return p
    C['FireBreath'] = Clip('FireBreath', 120, False, firebreath, tail_lag=0.03, wing_lag=0.1)
    # FireBreathB (polish, 23 Nov): the same breath with the sweep mirrored, from the player's right to the left, on the
    # same key times (inhale 0-1.0, fire 1.2-3.2), so the game can alternate the two
    C['FireBreathB'] = Clip('FireBreathB', 120, False, lambda t: mirror_about(firebreath(t), I0), tail_lag=0.03, wing_lag=0.1)

    # ------------------------------------------------------------ FireballShot
    fb_back = mod(I0, head_pos=(2.84, 4.52, 0), neck_arch=66, head_rot=(-26, 0, 0), jaw=0, spine=(10, 0, 0), ribs=1.06, throat=0.03)
    fb_back2 = mod(fb_back, head_pos=(2.78, 4.57, 0), head_rot=(-24, 0, 0), spine=(10.6, 0, 0), hip_pos=(-0.02, 0.01, 0))
    fb_shot = mod(I0, head_pos=(3.72, 4.02, 0), neck_arch=24, head_rot=(-16, 0, 0), jaw=32, spine=(6.5, 0, 0), hip_pos=(0.06, -0.03, 0),
                  ribs=0.99)
    fb_shot2 = mod(fb_shot, head_pos=(3.74, 4.00, 0), jaw=30, hip_pos=(0.07, -0.035, 0))
    fb_rec = mod(I0, head_pos=(3.42, 4.28, 0), neck_arch=40, head_rot=(-22, 0, 0), jaw=2, spine=(11, 0, 0), hip_pos=(-0.07, 0.01, 0))
    fb_rec = wing_shift(fb_rec, (-0.05, 0.10, 0.0), (-0.10, 0.06, 0.05))
    fb_set = mix(I0, fb_rec, -0.10)

    def fireball(t):
        p = seq(t, [(0, I0), (0.34, fb_back, 'io'), (13 / 30, fb_back2, 'io'), (17 / 30, fb_shot, 'strike'), (0.63, fb_shot2, 'io'),
                    (0.82, fb_rec, 'io'), (1.08, fb_set, 'io'), (1.36, I0, 'io'), (1.4, I0)])
        p = dict(p)
        p['throat'] = p['throat'] + 0.08 * bump(t, 0.05, 0.20, 0.50)
        return p
    C['FireballShot'] = Clip('FireballShot', 42, False, fireball, tail_lag=0.025, wing_lag=0.08)

    # ------------------------------------------------------------ Roar
    r_dip = mod(I0, head_pos=(2.95, 3.35, -0.55), neck_arch=60, head_rot=(-30, -18, -8), jaw=2, hip_pos=(-0.06, -0.08, -0.03),
                spine=(9, -5, 0), ribs=1.08)
    r_dip = wing_shift(r_dip, (0, -0.28, -0.1), (0, -0.2, -0.15), (0, -0.12, 0))
    r_dip2 = mod(r_dip, head_pos=(2.88, 3.33, -0.58), hip_pos=(-0.08, -0.09, -0.035), head_rot=(-29, -19, -9))
    # 12.3 m over the wings (4.3 m at scale 0.35: the young dragon roars in the 4.4 m corridor)
    w_roar = wing_gen(raise_=37, sweep=6, pitch=70, hum=6, fore=22, f1=-22, f2=-62, f3=-96)
    r_lunge = mod(I0, hip_rot=(8, 0, 0), spine=(7, 0, 0), hip_pos=(0.20, -0.12, 0), head_pos=(3.95, 3.02, 0), neck_arch=12,
                  head_rot=(-10, 0, 0), jaw=45, ribs=1.07, tail_elev=[-6, -2, 4, 8, 12, 14, 16, 18], tail_yaw=[6, 14, 20, 22, 18, 10, 0, -10])
    r_lunge = wing_set(r_lunge, w_roar, -8)
    r_end = mod(r_lunge, ribs=0.96, jaw=43, tail_yaw=[-5, -10, -14, -15, -12, -6, 0, 6], hip_pos=(0.17, -0.10, 0))
    r_end = wing_set(r_end, w_roar, -4)
    r_set = mix(I0, r_end, -0.05)

    def roar(t):
        p = seq(t, [(0, I0), (0.5, r_dip, 'io'), (0.6, r_dip2, 'io'), (0.9, r_lunge, 'strike'), (2.3, r_end, 'io'),
                    (2.68, r_set, 'io2'), (2.96, I0, 'io'), (3.0, I0)])
        if 0.8 < t < 2.5:
            k = bump(t, 0.8, 0.95, 2.5) if t < 0.95 else (1.0 if t < 2.25 else bump(t, 0.5, 2.25, 2.5))
            p = dict(p)
            sh = math.sin(TAU * 6 * t)
            p['head_rot'] = p['head_rot'] + np.array((0.8 * math.sin(TAU * 12 * t) * k, 4 * sh * k, 3 * math.sin(TAU * 6 * t + 1.4) * k))
            p['head_pos'] = p['head_pos'] + np.array((0, 0.012 * math.sin(TAU * 12 * t + 0.5) * k, 0.03 * sh * k))
            p['jaw'] = p['jaw'] - 1.5 * (0.5 + 0.5 * math.sin(TAU * 11 * t)) * k
            p = wing_shift(p, (0, 0.04 * sh * k, 0), (0, 0.10 * math.sin(TAU * 6 * t + 0.9) * k, 0))
            p = alive(p, t - 0.9, 1.4, 1.2 * k)
        return p
    C['Roar'] = Clip('Roar', 90, False, roar, tail_lag=0.035, wing_lag=0.09)

    # ------------------------------------------------------------ GetHit
    hit = mod(I0, head_pos=(2.30, 4.35, 0.55), neck_arch=78, head_rot=(-12, 35, 20), jaw=15, spine=(13, 12, 3), hip_pos=(-0.20, -0.05, 0.03),
              hip_rot=(21, 3, 0), tail_elev=[-14, -18, -19, -17, -10, -2, 8, 18])
    hit = wing_shift(hit, (-0.30, 0.35, 0.05), (-0.45, 0.30, 0.10), (-0.1, 0.15, 0))
    hit2 = mix(I0, hit, 1.04)
    reb = mix(I0, hit, -0.15)
    reb = mod(reb, jaw=0)

    def gethit(t):
        return seq(t, [(0, I0), (0.10, hit, 'snap'), (0.16, hit2, 'io'), (0.48, reb, 'io'), (0.76, mix(I0, hit, 0.03), 'io'), (0.97, I0, 'io'), (1.0, I0)])
    C['GetHit'] = Clip('GetHit', 30, False, gethit, tail_lag=0.03, wing_lag=0.09)
    # GetHitB (polish, 23 Nov): the flinch mirrored, the head thrown to the dragon's right (the player's left), same timing
    C['GetHitB'] = Clip('GetHitB', 30, False, lambda t: mirror_about(gethit(t), I0), tail_lag=0.03, wing_lag=0.09)

    # ------------------------------------------------------------ Stunned
    # The head must not hang in front of the ward plates (the player aims at them): it lolls over the dragon's left
    # shoulder, beside the cluster, and the neck leaves the neck base sideways behind the plates' plane.
    St = mod(I0, hip_pos=(-0.30, -0.55, 0), hip_rot=(40, 0, 0), spine=(10, 0, 0), head_pos=(1.15, 3.70, 0.90), neck_arch=30, neck_root=1.0,
             head_rot=(-34, 50, 36), jaw=18, tail_elev=[-46, -40, -24, -8, -2, 0, 0, 0], tail_yaw=[0, 4, 9, 14, 17, 18, 17, 15], ribs=1.0)
    wst = rig.wing_reach(St, (0.95, 0.40, 2.30), [(0.55, 0.20, 5.45), (-0.95, 0.46, 4.35), (-1.35, 1.10, 2.95)], pole_fus=(-0.3, 1, 0.5))
    St = wing_set(St, wst, 4)
    St['wing_floor'] = np.array(1.0)

    def stunned(t):
        w = TAU * t / 3.0
        p = mod(St, ribs=1 + 0.03 * (0.5 - 0.5 * math.cos(2 * w)), jaw=18 + 2 * math.sin(2 * w + 0.5))
        # the figure of eight, kept beside the cluster (it never comes nearer the centre line than s 1.6)
        p['head_pos'] = p['head_pos'] + np.array((0.08 * math.sin(2 * w), 0.06 * math.sin(2 * w + 0.6), 0.11 * math.sin(w)))
        p['head_rot'] = p['head_rot'] + np.array((3 * math.sin(2 * w + 0.6), 5 * math.sin(w + 0.4), 5 * math.sin(w)))
        p = alive(p, t, 3.0, 1.0)
        wr = 0.025 * math.sin(2 * w + 0.9)
        p = wing_shift(p, (0, 0, 0), (0, wr, 0), (0, wr * 1.5, 0))
        tw = bump(t, 1.75, 1.9, 2.15)
        p['tail_yaw'] = p['tail_yaw'] + np.array([0, 0, 0, 0, 0, 3, 9, 16]) * tw
        return p
    C['Stunned'] = Clip('Stunned', 90, True, stunned, tail_lag=0.0, wing_lag=0.0)

    # ------------------------------------------------------------ Hover
    # Torso at 40 degrees. Nothing hangs under Root's ground plane in any flight clip: the game only adds height, so
    # nothing can pass through the floor at take-off and landing. The tail streams back in an S to the dragon's left.
    Hb = mod(B, hip_rot=(30, 0, 0), spine=(10, 0, 0), tail_free=1, tail_elev=[-30, -30, -27, -22, -16, -10, -4, 2],
             tail_yaw=[6, 14, 22, 28, 30, 26, 18, 8], legfree_L=1, legfree_R=1, foot_pitch_L=40, foot_pitch_R=40, toe_pitch_L=10, toe_pitch_R=10,
             knee_L=(1, 0.25, 0.45), knee_R=(1, 0.25, -0.45), jaw=7, neck_arch=40, head_rot=(-12, 0, 0))
    nb = rig.neck_base(Hb)
    Hb['head_pos'] = np.array((nb[0] + 1.42, nb[1] + 0.62, 0.0))
    fh = rig.to_space(Hb, 'Hips', [(1.32, 0.52, 0.82), (1.32, 0.52, -0.82)])         # talons forward and open
    Hb['footh_L'], Hb['footh_R'] = fh[0], fh[1]
    HT = 2.0            # the stroke runs square to the body: down and forward, up and back, the membranes toward the player
    W_UP = wing_gen(raise_=36, sweep=-2, pitch=8, tilt=HT)
    W_DN = wing_gen(raise_=-25, sweep=14, pitch=3, tilt=HT)
    W_F1 = wing_gen(raise_=-8, sweep=8, pitch=18, hum=-28, fore=38, f1=-36, f2=-76, f3=-102, tilt=HT)
    W_F2 = wing_gen(raise_=24, sweep=0, pitch=14, hum=-20, fore=32, f1=-28, f2=-70, f3=-97, tilt=HT)
    hov_w = [(0.0, wing_set(Hb, W_UP, 4)), (14 / 30, wing_set(Hb, W_DN, -10)), (22 / 30, wing_set(Hb, W_F1, 22)),
             (29 / 30, wing_set(Hb, W_F2, 14)), (36 / 30, wing_set(Hb, W_UP, 4))]

    def hover(t):
        p = tracks(t, Hb, wing=spline(t, hov_w, 1.2))
        w = TAU * t / 1.2
        w16 = TAU * (16 / 36)
        p['hip_pos'] = p['hip_pos'] + np.array((0.03 * math.cos(w - w16), 0.125 * (1 + math.cos(w - w16)), 0))
        p['hip_rot'] = p['hip_rot'] + np.array((2.5 * math.cos(w - w16 + 0.6), 0, 0))
        p['tail_elev'] = p['tail_elev'] + 5.0 * np.cos(w - w16 - math.pi / 2 - np.arange(8) * 0.12)
        p['tail_yaw'] = p['tail_yaw'] + 3.0 * np.cos(w - w16 - 1.0 - np.arange(8) * 0.2)
        p['head_pos'] = p['head_pos'] + np.array((0, 0.03 * math.cos(w - w16 - 0.8), 0))
        for sfx in ('_L', '_R'):
            p['foot_pitch' + sfx] = p['foot_pitch' + sfx] + 5 * math.cos(w - w16 - 1.2)
            p['toe_pitch' + sfx] = p['toe_pitch' + sfx] + 6 * math.cos(w - w16 - 1.8)
        return p
    C['Hover'] = Clip('Hover', 36, True, hover, tail_lag=0.0, wing_lag=0.10)
    H0 = C['Hover'].sample(0.0)

    # ------------------------------------------------------------ TakeOff
    W_TK = wing_gen(raise_=60, sweep=-14, pitch=4)
    W_DN2 = wing_gen(raise_=-26, sweep=22, pitch=-6, tilt=14)
    crouch = mod(I0, hip_pos=(0.10, -0.43, 0), hip_rot=(5, 0, 0), spine=(5, 0, 0), head_pos=(3.78, 2.74, 0), neck_arch=14, head_rot=(-9, 0, 0),
                 jaw=8, tail_elev=[-4, 0, 5, 8, 10, 12, 14, 16], tail_yaw=I0['tail_yaw'] * 0.4, ribs=1.06)
    crouch2 = mod(crouch, hip_pos=(0.09, -0.46, 0), head_pos=(3.76, 2.70, 0), hip_rot=(4, 0, 0))
    rise = mod(H0, hip_pos=(0.10, 0.34, 0), hip_rot=(34, 0, 0))
    rise['head_pos'] = H0['head_pos'] + np.array((0.10, 0.22, 0))
    push = mod(Hb, hip_pos=(0.16, 0.30, 0), hip_rot=(33, 0, 0), spine=(10, 0, 0), legfree_L=0, legfree_R=0, foot_pitch_L=64, foot_pitch_R=64,
               toe_pitch_L=0, toe_pitch_R=0, knee_L=I0['knee_L'], knee_R=I0['knee_R'], jaw=14, neck_arch=30)
    # the head is still on its way up at the push-off: the 'in' and 'out' eases on both sides then meet at one speed
    push['head_pos'] = lerp(crouch2['head_pos'], rise['head_pos'], 0.40)
    push['head_rot'] = lerp(crouch2['head_rot'], rise['head_rot'], 0.40)
    trail = mod(Hb, foot_pitch_L=62, foot_pitch_R=62, toe_pitch_L=-28, toe_pitch_R=-28)
    ft = rig.to_space(Hb, 'Hips', [(0.50, 0.62, 0.70), (0.50, 0.62, -0.70)])
    trail['footh_L'], trail['footh_R'] = ft[0], ft[1]
    tk_body = [(0, I0), (0.5, crouch, 'io'), (0.62, crouch2, 'io'), (0.85, push, 'in'), (1.25, rise, 'out'), (1.8, H0, 'io'), (2.0, H0)]
    tk_wing = [(0, I0), (0.30, wing_set(I0, lerp(I0['wingL'], W_TK, 0.55), 4)), (0.55, wing_set(I0, W_TK, 2)), (0.66, wing_set(I0, W_TK, 2)),
               (0.86, wing_set(I0, W_DN2, -14)), (1.04, wing_set(I0, W_F1, 24)), (1.24, wing_set(I0, W_UP, 4)),
               (1.48, wing_set(I0, W_DN, -12)), (1.62, wing_set(I0, W_F1, 22)), (1.75, wing_set(I0, W_F2, 14)), (1.86, H0), (1.90, H0),
               (2.0, H0), (2.3, H0)]
    tk_legs = [(0, I0), (0.85, push, 'lin'), (1.15, trail, 'io'), (1.74, H0, 'io'), (2.0, H0)]
    tk_tail = [(0, I0), (0.55, crouch, 'io'), (0.9, mod(H0, tail_elev=[-14, -16, -16, -13, -8, -3, 2, 6]), 'io'), (1.7, H0, 'io'), (2.0, H0)]

    def takeoff(t):
        return tracks(t, tk_body, wing=spline(t, tk_wing), legs=tk_legs, tail=tk_tail)
    C['TakeOff'] = Clip('TakeOff', 60, False, takeoff, tail_lag=0.025, wing_lag=0.09)

    # ------------------------------------------------------------ Land
    W_FL = wing_gen(raise_=40, sweep=30, pitch=40)
    W_BAL = wing_gen(raise_=18, sweep=38, pitch=58, hum=-4, fore=26, f1=-24, f2=-64, f3=-94)
    flare = mod(H0, hip_rot=(47, 0, 0), spine=(12, 0, 0), hip_pos=(-0.05, 0.12, 0), jaw=10)
    fr = rig.to_space(flare, 'Hips', [(0.95, 0.20, 0.82), (0.95, 0.20, -0.82)])
    flare = mod(flare, footh_L=fr[0], footh_R=fr[1], foot_pitch_L=52, foot_pitch_R=52, toe_pitch_L=12, toe_pitch_R=12)
    flare['head_pos'] = H0['head_pos'] + np.array((-0.25, 0.20, 0))
    # the flare is not a held pose: through its second half the body keeps sinking and the head keeps reaching down
    flare2 = mod(flare, hip_rot=(50, 0, 0), hip_pos=(-0.07, 0.07, 0), jaw=12)
    flare2['head_pos'] = flare['head_pos'] + np.array((0.12, -0.16, 0))
    flare2['head_rot'] = flare['head_rot'] + np.array((-5, 0, 0))
    fr2 = rig.to_space(flare2, 'Hips', [(0.97, 0.19, 0.82), (0.97, 0.19, -0.82)])
    flare2 = mod(flare2, footh_L=fr2[0], footh_R=fr2[1], toe_pitch_L=3, toe_pitch_R=3, foot_pitch_L=48, foot_pitch_R=48)
    touch = mod(I0, hip_rot=(36, 0, 0), spine=(10, 0, 0), hip_pos=(-0.04, 0.05, 0), head_pos=(2.75, 4.55, 0), neck_arch=46, head_rot=(-16, 0, 0),
                jaw=8, tail_elev=[-30, -36, -34, -28, -18, -8, 0, 6], tail_yaw=zero8)
    squash = mod(I0, hip_rot=(7, 0, 0), spine=(8, 0, 0), hip_pos=(0.16, -0.50, 0), head_pos=(3.70, 2.95, 0), neck_arch=20, head_rot=(-14, 0, 0),
                 jaw=6, tail_elev=[-28, -30, -24, -14, -6, 0, 2, 4], tail_yaw=zero8)
    rebound = mod(I0, hip_rot=(20, 0, 0), spine=(10, 0, 0), hip_pos=(-0.03, 0.05, 0), head_pos=(3.05, 4.28, 0), neck_arch=56, head_rot=(-30, 0, 0))
    l_set = mix(I0, rebound, -0.06)
    ld_body = [(0, H0), (0.45, flare), (0.9, flare2), (1.0, touch), (1.17, squash), (1.5, rebound), (1.76, l_set), (2.0, I0)]
    ld_wing = [(-0.3, H0), (0.0, H0), (0.40, wing_set(I0, W_FL, -6)), (0.9, wing_set(I0, W_FL, -10)), (1.18, wing_set(I0, W_BAL, 10)),
               (1.45, wing_set(I0, lerp(W_BAL, I0['wingL'], 0.6), 8)), (1.70, I0), (1.74, I0), (2.0, I0), (2.3, I0)]
    ld_legs = [(0, H0), (0.45, flare, 'io'), (0.9, flare2, 'io'), (1.0, I0, 'io'), (2.0, I0)]
    # the tail lifts back and up as a counterweight from the first frames, slaps down after the touchdown and whips up
    ld_tail = [(0, H0), (0.45, mod(H0, tail_elev=[-16, -14, -10, -5, 0, 5, 10, 14], tail_yaw=H0['tail_yaw'] * 0.5), 'io'),
               (0.95, mod(H0, tail_elev=[-10, -6, -1, 4, 9, 13, 17, 20], tail_yaw=zero8), 'io'),
               (1.14, mod(I0, tail_elev=[-34, -40, -40, -34, -24, -14, -6, 0], tail_yaw=I0['tail_yaw'] * 0.3), 'in'),
               (1.40, mod(I0, tail_elev=[-10, -8, -2, 6, 14, 20, 26, 30], tail_yaw=I0['tail_yaw'] * 0.6), 'out'), (1.74, I0, 'io'), (2.0, I0)]

    def land(t):
        return tracks(t, spline_t(t, ld_body), wing=spline(t, ld_wing), legs=ld_legs, tail=ld_tail)
    C['Land'] = Clip('Land', 60, False, land, tail_lag=0.03, wing_lag=0.09)

    # ------------------------------------------------------------ Dive (rev. polish, 23 Nov: the stoop)
    # D0: the body pitched 35 degrees down, the neck straight at the player, the jaw open 15 degrees, the legs tucked back
    # with the talons under the belly (as before: the head is the Ignite target and the game's dive reach is measured on
    # it). The wings are a falcon's stoop: the arms laid back along the flanks with the elbows toward the hips, the wrists
    # forward beside the chest, the fingers swept straight back, a narrow dart about 7 m across, slightly below the body
    # (it was a V standing up behind the back). Motion: the membranes shudder in the wind (the outer fingers about 6
    # degrees at 8 Hz, the two wings out of step), the hands steer a little against each other, the tail whips once a
    # loop with a quicker correction on top, the body trims its roll; the head stays steady.
    W_DV = wing_gen(raise_=-16, sweep=0, pitch=-4, hum=-60, fore=46, f1=-74, f2=-89, f3=-103)
    Db = mod(B, hip_rot=(-35, 0, 0), spine=(0, 0, 0), tail_free=1, tail_elev=35 + 0.5 * np.array(REST_TAIL_ELEV), tail_yaw=zero8,
             legfree_L=1, legfree_R=1, footh_L=(-0.50, 1.05, 0.52), footh_R=(-0.50, 1.05, -0.52), foot_pitch_L=8, foot_pitch_R=8,
             toe_pitch_L=-42, toe_pitch_R=-42, knee_L=(0.8, -0.6, 0.25), knee_R=(0.8, -0.6, -0.25), jaw=15, neck_arch=4, head_rot=(-13, 0, 0))
    nb = rig.neck_base(Db)
    Db['head_pos'] = np.array((nb[0] + 1.86 * math.cos(math.radians(-16)), nb[1] + 1.86 * math.sin(math.radians(-16)), 0.0))
    Db = wing_set(Db, W_DV, 4)

    def dive(t):
        p = dict(Db)
        w8 = TAU * 8 * t
        # the membranes shudder: the outer finger segments (curl) and the finger tips, 8 Hz with a 13 Hz flicker, out of step
        p['curlL'] = p['curlL'] + 6 * math.sin(w8) + 2 * math.sin(TAU * 13 * t + 0.4)
        p['curlR'] = p['curlR'] + 6 * math.sin(w8 + 2.1) + 2 * math.sin(TAU * 13 * t + 2.3)
        a, b = np.array(p['wingL']), np.array(p['wingR'])
        steer = 0.10 * math.sin(TAU * t + 0.3)                         # the hands trim against each other once a loop
        a[1] = a[1] + P(0, 0.02 * math.sin(w8 + 0.5) + steer * 0.5, 0)
        b[1] = b[1] + P(0, 0.02 * math.sin(w8 + 2.6) - steer * 0.5, 0)
        a[2:] = a[2:] + P(0, 0.07 * math.sin(w8 + 1.2) + steer, 0)
        b[2:] = b[2:] + P(0, 0.07 * math.sin(w8 + 3.3) - steer, 0)
        p['wingL'], p['wingR'] = a, b
        # the tail whips once a loop, a quicker correction on top, the wave running down the tail
        i = np.arange(8)
        p['tail_yaw'] = p['tail_yaw'] + (1.0 + 0.9 * i) * np.sin(TAU * t - i * 0.55) + 1.2 * np.sin(TAU * 3 * t - i * 0.7 + 0.8)
        p['tail_elev'] = p['tail_elev'] + 2.0 * np.sin(TAU * 2 * t - i * 0.45 + 0.3)
        # the body trims its roll and pitch; the head (the Ignite target) holds its place
        p['hip_rot'] = p['hip_rot'] + np.array((0.8 * math.sin(TAU * t + 1.0), 0.6 * math.sin(TAU * t + 2.0), 1.8 * math.sin(TAU * t) + 0.6 * math.sin(TAU * 3 * t + 0.4)))
        p['hip_pos'] = p['hip_pos'] + np.array((0, 0.015 * math.sin(TAU * 2 * t + 1.0), 0))
        p['jaw'] = p['jaw'] + 1.5 * math.sin(TAU * 4 * t)
        return p
    C['Dive'] = Clip('Dive', 30, True, dive, tail_lag=0.0, wing_lag=0.0)
    D0 = C['Dive'].sample(0.0)

    # ------------------------------------------------------------ Fly (polish, 23 Nov): forward flight
    # The body level (Hover stands at 40 degrees), the legs trailing back beside the tail with the talons closed, the tail
    # streaming straight back, the neck reaching forward with the head steady and looking ahead and a little down. One
    # beat a second: from the top (arms high and a little forward, the hand open) a strong downstroke through the level
    # to 26 degrees below it, ending down and back (the hand sweeps back at the bottom, the finger tips trailing up);
    # then the upstroke with the wing folded (the elbow and the wrist flexed, the fingers swept back, the span down to
    # about 60 %), the wrist leading up and forward, the hand opening again at the top. The body rises on the downstroke
    # and sinks on the upstroke (0.12 m) and noses up a little as the wings push; the neck cancels the bob. The game
    # plays it only in the air: like Dive it may reach under Root's ground plane (gate H6).
    Fb = mod(B, hip_rot=(-4, 0, 0), spine=(3, 0, 0), tail_free=1, tail_elev=[-11, -10, -8, -6, -4, -2, 0, 2], tail_yaw=zero8,
             legfree_L=1, legfree_R=1, foot_pitch_L=160, foot_pitch_R=160, toe_pitch_L=-165, toe_pitch_R=-165,
             knee_L=(0.2, -1.0, 0.5), knee_R=(0.2, -1.0, -0.5), jaw=6, neck_arch=16, head_rot=(-12, 0, 0))
    nb = rig.neck_base(Fb)
    Fb['head_pos'] = np.array((nb[0] + 1.68, nb[1] + 0.55, 0.0))
    ff = rig.to_space(Fb, 'Hips', [(-2.45, 1.55, 0.64), (-2.45, 1.55, -0.64)])     # nearly straight, beside the tail
    Fb['footh_L'], Fb['footh_R'] = ff[0], ff[1]
    FT = -4.0           # the stroke plane: the raised wing a little behind the shoulder, the lowered one a little ahead
    F_TOP = wing_gen(raise_=50, sweep=6, pitch=10, hum=-12, fore=22, f1=-14, f2=-56, f3=-86, tilt=FT)
    F_MID = wing_gen(raise_=12, sweep=-1, pitch=4, hum=-10, fore=24, f1=-17, f2=-60, f3=-89, tilt=FT)
    F_BOT = wing_gen(raise_=-26, sweep=-12, pitch=-8, hum=-14, fore=28, f1=-24, f2=-66, f3=-95, tilt=FT)
    F_UP1 = wing_gen(raise_=-12, sweep=-14, pitch=16, hum=-40, fore=56, f1=-62, f2=-96, f3=-116, tilt=FT)
    F_UP2 = wing_gen(raise_=22, sweep=-6, pitch=18, hum=-32, fore=50, f1=-50, f2=-88, f3=-110, tilt=FT)
    F_UP3 = wing_gen(raise_=42, sweep=3, pitch=14, hum=-18, fore=30, f1=-24, f2=-66, f3=-95, tilt=FT)
    fly_w = [(0.0, wing_set(Fb, F_TOP, 6)), (0.20, wing_set(Fb, F_MID, -12)), (0.40, wing_set(Fb, F_BOT, -8)),
             (0.56, wing_set(Fb, F_UP1, 24)), (0.72, wing_set(Fb, F_UP2, 20)), (0.88, wing_set(Fb, F_UP3, 12)), (1.0, wing_set(Fb, F_TOP, 6))]

    def fly(t):
        p = tracks(t, Fb, wing=spline(t, fly_w, 1.0))
        w = TAU * t
        i = np.arange(8)
        p['hip_pos'] = p['hip_pos'] + np.array((0.02 * math.cos(w - 2.0), 0.06 * math.cos(w - TAU * 0.45), 0))
        p['hip_rot'] = p['hip_rot'] + np.array((1.6 * math.cos(w - TAU * 0.30), 0, 0))
        p['head_pos'] = p['head_pos'] + np.array((0, 0.012 * math.cos(w - TAU * 0.45 - 0.9), 0))
        p['head_rot'] = p['head_rot'] + np.array((-1.0 * math.cos(w - TAU * 0.30), 0, 0))
        p['tail_elev'] = p['tail_elev'] + 3.5 * np.cos(w - TAU * 0.55 - i * 0.45)
        p['tail_yaw'] = p['tail_yaw'] + (0.5 + 0.35 * i) * np.sin(w - i * 0.5)
        p['jaw'] = p['jaw'] + 1.5 * math.sin(w + 0.4)
        for sfx in ('_L', '_R'):
            p['foot_pitch' + sfx] = p['foot_pitch' + sfx] + 4 * math.cos(w - 2.2)
        return p
    C['Fly'] = Clip('Fly', 30, True, fly, tail_lag=0.03, wing_lag=0.08)

    # ------------------------------------------------------------ Glide (polish, 23 Nov)
    # Fly's body with the wings spread nearly flat (6 degrees of dihedral) and swept back 13 degrees, held for 2.5 s: the
    # fingers flex slowly, the trailing edge and the tips flutter, the body trims its roll and pitch, the tail swings in
    # a slow S. The game plays it for a glide down (the land-back) and the prologue's crossing.
    def glide(t):
        w = TAU * t / 2.5
        i = np.arange(8)
        r = 3.0 * math.sin(w)                      # the wings rise and fall a little, out of step
        q = wing_set(Fb, wing_gen(raise_=6 + r, sweep=-13 + 1.5 * math.sin(w + 1.2), pitch=5 + 1.5 * math.sin(2 * w),
                                  hum=-12, fore=24, f1=-19 + 3 * math.sin(2 * w + 0.5), f2=-61 + 4 * math.sin(2 * w + 0.9),
                                  f3=-91 + 4 * math.sin(2 * w + 1.3), tilt=FT),
                     -4 + 3 * math.sin(TAU * 6 * t / 2.5),
                     wr=wing_gen(raise_=6 - 0.6 * r, sweep=-13 + 1.5 * math.sin(w + 2.4), pitch=5 + 1.5 * math.sin(2 * w + 1.0),
                                 hum=-12, fore=24, f1=-19 + 3 * math.sin(2 * w + 1.5), f2=-61 + 4 * math.sin(2 * w + 1.9),
                                 f3=-91 + 4 * math.sin(2 * w + 2.3), tilt=FT),
                     curl_r=-4 + 3 * math.sin(TAU * 6 * t / 2.5 + 1.7))
        p = dict(q)
        fl = 0.05 * math.sin(TAU * 10 * t / 2.5)
        p = wing_shift(p, (0, 0, 0), (0, fl, 0))
        p['hip_rot'] = p['hip_rot'] + np.array((1.2 * math.sin(2 * w + 0.6), 0.8 * math.sin(w + 2.0), 2.5 * math.sin(w + 0.3)))
        p['hip_pos'] = p['hip_pos'] + np.array((0, 0.03 * math.sin(2 * w), 0))
        p['head_pos'] = p['head_pos'] + np.array((0, 0.02 * math.sin(2 * w + 1.4), 0.04 * math.sin(w + 0.8)))
        p['head_rot'] = p['head_rot'] + np.array((1.5 * math.sin(2 * w + 0.2), 3 * math.sin(w + 0.8), -1.5 * math.sin(w + 0.3)))
        p['tail_yaw'] = p['tail_yaw'] + (1.0 + 0.6 * i) * np.sin(w - i * 0.4)
        p['tail_elev'] = p['tail_elev'] + 2.0 * np.sin(2 * w - i * 0.4 + 0.5)
        return p
    C['Glide'] = Clip('Glide', 75, True, glide, tail_lag=0.03, wing_lag=0.0)

    # ------------------------------------------------------------ X0: the Downed pose (game spec 5.4, 6.8)
    # Prone and level, the keel on the ground, legs folded under the wings like a sitting bird, wings flat and low.
    # The portcullis' rail comes to rest across the shoulders, 1.9 m in front of Root, 2.2 m above the floor: between
    # f 1.4 and 2.4 the back is level just under that, and the dorsal spikes there lie flat (the Crest bone). The
    # ribcage sags onto the ground (ribs_sag). The neck hangs from the shoulders down to the head on the ground.
    Xb = mod(B, hip_pos=X0_HIP, hip_rot=(0, 0, 0), spine=(0, 0, 0), crest=1.0, ribs_sag=X0_SAG, ribs=1.03, wing_floor=1.0,
             tail_elev=[-60] * 8, tail_yaw=[6, 14, 22, 22, 12, -4, -16, -24],
             head_pos=(4.04, 0.40, -0.14), neck_arch=-12, neck_shape=0.55, head_rot=(4, -9, 14), jaw=8,
             footw_L=(1.02, 0.10, 0.98), footw_R=(0.96, 0.10, -0.94), foot_pitch_L=24, foot_pitch_R=22, foot_yaw_L=16, foot_yaw_R=12,
             knee_L=(1.0, 0.0, 0.40), knee_R=(1.0, 0.0, -0.36))
    xl = rig.wing_reach(Xb, (1.50, 0.26, 3.42), [(0.95, 0.14, 6.50), (-0.65, 0.14, 5.45), (-1.35, 0.16, 3.95)], pole_fus=(-1.0, 0.25, 0.0), sg=1)
    xr = rig.wing_reach(Xb, (1.60, 0.26, -3.26), [(1.40, 0.14, -6.25), (-0.25, 0.14, -5.60), (-1.20, 0.16, -4.20)], pole_fus=(-1.0, 0.25, 0.0), sg=-1)
    Xb = wing_set(Xb, xl, 2, wr=xr)
    rig.solve_body(Xb)
    rig.pin_ref = (rig._pre('Chest')[:3, 3].copy(), rig.M['Chest'][:3, :3].copy())
    Xp = mod(Xb, pin=1.0)                                # the same pose with the chest held: Downed and Death start here

    def heave_pose(base, k, kh, wrist_up, tail_up, jaw, throat):
        """The dragon strains against the portcullis: the rump pushes up (the hips swing about the held chest), the neck
        lifts the head, the wrists press down and rise, the tail tip lifts. k: body, kh: head (0..1)."""
        p = mod(base, hip_rot=base['hip_rot'] + np.array((-8.0 * k, 0, 1.5 * k)), spine=base['spine'] + np.array((5.0 * k, 0, 0)),
                jaw=jaw, throat=throat, ribs=1.03 + 0.05 * k, neck_arch=base['neck_arch'] + 30 * kh, neck_shape=base['neck_shape'] * (1 - 0.6 * kh),
                head_pos=base['head_pos'] + np.array((-0.22 * kh, 0.50 * kh, 0.06 * kh)),
                head_rot=base['head_rot'] + np.array((15 * kh, 5 * kh, -8 * kh)),
                tail_elev=np.array([-60, -50, -25, 5, 25, 42, 55, 62]) * tail_up + np.array([-60.0] * 8) * (1 - tail_up),
                footw_L=base['footw_L'] + np.array((-0.14 * k, 0, 0.03 * k)), footw_R=base['footw_R'] + np.array((-0.10 * k, 0, -0.03 * k)))
        a, b = np.array(p['wingL']), np.array(p['wingR'])
        for arr in (a, b):
            arr[0] = arr[0] + P(0, 0.30 * wrist_up, 0)
            arr[1] = arr[1] + P(-0.1 * wrist_up, 1.0 * wrist_up, -0.25 * wrist_up)
            arr[2:] = arr[2:] + P(-0.1 * wrist_up, 0.95 * wrist_up, -0.25 * wrist_up)
        p['wingL'], p['wingR'] = a, b
        return p

    # Downed: one heave per loop. It strains to lift its head, the throat swells as if for a last breath, then it sags.
    dn_up = heave_pose(Xp, 0.55, 1.0, 0.16, 0.45, 20, 0.085)
    dn_hold = mod(dn_up, head_pos=dn_up['head_pos'] + np.array((0.03, -0.06, -0.03)), jaw=24, throat=0.10,
                  head_rot=dn_up['head_rot'] + np.array((-3, -3, 2)), hip_rot=dn_up['hip_rot'] + np.array((1.0, 0, 0)))
    dn_sag = mod(Xp, jaw=13, head_rot=Xp['head_rot'] + np.array((3, 0, 2)), ribs=0.99, throat=0.0)
    dn_b = mod(Xp, jaw=10, head_pos=Xp['head_pos'] + np.array((0, 0.05, 0)), head_rot=Xp['head_rot'] + np.array((-2, 0, 0)), ribs=1.0)
    dn_keys = [(0.0, Xp), (0.3, mod(Xp, ribs=1.05, jaw=9), 'io'), (1.5, dn_up, 'io2'), (1.95, dn_hold, 'io'), (2.26, dn_sag, 'in'),
               (2.40, dn_b, 'out'), (2.56, mod(Xp, jaw=9, ribs=1.01), 'in'), (3.0, Xp, 'io')]

    def downed(t):
        p = dict(seq(t, dn_keys))
        w = TAU * t / 3.0
        k = bump(t, 0.9, 1.5, 2.2)                                     # trembling at the top of the heave
        tr = math.sin(TAU * 7 * t)
        p['head_rot'] = p['head_rot'] + np.array((0.9 * tr * k, 0.5 * math.sin(TAU * 7 * t + 1.1) * k, 0))
        p['head_pos'] = p['head_pos'] + np.array((0, 0.012 * tr * k, 0))
        p['jaw'] = p['jaw'] + 1.2 * math.sin(TAU * 7 * t + 0.6) * k
        p = alive(p, t, 3.0, 0.8)
        p['ribs'] = p['ribs'] + 0.012 * math.sin(2 * w + 0.3)
        sc = bump(t, 0.5, 1.0, 1.7)                                    # one wing finger scrapes
        a = np.array(p['wingL'])
        a[2] = a[2] + P(-0.22 * sc, 0.0, -0.10 * sc)
        p['wingL'] = a
        return p
    C['Downed'] = Clip('Downed', 90, True, downed, tail_lag=0.0, wing_lag=0.0)
    X0 = C['Downed'].sample(0.0)
    Xf = X0                                                            # the crash ends in X0 with the chest held
    Xu = mod(X0, pin=0.0)                                              # the same numbers with the chest free: impact, bounce

    # ------------------------------------------------------------ Crash
    nbd = rig.neck_base(D0)
    blind = mod(D0, hip_rot=(-24, 0, 20), spine=(6, 4, 0), jaw=35, neck_arch=30, head_rot=(18, 40, 12))
    blind['head_pos'] = np.array((nbd[0] + 1.25, nbd[1] + 0.95, 0.55))
    blind = wing_set(blind, wing_gen(raise_=42, sweep=22, pitch=30), -12, wr=wing_gen(raise_=14, sweep=4, pitch=10, hum=-30, fore=36, f1=-45, f2=-80, f3=-104), curl_r=14)
    # the legs kick forward and down; the knee pole points forward and up so the leg never passes through its own pole
    # (it did: the knee jumped 1.8 m in one frame)
    kick = rig.to_space(blind, 'Hips', [(1.05, 0.95, 0.8), (0.8, 0.75, -0.8)])
    blind = mod(blind, footh_L=kick[0], footh_R=kick[1], toe_pitch_L=10, toe_pitch_R=-10, foot_pitch_L=40, foot_pitch_R=30,
                knee_L=(1.0, 0.45, 0.3), knee_R=(1.0, 0.45, -0.3),
                tail_elev=45 + 0.5 * np.array(REST_TAIL_ELEV), tail_yaw=[-3, -8, -12, -14, -12, -8, -2, 4])
    # the chest hits first, nose down and rolled to its right; the body floor in the solver keeps the keel on the ground
    impact = mod(Xu, hip_pos=Xu['hip_pos'] + np.array((-0.22, 0.32, 0.05)), hip_rot=(-13, 0, 12), spine=(-1, 0, 0), jaw=28, neck_arch=18, neck_shape=0,
                 head_rot=(-2, 22, 14), tail_free=0, crest=0.0, ribs_sag=0.0, ribs=1.0,
                 tail_elev=[22, 36, 50, 62, 72, 80, 86, 90], tail_yaw=[-2, -5, -8, -9, -8, -5, 0, 4])
    nbi = rig.neck_base(impact)
    impact['head_pos'] = np.array((nbi[0] + 1.55, nbi[1] + 0.20, 0.30))
    bounce = mod(Xu, hip_pos=Xu['hip_pos'] + np.array((-0.10, 0.36, 0.02)), hip_rot=(-5, 0, 5), jaw=20, neck_arch=-6, neck_shape=0.3, head_rot=(-20, 6, 16),
                 crest=0.3, ribs_sag=0.0, ribs=0.98)
    nbb = rig.neck_base(bounce)
    bounce['head_pos'] = np.array((nbb[0] + 1.62, nbb[1] - 0.45, 0.05))
    slap = mod(Xf, jaw=14, head_rot=(9, -4, 22))
    hop = mod(Xf, jaw=16, neck_arch=-20, head_rot=(-6, -6, 24))
    hop['head_pos'] = Xf['head_pos'] + np.array((-0.03, 0.30, 0.02))
    lift = mod(Xf, jaw=14, neck_arch=8, neck_shape=0.3, head_rot=(10, 2, 16))
    lift['head_pos'] = Xf['head_pos'] + np.array((-0.14, 0.50, 0.08))
    drop = mod(Xf, jaw=11, head_pos=Xf['head_pos'] + np.array((0, 0.04, 0)), head_rot=Xf['head_rot'] + np.array((-2, 0, 1)))
    cr_body = [(0, D0), (0.30, blind, 'strike'), (0.36, mix(blind, impact, 0.04)), (0.5, impact, 'in'), (0.7, bounce, 'out'), (0.86, slap, 'in'),
               (1.0, hop, 'out'), (1.14, Xf, 'in'), (1.3, mod(Xf, ribs=1.06), 'io'), (1.55, lift, 'io'), (1.66, mod(lift, jaw=17), 'io'),
               (1.84, Xf, 'in'), (1.93, drop, 'out'), (2.05, Xf, 'in'), (2.4, Xf, 'io')]
    spl_l = rig.wing_reach(impact, (1.9, 0.9, 3.2), [(2.2, 0.5, 6.3), (0.3, 1.3, 5.9), (-1.0, 1.6, 4.4)], pole_fus=(0, 1, 0.2), sg=1)
    spl_r = rig.wing_reach(impact, (1.5, 0.30, -3.2), [(1.6, 0.20, -6.2), (-0.4, 0.5, -5.6), (-1.5, 0.8, -4.1)], pole_fus=(-0.6, 0.6, -0.2), sg=-1)
    up_l = rig.wing_reach(bounce, (1.5, 0.75, 3.5), [(1.2, 0.55, 6.7), (-0.8, 0.9, 5.8), (-1.8, 1.0, 4.3)], pole_fus=(-0.6, 0.6, 0.2), sg=1)
    up_r = rig.wing_reach(bounce, (1.5, 0.55, -3.4), [(1.4, 0.45, -6.4), (-0.6, 0.7, -5.7), (-1.7, 0.8, -4.2)], pole_fus=(-0.6, 0.6, -0.2), sg=-1)
    cr_wing = [(0, D0), (0.30, blind, 'strike'), (0.36, blind), (0.56, wing_set(Xf, spl_l, -8, wr=spl_r, curl_r=4), 'in'),
               (0.78, wing_set(Xf, up_l, 8, wr=up_r), 'out'), (1.16, Xf, 'in'), (1.3, Xf), (1.6, wing_shift(Xf, (0, 0.10, 0), (0, 0.05, 0), (0, 0.08, 0)), 'io'),
               (1.95, Xf, 'io'), (2.4, Xf)]
    l_hit = mod(Xu, footw_L=Xu['footw_L'] + np.array((-0.25, 0.34, 0.10)), footw_R=Xu['footw_R'] + np.array((-0.20, 0.26, -0.08)),
                toe_pitch_L=14, toe_pitch_R=10)
    cr_legs = [(0, D0), (0.30, blind, 'strike'), (0.5, l_hit, 'io'), (0.64, Xf, 'in'), (2.4, Xf)]
    # the tail keeps going when the body stops: it whips up past the vertical, topples to the dragon's left and is down
    # by 1.0 s, then its tip bounces once
    t_over = mod(Xf, tail_free=0, tail_elev=[30, 50, 70, 88, 100, 108, 112, 114], tail_yaw=[0, 2, 6, 10, 14, 18, 20, 22])
    t_fall = mod(Xf, tail_free=0, tail_elev=[8, 18, 30, 42, 52, 58, 62, 64], tail_yaw=[8, 18, 30, 40, 46, 48, 46, 44])
    t_hop = mod(Xf, tail_elev=[-60, -60, -60, -40, -10, 12, 26, 34])
    cr_tail = [(0, D0), (0.30, blind, 'io'), (0.5, impact, 'io'), (0.64, t_over, 'out'), (0.80, t_fall, 'in'), (0.90, Xf, 'in'),
               (1.02, t_hop, 'out'), (1.16, Xf, 'in'), (2.4, Xf)]

    def crash(t):
        p = tracks(t, cr_body, wing=cr_wing, legs=cr_legs, tail=cr_tail)
        if t > 1.16:                                                   # at rest it still breathes and the tail drifts
            p = alive(p, t - 1.16, 2.48, 0.7 * bump(t, 1.16, 1.6, 2.4))
        return p
    C['Crash'] = Clip('Crash', 72, False, crash, tail_lag=0.02, wing_lag=0.07)

    # ------------------------------------------------------------ Death
    # The rail lies on the shoulders: Chest and both WingShoulder bones are held (pin). The rump, the tail, the wrists,
    # the neck and the head strain against it, weaker each time; then the head drops and the last breath goes out.
    def heave(k):
        return heave_pose(X0, k, k, k, k, 8 + 32 * k, 0.03 * k)

    def xj(jaw, lift=0.0, **kw):
        return mod(X0, jaw=jaw, head_pos=X0['head_pos'] + np.array((-0.3 * lift, lift, 0)),
                   head_rot=X0['head_rot'] + np.array(((jaw - 8) * 0.5 + 20 * lift, 0, 0)), **kw)
    dead = xj(6, ribs=0.94, ribs_sag=X0_SAG + 0.03)
    sag = mod(dead, ribs=1.02, jaw=12, head_rot=dead['head_rot'] + np.array((5, 0, 0)))
    d_keys = [(0, X0), (0.14, heave(1.0), 'strike'), (0.25, mod(heave(0.95), jaw=38), 'io'), (0.45, xj(14, 0.16), 'io'), (0.62, heave(0.62), 'io'),
              (0.72, heave(0.58), 'io'), (0.92, xj(12, 0.08), 'io'), (1.12, heave(0.34), 'io'), (1.22, heave(0.30), 'io'),
              (1.6, xj(12, 0.14, ribs=1.05), 'io'), (2.3, sag, 'in'), (2.42, mod(sag, head_pos=sag['head_pos'] + np.array((0, 0.06, 0)),
                                                                             head_rot=sag['head_rot'] + np.array((3, 0, -2)), jaw=9), 'out'),
              (2.56, sag, 'in'), (3.05, dead, 'io'), (3.6, dead)]

    def death(t):
        p = dict(seq(t, d_keys))
        if 1.6 < t < 2.3:
            # the head hangs a moment, then drops
            k = float(smooth((t - 1.6) / 0.25)) * (1 - float(smooth((t - 2.05) / 0.25)))
            p['head_rot'] = p['head_rot'] + np.array((7 * k, 0, -4 * k))
            p['head_pos'] = p['head_pos'] + np.array((0, 0.10 * k, 0))
        tw = bump(t, 2.82, 2.9, 3.05)
        p['tail_yaw'] = p['tail_yaw'] + np.array([0, 0, 0, 0, 0, 3, 8, 14]) * tw
        p = alive(p, t, 3.0, 0.7 * float(smooth(t / 0.3)) * (1 - float(smooth((t - 1.6) / 1.3))))
        return p
    C['Death'] = Clip('Death', 108, False, death, tail_lag=0.03, wing_lag=0.0)       # wings flat on the ground: no lag, or the tips dip

    return C, dict(I0=I0, St=St, H0=H0, D0=D0, X0=X0)


CHANNELS = [('location', 3), ('rotation_quaternion', 4), ('scale', 3)]


def bake_clip(arm, rig, clip, report):
    """Sample the clip on every frame, write one action. Returns the action."""
    n = clip.frames + 1
    names = rig.names
    data = {b: (np.zeros((n, 3)), np.zeros((n, 4)), np.ones((n, 3))) for b in names}
    stats = dict(ball_drift=0.0, ball_z=[9.0, -9.0], width=0.0, tip_min=9.0, head=[])
    ball0 = None
    for fr in range(n):
        p = clip.sample(fr / FPS)
        basis = rig.solve(p)
        for b in names:
            loc, q, sc = basis_to_channels(basis, b)
            L, Q, Sc = data[b]
            L[fr] = loc
            if fr > 0 and float(np.dot(Q[fr - 1], q)) < 0:
                q = -q
            Q[fr] = q
            Sc[fr] = sc
        j = rig.joints()
        balls = np.array([j['ball_L'], j['ball_R']])
        if ball0 is None:
            ball0 = balls.copy()
        stats['ball_drift'] = max(stats['ball_drift'], float(np.abs(balls - ball0).max()))
        stats['ball_z'] = [min(stats['ball_z'][0], float(balls[:, 2].min())), max(stats['ball_z'][1], float(balls[:, 2].max()))]
        xs = [abs(j[k][0]) for k in j if k.startswith(('tip', 'wrist', 'elbow'))]
        stats['width'] = max(stats['width'], 2 * max(xs))
        stats['tip_min'] = min(stats['tip_min'], min(j[k][2] for k in j if k.startswith(('tip', 'wrist'))))
        stats['head'].append(j['head'])
    if clip.loop:
        for b in names:
            for arr in data[b]:
                arr[-1] = arr[0]
    report[clip.name] = stats
    act = bpy.data.actions.new(clip.name)
    act.use_fake_user = True
    slot = act.slots.new('OBJECT', 'Dragon')
    layer = act.layers.new('Layer')
    strip = layer.strips.new(type='KEYFRAME')
    bag = strip.channelbag(slot, ensure=True)
    frames = np.arange(n, dtype=np.float32)
    co = np.empty(n * 2, np.float32)
    co[0::2] = frames
    for b in names:
        L, Q, Sc = data[b]
        for (path, cnt), arr in zip(CHANNELS, (L, Q, Sc)):
            if path == 'location' and b not in ('Hips', 'Throat', 'Root', 'Ribs', 'Crest'):
                continue
            if path == 'scale' and b not in ('Ribs', 'Root'):
                continue
            for i in range(cnt):
                fc = bag.fcurves.new('pose.bones["%s"].%s' % (b, path), index=i, group_name=b)
                fc.keyframe_points.add(n)
                co[1::2] = arr[:, i]
                fc.keyframe_points.foreach_set('co', co)
                fc.keyframe_points.foreach_set('interpolation', np.full(n, 1, np.int32))
                fc.update()
    return act


def bake_all(arm, ctx):
    rig = Rig(arm)
    clips, poses = make_clips(rig)
    if arm.animation_data is None:
        arm.animation_data_create()
    report = {}
    out = []
    for name, frames, loop in S.CLIPS:
        if name not in clips:
            continue
        bake_clip(arm, rig, clips[name], report)
        out.append(name)
    arm.animation_data.action = None
    ctx.info['clip_report'] = report
    ctx.info['clip_objs'] = clips
    return out
