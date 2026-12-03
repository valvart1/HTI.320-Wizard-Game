# The hard gates of DESIGN 14.3, measured on a scene that holds the dragon: either the scene build_dragon.py has just
# made (--gates, quick, while iterating) or the FBX re-imported into an empty scene (verify_fbx.py, the real test).
import os, math, json, struct, hashlib
import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import dg_spec as S

TEXTURES = ('Dragon_Body_BaseColor', 'Dragon_Body_Normal', 'Dragon_Body_Mask', 'Dragon_Body_Emission',
            'Dragon_Wing_BaseColor', 'Dragon_Wing_Normal')
FLOOR = -0.02                     # "below the ground" means lower than this
STILL = 0.0005                    # a joint that travels less than this in a frame stands still


def takes_in_file(path):
    raw = open(path, 'rb').read()
    takes = []
    i = 0
    while True:
        i = raw.find(b'\x00\x01AnimStack', i)
        if i < 0:
            break
        j = i
        while j > 0 and 32 <= raw[j - 1] < 127:
            j -= 1
        takes.append(raw[j:i].decode('ascii', 'replace'))
        i += 1
    return sorted(set(takes))


def measure(fbx=None, fast=False, log=print):
    """Returns (results, gates). gates: key -> (passed, text)."""
    sc = bpy.context.scene
    res, gates = {}, {}

    def gate(key, ok, text):
        gates[key] = (bool(ok), text)
        log('%-4s %s  %s' % (key, 'PASS' if ok else 'FAIL', text))

    arm = [o for o in bpy.data.objects if o.type == 'ARMATURE'][0]
    meshes = [o for o in bpy.data.objects if o.type == 'MESH' and not o.name.startswith('STAGE_')]
    body = bpy.data.objects.get('Dragon_Body')
    wings = bpy.data.objects.get('Dragon_Wings')
    plates = sorted([o for o in meshes if o.name.startswith('ArmourPlate_')], key=lambda o: o.name)
    for o in meshes:
        o.hide_viewport = False

    # ---- objects, triangles, bones
    res['objects'] = sorted((o.name, o.type, o.parent.name if o.parent else None, o.parent_bone or None)
                            for o in bpy.data.objects if not o.name.startswith(('STAGE_', 'ViewCam')))
    tris = {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in meshes}
    res['triangles'] = tris
    res['triangles_total'] = sum(tris.values())
    res['vertices'] = {o.name: len(o.data.vertices) for o in meshes}
    gate('H1', res['triangles_total'] <= 25000, 'triangles %d (limit 25000) %s' % (res['triangles_total'], tris))

    bones = [b.name for b in arm.data.bones]
    res['bones'] = len(bones)
    extra = sorted(set(bones) - set(S.BONE_NAMES))
    missing = sorted(set(S.BONE_NAMES) - set(bones))
    max_inf = 0
    for o in (body, wings):
        for v in o.data.vertices:
            max_inf = max(max_inf, sum(1 for g in v.groups if g.weight > 1e-5))
    res['max_influences'] = max_inf
    gate('H2', len(bones) <= 80 and not extra and not missing and max_inf <= 4,
         'bones %d (limit 80), unexpected %s, missing %s, max influences %d' % (len(bones), extra, missing, max_inf))

    # ---- materials, textures, takes: only with the file
    mats = sorted({m.name.split('.')[0] for o in meshes for m in o.data.materials if m})
    res['materials'] = mats
    if fbx:
        folder = os.path.dirname(fbx)
        tex = {}
        for n in TEXTURES:
            pth = os.path.join(folder, n + '.png')
            if os.path.exists(pth):
                with open(pth, 'rb') as fh:
                    data = fh.read()
                tex[n] = struct.unpack('>II', data[16:24])
                res.setdefault('texture_md5', {})[n] = hashlib.md5(data).hexdigest()
        res['textures'] = {k: list(v) for k, v in tex.items()}
        gate('H3', mats == ['Dragon_Body', 'Dragon_Wing'] and len(tex) == 6 and all(max(v) <= 2048 for v in tex.values()),
             'materials %s, textures %s' % (mats, {k: '%dx%d' % v for k, v in tex.items()}))
        takes = takes_in_file(fbx)
        res['takes_in_file'] = takes

    # ---- actions
    acts = {}
    other_actions = 0
    for a in bpy.data.actions:
        parts = a.name.split('|')
        if len(parts) > 1 and parts[0] != arm.name:
            other_actions += 1          # constant curves of the bone-parented sockets
            continue
        acts[parts[1] if len(parts) > 1 else parts[0]] = a
    res['socket_actions'] = other_actions
    res['actions'] = {n: [float(a.frame_range[0]), float(a.frame_range[1])] for n, a in sorted(acts.items())}
    ok = True
    msg = []
    for name, frames, loop in S.CLIPS:            # the contract's twelve and the extras (Downed, Fly, Glide, the variants)
        if name not in acts:
            ok = False
            msg.append('%s missing' % name)
            continue
        ln = acts[name].frame_range[1] - acts[name].frame_range[0]
        if abs(ln - frames) > 1.0:
            ok = False
        msg.append('%s %.0f' % (name, ln))
    if fbx:
        ok = ok and all(c[0] in takes for c in S.CLIPS)
        gate('H4', ok, 'clips (frames): %s; takes in the file: %s' % (', '.join(msg), takes))
    else:
        gate('H4', ok, 'clips (frames): %s' % ', '.join(msg))
    if arm.animation_data is None:
        arm.animation_data_create()

    def use(name):
        a = acts[name]
        arm.animation_data.action = a
        try:
            arm.animation_data.action_slot = a.slots[0]
        except Exception:
            pass
        return int(round(a.frame_range[0])), int(round(a.frame_range[1]))

    def pose_at(name, fr):
        f0, f1 = use(name)
        sc.frame_set(f0 + fr if fr >= 0 else f1 + 1 + fr)
        bpy.context.view_layer.update()
        return {pb.name: pb.matrix.copy() for pb in arm.pose.bones}

    def pose_diff(pa, pb_, names=None):
        worst, wb = 0.0, None
        for n in (names or pa):
            q1, q2 = pa[n].to_quaternion(), pb_[n].to_quaternion()
            ang = math.degrees(q1.rotation_difference(q2).angle)
            ang = min(ang, 360 - ang)
            d = (pa[n].translation - pb_[n].translation).length * 100      # cm
            if max(ang, d) > worst:
                worst, wb = max(ang, d), n
        return worst, wb

    # ---- H5 loops and chain poses
    msg = []
    ok = True
    for name, frames, loop in S.CLIPS:
        if loop and name in acts:
            w, b = pose_diff(pose_at(name, 0), pose_at(name, -1))
            msg.append('%s loop %.3f' % (name, w))
            ok = ok and w < 0.5
    chains = {'I0': [('Idle', 0), ('FireBreath', 0), ('FireBreath', -1), ('FireballShot', 0), ('FireballShot', -1), ('Roar', 0),
                     ('Roar', -1), ('GetHit', 0), ('GetHit', -1), ('TakeOff', 0), ('Land', -1), ('GetHitB', 0), ('GetHitB', -1),
                     ('FireBreathB', 0), ('FireBreathB', -1)],
              'H0': [('Hover', 0), ('TakeOff', -1), ('Land', 0)],
              'D0': [('Dive', 0), ('Crash', 0)],
              'X0': [('Downed', 0), ('Crash', -1), ('Death', 0)]}
    for key, lst in chains.items():
        lst = [(c, f) for c, f in lst if c in acts]
        if not lst:
            continue
        ref = pose_at(*lst[0])
        worst = 0.0
        for c, f in lst[1:]:
            w, b = pose_diff(ref, pose_at(c, f))
            worst = max(worst, w)
            if w >= 0.5:
                msg.append('%s vs %s[%d] %.2f at %s' % (key, c, f, w, b))
        msg.append('%s chain %.3f' % (key, worst))
        ok = ok and worst < 0.5
    gate('H5', ok, 'worst difference per bone (degrees or cm): ' + '; '.join(msg))

    def eval_verts(objs):
        dg = bpy.context.evaluated_depsgraph_get()
        out = []
        for o in objs:
            e = o.evaluated_get(dg)
            me = e.to_mesh()
            co = np.empty(len(me.vertices) * 3, np.float32)
            me.vertices.foreach_get('co', co)
            co = co.reshape(-1, 3).astype(np.float64)
            M = np.array(e.matrix_world)
            out.append(co @ M[:3, :3].T + M[:3, 3])
            e.to_mesh_clear()
        return out

    body_polys = [tuple(p.vertices) for p in body.data.polygons]
    wing_polys = [tuple(p.vertices) for p in wings.data.polygons]
    all_polys, off = [], 0
    for o in [body, wings] + plates:
        all_polys += [tuple(i + off for i in p.vertices) for p in o.data.polygons]
        off += len(o.data.vertices)
    gi = {g.name: g.index for g in body.vertex_groups}
    toe_groups = [gi[n] for n in ('Toes_L', 'Toes_R') if n in gi]
    toe_mask = np.zeros(len(body.data.vertices), bool)
    for v in body.data.vertices:
        if any(g.group in toe_groups and g.weight > 0.5 for g in v.groups):
            toe_mask[v.index] = True

    def main_group(o, vi):
        gs = sorted(o.data.vertices[vi].groups, key=lambda g: -g.weight)
        return o.vertex_groups[gs[0].group].name if gs else '?'

    # ---- one pass over every frame of every clip
    step = 3 if fast else 1
    root_move = 0.0
    feet, ground, lowest, width, motion = {}, {}, {}, {}, {}
    air = {}
    stun, vis = [], {}
    band = {}
    pinned = {}
    f_lo, f_hi = S.SHOULDER_BAND
    slices = np.arange(f_lo, f_hi - 1e-6, 0.2)
    track = ('Hips', 'Head', 'Shin_L', 'Tail5', 'WingHand_L')
    vheads = {n: [] for pair in S.VARIANTS.items() for n in pair}
    for name, frames, loop in S.CLIPS:
        if name not in acts:
            continue
        f0, f1 = use(name)
        r0 = None
        balls0 = None
        prev = None
        mo = {b: [0, 0.0] for b in track}
        for fr in range(f0, f1 + 1, step):
            k = fr - f0
            sc.frame_set(fr)
            bpy.context.view_layer.update()
            rm = arm.matrix_world @ arm.pose.bones['Root'].matrix
            if r0 is None:
                r0 = rm.copy()
            root_move = max(root_move, (rm.translation - r0.translation).length,
                            math.degrees(rm.to_quaternion().rotation_difference(r0.to_quaternion()).angle))
            cur = {b: (arm.matrix_world @ arm.pose.bones[b].matrix).translation.copy() for b in track}
            if prev is not None and step == 1:
                for b in track:
                    d = (cur[b] - prev[b]).length
                    mo[b][0] += 1 if d < STILL else 0
                    mo[b][1] = max(mo[b][1], d)
            prev = cur
            if name in vheads:
                vheads[name].append(cur['Head'].copy())
            if name in S.GROUND_CLIPS:
                balls = [(arm.matrix_world @ arm.pose.bones['Toes' + s].matrix).translation.copy() for s in ('_L', '_R')]
                if balls0 is None:
                    balls0 = balls
                    feet[name] = [0.0, 9.0, -9.0]
                for a_, b_ in zip(balls, balls0):
                    feet[name][0] = max(feet[name][0], (a_ - b_).length)
                    feet[name][1] = min(feet[name][1], a_.z)
                    feet[name][2] = max(feet[name][2], a_.z)
            vs = eval_verts([body, wings] + plates)
            vb, vw = vs[0], vs[1]
            vp = np.vstack(vs[2:]) if plates else np.zeros((0, 3))
            allv = np.vstack([vb, vw, vp])
            zmins = (float(vb[:, 2].min()), float(vw[:, 2].min()), float(vp[:, 2].min()) if len(vp) else 9.0)
            zmin = min(zmins)
            # which stretch of the clip this frame belongs to
            part = name
            if name == 'Crash':
                part = 'Crash 0-14' if k < 15 else 'Crash 15-'
            if zmin < ground.get(part, 9.0):
                ground[part] = zmin
                which = int(np.argmin(zmins))
                if which == 0:
                    lowest[part] = '%s frame %d' % (main_group(body, int(np.argmin(vb[:, 2]))), k)
                elif which == 1:
                    lowest[part] = 'wing %s frame %d' % (main_group(wings, int(np.argmin(vw[:, 2]))), k)
                else:
                    lowest[part] = 'plate frame %d' % k
            wd = float(allv[:, 0].max() - allv[:, 0].min())
            wpart = name
            if name == 'Land':
                wpart = 'Land 30-' if k >= 30 else 'Land 0-29'
            if name == 'TakeOff':
                wpart = 'TakeOff 0-26' if k <= 26 else 'TakeOff 27-'
            width[wpart] = max(width.get(wpart, 0.0), wd)
            if name in ('Hover', 'TakeOff', 'Land'):
                toes = float(vb[toe_mask, 2].min())
                a = air.setdefault(name, [9.0, 0])
                if zmin - toes < a[0]:
                    air[name] = [zmin - toes, k]
            if name == 'Stunned' and plates:
                c = sum((p.matrix_world.translation for p in plates), Vector()) / len(plates)
                ch = bpy.data.objects.get('Chest')
                zdir = (ch.matrix_world.to_3x3() @ Vector((0, 0, 1))).normalized()
                stun.append((c.copy(), zdir))
                bvh = BVHTree.FromPolygons([Vector(v) for v in np.vstack([vb, vw])],
                                           body_polys + [tuple(i + len(vb) for i in p) for p in wing_polys])
                for dist in S.STUN_VIEW:
                    eye = Vector((0.0, -dist, S.PLAYER_EYE))
                    for pi, pv in enumerate(vs[2:]):
                        cen = pv.mean(axis=0)
                        u_, s_, vt = np.linalg.svd(pv - cen)
                        n = vt[2]
                        h = (pv - cen) @ n
                        if np.sum(h < h.min() + 0.004) < np.sum(h > h.max() - 0.004):
                            n, h = -n, -h
                        seen = 0
                        pts = pv[np.argsort(-h)[:19]]
                        for q in pts:
                            q = Vector(q + n * 0.01)
                            d = q - eye
                            L = d.length
                            hit = bvh.ray_cast(eye, d / L, L)
                            if hit[0] is None or hit[3] > L - 0.03:
                                seen += 1
                        key = plates[pi].name[-2:]
                        fr_ = seen / len(pts)
                        if fr_ < vis.get(key, (2.0, 0, 0))[0]:
                            vis[key] = (fr_, k, dist)
            if name in ('Downed', 'Death') or (name == 'Crash' and fr == f1):
                key = 'CrashEnd' if name == 'Crash' else name
                f_ = -allv[:, 1]
                # the surface itself, not only its vertices: rays straight down on a 5 cm grid over the band
                bv = BVHTree.FromPolygons([Vector(v) for v in allv], all_polys)
                fs = np.arange(f_lo + 0.025, f_hi, 0.05)
                ss = np.arange(-1.375, 1.4, 0.05)
                grid = np.zeros((len(fs), len(ss)))
                for i_, fv in enumerate(fs):
                    for j_, sv in enumerate(ss):
                        hit = bv.ray_cast(Vector((sv, -fv, 6.0)), Vector((0, 0, -1)))
                        grid[i_, j_] = hit[0].z if hit[0] is not None else 0.0
                col = grid.max(axis=1)                               # the top at each f, over the width
                tops = [float(col[(fs >= a_) & (fs < a_ + 0.2)].max()) for a_ in slices]
                tops[0] = max(tops[0], 0.0)
                # across the width, at the portcullis line: left shoulder, spine, right shoulder
                m = np.abs(fs - S.PORTCULLIS_F) <= 0.15
                cross = [float(grid[m][:, (ss >= s0) & (ss < s1)].max()) for s0, s1 in ((-1.1, -0.3), (-0.3, 0.3), (0.3, 1.1))]
                wf = vw[np.abs(vw[:, 0]) > 2.5]
                b = band.setdefault(key, dict(top_max=0.0, top_min=9.0, slice_min=9.0, cross_spread=0.0, wing_front_f=-9.0, frame_max=0))
                vtop = float(allv[(f_ >= f_lo) & (f_ <= f_hi), 2].max())
                if vtop > b['top_max']:
                    b['top_max'], b['frame_max'] = vtop, k
                b['top_min'] = min(b['top_min'], vtop)
                b['slice_min'] = min(b['slice_min'], min(tops))
                b['cross_spread'] = max(b['cross_spread'], max(cross) - min(cross))
                if len(wf):
                    b['wing_front_f'] = max(b['wing_front_f'], float(-wf[:, 1].min()))
                if k == 0 or key == 'CrashEnd':
                    b['profile'] = [round(t, 3) for t in tops]
                    b['cross'] = [round(t, 3) for t in cross]
                pm = {n: (arm.matrix_world @ arm.pose.bones[n].matrix).copy() for n in ('Chest', 'WingShoulder_L', 'WingShoulder_R')}
                if key in ('Downed', 'Death'):
                    ref = pinned.setdefault(key, dict(ref=pm, worst=0.0))
                    ref['worst'] = max(ref['worst'], pose_diff(ref['ref'], pm)[0])
        motion[name] = {b: dict(still_frames=mo[b][0], max_step=round(mo[b][1], 3)) for b in track}
    res['root_motion'] = root_move
    res['feet'] = feet
    res['ground_min_z'] = ground
    res['lowest_part'] = lowest
    res['width'] = width
    res['air_lowest_minus_toes'] = air
    res['motion'] = motion
    ok = root_move < 1e-3
    ok = ok and all(v[0] <= 0.03 and abs(v[1] - 0.10) <= 0.03 and abs(v[2] - 0.10) <= 0.03 for v in feet.values())
    floor_clips = [n for n in ground if n not in tuple(S.AIR_ONLY) + ('Crash 0-14',)]
    ok = ok and all(ground[n] >= FLOOR for n in floor_clips)
    gate('H6', ok, 'root motion %.5f; feet (drift m, min z, max z): %s; lowest point, body + wings + plates (limit %.2f in every '
         'clip but %s and Crash before its impact): %s' % (root_move, {k: [round(x, 3) for x in v] for k, v in feet.items()}, FLOOR,
                                                           ', '.join(S.AIR_ONLY),
                                                              {k: '%.3f (%s)' % (v, lowest.get(k, '')) for k, v in ground.items()}))

    # ---- rest pose: sockets, plates, size
    arm.animation_data.action = None
    for pb in arm.pose.bones:
        pb.location = (0, 0, 0)
        pb.rotation_quaternion = (1, 0, 0, 0)
        pb.rotation_euler = (0, 0, 0)
        pb.scale = (1, 1, 1)
    sc.frame_set(0)
    bpy.context.view_layer.update()

    def bone_dir(n):
        b = arm.data.bones[n]
        return (arm.matrix_world.to_3x3() @ (b.tail_local - b.head_local)).normalized()

    def zaxis(o):
        return (o.matrix_world.to_3x3() @ Vector((0, 0, 1))).normalized()

    def yaxis(o):
        return (o.matrix_world.to_3x3() @ Vector((0, 1, 0))).normalized()

    tilt = math.radians(S.PLATE_TILT)
    expect = {'Mouth': ('Head', bone_dir('Head')), 'Head': ('Head', bone_dir('Head')),
              'Chest': ('Chest', Vector((0, -math.cos(tilt), math.sin(tilt)))), 'TailTip': ('Tail8', bone_dir('Tail8'))}
    msg = []
    ok = True
    sock = {}
    for n, (pb_, d) in expect.items():
        o = bpy.data.objects.get(n)
        if o is None or o.type != 'EMPTY':
            ok = False
            msg.append('%s missing' % n)
            continue
        ang = math.degrees(zaxis(o).angle(d))
        up = yaxis(o).z
        sock[n] = dict(parent_bone=o.parent_bone, z_error_deg=round(ang, 2), y_up=round(up, 3), pos=[round(c, 3) for c in o.matrix_world.translation])
        good = o.parent_bone == pb_ and ang < 3.0 and up > 0.3
        ok = ok and good
        msg.append('%s on %s, +Z off by %.1f deg, +Y up %.2f' % (n, o.parent_bone, ang, up))
    for n in ('EyeL', 'EyeR'):
        o = bpy.data.objects.get(n)
        if o is not None:
            sock[n] = dict(parent_bone=o.parent_bone, pos=[round(c, 3) for c in o.matrix_world.translation])
    res['sockets'] = sock
    gate('H7', ok, '; '.join(msg) + '; extras: %s' % [n for n in ('EyeL', 'EyeR') if n in sock])

    ok = len(plates) == 6
    msg = []
    for p in plates:
        co = np.array([v.co for v in p.data.vertices])
        off = float(np.linalg.norm((co.max(axis=0) + co.min(axis=0)) / 2 * np.array((1, 1, 0))))
        good = p.parent_bone == 'Chest' and off < 0.02
        ok = ok and good
        msg.append('%s parent %s, centre offset %.3f' % (p.name[-2:], p.parent_bone, off))
    gate('H8', ok, '%d plates; %s' % (len(plates), '; '.join(msg)))

    vb, vw = eval_verts([body, wings])
    allv = np.vstack([vb, vw])
    length = float(allv[:, 1].max() - allv[:, 1].min())
    span = float(allv[:, 0].max() - allv[:, 0].min())
    snout_y = float(allv[:, 1].min())
    vhash = hashlib.md5(np.round(allv * 10000).astype(np.int64).tobytes()).hexdigest()
    res['rest'] = dict(length=length, span=span, min_z=float(allv[:, 2].min()), max_z=float(allv[:, 2].max()), front_y=snout_y)
    res['vertex_md5'] = vhash
    rootpos = (arm.matrix_world @ arm.pose.bones['Root'].matrix).translation
    gate('H9', 8.7 <= length <= 9.6 and 13.5 <= span <= 14.5 and rootpos.length < 1e-3 and abs(allv[:, 2].min()) < 0.03 and snout_y < -4,
         'length %.2f (8.7-9.6), span %.2f (13.5-14.5), lowest point %.3f, Root at %s, faces -Y (snout y %.2f)' % (
             length, span, allv[:, 2].min(), [round(c, 4) for c in rootpos], snout_y))

    narrow = tuple(n for n in ('Idle', 'FireballShot', 'GetHit', 'GetHitB') if n in width or n in acts)
    wide = ('Roar', 'Land 30-', 'TakeOff 0-26')
    # the forward-flight clips replace Hover in the air: never wider than it, so they fit wherever Hover does
    flight = tuple(n for n in ('Fly', 'Glide') if n in width)
    hov = width.get('Hover', 0.0)
    gate('H10', all(width.get(n, 99) <= 11.5 for n in narrow) and all(width.get(n, 99) <= 12.5 for n in wide)
         and all(width[n] <= hov + 0.02 for n in flight),
         'width over the wings: %s (limit 11.5); %s (limit 12.5: 4.4 m at scale 0.35); %s (limit Hover\'s %.2f); for the record %s' % (
             {n: round(width.get(n, 99), 2) for n in narrow}, {n: round(width.get(n, 99), 2) for n in wide},
             {n: round(width[n], 2) for n in flight}, hov,
             {n: round(v, 2) for n, v in width.items() if n not in narrow + wide + flight}))

    if stun:
        cs = np.array([c for c, z in stun])
        move = float(np.linalg.norm(cs.max(axis=0) - cs.min(axis=0)))
        worst = max(math.degrees(z.angle(Vector((0, -1, 0)))) for c, z in stun)
        elev = max(abs(math.degrees(math.asin(max(-1, min(1, z.z))))) for c, z in stun)
        res['stunned'] = dict(centre_extent=move, facing_error_deg=worst, normal_elev_deg=elev, centre=[round(float(x), 3) for x in cs.mean(axis=0)],
                              plate_visibility_min={k: dict(visible=round(v[0], 2), frame=v[1], distance=v[2]) for k, v in sorted(vis.items())})
        vmin = min(v[0] for v in vis.values()) if vis else 0.0
        gate('H11', move < 0.15 and worst <= 15.0 and vmin >= 0.9,
             'Stunned: plate cluster moves %.3f m (limit 0.15), faces the player within %.1f deg (limit 15); least visible share of '
             'each plate from the player\'s eye at %s m over the loop: %s (limit 0.90)' % (
                 move, worst, ' and '.join('%g' % d for d in S.STUN_VIEW), {k: round(v[0], 2) for k, v in sorted(vis.items())}))

    # ---- H12 the shoulders under the portcullis
    lo, hi = S.RAIL_HEIGHT - S.RAIL_SLACK, S.RAIL_HEIGHT
    ok = bool(band)
    for key, b in band.items():
        ok = ok and b['top_max'] <= hi and b['top_min'] >= lo and b['slice_min'] >= lo and b['cross_spread'] <= 0.15
    for key, pr in pinned.items():
        band[key]['pinned_bones_move'] = round(pr['worst'], 4)
        ok = ok and pr['worst'] < 0.1
    res['shoulders_under_portcullis'] = band
    gate('H12', ok, 'top of the dragon (spikes, wings, plates included) between f %.1f and %.1f, limits %.2f-%.2f: %s' % (
        f_lo, f_hi, lo, hi, {k: 'highest %.3f (frame %d), lowest top %.3f, lowest 0.2 m slice %.3f, across the width at f %.1f within %.3f, '
                             'wings beside the arch reach f %.2f%s' % (
                                 b['top_max'], b['frame_max'], b['top_min'], b['slice_min'], S.PORTCULLIS_F, b['cross_spread'], b['wing_front_f'],
                                 ', Chest and WingShoulder bones move %.3f (cm or deg)' % b['pinned_bones_move'] if 'pinned_bones_move' in b else '')
                             for k, b in band.items()}))

    # ---- H15 the mirrored variants (polish, 23 Nov): the original's length, loop flag and key times; the head moves to the
    # other side by the same amount (mirrored about I0's head, since both start and end in I0) on every frame
    if S.VARIANTS:
        ok = True
        msg = []
        loops = dict((n, l) for n, f, l in S.CLIPS)
        frames_of = dict((n, f) for n, f, l in S.CLIPS)
        h0 = None
        if 'Idle' in acts:
            pose_at('Idle', 0)
            h0 = (arm.matrix_world @ arm.pose.bones['Head'].matrix).translation.copy()
        for b_, a_ in S.VARIANTS.items():
            if b_ not in acts or a_ not in acts:
                ok = False
                msg.append('%s or %s missing' % (b_, a_))
                continue
            same = frames_of[b_] == frames_of[a_] and loops[b_] == loops[a_] and S.CLIP_KEYS.get(b_) == S.CLIP_KEYS.get(a_)
            la = acts[a_].frame_range[1] - acts[a_].frame_range[0]
            lb = acts[b_].frame_range[1] - acts[b_].frame_range[0]
            same = same and abs(la - lb) < 0.5
            ha, hb = vheads.get(a_, []), vheads.get(b_, [])
            worst, side = 9.0, 0.0
            if ha and len(ha) == len(hb) and h0 is not None:
                worst = max(max(abs(p.x + q.x - 2 * h0.x), abs(p.y - q.y), abs(p.z - q.z)) for p, q in zip(ha, hb))
                side = max(abs(p.x - h0.x) for p in ha)
            ok = ok and same and worst < 0.02
            msg.append('%s mirrors %s: %s length, loop and key times; the head mirrored within %.3f m on every frame (it swings out '
                       'to %.2f m)' % (b_, a_, 'same' if same else 'DIFFERENT', worst, side))
        gate('H15', ok, '; '.join(msg))

    # ---- H14 the clip timing file
    if fbx:
        pth = os.path.join(os.path.dirname(fbx), 'Dragon.clips.json')
        ok = os.path.exists(pth)
        msg = 'Dragon.clips.json missing'
        if ok:
            cj = json.load(open(pth))
            byname = {c['name']: c for c in cj.get('clips', [])}
            bad = []
            for name, a in acts.items():
                c = byname.get(name)
                if c is None:
                    bad.append('%s not listed' % name)
                    continue
                if abs(c['firstFrame'] - a.frame_range[0]) > 1 or abs(c['lastFrame'] - a.frame_range[1]) > 1:
                    bad.append('%s frames %s-%s, file %.0f-%.0f' % (name, c['firstFrame'], c['lastFrame'], a.frame_range[0], a.frame_range[1]))
                if bool(c['loop']) != dict((n, l) for n, f, l in S.CLIPS)[name]:
                    bad.append('%s loop flag' % name)
                if any(t < -1e-6 or t > c['length'] + 1e-6 for t in c.get('keyTimes', {}).values()):
                    bad.append('%s key time outside the clip' % name)
            bad += ['%s listed but not in the FBX' % n for n in byname if n not in acts]
            ok = not bad and cj.get('fps') == 30
            msg = 'Dragon.clips.json: %d clips, fps %s%s' % (len(byname), cj.get('fps'), '' if not bad else '; ' + '; '.join(bad))
        gate('H14', ok, msg)

    res['gates'] = {k: {'pass': v[0], 'text': v[1]} for k, v in gates.items()}
    log('MOTION (frames a joint stands still / largest step in one frame, m): ' + '; '.join(
        '%s %s' % (n, ' '.join('%s %d/%.2f' % (b, m[b]['still_frames'], m[b]['max_step']) for b in track)) for n, m in motion.items()))
    log('SUMMARY triangles %d, bones %d, actions %d (%s), objects %d' % (res['triangles_total'], res['bones'], len(acts), ' '.join(sorted(acts)),
                                                                        len(res['objects'])))
    log('VERTEX_MD5 ' + vhash)
    return res, gates
