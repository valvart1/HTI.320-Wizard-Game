# Rig solver and pose parameters. A pose is a small dict of numbers in dragon space (hips, spine, head target, tail
# angles, foot targets, wing points); solve() turns it into local bone transforms: analytic leg IK with planted feet,
# a two-parameter neck arch, world-space tail with a ground clamp, wings aimed from key points.
import math
import numpy as np
from mathutils import Matrix
from dg_common import P, norm, lerp, smooth, rot_axis, rot_between, frame_from, FPS
import dg_spec as S

X = np.array((1.0, 0.0, 0.0))
Y = np.array((0.0, 1.0, 0.0))
Z = np.array((0.0, 0.0, 1.0))
FWD = -Y

BODY_FLOOR = 0.03                    # lowest allowed height of the keel and the belly in ground-contact poses
WING_FLOOR = (0.24, 0.27, 0.10)      # lowest allowed height of the elbow, the wrist and the finger tips
TAIL_R = [0.37, 0.30, 0.235, 0.18, 0.13, 0.09, 0.06, 0.035]      # tail half-height at the end of each tail bone
REST_TAIL_ELEV = [-15.3, -19.0, -19.0, -18.0, -12.3, -9.0, -4.9, -1.9]


def ypr(pitch=0.0, yaw=0.0, roll=0.0):
    """Rotation in armature axes: pitch = nose up, yaw = turn to the dragon's left, roll = right side down (degrees)."""
    return rot_axis(Z, math.radians(yaw)) @ rot_axis(X, -math.radians(pitch)) @ rot_axis(FWD, math.radians(roll))


def wing_gen(raise_=0.0, sweep=0.0, pitch=0.0, hum=-9.8, fore=24.4, f1=-15.7, f2=-58.8, f3=-88.3, tilt=0.0):
    """Left-wing key points (elbow, wrist, three finger tips) in chest-rest space from a plane orientation and
    in-plane joint angles (degrees from the span axis toward forward). pitch = leading edge up, raise = tip up,
    sweep = tip forward."""
    R = rot_axis(Z, -math.radians(sweep)) @ rot_axis(Y, -math.radians(raise_)) @ rot_axis(X, -math.radians(pitch))
    # tilt: nose-down rotation of the whole stroke, so an upright body can still beat its wings up and down
    R = rot_axis(X, math.radians(tilt)) @ R

    def d(a):
        a = math.radians(a)
        return R @ (X * math.cos(a) + FWD * math.sin(a))
    sh, el, wr = P(*S.SHOULDER), P(*S.ELBOW), P(*S.WRIST)
    Lh, Lf = np.linalg.norm(el - sh), np.linalg.norm(wr - el)
    Ls = [np.linalg.norm(P(*t) - wr) for t in (S.F1, S.F2, S.F3)]
    E = sh + d(hum) * Lh
    W = E + d(fore) * Lf
    return np.array([E, W, W + d(f1) * Ls[0], W + d(f2) * Ls[1], W + d(f3) * Ls[2]])


REST_WING = np.array([P(*S.ELBOW), P(*S.WRIST), P(*S.F1), P(*S.F2), P(*S.F3)])


def base_pose():
    """The rest pose expressed as pose parameters."""
    return dict(
        hip_pos=np.zeros(3), hip_rot=np.zeros(3), spine=np.zeros(3), ribs=np.array(1.0), throat=np.array(0.0),
        head_pos=np.array((3.55, 3.85, 0.0)), neck_arch=np.array(3.0), neck_shape=np.array(0.0), head_rot=np.array((-20.0, 0.0, 0.0)),
        jaw=np.array(0.0),
        tail_elev=np.array(REST_TAIL_ELEV), tail_yaw=np.zeros(8), tail_free=np.array(0.0),
        footw_L=np.array(S.BALL), footw_R=np.array((S.BALL[0], S.BALL[1], -S.BALL[2])),
        footh_L=np.array(S.BALL), footh_R=np.array((S.BALL[0], S.BALL[1], -S.BALL[2])),
        legfree_L=np.array(0.0), legfree_R=np.array(0.0), foot_pitch_L=np.array(45.0), foot_pitch_R=np.array(45.0),
        foot_yaw_L=np.array(0.0), foot_yaw_R=np.array(0.0), toe_pitch_L=np.array(0.0), toe_pitch_R=np.array(0.0),
        knee_L=np.array((1.0, 0.0, 0.25)), knee_R=np.array((1.0, 0.0, -0.25)),
        wingL=REST_WING.copy(), wingR=REST_WING.copy(), curlL=np.array(0.0), curlR=np.array(0.0),
        shrugL=np.array(0.0), shrugR=np.array(0.0),
        # crest: 1 lays the dorsal spikes over the shoulders flat; ribs_sag: the ribcage sags this far (m) onto the
        # ground; pin: 1 holds the chest where it is in the prone pose X0 whatever the hips do (the portcullis);
        # wing_floor: 1 keeps elbows, wrists and finger tips above the ground
        crest=np.array(0.0), ribs_sag=np.array(0.0), pin=np.array(0.0), wing_floor=np.array(0.0),
        # neck_root: 1 keeps the two lowest neck bones where the chest carries them; only the upper neck reaches
        neck_root=np.array(0.0))


def mix(a, b, t):
    return {k: a[k] + (b[k] - a[k]) * t for k in a}


def mod(p, **kw):
    """Copy of a pose with some parameters replaced (arrays) or offset (keys ending in '+')."""
    q = {k: np.array(v, dtype=float) for k, v in p.items()}
    for k, v in kw.items():
        if k.endswith('_add'):
            q[k[:-4]] = q[k[:-4]] + np.array(v, dtype=float)
        else:
            q[k] = np.array(v, dtype=float)
    return q


class Rig:
    def __init__(self, arm):
        self.names = [b.name for b in arm.data.bones]
        self.par = {b.name: (b.parent.name if b.parent else None) for b in arm.data.bones}
        self.rest = {b.name: np.array(b.matrix_local) for b in arm.data.bones}
        self.rinv = {k: np.linalg.inv(v) for k, v in self.rest.items()}
        self.len = {b.name: b.length for b in arm.data.bones}
        self.lrest = {k: (self.rinv[self.par[k]] @ self.rest[k] if self.par[k] else self.rest[k]) for k in self.names}
        self.M = {}
        self.basis = {}
        self.pin_ref = None             # (position of the Chest bone's head, its world rotation) in the prone pose X0
        head = {b[0]: P(*b[2]) for b in S.BONES}
        tail = {b[0]: P(*b[3]) for b in S.BONES}
        self.head0, self.tail0 = head, tail
        # rest frames used by aim(): (direction, hint) pairs built exactly like the posed ones
        self.rf = {}
        for i in range(1, 6):
            self.rf['Neck%d' % i] = frame_from(tail['Neck%d' % i] - head['Neck%d' % i], X)
        for i in range(1, 9):
            self.rf['Tail%d' % i] = frame_from(tail['Tail%d' % i] - head['Tail%d' % i], X)
        self.leg = {}
        for sg, sfx in ((1, '_L'), (-1, '_R')):
            hip, knee, ank, ball = head['Thigh' + sfx], head['Shin' + sfx], head['Foot' + sfx], head['Toes' + sfx]
            hinge = norm(np.cross(knee - hip, ank - knee))
            self.rf['Thigh' + sfx] = frame_from(knee - hip, hinge)
            self.rf['Shin' + sfx] = frame_from(ank - knee, hinge)
            self.rf['Foot' + sfx] = frame_from(ball - ank, X)
            self.rf['Toes' + sfx] = frame_from(tail['Toes' + sfx] - ball, Z)
            self.leg[sfx] = (np.linalg.norm(knee - hip), np.linalg.norm(ank - knee), np.linalg.norm(ball - ank))
            self.fing = [float(np.linalg.norm(P(*t_) - P(*S.WRIST))) for t_ in (S.F1, S.F2, S.F3)]
            n0 = norm(np.cross(tail['WingF1c' + sfx] - head['WingF1a' + sfx], tail['WingF3c' + sfx] - head['WingF3a' + sfx])) * sg
            self.wing_n0 = n0 if sg == 1 else self.wing_n0
            for b in ['WingArm', 'WingForearm', 'WingHand'] + ['WingF%d%s' % (f, q) for f in (1, 2, 3) for q in 'abc']:
                self.rf[b + sfx] = frame_from(tail[b + sfx] - head[b + sfx], n0)

    # -- low level
    def _put(self, name, R3=None, loc=None, scale=None):
        b = np.eye(4)
        if R3 is not None:
            b[:3, :3] = R3
        if scale is not None:
            b[:3, :3] = b[:3, :3] * scale
        if loc is not None:
            b[:3, 3] = loc
        p = self.par[name]
        self.M[name] = (self.M[p] if p else np.eye(4)) @ self.lrest[name] @ b
        self.basis[name] = (None if loc is None else np.array(loc, dtype=float), None if R3 is None else np.array(R3),
                            None if scale is None else float(scale))

    def _pre(self, name):
        p = self.par[name]
        return (self.M[p] if p else np.eye(4)) @ self.lrest[name]

    def _world(self, name, W3, loc=None):
        self._put(name, self._pre(name)[:3, :3].T @ W3, loc)

    def _delta(self, name, D3, loc=None, scale=None):
        Rr = self.rest[name][:3, :3]
        self._put(name, Rr.T @ D3 @ Rr, loc, scale)

    def _aim(self, name, direction, hint):
        W = frame_from(direction, hint) @ self.rf[name].T @ self.rest[name][:3, :3]
        self._world(name, W)

    def carry(self, bone):
        """Matrix that moves rest-space points with a posed bone."""
        return self.M[bone] @ self.rinv[bone]

    # -- the solver
    def solve_body(self, p):
        """Root, hips, spine, ribs: enough to know where the chest is."""
        self.M, self.basis = {}, {}
        self._put('Root')
        Rr = self.rest['Hips'][:3, :3]
        off = P(*p['hip_pos'])
        sp = p['spine']

        def hips_spine(o):
            self._delta('Hips', ypr(*p['hip_rot']), loc=Rr.T @ o)
            for name, share in (('Spine1', 0.3), ('Spine2', 0.3)):
                self._delta(name, ypr(sp[0] * share, sp[1] * share, sp[2] * share))
        hips_spine(off)
        self._delta('Chest', ypr(sp[0] * 0.4, sp[1] * 0.4, sp[2] * 0.4))
        pin = float(p.get('pin', 0.0))
        if pin > 1e-4 and self.pin_ref is not None:
            # the chest is held (pinned under the portcullis): shift the hips so the chest bone's head stays where
            # it was in X0, and give the chest bone X0's world rotation. The hips then swing about the chest.
            ref_pos, ref_R = self.pin_ref
            hips_spine(off + (ref_pos - self._pre('Chest')[:3, 3]) * pin)
            if pin > 0.9999:
                self._world('Chest', ref_R)
            else:
                self._delta('Chest', ypr(sp[0] * 0.4, sp[1] * 0.4, sp[2] * 0.4))
                qa = Matrix(self.M['Chest'][:3, :3].tolist()).to_quaternion()
                qb = Matrix(ref_R.tolist()).to_quaternion()
                self._world('Chest', np.array(qa.slerp(qb, pin).to_matrix()))
        sag = float(p.get('ribs_sag', 0.0))
        fl = float(p.get('wing_floor', 0.0)) * (1.0 - pin)
        if fl > 1e-4:
            # a body on the ground (the crash): if the keel, the belly or the neck base would go under the floor, lift
            # the hips by that much. Pinned poses are tuned by hand and left alone.
            keel = 0.62 * (sag + 0.71 * (float(p['ribs']) - 1.0))
            low = 9.0
            for bone, q in (('Chest', P(1.40, 1.03 - keel)), ('Chest', P(1.90, 1.38)), ('Chest', P(2.30, 1.92)), ('Spine1', P(0.70, 1.57)),
                            ('Hips', P(0.10, 1.43))):
                low = min(low, float((self.carry(bone) @ np.append(q, 1.0))[2]))
            if low < BODY_FLOOR:
                Mc = self.M['Chest'][:3, :3].copy()
                hips_spine(self.M['Hips'][:3, 3] - self.rest['Hips'][:3, 3] + Z * (BODY_FLOOR - low) * fl)
                self._world('Chest', Mc)
        self._put('Ribs', scale=float(p['ribs']), loc=(0.0, sag, 0.0) if abs(sag) > 1e-6 else None)
        cr = float(p.get('crest', 0.0))
        self._put('Crest', loc=(self.rest['Crest'][:3, :3].T @ P(S.CREST_FLAT[0] * cr, S.CREST_FLAT[1] * cr)) if abs(cr) > 1e-6 else None)

    def solve(self, p):
        self.solve_body(p)
        # ---- neck and head
        Bn = self._pre('Neck1')[:3, 3]
        lens = [self.len['Neck%d' % i] for i in range(1, 6)]
        Tg = P(*p['head_pos'])
        h, phis = solve_neck(Bn, Tg, lens, float(p['neck_arch']), float(p['neck_shape']))
        side = np.cross(Z, h)
        hr = p['head_rot']
        roll = math.radians(float(hr[2]))
        dirs = [h * math.cos(phis[i]) + Z * math.sin(phis[i]) for i in range(5)]
        hints = [rot_axis(dirs[i], roll * (i + 1) / 7.0) @ side for i in range(5)]
        kroot = float(p.get('neck_root', 0.0))
        if kroot > 1e-4:
            # The root of the neck keeps its place on the chest (the two lowest bones stay as in the rest pose, carried
            # by the chest) and only the upper three bones reach for the head: the head can loll far to one side without
            # the neck's root sweeping over the ward plates under it. No twist is added bone to bone (each hint is the
            # one before, turned by the shortest arc); the twist the head asks for is spread over the upper bones.
            Rc = self.carry('Chest')[:3, :3]
            for i in (0, 1):
                dr = Rc @ norm(self.tail0['Neck%d' % (i + 1)] - self.head0['Neck%d' % (i + 1)])
                dirs[i] = norm(lerp(dirs[i], dr, kroot))
            P2 = Bn + dirs[0] * lens[0] + dirs[1] * lens[1]
            h2, ph2 = solve_neck(P2, Tg, lens[2:], float(p['neck_arch']), float(p['neck_shape']))
            for i in range(3):
                dirs[2 + i] = h2 * math.cos(ph2[i]) + Z * math.sin(ph2[i])
            left = Rc @ X
            hints = []
            for i in range(5):
                hv = left if i < 2 else rot_between(dirs[i - 1], dirs[i]) @ hints[i - 1]
                hints.append(norm(hv - dirs[i] * float(np.dot(hv, dirs[i]))))
            Hl = ypr(hr[0] - S.HEAD_PITCH, hr[1], hr[2]) @ X
            want = Hl - dirs[4] * float(np.dot(Hl, dirs[4]))
            if float(np.linalg.norm(want)) > 1e-3:
                want = norm(want)
                ang = math.atan2(float(np.dot(np.cross(hints[4], want), dirs[4])), float(np.dot(hints[4], want)))
                for i in (2, 3, 4):
                    hints[i] = rot_axis(dirs[i], ang * 0.8 * (i - 1) / 3.0) @ hints[i]
        for i in range(5):
            self._aim('Neck%d' % (i + 1), dirs[i], hints[i])
            if i == 1:
                self._put('Throat', loc=(0.0, float(p['throat']), 0.0))
        self._world('Head', ypr(hr[0] - S.HEAD_PITCH, hr[1], hr[2]) @ self.rest['Head'][:3, :3])
        self._delta('Jaw', ypr(-float(p['jaw'])))
        # ---- tail: world elevation and yaw per bone, clamped to the ground
        hyaw = float(p['hip_rot'][1])
        carry = self.carry('Hips')[:3, :3]
        free = float(p['tail_free'])
        for i in range(8):
            name = 'Tail%d' % (i + 1)
            pos = self._pre(name)[:3, 3]
            e = math.radians(float(p['tail_elev'][i]))
            psi = math.radians(float(p['tail_yaw'][i]) + hyaw)
            b = np.array((math.sin(psi), math.cos(psi), 0.0))
            L = self.len[name]
            zmin = TAIL_R[i] * 0.95 + 0.035
            Lc = L + (0.40 if i == 7 else 0.0)                    # the end spikes reach past the last joint
            if free < 0.999 and pos[2] + Lc * math.sin(e) < zmin:
                e2 = math.asin(float(np.clip((zmin - pos[2]) / Lc, -1, 1)))
                e = lerp(e2, e, free)
            d = b * math.cos(e) + Z * math.sin(e)
            self._aim(name, d, np.array((math.cos(psi), -math.sin(psi), 0.0)))
        # ---- legs
        hc = self.carry('Hips')
        for sg, sfx in ((1, '_L'), (-1, '_R')):
            L1, L2, L3 = self.leg[sfx]
            H = self._pre('Thigh' + sfx)[:3, 3]
            bw = P(*p['footw' + sfx])
            bh = (hc @ np.append(P(*p['footh' + sfx]), 1.0))[:3]
            ball = lerp(bw, bh, float(p['legfree' + sfx]))
            psi = math.radians(float(p['foot_yaw' + sfx]))
            td = np.array((sg * math.sin(psi), -math.cos(psi), 0.0))
            a = math.radians(float(p['foot_pitch' + sfx]))
            ank = ball + L3 * (-td * math.cos(a) + Z * math.sin(a))
            v = ank - H
            dist = float(np.linalg.norm(v))
            vh = v / dist
            dc = float(np.clip(dist, abs(L1 - L2) + 0.02, L1 + L2 - 0.004))
            ank_e = H + vh * dc
            aa = (L1 * L1 - L2 * L2 + dc * dc) / (2 * dc)
            hh = math.sqrt(max(L1 * L1 - aa * aa, 0.0))
            pole = P(*p['knee' + sfx])
            pp = pole - vh * float(np.dot(pole, vh))
            pp = norm(pp) if np.linalg.norm(pp) > 1e-6 else norm(np.cross(vh, X))
            knee = H + vh * aa + pp * hh
            hinge = np.cross(knee - H, ank_e - knee)
            hinge = norm(hinge) if np.linalg.norm(hinge) > 1e-6 else norm(np.cross(pp, vh))
            self._aim('Thigh' + sfx, knee - H, hinge)
            self._aim('Shin' + sfx, ank_e - knee, hinge)
            ball_e = ball + (ank_e - ank)
            self._aim('Foot' + sfx, ball_e - ank_e, np.cross(Z, td))
            tp = math.radians(float(p['toe_pitch' + sfx]))
            self._aim('Toes' + sfx, td * math.cos(tp) + Z * math.sin(tp), Z)
        # ---- wings
        Rc = self.carry('Chest')[:3, :3]
        for sg, sfx, key, ck, sk in ((1, '_L', 'wingL', 'curlL', 'shrugL'), (-1, '_R', 'wingR', 'curlR', 'shrugR')):
            pts = np.array(p[key], dtype=float)
            sh = P(*S.SHOULDER)
            dA, dF = norm(pts[0] - sh), norm(pts[1] - pts[0])
            dfs = [norm(pts[2 + i] - pts[1]) for i in range(3)]
            n = norm(np.cross(dfs[0], dfs[2]))
            mir = np.array((sg, 1.0, 1.0))
            shrug = float(p[sk])
            self._delta('WingShoulder' + sfx, ypr(0, 0, -sg * shrug))
            Rs = self.carry('WingShoulder' + sfx)[:3, :3] @ self.carry('Chest')[:3, :3].T @ Rc

            def w(vv):
                return Rs @ (vv * mir)
            nw = w(n)
            dAw, dFw, dfw = w(dA), w(dF), [w(d) for d in dfs]
            floor = float(p.get('wing_floor', 0.0))
            if floor > 1e-4:
                # keep the elbow, the wrist and the finger tips above the ground (wings lying on it): each bone is
                # tipped up just enough, like the tail's clamp
                def up(o, d, L, zmin):
                    c = (zmin - o[2]) / L
                    if d[2] >= c or abs(c) > 0.999:
                        return d
                    c = d[2] + (c - d[2]) * floor
                    hz = np.array((d[0], d[1], 0.0))
                    hn = float(np.linalg.norm(hz))
                    hz = hz / hn if hn > 1e-6 else np.array((float(sg), 0.0, 0.0))
                    return hz * math.sqrt(max(1.0 - c * c, 0.0)) + Z * c
                Sw = (self.carry('WingShoulder' + sfx) @ np.append(sh * mir, 1.0))[:3]
                dAw = up(Sw, dAw, self.len['WingArm' + sfx], WING_FLOOR[0])
                Ew = Sw + dAw * self.len['WingArm' + sfx]
                dFw = up(Ew, dFw, self.len['WingForearm' + sfx], WING_FLOOR[1])
                Ww = Ew + dFw * self.len['WingForearm' + sfx]
                dfw = [up(Ww, dfw[i], self.fing[i], WING_FLOOR[2]) for i in range(3)]
            self._aim('WingArm' + sfx, dAw, nw)
            self._aim('WingForearm' + sfx, dFw, nw)
            self._aim('WingHand' + sfx, dfw[1], nw)
            self._put('WingThumb' + sfx)
            curl = math.radians(float(p[ck]))
            nw2 = norm(np.cross(dfw[0], dfw[2])) * sg
            if float(np.dot(nw2, nw)) < 0:
                nw2 = -nw2
            Ww = self.M['WingHand' + sfx][:3, 3]
            for fi in range(3):
                d = dfw[fi]
                segs = [self.len['WingF%d%s%s' % (fi + 1, q, sfx)] for q in 'abc']
                for it in range(4):
                    ax = np.cross(d, nw2)
                    dds = [d, rot_axis(ax, -curl * 0.5) @ d, rot_axis(ax, -curl) @ d]
                    if floor <= 1e-4:
                        break
                    # the curled outer segments may dip under the floor although the straight finger does not
                    z1 = Ww[2] + dds[0][2] * segs[0]
                    z2 = z1 + dds[1][2] * segs[1]
                    z3 = z2 + dds[2][2] * segs[2]
                    lack = max(WING_FLOOR[2] + 0.04 - z1, WING_FLOOR[2] + 0.02 - z2, WING_FLOOR[2] - z3)
                    if lack <= 1e-4:
                        break
                    d = norm(d + Z * (lack * floor / sum(segs)) * 1.5)
                for q, dd in zip('abc', dds):
                    self._aim('WingF%d%s%s' % (fi + 1, q, sfx), dd, nw)
        return self.basis

    # -- helpers for pose authoring
    def chest_space(self, p, pts_world):
        """World points (dragon f,u,s rows; left-wing side) -> chest-rest space (Blender axes) for the body pose p."""
        self.solve_body(p)
        inv = np.linalg.inv(self.carry('Chest'))
        return np.array([(inv @ np.append(P(*q), 1.0))[:3] for q in pts_world])

    def shoulder_world(self, p, sg=1):
        self.solve_body(p)
        sh = P(*S.SHOULDER) * np.array((sg, 1, 1))
        return (self.carry('Chest') @ np.append(sh, 1.0))[:3]

    def to_space(self, p, bone, pts_world):
        """World points (f,u,s rows) -> the rest space carried by a posed bone, returned as f,u,s rows."""
        self.solve_body(p)
        inv = np.linalg.inv(self.carry(bone))
        out = []
        for q in pts_world:
            v = (inv @ np.append(P(*q), 1.0))[:3]
            out.append((-v[1], v[2], v[0]))
        return np.array(out)

    def neck_base(self, p):
        """World position (f, u, s) of the neck base for the body pose p."""
        self.solve_body(p)
        v = self._pre('Neck1')[:3, 3]
        return np.array((-v[1], v[2], v[0]))

    def wing_reach(self, p, wrist_fus, tips_fus, pole_fus=(0, 1, 0.3), sg=1):
        """Wing points for a wrist target in the world (two-bone IK for the elbow), in chest-rest space and in the
        left-wing convention. For the right wing (sg = -1) give the targets with their real (negative) s."""
        Sw = self.shoulder_world(p, sg)
        Wt = P(*wrist_fus)
        sh, el, wr = P(*S.SHOULDER), P(*S.ELBOW), P(*S.WRIST)
        L1, L2 = np.linalg.norm(el - sh), np.linalg.norm(wr - el)
        v = Wt - Sw
        dist = float(np.linalg.norm(v))
        vh = v / dist
        dc = min(dist, (L1 + L2) * 0.995)
        aa = (L1 * L1 - L2 * L2 + dc * dc) / (2 * dc)
        hh = math.sqrt(max(L1 * L1 - aa * aa, 0.0))
        pole = P(*pole_fus)
        pp = norm(pole - vh * float(np.dot(pole, vh)))
        E = Sw + vh * aa + pp * hh
        Wr = Sw + vh * dc
        Ls = [np.linalg.norm(P(*t) - wr) for t in (S.F1, S.F2, S.F3)]
        tips = [Wr + norm(P(*t) - Wr) * Ls[i] for i, t in enumerate(tips_fus)]
        inv = np.linalg.inv(self.carry('Chest'))
        mir = np.array((sg, 1.0, 1.0))
        return np.array([(inv @ np.append(q, 1.0))[:3] * mir for q in [E, Wr] + tips])

    def joints(self):
        """World positions that the gates measure, after solve()."""
        out = {}
        for sfx in ('_L', '_R'):
            out['ball' + sfx] = self.M['Toes' + sfx][:3, 3].copy()
            for f in (1, 2, 3):
                m = self.M['WingF%dc%s' % (f, sfx)]
                out['tip%d%s' % (f, sfx)] = (m @ np.array((0, self.len['WingF%dc%s' % (f, sfx)], 0, 1.0)))[:3]
            out['wrist' + sfx] = self.M['WingHand' + sfx][:3, 3].copy()
            out['elbow' + sfx] = self.M['WingForearm' + sfx][:3, 3].copy()
        out['head'] = self.M['Head'][:3, 3].copy()
        m = self.M['Tail8']
        out['tailtip'] = (m @ np.array((0, self.len['Tail8'], 0, 1.0)))[:3]
        return out


def solve_neck(B, T, lens, arch_deg, shape=0.0):
    """Five neck bones from B to T as an arc: elevation runs from th0 at the base to th1 at the skull, linearly
    (shape 0) or steep at the base and then flat (shape 1: a neck draped onto the ground).
    Returns the horizontal direction of the neck plane and the five elevation angles."""
    v = T - B
    hv = np.array((v[0], v[1], 0.0))
    ta = float(np.linalg.norm(hv))
    h = hv / ta if ta > 0.03 else FWD.copy()
    tz = float(v[2])
    Lt = float(sum(lens))
    dist = math.hypot(ta, tz)
    if dist > 0.985 * Lt:
        ta, tz = ta * 0.985 * Lt / dist, tz * 0.985 * Lt / dist
    n = len(lens)
    c1 = np.array((0.0, 0.05, 1.0, 1.0, 1.0)) if n == 5 else np.array([0.0] + [1.0] * (n - 1))
    c = np.linspace(0, 1, n) * (1 - shape) + c1 * shape
    lens = np.asarray(lens)

    def end(th):
        ph = th[0] + (th[1] - th[0]) * c
        return np.array((float(np.sum(lens * np.cos(ph))), float(np.sum(lens * np.sin(ph))))), ph
    elev = math.atan2(tz, ta)
    th = np.array((elev + math.radians(arch_deg), elev - math.radians(arch_deg)))
    tgt = np.array((ta, tz))
    for it in range(30):
        e, ph = end(th)
        r = e - tgt
        if float(np.linalg.norm(r)) < 1e-6:
            break
        J = np.zeros((2, 2))
        for j in range(2):
            d = np.zeros(2)
            d[j] = 1e-5
            J[:, j] = (end(th + d)[0] - e) / 1e-5
        step = np.linalg.solve(J.T @ J + 1e-6 * np.eye(2), -J.T @ r)
        n = float(np.linalg.norm(step))
        if n > 0.4:
            step = step * 0.4 / n
        th = th + step
    return h, end(th)[1]


def basis_to_channels(basis, name):
    """(loc, quaternion wxyz, scale) for one bone from the solver's basis entry."""
    loc, R3, sc = basis.get(name, (None, None, None))
    q = Matrix(R3.tolist()).to_quaternion() if R3 is not None else None
    return (loc if loc is not None else np.zeros(3), np.array((q.w, q.x, q.y, q.z)) if q is not None else np.array((1.0, 0, 0, 0)),
            sc if sc is not None else 1.0)
