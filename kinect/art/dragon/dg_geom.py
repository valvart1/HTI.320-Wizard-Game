# Geometry of the dragon: parametric lofts with analytic UVs (island-local) and analytic weights.
# Nothing here touches bpy: parts are plain lists, turned into Blender meshes by build_dragon.py.
import math
import numpy as np
from dg_common import (P, norm, lerp, smooth, sstep, gauss, catmull, arclen, sample_rows, rot_axis, frame_from, hash2)
import dg_spec as S

X_AXIS = np.array((1.0, 0.0, 0.0))
Z_AXIS = np.array((0.0, 0.0, 1.0))


class Part:
    """A bag of vertices (with weights) and faces (with island-local UVs)."""

    def __init__(self, name, mat=0, smooth=True, group='misc'):
        self.name, self.mat, self.smooth, self.group = name, mat, smooth, group
        self.v, self.w, self.f, self.uv, self.isl = [], [], [], [], []

    def add_v(self, p, w):
        self.v.append(np.asarray(p, dtype=float))
        self.w.append(dict(w))
        return len(self.v) - 1

    def add_f(self, idx, uvs, island):
        self.f.append(tuple(int(i) for i in idx))
        self.uv.append([tuple(map(float, t)) for t in uvs])
        self.isl.append(island)

    def tri_auto(self, i0, i1, i2, out_dir, uvs, island):
        """Add a triangle wound so that its normal points along out_dir."""
        a, b, c = self.v[i0], self.v[i1], self.v[i2]
        if float(np.dot(np.cross(b - a, c - a), out_dir)) < 0:
            self.add_f((i0, i2, i1), (uvs[0], uvs[2], uvs[1]), island)
        else:
            self.add_f((i0, i1, i2), uvs, island)

    def tris(self):
        return sum(len(f) - 2 for f in self.f)

    def mirrored(self, name=None):
        m = Part(name or self.name.replace('_L', '_R'), self.mat, self.smooth, self.group)
        for p, w in zip(self.v, self.w):
            m.add_v((-p[0], p[1], p[2]), {swap_lr(k): val for k, val in w.items()})
        for f, uv, isl in zip(self.f, self.uv, self.isl):
            m.add_f(f[::-1], uv[::-1], isl.replace('_L', '_R'))
        return m


def swap_lr(name):
    if name.endswith('_L'):
        return name[:-2] + '_R'
    if name.endswith('_R'):
        return name[:-2] + '_L'
    return name


def blend_w(*pairs):
    """Blend weight dicts: pairs of (dict, factor)."""
    out = {}
    for d, f in pairs:
        if f <= 1e-6:
            continue
        for k, v in d.items():
            out[k] = out.get(k, 0.0) + v * f
    return out


def chain_weights(s, joints, bones, widths):
    """Non-overlapping blend zones: at most two bones. joints[i] is where bones[i] -> bones[i+1]."""
    k = 0
    while k < len(joints) and s > joints[k] + widths[k] * 0.5:
        k += 1
    # s is before the end of zone k (or after all zones)
    if k < len(joints) and s > joints[k] - widths[k] * 0.5:
        t = float(smooth((s - joints[k]) / widths[k] + 0.5))
        return {bones[k]: 1.0 - t, bones[k + 1]: t}
    return {bones[k]: 1.0}


# ---------------------------------------------------------------- generic builders

def tube(part, C, E1, E2, offs, lvals, island, ring_w, closed=True, flip=None, avals=None):
    """Loft. C, E1, E2: (M,3); offs: (M,n,2) offsets along E1/E2; ring_w: per ring a dict or a list of n dicts.
    Returns the (M,n) vertex index grid."""
    C, E1, E2, offs = (np.asarray(a, dtype=float) for a in (C, E1, E2, offs))
    M, n, _ = offs.shape
    pts = C[:, None, :] + E1[:, None, :] * offs[:, :, 0:1] + E2[:, None, :] * offs[:, :, 1:2]
    base = len(part.v)
    for i in range(M):
        rw = ring_w[i]
        for k in range(n):
            part.add_v(pts[i, k], rw if isinstance(rw, dict) else rw[k])
    idx = base + np.arange(M * n).reshape(M, n)
    nk = n if closed else n - 1
    if avals is None:
        avals = np.linspace(0, 1, n + 1) if closed else np.linspace(0, 1, n)
    if flip is None:
        acc = 0.0
        for i in range(0, M - 1, max(1, (M - 1) // 6)):
            for k in range(0, nk, max(1, nk // 6)):
                k2 = (k + 1) % n
                nrm = np.cross(pts[i, k2] - pts[i, k], pts[i + 1, k] - pts[i, k])
                acc += float(np.dot(nrm, pts[i, k] - C[i]))
        flip = acc < 0
    for i in range(M - 1):
        for k in range(nk):
            k2 = (k + 1) % n
            q = (idx[i, k], idx[i, k2], idx[i + 1, k2], idx[i + 1, k])
            uv = ((avals[k], lvals[i]), (avals[k + 1], lvals[i]), (avals[k + 1], lvals[i + 1]), (avals[k], lvals[i + 1]))
            if flip:
                q, uv = q[::-1], uv[::-1]
            part.add_f(q, uv, island)
    return idx


def cap_fan(part, ring, point, w, island, avals, l_ring, l_cap, out_dir):
    """Close a ring of vertex indices with a fan to a point."""
    c = part.add_v(point, w)
    n = len(ring)
    for k in range(n):
        k2 = (k + 1) % n
        am = 0.5 * (avals[k] + avals[k + 1])
        part.tri_auto(ring[k], ring[k2], c, out_dir, ((avals[k], l_ring), (avals[k + 1], l_ring), (am, l_cap)), island)
    return c


def path_frames(path, ref):
    """Tangents and a pair of perpendicular axes along a polyline. e1 = side (perpendicular to ref and tangent)."""
    path = np.asarray(path, dtype=float)
    T = np.gradient(path, axis=0)
    T = T / np.maximum(np.linalg.norm(T, axis=1, keepdims=True), 1e-12)
    E1, E2 = [], []
    for t in T:
        e1 = np.cross(t, ref)
        if np.linalg.norm(e1) < 1e-6:
            e1 = np.cross(t, (0.3, 0.9, 0.2))
        e1 = norm(e1)
        E1.append(e1)
        E2.append(norm(np.cross(e1, t)))
    return T, np.array(E1), np.array(E2)


def cone(part, path, radii, n, island, w, ref=Z_AXIS, tip=True, jag=0.0, seed=0, l0=0.0, l1=1.0, phase=0.5):
    """Tapered curved cone (horns, spikes, claws, teeth). path: (K,3) centres, the last one is the tip if tip=True.
    radii: (K,) or (K,2). e2 is the direction closest to ref."""
    path = np.asarray(path, dtype=float)
    radii = np.asarray(radii, dtype=float)
    if radii.ndim == 1:
        radii = np.stack([radii, radii], axis=1)
    K = len(path)
    T, E1, E2 = path_frames(path, ref)
    L = arclen(path)
    lv = l0 + (l1 - l0) * L / max(L[-1], 1e-9)
    m = K - 1 if tip else K
    ang = 2 * math.pi * (np.arange(n) + phase) / n
    offs = np.zeros((m, n, 2))
    for i in range(m):
        offs[i, :, 0] = radii[i, 0] * np.cos(ang)
        offs[i, :, 1] = radii[i, 1] * np.sin(ang)
    ws = [w] * K if isinstance(w, dict) else list(w)      # one weight dict per path point (the last one is the tip's)
    if len(ws) < K:
        ws = ws + [ws[-1]] * (K - len(ws))
    idx = tube(part, path[:m], E1[:m], E2[:m], offs, lv[:m], island, ws[:m])
    av = np.linspace(0, 1, n + 1)
    if tip:
        cap_fan(part, list(idx[-1]), path[-1], ws[K - 1], island, av, lv[m - 1], lv[-1], T[-1])
    elif jag > 0:
        # broken end: push alternate rim vertices along the axis and close with a sunken centre
        for k in range(n):
            j = (hash2(k, 7, seed) - 0.3) * jag
            part.v[idx[-1, k]] = part.v[idx[-1, k]] + T[-1] * j
        cap_fan(part, list(idx[-1]), path[-1] - T[-1] * jag * 0.6, ws[-1], island, av, lv[-1], lv[-1], T[-1])
    return idx


def bezier(p0, p1, p2, n):
    t = np.linspace(0, 1, n)[:, None]
    return (1 - t) ** 2 * np.asarray(p0) + 2 * (1 - t) * t * np.asarray(p1) + t ** 2 * np.asarray(p2)


class Ctx:
    """What later builders, the rig, the textures and the sockets need to know."""

    def __init__(self):
        self.parts = []
        self.islands = {}       # name -> dict(w, h, kind, wrap, meta)
        self.sockets = {}       # name -> (bone, origin, z_dir, y_dir)
        self.plates = []        # (name, origin, rot3x3, Part)
        self.info = {}

    def island(self, name, w, h, kind, wrap=False, **meta):
        self.islands[name] = dict(w=int(w), h=int(h), kind=kind, wrap=wrap, meta=meta)

    def add(self, part):
        self.parts.append(part)
        return part


# ---------------------------------------------------------------- trunk

def trunk_section(phi, hw, hh, ridge, keel, tri, bflat):
    """Cross-section offsets (side, up) at angle phi (0 = dorsal, pi = ventral, + = the dragon's left)."""
    sn, cs = np.sin(phi), np.cos(phi)
    x0 = np.sign(sn) * np.abs(sn) ** 0.9
    z0 = np.sign(cs) * np.abs(cs) ** 0.9
    x = hw * x0 * (1.0 + tri * z0)
    z = hh * z0
    dphi = np.minimum(phi, 2 * math.pi - phi)
    z = z + ridge * np.exp(-(dphi / 0.30) ** 2)
    z = z - keel * np.exp(-((phi - math.pi) / 0.45) ** 2)
    zb = -hh * (1.0 - 0.45 * bflat)
    z = np.where(z < zb, zb + (z - zb) * 0.35, z)
    return x, z


def build_trunk(ctx):
    table = np.hstack([np.array(S.SPINE), np.array(S.SPINE_SHAPE)])
    NP = 16
    dense = catmull(table, NP)
    s = arclen(dense[:, :2])
    st_s = s[::NP]
    ring_s = []
    for i, n in enumerate(S.TRUNK_RINGS):
        ring_s += list(np.linspace(st_s[i], st_s[i + 1], n, endpoint=False))
    ring_s.append(st_s[-1])
    ring_s = np.array(ring_s)
    R = sample_rows(s, dense, ring_s)
    dfu = np.gradient(dense[:, :2], s, axis=0)
    Tfu = sample_rows(s, dfu, ring_s)
    Tfu = Tfu / np.linalg.norm(Tfu, axis=1, keepdims=True)
    # one extra ring pushed into the skull
    last = R[-1].copy()
    last[0] += Tfu[-1, 0] * 0.12
    last[1] += Tfu[-1, 1] * 0.12
    last[2] *= 0.8
    last[3] *= 0.8
    R = np.vstack([R, last])
    Tfu = np.vstack([Tfu, Tfu[-1]])
    ring_s = np.append(ring_s, ring_s[-1] + 0.12)
    M = len(R)
    n = S.TRUNK_AROUND
    phi = 2 * math.pi * np.arange(n) / n
    C = np.array([P(r[0], r[1]) for r in R])
    T = np.array([P(t[0], t[1]) for t in Tfu])
    E1 = np.tile(X_AXIS, (M, 1))
    E2 = np.array([P(-t[1], t[0]) for t in Tfu])
    offs = np.zeros((M, n, 2))
    for i in range(M):
        x, z = trunk_section(phi, *R[i, 2:8])
        offs[i, :, 0], offs[i, :, 1] = x, z

    # chain weights from the arclength coordinate of each bone head
    bone_head = {b[0]: b[2] for b in S.BONES}
    chain = S.SPINE_CHAIN
    joints = []
    for name in chain[:8]:                       # Tail8..Tail1: the joint toward the body is the bone's own head
        h = bone_head[name]
        joints.append(float(s[np.argmin((dense[:, 0] - h[0]) ** 2 + (dense[:, 1] - h[1]) ** 2)]))
    for name in chain[9:]:                       # Spine1.. Head: the joint is the head of the next bone
        h = bone_head[name]
        joints.append(float(s[np.argmin((dense[:, 0] - h[0]) ** 2 + (dense[:, 1] - h[1]) ** 2)]))
    seg = np.diff([0.0] + joints + [s[-1] + 0.4])
    widths = [0.85 * min(seg[i], seg[i + 1]) for i in range(len(joints))]

    def spine_w(sv):
        return chain_weights(sv, joints, chain, widths)

    ring_w = []
    for i in range(M):
        base = spine_w(ring_s[i])
        f = R[i, 0]
        row = []
        for k in range(n):
            w = dict(base)
            dv = abs(phi[k] - math.pi)                   # 0 at the belly line
            ribs = 0.62 * math.exp(-((f - 1.42) / 0.50) ** 2) * (0.25 + 0.75 * math.exp(-(dv / 1.9) ** 2))
            thro = 0.75 * math.exp(-((f - 2.72) / 0.26) ** 2) * math.exp(-(dv / 0.75) ** 2)
            if ribs > 0.02:
                w = blend_w((w, 1 - ribs), ({'Ribs': 1.0}, ribs))
            if thro > 0.02:
                w = blend_w((w, 1 - thro), ({'Throat': 1.0}, thro))
            row.append(w)
        ring_w.append(row)

    part = ctx.add(Part('Trunk', group='trunk'))
    # two UV islands: tail | torso + neck (the pattern is a function of arclength, so the split is invisible)
    i_split = sum(S.TRUNK_RINGS[:S.TAIL_ROOT_STATION])
    s_split = ring_s[i_split]
    l_tail = ring_s[:i_split + 1] / s_split
    l_main = (ring_s[i_split:] - s_split) / (ring_s[-1] - s_split)
    tube(part, C[:i_split + 1], E1[:i_split + 1], E2[:i_split + 1], offs[:i_split + 1], l_tail, 'tail', ring_w[:i_split + 1])
    # the second tube would duplicate the split ring: weld by reusing its vertices
    nv0 = len(part.v)
    tube(part, C[i_split:], E1[i_split:], E2[i_split:], offs[i_split:], l_main, 'trunk', ring_w[i_split:])
    weld = {nv0 + k: i_split * n + k for k in range(n)}
    part.f = [tuple(weld.get(i, i) for i in f) for f in part.f]
    # tail tip cap
    tipc = C[0] - T[0] * 0.05
    cap_fan(part, list(range(n)), tipc, ring_w[0][0], 'tail', np.linspace(0, 1, n + 1), 0.0, 0.0, -T[0])

    r_eff = 0.5 * (R[:, 2] + R[:, 3])
    circ = 2 * math.pi * r_eff * 0.97
    ctx.island('tail', 448, 920, 'trunk', wrap=True, s0=0.0, s1=float(s_split), s_tab=ring_s.tolist(), r_tab=r_eff.tolist(),
               f_tab=R[:, 0].tolist(), total=float(ring_s[-1]))
    ctx.island('trunk', 1024, 1104, 'trunk', wrap=True, s0=float(s_split), s1=float(ring_s[-1]), s_tab=ring_s.tolist(),
               r_tab=r_eff.tolist(), f_tab=R[:, 0].tolist(), total=float(ring_s[-1]))
    ctx.trunk = dict(s=ring_s, R=R, C=C, T=T, E2=E2, phi=phi, offs=offs, spine_w=spine_w, dense=dense, dense_s=s, part=part,
                     n=n, ring_w=ring_w)
    ctx.info['trunk_len'] = float(ring_s[-1])
    return part


def trunk_at(ctx, sv):
    """Centre, tangent, up axis and section parameters of the trunk at arclength sv."""
    t = ctx.trunk
    row = sample_rows(t['dense_s'], t['dense'], [sv])[0]
    dfu = np.gradient(t['dense'][:, :2], t['dense_s'], axis=0)
    tf = sample_rows(t['dense_s'], dfu, [sv])[0]
    tf = tf / np.linalg.norm(tf)
    return P(row[0], row[1]), P(tf[0], tf[1]), P(-tf[1], tf[0]), row


def build_dorsal(ctx):
    """One row of blade spikes from the back of the skull to the last tail joint, and the tail-end weapon."""
    t = ctx.trunk
    part = ctx.add(Part('Dorsal', group='spikes'))
    s_all, dense = t['dense_s'], t['dense']
    size_f = [(-3.9, 0.09), (-2.5, 0.17), (-0.4, 0.25), (0.2, 0.30), (1.0, 0.33), (1.55, 0.46), (2.15, 0.38), (2.5, 0.30),
              (3.0, 0.24), (3.5, 0.18)]
    sf = np.array(size_f)
    s_end = s_all[-1] - 0.10
    s_start = float(s_all[np.argmin(np.abs(dense[:, 0] + 3.90))])
    sv = s_end
    count = 0
    while sv > s_start:
        c, T, up, row = trunk_at(ctx, sv)
        size = float(np.interp(row[0], sf[:, 0], sf[:, 1]))
        size *= 0.9 + 0.2 * hash2(count, 3)
        top = row[3] + row[4] - 0.035
        base = c + up * top
        dirv = norm(up * math.cos(math.radians(32)) - T * math.sin(math.radians(32)))
        a = 0.5 * (0.10 + 0.42 * size)            # half-length along the body
        b = 0.028 + 0.035 * size                  # half-width
        path = [base, base + dirv * size * 0.5 - T * size * 0.03, base + dirv * size - T * size * 0.16]
        w = t['spine_w'](sv)
        # the spikes over the shoulders lean on the Crest bone: base on the back, tip fully on the bone, so one
        # translation of that bone lays them all flat (the prone pose under the portcullis)
        f0, f1, f2, f3 = S.CREST_F
        zone = float(smooth((row[0] - f0) / (f1 - f0))) * float(smooth((f3 - row[0]) / (f3 - f2)))
        k = zone * min(1.0, size / S.CREST_SIZE)
        if k > 0.02:
            ws = [w, blend_w((w, 1 - 0.5 * k), ({'Crest': 1.0}, 0.5 * k)), blend_w((w, 1 - k), ({'Crest': 1.0}, k))]
        else:
            ws = w
        # e1 = cross(tangent, ref): with ref = X the long axis of the blade lies along the body
        cone(part, path, [(a, b), (a * 0.6, b * 0.55), (0.004, 0.004)], 4, 'bone_s', ws, ref=X_AXIS, phase=0.0)
        sv -= 0.15 + size * 0.72
        count += 1
    ctx.info['dorsal_spikes'] = count
    # tail weapon
    c0, T0, up0, _ = trunk_at(ctx, 0.0)
    tdir = -T0
    tip = c0
    w8 = {'Tail8': 1.0}
    for sg in (1, -1):
        for back, ln, r0 in ((0.42, 0.45, 0.055), (0.16, 0.36, 0.05)):
            b = tip - tdir * back + X_AXIS * sg * 0.03
            d = norm(X_AXIS * sg * 1.0 + tdir * 0.85 + Z_AXIS * 0.12)
            path = [b + d * ln * q + tdir * ln * 0.10 * q * q for q in (0, 0.33, 0.66, 1.0)]
            sv = max(0.0, back - 0.02)
            cone(part, path, [r0, r0 * 0.75, r0 * 0.42, 0.004], 5, 'bone_s', t['spine_w'](sv), ref=Z_AXIS)
    path = [tip + tdir * 0.36 * q for q in (-0.1, 0.3, 0.65, 1.0)]
    cone(part, path, [0.05, 0.042, 0.026, 0.004], 5, 'bone_s', w8, ref=Z_AXIS)
    ctx.sockets['TailTip'] = ('Tail8', tip + tdir * 0.36, tdir, norm(np.cross(np.cross(tdir, Z_AXIS), tdir)))
    return part


# ---------------------------------------------------------------- legs

def build_leg(ctx):
    part = Part('Leg_L', group='legs')
    st = np.array(S.LEG)
    NP = 10
    dense = catmull(st, NP)
    cen = np.array([P(r[0], r[1], r[2]) for r in dense])
    s = arclen(cen)
    M = 28
    ring_s = np.linspace(0, s[-1], M)
    rows = sample_rows(s, np.hstack([cen, dense[:, 3:4]]), ring_s)
    C = rows[:, :3]
    rad = rows[:, 3]
    T, E1, E2 = path_frames(C, ref=np.array((0.0, -1.0, 0.0)))     # e1 ~ side, e2 ~ fore-aft
    # e1 = cross(t, ref): for a leg pointing down with ref forward this is the side axis
    s_hip = s[2 * NP]
    s_knee = s[4 * NP]
    s_ankle = s[6 * NP]
    s_ball = s[8 * NP]
    n = 12
    ang = 2 * math.pi * np.arange(n) / n
    offs = np.zeros((M, n, 2))
    for i in range(M):
        q = float(smooth((ring_s[i] - s_hip * 0.3) / (s_knee - s_hip * 0.3)))      # 0 thigh .. 1 knee
        ws = lerp(0.80, 1.0, q)
        wf = lerp(1.18, 1.0, q)
        # calf: a bulge on the back of the upper shin; knee cap in front
        calf = 0.05 * math.exp(-((ring_s[i] - (s_knee + 0.30)) / 0.22) ** 2)
        cap = 0.035 * math.exp(-((ring_s[i] - s_knee) / 0.12) ** 2)
        fwd = 1.0 if float(np.dot(E2[i], (0.0, -1.0, 0.0))) >= 0 else -1.0     # does e2 point forward?
        for k in range(n):
            cx, sx = math.cos(ang[k]), math.sin(ang[k])
            fa = sx * rad[i] * wf
            if sx * fwd < 0:
                fa += sx * calf            # back of the leg
            else:
                fa += sx * cap             # front of the knee
            offs[i, k, 0] = cx * rad[i] * ws
            offs[i, k, 1] = fa
    bones = ['Thigh_L', 'Shin_L', 'Foot_L', 'Toes_L']
    joints = [s_knee, s_ankle, s_ball]
    widths = [0.42, 0.26, 0.10]
    ring_w = [chain_weights(sv, joints, bones, widths) for sv in ring_s]
    lv = ring_s / s[-1]
    idx = tube(part, C, E1, E2, offs, lv, 'leg', ring_w)
    av = np.linspace(0, 1, n + 1)
    cap_fan(part, list(idx[0]), C[0] - T[0] * 0.10, ring_w[0], 'leg', av, 0.0, 0.0, -T[0])
    cap_fan(part, list(idx[-1]), C[-1] + T[-1] * 0.03, ring_w[-1], 'leg', av, 1.0, 1.0, T[-1])
    ctx.island('leg', 416, 464, 'leg', wrap=True, s_tab=ring_s.tolist(), r_tab=rad.tolist(), s_knee=float(s_knee),
               s_ankle=float(s_ankle), total=float(s[-1]))
    # toes and claws
    ball = P(*S.BALL)
    wt = {'Toes_L': 1.0}
    for ti, (yaw, ln) in enumerate(S.TOES):
        y = math.radians(yaw)
        d = P(math.cos(y), 0.0, math.sin(y))
        qs = np.array([-0.10, 0.12, 0.38, 0.62, 0.84, 1.0])
        rr = 0.122 - 0.050 * np.clip(qs, 0, 1)
        if yaw == 180.0:
            rr = rr * 0.85
        path = np.array([ball + d * ln * q + Z_AXIS * (rr[j] - 0.10 + 0.035 * math.sin(math.pi * min(max(q, 0), 1) ** 0.8))
                         for j, q in enumerate(qs)])
        Tt, F1, F2 = path_frames(path, ref=Z_AXIS)
        offs_t = np.zeros((len(qs), 6, 2))
        a6 = 2 * math.pi * (np.arange(6) + 0.5) / 6
        for j in range(len(qs)):
            kn = 1.0 + 0.12 * math.exp(-((qs[j] - 0.5) / 0.12) ** 2)
            offs_t[j, :, 0] = np.cos(a6) * rr[j] * 1.05 * kn
            offs_t[j, :, 1] = np.sin(a6) * rr[j] * 0.92 * kn
        it = tube(part, path, F1, F2, offs_t, np.clip(qs, 0, 1), 'toe', [wt] * len(qs))
        end = path[-1]
        cap_fan(part, list(it[-1]), end + Tt[-1] * 0.03, wt, 'toe', np.linspace(0, 1, 7), 1.0, 1.0, Tt[-1])
        cl = S.CLAW * (0.8 if yaw == 180.0 else 1.0)
        cpath = [end - d * 0.05 + d * cl * q + Z_AXIS * (0.035 * q - 0.085 * q * q) for q in (0, 0.3, 0.62, 0.86, 1.0)]
        cone(part, cpath, [(0.050, 0.058), (0.043, 0.050), (0.031, 0.036), (0.018, 0.02), (0.003, 0.003)], 5, 'bone_s', wt,
             ref=Z_AXIS)
    ctx.island('toe', 96, 128, 'toe', wrap=True)
    return part


# ---------------------------------------------------------------- wings

def wing_points():
    return {k: P(*getattr(S, k)) for k in ('SHOULDER', 'ELBOW', 'WRIST', 'F1', 'F2', 'F3', 'FLANK_SH', 'FLANK_HIP', 'TAILROOT')}


def finger_w(fi, t, sfx='_L'):
    """Weights along finger fi at parameter t (0 wrist .. 1 tip)."""
    a, b, c = ('WingF%d%s%s' % (fi, q, sfx) for q in 'abc')
    w = chain_weights(t, list(S.FINGER_SPLIT), [a, b, c], [0.12, 0.12])
    hand = 1.0 - float(smooth(t / 0.07))
    if hand > 1e-3:
        w = blend_w((w, 1 - hand), ({'WingHand' + sfx: 1.0}, hand))
    return w


def build_wing_arm(ctx):
    part = Part('WingArm_L', group='wingarm')
    wp = wing_points()
    Sh, E, W = wp['SHOULDER'], wp['ELBOW'], wp['WRIST']
    dSE, dEW = norm(E - Sh), norm(W - E)
    mid = norm(wp['F2'] - W)
    ctl = [(Sh - dSE * 0.28, 0.20), (Sh, 0.27), (lerp(Sh, E, 0.45), 0.225), (lerp(Sh, E, 0.85), 0.165), (E, 0.185),
           (lerp(E, W, 0.14), 0.150), (lerp(E, W, 0.5), 0.140), (lerp(E, W, 0.88), 0.118), (W, 0.145), (W + mid * 0.13, 0.085)]
    tab = np.array([list(c) + [r] for c, r in ctl])
    NP = 6
    dense = catmull(tab, NP)
    s = arclen(dense[:, :3])
    M = 22
    ring_s = np.linspace(0, s[-1], M)
    rows = sample_rows(s, dense, ring_s)
    C, rad = rows[:, :3], rows[:, 3]
    T, E1, E2 = path_frames(C, ref=Z_AXIS)
    n = 10
    ang = 2 * math.pi * np.arange(n) / n
    offs = np.zeros((M, n, 2))
    offs[:, :, 0] = np.cos(ang)[None, :] * rad[:, None] * 1.05
    offs[:, :, 1] = np.sin(ang)[None, :] * rad[:, None] * 0.92
    s_e, s_w = s[4 * NP], s[8 * NP]
    ring_w = [chain_weights(sv, [s_e, s_w], ['WingArm_L', 'WingForearm_L', 'WingHand_L'], [0.45, 0.28]) for sv in ring_s]
    idx = tube(part, C, E1, E2, offs, ring_s / s[-1], 'wingarm', ring_w)
    av = np.linspace(0, 1, n + 1)
    cap_fan(part, list(idx[0]), C[0] - T[0] * 0.08, ring_w[0], 'wingarm', av, 0.0, 0.0, -T[0])
    cap_fan(part, list(idx[-1]), C[-1] + T[-1] * 0.04, ring_w[-1], 'wingarm', av, 1.0, 1.0, T[-1])
    ctx.island('wingarm', 256, 528, 'wingarm', wrap=True, total=float(s[-1]), s_e=float(s_e), s_w=float(s_w))
    # fingers
    ts = np.array([0.015, 0.09, 0.19, 0.30, 0.37, 0.40, 0.44, 0.54, 0.64, 0.70, 0.72, 0.75, 0.86, 0.96])
    for fi, key in ((1, 'F1'), (2, 'F2'), (3, 'F3')):
        tipp = wp[key]
        Cf = np.array([lerp(W, tipp, t) for t in ts])
        rr = 0.024 + 0.066 * (1 - ts) ** 1.2
        rr = rr * (1 + 0.28 * np.exp(-((ts - S.FINGER_SPLIT[0]) / 0.028) ** 2) + 0.28 * np.exp(-((ts - S.FINGER_SPLIT[1]) / 0.028) ** 2))
        Tf, G1, G2 = path_frames(Cf, ref=Z_AXIS)
        a6 = 2 * math.pi * (np.arange(6) + 0.5) / 6
        of = np.zeros((len(ts), 6, 2))
        of[:, :, 0] = np.cos(a6)[None, :] * rr[:, None]
        of[:, :, 1] = np.sin(a6)[None, :] * rr[:, None]
        rw = [finger_w(fi, t) for t in ts]
        fidx = tube(part, Cf, G1, G2, of, ts, 'finger', rw)
        # finger-tip claw
        d = norm(tipp - W)
        cpath = [lerp(W, tipp, 0.955) + d * 0.24 * q - Z_AXIS * 0.06 * q * q for q in (0, 0.4, 0.75, 1.0)]
        cone(part, cpath, [0.030, 0.024, 0.014, 0.003], 5, 'bone_s', rw[-1], ref=Z_AXIS)
    ctx.island('finger', 64, 528, 'finger', wrap=True)
    # thumb claw (at the wrist, pointing forward) and elbow spur
    fw = P(1, 0, 0)
    tp = [W + fw * 0.06 + (fw * 0.50 + X_AXIS * 0.07) * q - Z_AXIS * (0.02 * q + 0.15 * q * q) for q in (0, 0.25, 0.5, 0.75, 1.0)]
    cone(part, tp, [0.075, 0.066, 0.05, 0.03, 0.004], 6, 'bone_s', {'WingThumb_L': 1.0}, ref=Z_AXIS)
    sp = [E - fw * 0.08 + (-fw * 0.30 - X_AXIS * 0.05 + Z_AXIS * 0.05) * q for q in (0, 0.4, 0.75, 1.0)]
    cone(part, sp, [0.055, 0.042, 0.024, 0.004], 5, 'bone_s', {'WingForearm_L': 1.0}, ref=Z_AXIS)
    return part


WING_UV = dict(s0=0.15, s1=7.15, f0=-1.75, f1=2.25)


def wing_uv(p):
    """Planar UV of a rest-pose membrane point (left wing coordinates)."""
    a = (p[0] - WING_UV['s0']) / (WING_UV['s1'] - WING_UV['s0'])
    l = (-p[1] - WING_UV['f0']) / (WING_UV['f1'] - WING_UV['f0'])
    return (a, l)


def build_membrane(ctx):
    part = Part('Membrane_L', mat=1, group='membrane')
    wp = wing_points()
    Sh, E, W, T1, T2, T3 = (wp[k] for k in ('SHOULDER', 'ELBOW', 'WRIST', 'F1', 'F2', 'F3'))
    FS, FH, TR = wp['FLANK_SH'].copy(), wp['FLANK_HIP'].copy(), wp['TAILROOT'].copy()
    for q in (FS, FH, TR):
        q[0] *= 0.90                               # tuck the root edge just inside the skin
    spine_w = ctx.trunk['spine_w']
    dense, dense_s = ctx.trunk['dense'], ctx.trunk['dense_s']

    def body_w(p):
        f = -p[1]
        sv = float(dense_s[np.argmin(np.abs(dense[:, 0] - f))])
        return spine_w(sv)

    def panel(A, B, wA, wB, K, R, scallop, sag, t0=0.0, lead=0.0):
        grid = []
        for i in range(R + 1):
            t = t0 + (1 - t0) * i / R
            row = []
            for k in range(K + 1):
                x = k / K
                p = lerp(A(t), B(t), x)
                root = lerp(A(t0), B(t0), x)
                pull = scallop * math.sin(math.pi * x) * t ** 2.2
                p = lerp(p, root, pull)
                if lead:
                    pass
                p = p - Z_AXIS * sag * math.sin(math.pi * x) * math.sin(math.pi * min(1.0, 0.15 + t)) ** 0.7
                w = blend_w((wA(t), 1 - x), (wB(t), x))
                row.append(part.add_v(p, w))
            grid.append(row)
        for i in range(R):
            for k in range(K):
                q = (grid[i][k], grid[i][k + 1], grid[i + 1][k + 1], grid[i + 1][k])
                pv = [part.v[j] for j in q]
                nrm = np.cross(pv[1] - pv[0], pv[3] - pv[0]) + np.cross(pv[2] - pv[1], pv[0] - pv[1])
                if nrm[2] < 0:
                    q = q[::-1]
                part.add_f(q, [wing_uv(part.v[j]) for j in q], 'wing_L')

    # finger panels
    panel(lambda t: lerp(W, T1, t), lambda t: lerp(W, T2, t), lambda t: finger_w(1, t), lambda t: finger_w(2, t),
          14, 14, 0.11, 0.05, t0=0.04)
    panel(lambda t: lerp(W, T2, t), lambda t: lerp(W, T3, t), lambda t: finger_w(2, t), lambda t: finger_w(3, t),
          14, 14, 0.15, 0.05, t0=0.04)

    # inner panel: body line <-> arm, then finger 3
    def arm_f3(t):
        if t < 0.22:
            return lerp(Sh, E, t / 0.22)
        if t < 0.48:
            return lerp(E, W, (t - 0.22) / 0.26)
        return lerp(W, T3, (t - 0.48) / 0.52)

    def arm_f3_w(t):
        if t < 0.22:
            q = t / 0.22
            return chain_weights(q, [1.0], ['WingArm_L', 'WingForearm_L'], [0.5])
        if t < 0.48:
            q = (t - 0.22) / 0.26
            w = chain_weights(q, [0.0, 1.0], ['WingArm_L', 'WingForearm_L', 'WingHand_L'], [0.5, 0.3])
            return w
        return finger_w(3, (t - 0.48) / 0.52)

    def body_line(t):
        if t < 0.55:
            return lerp(FS, FH, t / 0.55)
        return lerp(FH, TR, (t - 0.55) / 0.45)

    panel(body_line, arm_f3, lambda t: body_w(body_line(t)), arm_f3_w, 14, 20, 0.13, 0.06)

    # leading panel (propatagium): the straight tendon shoulder -> wrist against the arm
    Sf = Sh + P(0.22, -0.05, -0.05) - P(0, 0, 0)

    def lead_line(t):
        p = lerp(Sf, W + P(0.05, 0, 0), t)
        return lerp(p, E, 0.16 * math.sin(math.pi * t))

    def arm_line(t):
        return lerp(Sh, E, t / 0.45) if t < 0.45 else lerp(E, W, (t - 0.45) / 0.55)

    def arm_w(t):
        if t < 0.45:
            return chain_weights(t / 0.45, [1.0], ['WingArm_L', 'WingForearm_L'], [0.4])
        return chain_weights((t - 0.45) / 0.55, [0.0, 1.0], ['WingArm_L', 'WingForearm_L', 'WingHand_L'], [0.4, 0.3])

    def lead_w(t):
        # the free edge is a tendon from the shoulder to the wrist: it stays near a straight line when the elbow folds
        return {'WingArm_L': (1 - t) ** 2, 'WingForearm_L': 2 * t * (1 - t), 'WingHand_L': t * t}

    panel(lead_line, arm_line, lead_w, arm_w, 6, 12, 0.0, 0.09)
    ctx.island('wing_L', 1008, 496, 'wing', side=1)
    ctx.island('wing_R', 1008, 496, 'wing', side=-1)
    return part


def build_shoulder(ctx):
    """The flight-muscle mass over each wing shoulder: not a ball but a long, flat-topped hump (the shoulder blade) with a
    ridge running out toward the wing arm. Its top is the highest part of the back between rest f 1.0 and 2.0: in the
    prone pose the portcullis' rail comes to rest on these two humps."""
    part = Part('Shoulder_L', group='shoulder')
    c = P(1.47, 2.46, 0.55)
    nu, nv = 14, 8
    RA, RF, RV = 0.47, 0.74, 0.60
    # pole axis along the wing arm so the poles are hidden (inside the chest / under the arm root)
    axis = norm(P(*S.ELBOW) - P(*S.SHOULDER))
    f1 = norm(np.cross(axis, Z_AXIS))                 # forward
    f2 = np.cross(f1, axis)                           # up
    rings = []
    for j in range(1, nv):
        th = math.pi * j / nv
        row = []
        for i in range(nu):
            ph = 2 * math.pi * i / nu
            cx, sy = math.cos(ph), math.sin(ph)
            e = lerp(1.0, 0.58, float(smooth(sy * 1.6)))          # the upper half is squared off: a flat top, steep ends
            px = math.copysign(abs(cx) ** e, cx) * RF * (1.0 if sy > -0.2 else 0.86)
            py = math.copysign(abs(sy) ** e, sy) * RV
            d = axis * math.cos(th) * RA + (f1 * px + f2 * py) * math.sin(th)
            # the deltoid ridge: a crest along the top that runs out to the wing arm
            d = d + f2 * 0.035 * math.exp(-((ph - math.pi / 2) / 0.40) ** 2) * float(smooth(math.cos(th) * 1.2 + 0.6)) * math.sin(th)
            p = c + d
            # pectoral: pull the lower front of the mass down and in, toward the keel
            low = float(smooth((c[2] - p[2]) / 0.5))
            p = p + np.array((-0.20 * low * (1 if p[0] > 0 else -1), -0.10 * low, -0.22 * low))
            # scapular: sweep the upper rear back along the body
            up = float(smooth((p[2] - c[2]) / 0.5)) * float(smooth((p[1] - c[1]) / 0.5))
            p = p + np.array((-0.10 * up, 0.14 * up, 0.0))
            lat = float(smooth((p[0] - 0.45) / 0.55))
            w = {'Chest': 1 - 0.75 * lat, 'WingShoulder_L': 0.75 * lat}
            row.append(part.add_v(p, w))
        rings.append(row)
    for j in range(len(rings) - 1):
        for i in range(nu):
            i2 = (i + 1) % nu
            q = (rings[j][i], rings[j][i2], rings[j + 1][i2], rings[j + 1][i])
            uv = ((i / nu, (j + 1) / nv), ((i + 1) / nu, (j + 1) / nv), ((i + 1) / nu, (j + 2) / nv), (i / nu, (j + 2) / nv))
            pv = [part.v[t] for t in q]
            if float(np.dot(np.cross(pv[1] - pv[0], pv[3] - pv[0]), pv[0] - c)) < 0:
                q, uv = q[::-1], uv[::-1]
            part.add_f(q, uv, 'shoulder')
    av = np.linspace(0, 1, nu + 1)
    cap_fan(part, rings[0], c + axis * RA, {'WingShoulder_L': 0.75, 'Chest': 0.25}, 'shoulder', av, 1 / nv, 0.0, axis)
    cap_fan(part, rings[-1], c - axis * RA, {'Chest': 1.0}, 'shoulder', av, (nv - 1) / nv, 1.0, -axis)
    ctx.island('shoulder', 320, 208, 'shoulder', wrap=True)
    return part


# ---------------------------------------------------------------- head

class HeadSpace:
    def __init__(self):
        self.occ = P(*S.OCC)
        hp = math.radians(S.HEAD_PITCH)
        self.ax = P(math.cos(hp), math.sin(hp))
        self.up = P(-math.sin(hp), math.cos(hp))
        tab = np.array(S.HEAD)
        self.dense = catmull(tab, 12)

    def H(self, d, y, x):
        return self.occ + self.ax * d + self.up * y + X_AXIS * x

    def D(self, d, y, x):
        """Direction (no translation)."""
        return self.ax * d + self.up * y + X_AXIS * x

    def prof(self, d):
        dn = self.dense
        return tuple(float(np.interp(d, dn[:, 0], dn[:, j])) for j in (1, 2, 3))


def _arch(hw, ab, be, d, n_half):
    """Outer skull section from the left lip over the roof to the right lip: (2*n_half+1, 2) points (x, y).
    A wedge, not a box: near-vertical cheeks, then the upper sides lean in to a roof that is clearly narrower than the
    cheeks and the jaw muscles; along the snout the roof closes to a hard centre ridge."""
    sn = float(smooth((d - 0.75) / 0.45))
    bk = float(smooth((0.12 - d) / 0.2))                 # the back of the skull rounds off
    half = [(0.93 * hw, -be), (1.0 * hw, -0.30 * be), (lerp(0.985, 0.93, sn) * hw, lerp(0.40, 0.44, sn) * ab),
            (lerp(lerp(0.80, 0.64, sn), 0.74, bk) * hw, lerp(0.80, 0.76, sn) * ab),
            (lerp(lerp(0.40, 0.24, sn), 0.42, bk) * hw, lerp(0.975, 0.92, sn) * ab), (0.0, ab * lerp(1.0, 1.04, sn))]
    full = half + [(-x, y) for x, y in half[-2::-1]]
    dn = catmull(np.array(full), 10)
    s = arclen(dn)
    return sample_rows(s, dn, np.linspace(0, s[-1], 2 * n_half + 1))


def _poly_dist(D, Y, Xc, path):
    """Distance of points to a polyline in head space and the parameter (0..1) of the closest point."""
    pts = np.stack([D, Y, Xc], axis=-1)
    path = np.asarray(path, dtype=float)
    seglen = np.linalg.norm(np.diff(path, axis=0), axis=1)
    cum = np.concatenate([[0], np.cumsum(seglen)])
    best = np.full(D.shape, 1e9)
    par = np.zeros(D.shape)
    for i in range(len(path) - 1):
        a, b = path[i], path[i + 1]
        ab = b - a
        t = np.clip(((pts - a) @ ab) / float(ab @ ab), 0, 1)
        q = a + t[..., None] * ab
        dd = np.linalg.norm(pts - q, axis=-1)
        m = dd < best
        best = np.where(m, dd, best)
        par = np.where(m, (cum[i] + t * seglen[i]) / cum[-1], par)
    return best, par


# The brow ridges (d, y, x): from the horn base forward over each eye, then swinging in toward the nasal ridge, so the two
# of them make a V from the front and the eyes look out past them. They overhang the eyes by 8-10 cm.
BROW_PATH = [(1.04, 0.150, 0.095), (0.88, 0.176, 0.125), (0.74, 0.212, 0.195), (0.58, 0.262, 0.305), (0.38, 0.296, 0.350),
             (0.14, 0.280, 0.300)]
BROW_AMP = [0.010, 0.030, 0.085, 0.112, 0.078, 0.036]


def sculpt_skull(D, Y, Xc):
    """Procedural sculpting of the outer skull in head space (arrays d, y, x)."""
    D, Y, Xc = D.copy(), Y.copy(), Xc.copy()
    for sg in (1.0, -1.0):
        path = [(d, y, sg * x) for d, y, x in BROW_PATH]
        dist, par = _poly_dist(D, Y, Xc, path)
        amp = np.interp(par, np.linspace(0, 1, len(BROW_AMP)), BROW_AMP)
        g = amp * np.exp(-(dist / 0.056) ** 2)
        Y += g * 0.50
        Xc += g * 0.88 * sg
        # eye socket under the brow, and a groove running forward from it so the eye sees past the snout
        e = np.exp(-(((D - 0.62) / 0.10) ** 2 + ((Y - 0.085) / 0.062) ** 2 + ((Xc - sg * 0.31) / 0.16) ** 2))
        Xc -= sg * 0.058 * e
        e = np.exp(-(((D - 0.82) / 0.11) ** 2 + ((Y - 0.105) / 0.060) ** 2 + ((Xc - sg * 0.27) / 0.10) ** 2))
        Xc -= sg * 0.040 * e
        Y -= 0.010 * e
        # cheek bone under the eye and the jaw muscle
        e = np.exp(-(((D - 0.52) / 0.16) ** 2 + ((Y + 0.035) / 0.05) ** 2 + ((Xc - sg * 0.34) / 0.2) ** 2))
        Xc += sg * 0.030 * e
        e = np.exp(-(((D - 0.20) / 0.13) ** 2 + ((Y + 0.03) / 0.12) ** 2 + ((Xc - sg * 0.38) / 0.2) ** 2))
        Xc += sg * 0.040 * e
        # nostril: a bulge with a recess in it
        e = np.exp(-(((D - 1.28) / 0.055) ** 2 + ((Y - 0.10) / 0.045) ** 2 + ((Xc - sg * 0.105) / 0.055) ** 2))
        Y += 0.022 * e
        Xc += sg * 0.026 * e
        e = np.exp(-(((D - 1.30) / 0.030) ** 2 + ((Y - 0.105) / 0.030) ** 2 + ((Xc - sg * 0.120) / 0.030) ** 2))
        Y -= 0.024 * e
        Xc -= sg * 0.030 * e
    # low sagittal crest at the back, a shallow dip between the eyes
    mid = np.exp(-(Xc / 0.07) ** 2) * (Y > 0.1)
    Y += 0.022 * mid * sstep(0.5, 0.1, D) - 0.012 * mid * np.exp(-((D - 0.78) / 0.15) ** 2)
    return D, Y, Xc


def build_head(ctx):
    hs = HeadSpace()
    ctx.head = hs
    wH, wJ = {'Head': 1.0}, {'Jaw': 1.0}
    part = ctx.add(Part('Head', group='head'))
    # ---- upper skull (closed ring: outer arch + palate)
    ds = np.array([-0.12, -0.05, 0.02, 0.09, 0.16, 0.22, 0.29, 0.36, 0.43, 0.50, 0.56, 0.62, 0.68, 0.74, 0.80, 0.87, 0.94,
                   1.01, 1.08, 1.15, 1.22, 1.28, 1.33, 1.38, 1.42, 1.45])
    NH, NPAL = 12, 7
    na = 2 * NH + 1
    n = na + NPAL
    M = len(ds)
    D = np.repeat(ds[:, None], n, axis=1)
    Y = np.zeros((M, n))
    Xc = np.zeros((M, n))
    lipx = np.zeros(M)
    for i, d in enumerate(ds):
        hw, ab, be = hs.prof(d)
        be = be + 0.010 * math.sin(d * 11.0) * float(smooth((d - 0.25) / 0.2)) * float(smooth((1.38 - d) / 0.1))
        arch = _arch(hw, ab, be, d, NH)
        Xc[i, :na], Y[i, :na] = arch[:, 0], arch[:, 1]
        xl = arch[0, 0]
        lipx[i] = xl
        ah = 0.075 * float(np.clip((1.43 - d) / 0.35, 0.12, 1.0)) * float(np.clip((d + 0.12) / 0.3, 0.3, 1.0))
        for j in range(NPAL):
            x = -xl + 2 * xl * (j + 1) / (NPAL + 1)
            Xc[i, na + j] = x
            Y[i, na + j] = -be + ah * (1 - (x / xl) ** 2) ** 0.8
    Dn, Yn, Xn = sculpt_skull(D[:, :na], Y[:, :na], Xc[:, :na])
    D[:, :na], Y[:, :na], Xc[:, :na] = Dn, Yn, Xn
    hook = 0.04 * sstep(1.30, 1.45, D)
    Y -= hook
    pts = hs.occ[None, None, :] + D[..., None] * hs.ax + Y[..., None] * hs.up + Xc[..., None] * X_AXIS
    cen = np.array([hs.H(d, -0.02, 0.0) for d in ds])
    lv = (ds - ds[0]) / (ds[-1] - ds[0])
    offs = np.zeros((M, n, 2))
    E1 = np.tile(X_AXIS, (M, 1))
    E2 = np.tile(hs.up, (M, 1))
    rel = pts - cen[:, None, :]
    offs[:, :, 0] = rel @ X_AXIS
    offs[:, :, 1] = rel @ hs.up
    cen2 = cen + (rel @ hs.ax).mean(axis=1)[:, None] * hs.ax * 0.0
    idx = tube(part, cen2, E1, E2, offs, lv, 'head', [wH] * M)
    # restore the exact sculpted positions (the sculpt also moved points along the axis)
    for i in range(M):
        for k in range(n):
            part.v[idx[i, k]] = pts[i, k]
    av = np.linspace(0, 1, n + 1)
    cap_fan(part, list(idx[0]), hs.H(-0.17, 0.0, 0.0), wH, 'head', av, 0.0, 0.0, -hs.ax)
    cap_fan(part, list(idx[-1]), hs.H(1.475, -0.05, 0.0), wH, 'head', av, 1.0, 1.0, hs.ax)
    ctx.island('head', 672, 400, 'head', wrap=True, na=na, n=n, d0=float(ds[0]), d1=float(ds[-1]))
    ctx.info['skull_idx'] = idx
    # landmarks on the skull surface in island coordinates, for the texture painter
    fi = np.linspace(0, M - 1, (M - 1) * 4 + 1)
    fk = np.linspace(0, na - 1, (na - 1) * 4 + 1)
    i0 = np.minimum(fi.astype(int), M - 2)
    k0 = np.minimum(fk.astype(int), na - 2)
    ti = (fi - i0)[:, None, None]
    tk = (fk - k0)[None, :, None]
    fine = ((pts[i0][:, k0] * (1 - tk) + pts[i0][:, k0 + 1] * tk) * (1 - ti)
            + (pts[i0 + 1][:, k0] * (1 - tk) + pts[i0 + 1][:, k0 + 1] * tk) * ti)
    marks = {}
    for key, dyx in (('nostrilL', (1.28, 0.115, 0.105)), ('nostrilR', (1.28, 0.115, -0.105)), ('eyeL', S.EYE),
                     ('eyeR', (S.EYE[0], S.EYE[1], -S.EYE[2])), ('hornL', (0.09, 0.24, 0.215)), ('hornR', (0.09, 0.24, -0.215)),
                     ('browR', (0.50, 0.275, -0.335)), ('scarEnd', (0.90, 0.02, -0.25))):
        dd = np.linalg.norm(fine - hs.H(*dyx), axis=-1)
        a_, b_ = np.unravel_index(np.argmin(dd), dd.shape)
        marks[key] = (float(fk[b_] / n), float(np.interp(fi[a_], np.arange(M), lv)))
    ctx.info['head_marks'] = marks
    lip_L = pts[:, 0, :]
    lip_R = pts[:, na - 1, :]

    # ---- lower jaw (outer U + mouth floor)
    jd_ = np.array([0.04, 0.10, 0.18, 0.26, 0.34, 0.42, 0.50, 0.58, 0.66, 0.74, 0.82, 0.90, 0.98, 1.06, 1.14, 1.21, 1.27, 1.32,
                    1.36, 1.385])
    JW, JD = np.array(S.JAW_W), np.array(S.JAW_D)
    NU, NF = 6, 7
    nj = 2 * NU + 1 + NF
    Mj = len(jd_)
    jp = np.zeros((Mj, nj, 3))
    jaw_top = np.zeros(Mj)
    jaw_w = np.zeros(Mj)
    for i, d in enumerate(jd_):
        hw, ab, be = hs.prof(d)
        jw = float(np.interp(d, JW[:, 0], JW[:, 1]))
        dep = float(np.interp(d, JD[:, 0], JD[:, 1]))
        ytop = -be - 0.008                                 # the hooked upper tip closes over the jaw's front
        if d < 0.18:
            ytop = -be - 0.008 + (0.18 - d) * 0.25         # the ramus rises a little behind the hinge
        jaw_top[i], jaw_w[i] = ytop, jw
        half = [(1.0 * jw, 0.0), (1.03 * jw, -0.34 * dep), (0.93 * jw, -0.74 * dep), (0.58 * jw, -0.97 * dep), (0.0, -dep)]
        full = half + [(-x, y) for x, y in half[-2::-1]]
        dn = catmull(np.array(full), 10)
        ss = arclen(dn)
        u = sample_rows(ss, dn, np.linspace(0, ss[-1], 2 * NU + 1))
        musc = 0.025 * math.exp(-((d - 0.22) / 0.14) ** 2)
        for k in range(2 * NU + 1):
            x, y = u[k]
            x += math.copysign(musc, x) * math.exp(-((y + 0.4 * dep) / (0.5 * dep)) ** 2) if abs(x) > 1e-6 else 0.0
            jp[i, k] = hs.H(d, ytop + y, x)
        fl = 0.045 * float(np.clip((1.38 - d) / 0.3, 0.2, 1.0))
        for j in range(NF):
            x = -jw + 2 * jw * (j + 1) / (NF + 1)
            jp[i, 2 * NU + 1 + j] = hs.H(d, ytop - fl * (1 - (x / jw) ** 2) ** 0.8, x)
    cj = np.array([hs.H(d, jaw_top[i] - 0.05, 0.0) for i, d in enumerate(jd_)])
    relj = jp - cj[:, None, :]
    offj = np.zeros((Mj, nj, 2))
    offj[:, :, 0] = relj @ X_AXIS
    offj[:, :, 1] = relj @ hs.up
    lvj = (jd_ - jd_[0]) / (jd_[-1] - jd_[0])
    jidx = tube(part, cj, np.tile(X_AXIS, (Mj, 1)), np.tile(hs.up, (Mj, 1)), offj, lvj, 'jaw', [wJ] * Mj)
    avj = np.linspace(0, 1, nj + 1)
    cap_fan(part, list(jidx[0]), hs.H(jd_[0] - 0.05, jaw_top[0] - 0.07, 0.0), wJ, 'jaw', avj, 0.0, 0.0, -hs.ax)
    cap_fan(part, list(jidx[-1]), hs.H(jd_[-1] + 0.012, jaw_top[-1] - 0.02, 0.0), wJ, 'jaw', avj, 1.0, 1.0, hs.ax)
    ctx.island('jaw', 400, 304, 'jaw', wrap=True, nu=2 * NU + 1, n=nj, d0=float(jd_[0]), d1=float(jd_[-1]))

    # ---- tongue, throat wall, mouth-corner webs (island 'mouth': a = across, l = 0 dark .. 1 hot)
    tq = np.linspace(0, 1, 8)
    tpath = np.array([hs.H(0.28 + 0.58 * q, float(np.interp(0.28 + 0.58 * q, jd_, jaw_top)) - 0.012 + 0.022 * math.sin(q * 3.0), 0.0)
                      for q in tq])
    tw = 0.112 * (1 - tq ** 3.0) ** 0.7 + 0.014            # a broad tongue with a blunt tip, not a tie
    Tt, G1, G2 = path_frames(tpath, ref=hs.up)
    a8 = 2 * math.pi * (np.arange(8) + 0.5) / 8
    oft = np.zeros((len(tq), 8, 2))
    oft[:, :, 0] = np.cos(a8)[None, :] * tw[:, None]
    # thick, with a groove along the middle of its back
    oft[:, :, 1] = (np.sin(a8)[None, :] * (0.052 * (1 - 0.55 * tq))[:, None]
                    - 0.016 * np.exp(-(np.cos(a8)[None, :] / 0.45) ** 2) * (np.sin(a8)[None, :] > 0) * (1 - 0.6 * tq)[:, None])
    tidx = tube(part, tpath, G1, G2, oft, 0.25 + 0.2 * tq, 'mouth', [wJ] * len(tq), avals=np.linspace(0.0, 0.45, 9))
    cap_fan(part, list(tidx[-1]), tpath[-1] + Tt[-1] * 0.03, wJ, 'mouth', np.linspace(0.0, 0.45, 9), 0.45, 0.45, Tt[-1])
    # throat: a concave wall across the back of the mouth, fixed to the skull
    gw = []
    for r_, yv in enumerate(np.linspace(-0.07, -0.36, 5)):
        row = []
        for c_, xv in enumerate(np.linspace(-0.27, 0.27, 7)):
            dd = 0.20 - 0.08 * (1 - (xv / 0.27) ** 2) * math.sin(math.pi * (r_ + 0.5) / 5)
            row.append(part.add_v(hs.H(dd, yv, xv), wH))
        gw.append(row)
    for r_ in range(4):
        for c_ in range(6):
            q = (gw[r_][c_], gw[r_][c_ + 1], gw[r_ + 1][c_ + 1], gw[r_ + 1][c_])
            uv = [(0.55 + 0.4 * (c / 6.0), 0.55 + 0.4 * (1 - abs(rr - 2) / 2.0)) for rr, c in ((r_, c_), (r_, c_ + 1), (r_ + 1, c_ + 1), (r_ + 1, c_))]
            pv = [part.v[t] for t in q]
            if float(np.dot(np.cross(pv[1] - pv[0], pv[3] - pv[0]), hs.ax)) < 0:
                q, uv = q[::-1], uv[::-1]
            part.add_f(q, uv, 'mouth')
    # webs at the corners of the mouth: upper edge on the skull, lower edge on the jaw
    for sg in (1, -1):
        dweb = np.linspace(0.17, 0.58, 6)
        top, mid, bot = [], [], []
        for d in dweb:
            hw, ab, be = hs.prof(d)
            xl = float(np.interp(d, ds, lipx)) - 0.012
            jw = float(np.interp(d, jd_, jaw_w)) - 0.008
            yt = float(np.interp(d, jd_, jaw_top))
            top.append(part.add_v(hs.H(d, -be + 0.01, sg * xl), wH))
            mid.append(part.add_v(hs.H(d, 0.5 * (-be + yt), sg * (min(xl, jw) - 0.035)), {'Head': 0.5, 'Jaw': 0.5}))
            bot.append(part.add_v(hs.H(d, yt - 0.005, sg * jw), wJ))
        for i in range(len(dweb) - 1):
            for a_, b_ in ((top, mid), (mid, bot)):
                q = (a_[i], a_[i + 1], b_[i + 1], b_[i])
                uv = [(0.05 + 0.3 * (i / 5.0), 0.05), (0.05 + 0.3 * ((i + 1) / 5.0), 0.05), (0.05 + 0.3 * ((i + 1) / 5.0), 0.2),
                      (0.05 + 0.3 * (i / 5.0), 0.2)]
                pv = [part.v[t] for t in q]
                if float(np.dot(np.cross(pv[1] - pv[0], pv[3] - pv[0]), X_AXIS * sg)) < 0:
                    q, uv = q[::-1], uv[::-1]
                part.add_f(q, uv, 'mouth')
    ctx.island('mouth', 128, 128, 'mouth')

    # ---- eyes: a convex eyeball that looks forward and out, under a slanted upper lid
    ed, ey, ex = S.EYE
    for sg, nm in ((1, 'EyeL'), (-1, 'EyeR')):
        yaw = math.radians(S.EYE_YAW)
        cdir = norm(hs.D(math.cos(yaw), 0.16, sg * math.sin(yaw)))
        c = hs.H(ed, ey - 0.006, sg * (ex - 0.028))
        e_up = norm(hs.up - cdir * float(np.dot(hs.up, cdir)))
        e_out = np.cross(e_up, cdir) * sg                       # away from the nose
        sl = math.radians(15)                                   # slanted: the inner corner sits lower
        a_long = e_out * math.cos(sl) + e_up * math.sin(sl)
        a_short = e_up * math.cos(sl) - e_out * math.sin(sl)
        RB, TH = 0.084, math.radians(62)                        # a cap of a ball: 18 x 13 cm at its base, 4.4 cm proud
        KL, KS = 1.25, 0.92
        cs = c - cdir * RB * math.cos(TH)

        def ball(x, y, grow=1.0, back=0.0):
            """Point of the eyeball over the unit disc (x along the long axis, y along the short one)."""
            r = min(math.hypot(x, y), 1.0)
            th = math.asin(r * math.sin(TH))
            ph = math.atan2(y, x)
            return cs + (cdir * math.cos(th) + (a_long * math.cos(ph) * KL + a_short * math.sin(ph) * KS) * math.sin(th)) * RB * grow - cdir * back

        NE = 12
        cv = part.add_v(ball(0, 0), wH)
        rings = []
        for rr in (0.36, 0.70, 1.0):
            rings.append([part.add_v(ball(rr * math.cos(2 * math.pi * k / NE), rr * math.sin(2 * math.pi * k / NE)), wH) for k in range(NE)])

        def euv(a, rr):
            return (0.5 + 0.40 * rr * math.cos(a), 0.5 + 0.40 * rr * math.sin(a))
        rr_ = (0.36, 0.70, 1.0)
        for k in range(NE):
            k2 = (k + 1) % NE
            a0, a1 = 2 * math.pi * k / NE, 2 * math.pi * (k + 1) / NE
            part.tri_auto(cv, rings[0][k], rings[0][k2], cdir, ((0.5, 0.5), euv(a0, rr_[0]), euv(a1, rr_[0])), 'eye')
            for j in range(2):
                q = (rings[j][k], rings[j + 1][k], rings[j + 1][k2], rings[j][k2])
                uv = (euv(a0, rr_[j]), euv(a0, rr_[j + 1]), euv(a1, rr_[j + 1]), euv(a1, rr_[j]))
                pv = [part.v[t] for t in q]
                if float(np.dot(np.cross(pv[1] - pv[0], pv[3] - pv[0]), cdir)) < 0:
                    q, uv = q[::-1], uv[::-1]
                part.add_f(q, uv, 'eye')
        # the upper lid: a hood over the top of the ball, lower toward the nose, running back into the socket
        NL = 8
        cols = []
        for i in range(NL + 1):
            x = -0.98 + 1.96 * i / NL
            y_lid = 0.30 + 0.30 * x
            y_rim = math.sqrt(max(1 - x * x, 0.0))
            y_lid = min(y_lid, y_rim)
            col = [part.add_v(ball(x, y_lid, 1.07), wH), part.add_v(ball(x, 0.5 * (y_lid + y_rim) + 0.08, 1.10), wH),
                   part.add_v(ball(x * 1.05, y_rim + 0.22, 1.04, 0.030), wH)]
            cols.append(col)
        for i in range(NL):
            for j in range(2):
                q = (cols[i][j], cols[i + 1][j], cols[i + 1][j + 1], cols[i][j + 1])
                pv = [part.v[t] for t in q]
                uv = [(0.045 + 0.03 * ((i + di) / NL), 0.03 + 0.03 * ((j + dj) / 2.0)) for di, dj in ((0, 0), (1, 0), (1, 1), (0, 1))]
                if float(np.dot(np.cross(pv[1] - pv[0], pv[3] - pv[0]), cdir + e_up * 0.5)) < 0:
                    q, uv = q[::-1], uv[::-1]
                part.add_f(q, uv, 'eye')
        ctx.sockets[nm] = ('Head', c + cdir * 0.03, cdir, e_up)
    ctx.island('eye', 96, 96, 'eye')

    # ---- teeth
    teeth = ctx.add(Part('Teeth', group='teeth'))
    nt = 0
    for sg in (1, -1):
        # upper: outside the closed mouth (overbite)
        dts = np.linspace(0.44, 1.40, 10)
        for j, d in enumerate(dts):
            d = float(d + 0.03 * (hash2(j, 11 + sg) - 0.5))
            fang = j in (4, 7)                            # two fangs a side: they hang over the lower lip
            ln = (0.17 if j == 4 else 0.21) if fang else 0.05 + 0.07 * hash2(j, 21 + sg) * (0.6 + 0.4 * math.sin(math.pi * j / 9))
            if not fang:
                ln = float(np.clip(ln, 0.05, 0.12))
            root = np.array([np.interp(d, ds, lip_L[:, c]) for c in range(3)])
            root[0] = sg * (abs(root[0]) - 0.014)
            root = root + hs.up * 0.012
            dirv = norm(-hs.up + X_AXIS * sg * 0.10 - hs.ax * 0.12)
            r0 = 0.024 + 0.10 * ln + (0.008 if fang else 0.0)
            path = [root, root + dirv * ln * 0.55 - hs.ax * ln * 0.03, root + dirv * ln - hs.ax * ln * 0.12 - X_AXIS * sg * ln * 0.10]
            cone(teeth, path, [r0, r0 * 0.6, 0.002], 4, 'tooth', wH, ref=hs.ax)
            nt += 1
        # lower: inside the upper lip
        dts = np.linspace(0.47, 1.34, 9)
        for j, d in enumerate(dts):
            d = float(d + 0.03 * (hash2(j, 31 + sg) - 0.5))
            fang = (j == 6)
            ln = 0.16 if fang else float(np.clip(0.05 + 0.06 * hash2(j, 41 + sg), 0.05, 0.11))
            jw = float(np.interp(d, jd_, jaw_w))
            yt = float(np.interp(d, jd_, jaw_top))
            root = hs.H(d, yt - 0.012, sg * (jw - 0.032))
            dirv = norm(hs.up - X_AXIS * sg * 0.06 - hs.ax * 0.10)
            r0 = 0.022 + 0.09 * ln
            path = [root, root + dirv * ln * 0.55, root + dirv * ln - hs.ax * ln * 0.10]
            cone(teeth, path, [r0, r0 * 0.6, 0.002], 4, 'tooth', wJ, ref=hs.ax)
            nt += 1
    ctx.info['teeth'] = nt
    ctx.island('tooth', 48, 96, 'tooth', wrap=True)

    # ---- horns and head spikes
    horns = ctx.add(Part('Horns', group='horns'))
    for sg in (1, -1):
        # main horn: back, outward, then up
        b = hs.H(0.09, 0.225, sg * 0.215)
        p1 = b + hs.D(-0.50, 0.10, sg * 0.30)
        p2 = b + hs.D(-0.72, 0.62, sg * 0.635)
        full = bezier(b - hs.D(-0.05, 0.01, sg * 0.03), p1, p2, 11)
        L = arclen(full)
        full = np.array([b + (q - b) * (1.15 / L[-1]) for q in full])      # exact length
        rr = 0.105 * (1 - np.linspace(0, 1, 11)) ** 0.75 + 0.004
        rr[0] = 0.112
        if sg == -1:
            # the right horn is broken off at 70 %
            cut = 8
            cone(horns, full[:cut], rr[:cut], 8, 'bone_r', wH, ref=hs.ax, tip=False, jag=0.07, seed=5, l1=0.7)
        else:
            cone(horns, full, rr, 8, 'bone_r', wH, ref=hs.ax)
        # lower horn: back and out
        b = hs.H(0.17, 0.03, sg * 0.355)
        full = bezier(b - hs.D(-0.04, 0.0, sg * 0.04), b + hs.D(-0.36, -0.03, sg * 0.20), b + hs.D(-0.58, 0.08, sg * 0.30), 7)
        cone(horns, full, 0.072 * (1 - np.linspace(0, 1, 7)) ** 0.8 + 0.004, 6, 'bone_r', wH, ref=hs.ax)
        # cheek spike
        b = hs.H(0.33, -0.13, sg * 0.36)
        full = bezier(b - hs.D(-0.03, 0.0, sg * 0.04), b + hs.D(-0.14, -0.06, sg * 0.10), b + hs.D(-0.26, -0.16, sg * 0.15), 5)
        cone(horns, full, 0.048 * (1 - np.linspace(0, 1, 5)) ** 0.8 + 0.003, 5, 'bone_s', wH, ref=hs.ax)
        # brow spikes
        for k, (d, ln) in enumerate(((0.33, 0.17), (0.45, 0.14), (0.56, 0.11))):
            bp = np.interp(d, [p[0] for p in BROW_PATH[::-1]], [p[1] for p in BROW_PATH[::-1]])
            bx = np.interp(d, [p[0] for p in BROW_PATH[::-1]], [p[2] for p in BROW_PATH[::-1]])
            b = hs.H(d, bp + 0.02, sg * (bx + 0.01))
            dv = norm(hs.D(-0.75, 0.75, sg * 0.45))
            cone(horns, [b - dv * 0.03, b + dv * ln * 0.5, b + dv * ln + hs.D(-0.02, 0, 0)], [0.034, 0.02, 0.003], 4, 'bone_s', wH,
                 ref=hs.ax)
    # nose horn
    b = hs.H(1.22, 0.135, 0.0)
    dv = norm(hs.D(-0.45, 1.0, 0.0))
    cone(horns, [b - dv * 0.03, b + dv * 0.09, b + dv * 0.18 + hs.D(-0.03, 0, 0)], [(0.04, 0.05), (0.024, 0.03), (0.003, 0.003)], 5,
         'bone_s', wH, ref=hs.ax)
    # chin spikes (on the jaw)
    for sg in (1, -1):
        for d, ln in ((0.86, 0.14), (1.03, 0.11), (1.18, 0.08)):
            jw = float(np.interp(d, jd_, jaw_w))
            yt = float(np.interp(d, jd_, jaw_top))
            dep = float(np.interp(d, JD[:, 0], JD[:, 1]))
            b = hs.H(d, yt - dep * 0.80, sg * jw * 0.72)
            dv = norm(hs.D(-0.55, -0.8, sg * 0.35))
            cone(horns, [b - dv * 0.02, b + dv * ln * 0.5, b + dv * ln], [0.028, 0.017, 0.003], 4, 'bone_s', wJ, ref=hs.ax)
    ctx.island('bone_r', 128, 384, 'bone_r', wrap=True)
    ctx.island('bone_s', 96, 256, 'bone_s', wrap=True)

    hw, ab, be = hs.prof(0.62)
    ctx.sockets['Mouth'] = ('Head', hs.H(1.15, -0.10, 0.0), hs.ax.copy(), hs.up.copy())
    ctx.sockets['Head'] = ('Head', hs.H(0.62, ab + 0.01, 0.0), hs.ax.copy(), hs.up.copy())
    return part


# ---------------------------------------------------------------- ward plates

def build_plates(ctx):
    """Six hexagonal ward plates, each fitted to the breast under it (plane fit through seven ray hits)."""
    from mathutils.bvhtree import BVHTree
    from mathutils import Vector
    vs, fs = [], []
    for part in ctx.parts:
        if part.group in ('trunk', 'shoulder'):
            off = len(vs)
            vs += [Vector(v) for v in part.v]
            fs += [[i + off for i in f] for f in part.f]
    bvh = BVHTree.FromPolygons(vs, fs)
    tilt = math.radians(S.PLATE_TILT)
    n0 = P(math.cos(tilt), math.sin(tilt))
    upp = P(-math.sin(tilt), math.cos(tilt))
    c0 = P(*S.PLATE_C)
    R = S.PLATE_R

    def depth(pt):
        hit, nrm, _, dist = bvh.ray_cast(Vector(pt + n0 * 1.5), Vector(-n0))
        return None if hit is None else 1.5 - dist

    h0 = depth(c0)
    ctx.sockets['Chest'] = ('Chest', c0 + n0 * (h0 or 0.0), n0.copy(), upp.copy())
    num = 0
    for dy, xs in S.PLATE_ROWS:
        for x in xs:
            num += 1
            c = c0 + upp * dy + X_AXIS * x
            sm = [(0.0, 0.0)] + [(0.62 * R * math.cos(math.radians(90 + 60 * k)), 0.62 * R * math.sin(math.radians(90 + 60 * k))) for k in range(6)]
            hc = depth(c)
            hc = 0.0 if hc is None else hc
            hv = []
            for sx, sy in sm:
                h = depth(c + X_AXIS * sx + upp * sy)
                hv.append(max(hc - 0.30, hc - 0.30 if h is None else h))
            A = np.array([[1.0, sx, sy] for sx, sy in sm])
            coef, *_ = np.linalg.lstsq(A, np.array(hv), rcond=None)
            a_, b_, c_ = coef
            b_, c_ = float(np.clip(b_, -0.9, 0.9)), float(np.clip(c_, -0.9, 0.9))
            resid = max(hv[i] - (a_ + b_ * sm[i][0] + c_ * sm[i][1]) for i in range(len(sm)))
            nz = norm(n0 - X_AXIS * b_ - upp * c_)
            centre = c + n0 * (a_ + max(resid, 0.0)) + nz * (0.035 + 0.03)
            px = norm(X_AXIS - nz * float(np.dot(X_AXIS, nz)))
            py = np.cross(nz, px)
            rot = np.stack([px, py, nz], axis=1)
            name = 'ArmourPlate_%02d' % num
            part = Part(name, smooth=False, group='plates')
            isl = 'plate%d' % num

            def uvp(xl, yl):
                return (0.5 + xl / (2.3 * R), 0.5 + yl / (2.3 * R))
            hexa = [(math.cos(math.radians(90 + 60 * k)), math.sin(math.radians(90 + 60 * k))) for k in range(6)]
            cz = part.add_v((0, 0, 0.03 + 0.022), {})
            ring_a = [part.add_v((hx * R * 0.5, hy * R * 0.5, 0.03 + 0.014), {}) for hx, hy in hexa]
            ring_b = [part.add_v((hx * (R - 0.03), hy * (R - 0.03), 0.03), {}) for hx, hy in hexa]
            ring_c = [part.add_v((hx * R, hy * R, 0.0), {}) for hx, hy in hexa]
            ring_d = [part.add_v((hx * R, hy * R, -0.03), {}) for hx, hy in hexa]
            cb = part.add_v((0, 0, -0.03), {})
            dark = (0.03, 0.03)
            for k in range(6):
                k2 = (k + 1) % 6
                va, vb = part.v[ring_a[k]], part.v[ring_a[k2]]
                part.add_f((cz, ring_a[k], ring_a[k2]), ((0.5, 0.5), uvp(va[0], va[1]), uvp(vb[0], vb[1])), isl)
                for r0, r1, front in ((ring_a, ring_b, True), (ring_b, ring_c, True), (ring_c, ring_d, False)):
                    q = (r0[k], r1[k], r1[k2], r0[k2])
                    uv = [uvp(part.v[j][0], part.v[j][1]) for j in q] if front else [dark] * 4
                    part.add_f(q, uv, isl)
                part.add_f((cb, ring_d[k2], ring_d[k]), (dark, dark, dark), isl)
            ctx.plates.append((name, centre, rot, part))
            ctx.island(isl, 136, 136, 'plate', num=num)
    return ctx.plates


# ---------------------------------------------------------------- everything

def build_all():
    ctx = Ctx()
    build_trunk(ctx)
    build_dorsal(ctx)
    leg = build_leg(ctx)
    ctx.add(leg)
    ctx.add(leg.mirrored())
    arm = build_wing_arm(ctx)
    ctx.add(arm)
    ctx.add(arm.mirrored())
    sh = build_shoulder(ctx)
    ctx.add(sh)
    ctx.add(sh.mirrored())
    build_head(ctx)
    mem = build_membrane(ctx)
    ctx.add(mem)
    ctx.add(mem.mirrored())
    build_plates(ctx)
    return ctx
