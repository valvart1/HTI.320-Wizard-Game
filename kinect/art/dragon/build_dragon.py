# Wizard Quest: the dragon. Builds mesh, rig, weights, textures and clips from nothing and exports Dragon.fbx.
#
#   /Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup --python build_dragon.py -- [options]
#
#   --out DIR        where Dragon.fbx and the six textures go (default: the Unity project's Assets/Quest/Art/Dragon)
#   --renders DIR    where renders go (default: ./renders_work)
#   --views          render the turnarounds, head close-ups and player views
#   --sheets [CLIP ...]   contact sheets (all clips when no name is given)
#   --beauty         night shots and the small corridor dragon
#   --no-export      skip the FBX
#   --quick          half-resolution textures and fewer render samples
#   --blend FILE     also save a .blend for inspection
#   --movies [CLIP ...]   one 30 fps MP4 per clip into RENDERS/motion (to watch the motion before the Unity import)
#   --gates          measure the hard gates on the built scene (quick; verify_fbx.py measures the exported file)
#   --strip Clip:first-last:step:view ...   strips of consecutive frames (view: player, side, 34, top, front)
#   --frames Clip:frame ...   one frame from three cameras; --night for the night stage; --only NAME ... filters views
import sys, os, time, math, argparse

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
sys.dont_write_bytecode = True          # no __pycache__ beside the scripts
import bpy
import numpy as np
import dg_common, dg_spec, dg_geom, dg_tex, dg_rig, dg_render

DEFAULT_OUT = os.path.normpath(os.path.join(HERE, '..', '..', 'unity', 'WandArena', 'Assets', 'Quest', 'Art', 'Dragon'))


def parse():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    ap = argparse.ArgumentParser()
    ap.add_argument('--out', default=DEFAULT_OUT)
    ap.add_argument('--renders', default=os.path.join(HERE, 'renders_work'))
    ap.add_argument('--views', action='store_true')
    ap.add_argument('--sheets', nargs='*', default=None)
    ap.add_argument('--beauty', action='store_true')
    ap.add_argument('--no-export', action='store_true')
    ap.add_argument('--quick', action='store_true')
    ap.add_argument('--blend', default=None)
    ap.add_argument('--only', nargs='*', default=None, help='render only the views whose name contains one of these')
    ap.add_argument('--frames', nargs='*', default=None, help='Clip:frame ... three-view sheets of single frames')
    ap.add_argument('--night', action='store_true', help='render --frames on the night stage')
    ap.add_argument('--strip', nargs='*', default=None, help='Clip:first-last:step:view ... frame strips (view: player, side, 34, top, front)')
    ap.add_argument('--movies', nargs='*', default=None, help='one 30 fps MP4 per clip (all clips when no name is given), into RENDERS/motion')
    ap.add_argument('--gates', action='store_true', help='measure the hard gates on the built scene (the real test is verify_fbx.py)')
    ap.add_argument('--report', default=None, help='with --gates: write the measured numbers to this JSON file')
    return ap.parse_args(argv)


def main():
    args = parse()
    t0 = time.time()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.fps = dg_common.FPS
    os.makedirs(args.out, exist_ok=True)

    # 1 geometry
    ctx = dg_geom.build_all()
    print('[build] geometry %.1fs' % (time.time() - t0))
    # 2 textures
    dg_tex.pack(ctx, 0.5 if args.quick else 1.0)
    paths = dg_tex.paint_all(ctx, args.out)
    print('[build] textures %.1fs (atlas rows used %d of %d)' % (time.time() - t0, ctx.info['atlas_used_rows'], ctx.info['atlas_size'][0]))
    # 3 Blender objects
    mats = dg_render.make_materials(paths)
    arm = dg_rig.make_armature()
    body_parts = [p for p in ctx.parts if p.mat == 0]
    wing_parts = [p for p in ctx.parts if p.mat == 1]
    body, inf_b = dg_rig.make_skinned('Dragon_Body', body_parts, ctx, arm, mats['body'])
    wings, inf_w = dg_rig.make_skinned('Dragon_Wings', wing_parts, ctx, arm, mats['wing'])
    plates = dg_rig.make_plates(ctx, arm, mats['body'])
    sockets = dg_rig.make_sockets(ctx, arm)
    meshes = [body, wings] + plates
    groups = {}
    for p in ctx.parts:
        groups[p.group] = groups.get(p.group, 0) + p.tris()
    groups['plates'] = sum(pp[3].tris() for pp in ctx.plates)
    tris = dg_rig.count_tris(meshes)
    print('[build] triangles %d  %s' % (tris, ' '.join('%s=%d' % kv for kv in sorted(groups.items()))))
    print('[build] bones %d, max influences %d, dorsal spikes %d, teeth %d' % (len(arm.data.bones), max(inf_b, inf_w),
                                                                             ctx.info['dorsal_spikes'], ctx.info['teeth']))
    allv = np.array([o.matrix_world @ v.co for o in (body, wings) for v in o.data.vertices])
    print('[build] rest size: length %.2f (f %.2f..%.2f), span %.2f, height %.2f..%.2f' % (
        np.ptp(allv[:, 1]), -allv[:, 1].max(), -allv[:, 1].min(), np.ptp(allv[:, 0]), allv[:, 2].min(), allv[:, 2].max()))

    # 4 animation
    clips = None
    try:
        import dg_clips as dg_anim
    except ImportError:
        dg_anim = None
    if dg_anim is not None:
        clips = dg_anim.bake_all(arm, ctx)
        print('[build] clips %.1fs: %s' % (time.time() - t0, ' '.join(clips)))

    # 5 renders
    want = lambda n: (args.only is None) or any(k in n for k in args.only)
    if args.gates and dg_anim is not None:
        import dg_gates, json
        res, gates = dg_gates.measure()
        print('[build] gates %.1fs: %s' % (time.time() - t0, 'all pass' if all(v[0] for v in gates.values()) else
                                          'FAILED ' + ' '.join(k for k, v in gates.items() if not v[0])))
        if args.report:
            with open(args.report, 'w') as fh:
                json.dump(res, fh, indent=1, default=str)
        import dg_shots
        dg_shots.set_pose(arm, None)
    if args.views or args.sheets is not None or args.beauty or args.frames or args.strip or args.movies is not None:
        import dg_shots
        os.makedirs(args.renders, exist_ok=True)
        dg_shots.run(args, ctx, arm, mats, plates, want)
        print('[build] renders %.1fs' % (time.time() - t0))

    # 6 export
    if not args.no_export and dg_anim is not None:
        import dg_export
        fbx = dg_export.export(arm, [body, wings] + plates + sockets, clips, os.path.join(args.out, 'Dragon.fbx'))
        print('[build] exported %s %.1fs' % (fbx, time.time() - t0))
    if args.blend:
        bpy.ops.wm.save_as_mainfile(filepath=args.blend)
    print('[build] done in %.1fs' % (time.time() - t0))


if __name__ == '__main__':
    main()
