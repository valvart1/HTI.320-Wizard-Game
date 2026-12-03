# Re-imports Dragon.fbx in Blender and writes evaluated vertex positions (world, converted to Unity axes:
# x = -xb, y = zb, z = -yb) as raw little-endian float32 files, for the Unity skinning comparison.
#   Blender -b --factory-startup --python blender_refs.py -- <Dragon.fbx> <clips.json> <outdir>
import sys, os, json
import bpy
import numpy as np

argv = sys.argv[sys.argv.index('--') + 1:]
FBX, CLIPS, OUT = argv[0], argv[1], argv[2]
os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
sc.render.fps = 30
bpy.ops.import_scene.fbx(filepath=FBX)

arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
meshes = sorted([o for o in bpy.data.objects if o.type == 'MESH'], key=lambda o: o.name)
acts = {a.name.split('|', 1)[1]: a for a in bpy.data.actions if a.name.split('|')[0] == arm.name}
others = sorted(a.name for a in bpy.data.actions if a.name.split('|')[0] != arm.name)
print('OTHER ACTIONS', len(others), others[:8])
print('ARMATURE', arm.name, 'MESHES', [o.name for o in meshes], 'ACTIONS', {k: tuple(a.frame_range) for k, a in acts.items()})
if arm.animation_data is None:
    arm.animation_data_create()


def to_unity(co):
    return np.stack([-co[:, 0], co[:, 2], -co[:, 1]], axis=1).astype(np.float32)


def write(tag, arrays):
    for name, co in arrays.items():
        to_unity(co).tofile(os.path.join(OUT, '%s__%s.f32' % (tag, name)))


def rest_verts():
    out = {}
    for o in meshes:
        co = np.empty(len(o.data.vertices) * 3, np.float64)
        o.data.vertices.foreach_get('co', co)
        co = co.reshape(-1, 3)
        M = np.array(o.matrix_world)  # rest: no action assigned yet
        out[o.name] = co @ M[:3, :3].T + M[:3, 3]
    return out


def eval_verts():
    dg = bpy.context.evaluated_depsgraph_get()
    out = {}
    for o in meshes:
        e = o.evaluated_get(dg)
        me = e.to_mesh()
        co = np.empty(len(me.vertices) * 3, np.float64)
        me.vertices.foreach_get('co', co)
        co = co.reshape(-1, 3)
        M = np.array(e.matrix_world)
        out[o.name] = co @ M[:3, :3].T + M[:3, 3]
        e.to_mesh_clear()
    return out


arm.animation_data.action = None
for pb in arm.pose.bones:
    pb.location = (0, 0, 0)
    pb.rotation_quaternion = (1, 0, 0, 0)
    pb.rotation_euler = (0, 0, 0)
    pb.scale = (1, 1, 1)
bpy.context.view_layer.update()
write('rest', rest_verts())

spec = json.load(open(CLIPS))
index = []
for c in spec['clips']:
    a = acts.get(c['name'])
    if a is None:
        print('MISSING ACTION', c['name'])
        continue
    arm.animation_data.action = a
    try:
        arm.animation_data.action_slot = a.slots[0]
    except Exception:
        pass
    f0 = int(round(a.frame_range[0]))
    last = c['lastFrame']
    for k in sorted(set([0, round(last / 3), round(2 * last / 3), last])):
        sc.frame_set(f0 + k)
        bpy.context.view_layer.update()
        write('%s_%03d' % (c['name'], k), eval_verts())
        index.append('%s\t%d' % (c['name'], k))
with open(os.path.join(OUT, 'index.tsv'), 'w') as fh:
    fh.write('\n'.join(index) + '\n')
with open(os.path.join(OUT, 'meshes.tsv'), 'w') as fh:
    fh.write('\n'.join('%s\t%d' % (o.name, len(o.data.vertices)) for o in meshes) + '\n')
print('DONE', len(index), 'frames')
