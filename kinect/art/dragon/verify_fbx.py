# Re-imports Dragon.fbx into an empty Blender scene and measures the hard gates of DESIGN 14.3 on it (dg_gates.py).
#
#   /Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup --python verify_fbx.py -- <Dragon.fbx> [--json out.json] [--fast]
import sys, os, json

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.dont_write_bytecode = True
import bpy
import dg_gates

argv = sys.argv[sys.argv.index('--') + 1:]
FBX = argv[0]
JSON = argv[argv.index('--json') + 1] if '--json' in argv else None

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.scene.render.fps = 30
bpy.ops.import_scene.fbx(filepath=FBX)
res, gates = dg_gates.measure(fbx=FBX, fast='--fast' in argv)
print('OBJECTS ' + ', '.join('%s:%s' % (o[0], o[1][:1]) for o in res['objects']))
print('RESULT %s' % ('all gates pass' if all(v[0] for v in gates.values()) else 'FAILED: ' + ' '.join(k for k, v in gates.items() if not v[0])))
if JSON:
    with open(JSON, 'w') as fh:
        json.dump(res, fh, indent=1, default=str)
