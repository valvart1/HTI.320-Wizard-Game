# Blender side of the model: armature, skinned meshes, ward plates, sockets.
import bpy
import numpy as np
from mathutils import Vector, Matrix
import dg_spec as S
from dg_common import P
import dg_tex


def make_armature():
    ad = bpy.data.armatures.new('DragonRig')
    arm = bpy.data.objects.new('Dragon', ad)
    bpy.context.collection.objects.link(arm)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode='EDIT')
    eb = ad.edit_bones
    for name, parent, head, tail in S.BONES:
        b = eb.new(name)
        b.head = Vector(P(*head))
        b.tail = Vector(P(*tail))
        if parent:
            b.parent = eb[parent]
        b.use_connect = False
        d = (b.tail - b.head).normalized()
        b.align_roll(Vector((0, 0, 1)) if abs(d.z) < 0.9 else Vector((0, -1, 0)))
    bpy.ops.object.mode_set(mode='OBJECT')
    for pb in arm.pose.bones:
        pb.rotation_mode = 'QUATERNION'
    ad.display_type = 'STICK'
    return arm


def _mesh_from_parts(name, parts, ctx, mat):
    verts, wts, faces, uvs, smooth = [], [], [], [], []
    for p in parts:
        off = len(verts)
        verts += p.v
        wts += p.w
        for f, uv, isl in zip(p.f, p.uv, p.isl):
            if len(set(f)) < 3:
                continue
            faces.append(tuple(i + off for i in f))
            uvs.append([dg_tex.atlas_uv(ctx, isl, a, l) for a, l in uv])
            smooth.append(p.smooth)
    used = sorted({i for f in faces for i in f})
    remap = {old: new for new, old in enumerate(used)}
    verts = [tuple(float(c) for c in verts[i]) for i in used]
    wts = [wts[i] for i in used]
    faces = [tuple(remap[i] for i in f) for f in faces]
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    uvl = me.uv_layers.new(name='UVMap')
    uvl.data.foreach_set('uv', [c for f in uvs for uv in f for c in uv])
    me.polygons.foreach_set('use_smooth', smooth)
    me.materials.append(mat)
    me.update()
    if me.validate(verbose=False):
        print('WARNING: mesh %s needed validation fixes' % name)
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    return ob, wts


def make_skinned(name, parts, ctx, arm, mat):
    ob, wts = _mesh_from_parts(name, parts, ctx, mat)
    groups = {}
    max_inf = 0
    for vi, w in enumerate(wts):
        items = sorted(w.items(), key=lambda t: (-t[1], t[0]))[:4]
        tot = sum(v for _, v in items)
        items = [(b, v / tot) for b, v in items if v / tot >= 0.004]
        tot = sum(v for _, v in items)
        max_inf = max(max_inf, len(items))
        for b, v in items:
            groups.setdefault(b, []).append((vi, v / tot))
    for b in S.BONE_NAMES:
        if b in groups:
            vg = ob.vertex_groups.new(name=b)
            for vi, v in groups[b]:
                vg.add([vi], v, 'REPLACE')
    unknown = set(groups) - set(S.BONE_NAMES)
    if unknown:
        raise RuntimeError('weights on unknown bones: %s' % sorted(unknown))
    ob.parent = arm
    mod = ob.modifiers.new('Armature', 'ARMATURE')
    mod.object = arm
    return ob, max_inf


def _bone_parent(ob, arm, bone_name, world):
    bone = arm.data.bones[bone_name]
    ob.parent = arm
    ob.parent_type = 'BONE'
    ob.parent_bone = bone_name
    pm = arm.matrix_world @ bone.matrix_local @ Matrix.Translation((0, bone.length, 0))
    ob.matrix_parent_inverse = Matrix.Identity(4)
    ob.matrix_basis = pm.inverted() @ world


def make_plates(ctx, arm, mat):
    obs = []
    for name, centre, rot, part in ctx.plates:
        ob, _ = _mesh_from_parts(name, [part], ctx, mat)
        world = Matrix.Identity(4)
        for r in range(3):
            for c in range(3):
                world[r][c] = float(rot[r, c])
            world[r][3] = float(centre[r])
        _bone_parent(ob, arm, 'Chest', world)
        obs.append(ob)
    return obs


def make_sockets(ctx, arm):
    obs = []
    for name in ('Mouth', 'Head', 'Chest', 'TailTip', 'EyeL', 'EyeR'):
        bone, origin, zdir, ydir = ctx.sockets[name]
        z = np.asarray(zdir, dtype=float)
        z = z / np.linalg.norm(z)
        y = np.asarray(ydir, dtype=float)
        y = y - z * float(np.dot(y, z))
        y = y / np.linalg.norm(y)
        x = np.cross(y, z)
        world = Matrix.Identity(4)
        for r in range(3):
            world[r][0], world[r][1], world[r][2], world[r][3] = float(x[r]), float(y[r]), float(z[r]), float(origin[r])
        e = bpy.data.objects.new(name, None)
        e.empty_display_type = 'ARROWS'
        e.empty_display_size = 0.15
        bpy.context.collection.objects.link(e)
        _bone_parent(e, arm, bone, world)
        obs.append(e)
    return obs


def count_tris(objs):
    return sum(len(p.vertices) - 2 for o in objs if o.type == 'MESH' for p in o.data.polygons)
