# The render list of DESIGN 14.2: turnarounds, head close-ups, player views, contact sheets, night shots, the whelp.
import os, math
import bpy
import numpy as np
from mathutils import Vector
import dg_render as R
import dg_spec as S
from dg_common import FPS, srgb, srgb_to_lin

FLIGHT_ALT = 3.0


def altitude(clip, t):
    """What the game would add for the flight clips (the clips themselves have no root motion). Display only."""
    sm = lambda x: max(0.0, min(1.0, x)) ** 2 * (3 - 2 * max(0.0, min(1.0, x)))
    if clip in ('Hover', 'Dive'):
        return FLIGHT_ALT
    if clip == 'TakeOff':
        return FLIGHT_ALT * sm((t - 0.85) / 1.15)
    if clip == 'Land':
        return FLIGHT_ALT * (1 - sm(t / 1.0))
    if clip == 'Crash':
        return FLIGHT_ALT * max(0.0, 1 - t / 0.5)
    return 0.0


def set_pose(arm, clip=None, frame=0, alt=True):
    """Rest pose when clip is None, otherwise the given frame of a clip."""
    ad = arm.animation_data
    if clip is None:
        if ad:
            ad.action = None
        for pb in arm.pose.bones:
            pb.location = (0, 0, 0)
            pb.rotation_quaternion = (1, 0, 0, 0)
            pb.scale = (1, 1, 1)
        arm.location.z = 0.0
    else:
        act = bpy.data.actions[clip]
        ad.action = act
        ad.action_slot = act.slots[0]
        arm.location.z = altitude(clip, frame / FPS) * arm.scale.z if alt else 0.0
    bpy.context.scene.frame_set(frame)
    bpy.context.view_layer.update()


def sheet(arm, clip, frames, loop, view, out, name, cell=(440, 275), cols=4, tmp=None):
    files = []
    idx = [int(round(i * frames / 8.0)) for i in range(8)] if loop else [int(round(i * frames / 7.0)) for i in range(8)]
    for i, fr in enumerate(idx):
        set_pose(arm, clip, fr)
        loc, target, fov = view
        R.aim(loc, target, fov)
        f = os.path.join(tmp or out, '_cell_%s_%d.png' % (name, i))
        R.render(f, cell)
        files.append(f)
    R.save_sheet(os.path.join(out, name + '.png'), files, cols)
    for f in files:
        os.remove(f)


def movies(arm, mats, out, names=None, res=(480, 270)):
    """One MP4 per clip at 30 fps on the night stage, so the motion can be watched before the Unity import: the player's
    camera at 12.5 m for the standing and flying clips, a three-quarter view for the prone ones. The flight clips get the
    display altitude (the game supplies the real one)."""
    sc = bpy.context.scene
    R.setup_stage('night', 8)
    R.set_emission(mats, 3.0)
    done = []
    for cname, frames, loop in S.CLIPS:
        if names and cname not in names:
            continue
        act = bpy.data.actions[cname]
        arm.animation_data.action = act
        arm.animation_data.action_slot = act.slots[0]

        def lift(scene, _c=cname):
            arm.location.z = altitude(_c, scene.frame_current / FPS)
        bpy.app.handlers.frame_change_pre.append(lift)
        if cname in ('Crash', 'Death', 'Downed'):
            R.aim((8.0, -12.0, 3.0), (0, -1.2, 1.4 if cname != 'Crash' else 2.2), 46)
        else:
            R.aim((0, -12.5, 1.6), (0, 0, 2.7 + (1.8 if cname in AIR else 0.0)), 58)
        sc.frame_start, sc.frame_end = 0, frames - (1 if loop else 0)
        sc.render.resolution_x, sc.render.resolution_y = res
        sc.render.resolution_percentage = 100
        try:
            sc.render.image_settings.media_type = 'VIDEO'
        except Exception:
            pass
        sc.render.image_settings.file_format = 'FFMPEG'
        sc.render.ffmpeg.format = 'MPEG4'
        sc.render.ffmpeg.codec = 'H264'
        sc.render.ffmpeg.constant_rate_factor = 'MEDIUM'
        sc.render.ffmpeg.gopsize = 15
        sc.render.use_file_extension = False
        sc.render.filepath = os.path.join(out, 'clip_%s.mp4' % cname)
        bpy.ops.render.render(animation=True)
        bpy.app.handlers.frame_change_pre.remove(lift)
        done.append(cname)
    try:
        sc.render.image_settings.media_type = 'IMAGE'
    except Exception:
        pass
    sc.render.image_settings.file_format = 'PNG'
    sc.render.use_file_extension = True
    arm.location.z = 0.0
    set_pose(arm, None)
    return done


SHEET_34 = ((8.6, -11.5, 3.4), (0, -0.6, 2.5), 42)
SHEET_34_AIR = ((9.5, -13.0, 4.6), (0, -0.4, 4.6), 44)
SHEET_SIDE = ((16.0, -1.0, 2.2), (0, -1.0, 2.2), 40)
SHEET_PLAYER = ((0, -12, 1.6), (0, 0, 3.4), 58)
SHEET_LOW = ((8.5, -11.5, 2.6), (0, -1.0, 1.1), 44)
# location, target, field of view, orthographic scale
STRIP_VIEWS = {'player': ((0, -12.5, 1.6), (0, 0, 2.7), 58, None), 'front': ((0, -12.5, 1.6), (0, 0, 2.6), 30, None),
               'side': ((16.0, -0.6, 2.0), (0, -0.6, 2.0), 38, None), '34': ((8.6, -11.0, 3.4), (0, -0.6, 2.3), 42, None),
               'low': ((8.5, -11.5, 2.6), (0, -1.0, 1.1), 44, None), 'top': ((0, -0.6, 40), (0, -0.6, 0), None, 16.0),
               'back': ((0.01, 14.0, 6.0), (0, 0, 1.5), 50, None), 'tele': ((0, -12.5, 1.6), (0, -1.5, 2.9), 16, None), 'sideo': ((40.0, -0.6, 2.4), (0, -0.6, 2.4), None, 13.0)}
AIR = ('Hover', 'TakeOff', 'Land', 'Dive', 'Crash')
LOW = ('Crash', 'Death', 'Downed', 'Stunned')


def run(args, ctx, arm, mats, plates, want):
    out = args.renders
    quick = args.quick
    have_clips = arm.animation_data is not None and 'Idle' in bpy.data.actions
    smp = 12 if quick else 32
    if args.views:
        R.setup_stage('neutral', smp)
        R.set_emission(mats, 1.5)
        set_pose(arm, None)
        for v in ('front', 'side', 'top', '34'):
            if want('rest_' + v):
                R.shot('rest_' + v, v, out)
        if have_clips:
            set_pose(arm, 'Idle', 0)
            for v in ('front', 'side', '34', 'back34'):
                if want('idle_' + v):
                    R.shot('idle_' + v, v, out)
            for which in ('34', 'front', 'low'):
                if want('head_' + which):
                    R.head_shot('head_' + which, arm, which, out)
            if want('head_player'):
                # the face as the player sees it: from the player's eye at 10 m through a long lens
                R.face_shot('head_player', arm, out)
            if want('head_open'):
                set_pose(arm, 'FireBreath', 42)
                R.head_shot('head_open', arm, '34', out)
                R.head_shot('head_open_front', arm, 'low', out)
            set_pose(arm, 'Idle', 0)
            if want('player_idle_10m'):
                R.shot('player_idle_10m', 'player10', out)
            if want('player_idle_14m'):
                R.shot('player_idle_14m', 'player14', out)
            if want('player_roar_10m'):
                set_pose(arm, 'Roar', 28)
                R.shot('player_roar_10m', 'player10', out)
            if want('player_hover_12m'):
                set_pose(arm, 'Hover', 4)
                R.aim((0, -12, 1.6), (0, 0, 4.6), 58)
                R.render(os.path.join(out, 'player_hover_12m.png'), (1280, 720))
        if have_clips and want('prone'):
            # the prone pose with a mock portcullis: its flat bottom rail at 2.2 m, 1.9 m in front of Root
            set_pose(arm, 'Downed', 0)
            bars = R.portcullis(S.PORTCULLIS_F, S.RAIL_HEIGHT)
            R.aim((40, -1.2, 1.6), (0, -1.2, 1.6), None, 11.0)
            R.render(os.path.join(out, 'prone_side.png'), (1400, 620))
            R.aim((7.5, -9.5, 3.4), (0, -1.6, 1.3), 40)
            R.render(os.path.join(out, 'prone_34.png'), (1280, 720))
            R.aim((0, -1.5, 30), (0, -1.5, 0), None, 15.0)
            for b in bars:
                b.hide_render = True
            R.render(os.path.join(out, 'prone_top.png'), (1400, 800))
            for b in bars:
                bpy.data.objects.remove(b, do_unlink=True)
            set_pose(arm, 'Idle', 0)
        if want('wire_34'):
            set_pose(arm, None)
            wires = []
            black = R._flat_mat('wire_black', (0.01, 0.01, 0.01), 0.5)
            for o in [o for o in bpy.data.objects if o.type == 'MESH' and not o.name.startswith(R.STAGE)]:
                d = o.copy()
                d.data = o.data.copy()
                d.name = R.STAGE + 'wire_' + o.name
                bpy.context.collection.objects.link(d)
                d.data.materials.clear()
                d.data.materials.append(black)
                m = d.modifiers.new('Wire', 'WIREFRAME')
                m.thickness = 0.008
                m.offset = 1.0
                wires.append(d)
            R.shot('wire_34', '34', out)
            for d in wires:
                bpy.data.objects.remove(d, do_unlink=True)

    if args.sheets is not None and have_clips:
        R.setup_stage('neutral', 8 if quick else 16)
        R.set_emission(mats, 1.5)
        names = args.sheets or [c[0] for c in S.CLIPS]
        for cname, frames, loop in S.CLIPS:
            if cname not in names:
                continue
            air = cname in AIR
            sheet(arm, cname, frames, loop, SHEET_34_AIR if air else (SHEET_LOW if cname in LOW else SHEET_34), out, 'sheet_' + cname)
            if air or cname in ('Idle', 'Roar', 'FireBreath', 'Stunned'):
                sheet(arm, cname, frames, loop, SHEET_PLAYER, out, 'sheet_' + cname + '_player')
        set_pose(arm, None)

    if args.frames and have_clips:
        R.setup_stage('night' if args.night else 'neutral', smp)
        R.set_emission(mats, 3.0 if args.night else 1.5)
        for spec in args.frames:
            cname, fr = spec.split(':')
            fr = int(fr)
            files = []
            set_pose(arm, cname, fr)
            z = arm.location.z
            low = cname in LOW
            for i, (loc, target, fov) in enumerate((((0, -11, 1.6), (0, 0, 2.2 + z if not low else 1.6), 58),
                                                    ((8.6, -11.0, 3.4 + z), (0, -0.6, 2.3 + z if not low else 1.2), 42),
                                                    ((17.0, -0.8, 2.4 + z), (0, -0.8, 2.4 + z if not low else 1.6), 36))):
                R.aim(loc, target, fov)
                f = os.path.join(out, '_cell_%d.png' % i)
                R.render(f, (520, 340))
                files.append(f)
            R.save_sheet(os.path.join(out, 'f_%s_%d.png' % (cname, fr)), files, 3)
            for f in files:
                os.remove(f)
        set_pose(arm, None)

    if args.strip and have_clips:
        R.setup_stage('night' if args.night else 'neutral', 8 if quick else 16)
        R.set_emission(mats, 3.0 if args.night else 1.5)
        for spec in args.strip:
            bits = spec.split(':')
            cname = bits[0]
            total = dict((c[0], c[1]) for c in S.CLIPS)[cname]
            a, b = (int(x) for x in bits[1].split('-')) if len(bits) > 1 and bits[1] else (0, total)
            st = int(bits[2]) if len(bits) > 2 and bits[2] else max(1, (b - a) // 11)
            view = bits[3] if len(bits) > 3 else 'player'
            files = []
            frs = list(range(a, b + 1, st))
            for i, fr in enumerate(frs):
                set_pose(arm, cname, fr)
                z = arm.location.z
                loc, target, fov, ortho = STRIP_VIEWS[view]
                R.aim((loc[0], loc[1], loc[2] + (z if view not in ('player', 'front', 'tele') else 0)),
                      (target[0], target[1], target[2] + z * (0.6 if view in ('player', 'front', 'tele') else 1.0)), fov, ortho)
                f = os.path.join(out, '_cell_%d.png' % i)
                R.render(f, (520, 325) if view not in ('front', 'tele') else (420, 420))
                files.append(f)
            R.save_sheet(os.path.join(out, 'strip_%s_%s_%d-%d%s.png' % (cname, view, a, b, '_night' if args.night else '')), files,
                         min(len(files), 4))
            for f in files:
                os.remove(f)
        arm.location.z = 0.0
        set_pose(arm, None)

    if args.movies is not None and have_clips:
        mdir = os.path.join(out, 'motion')
        os.makedirs(mdir, exist_ok=True)
        print('[build] movies: %s' % ' '.join(movies(arm, mats, mdir, args.movies or None)))

    if args.beauty and have_clips:
        R.setup_stage('night', smp)
        set_pose(arm, 'Idle', 0)
        R.set_emission(mats, 3.0)
        if want('beauty_night'):
            R.shot('beauty_night', 'player10', out)
            R.shot('beauty_night_34', '34', out)
        if want('head_player_night'):
            R.face_shot('head_player_night', arm, out)
        R.set_emission(mats, 0.0)
        for pl in plates:
            pl.hide_render = False
        if want('beauty_night_noemission'):
            R.shot('beauty_night_noemission', 'player10', out)
        if want('whelp'):
            R.setup_stage('corridor', smp)
            R.set_emission(mats, 3.0 * 1.6)
            R.set_tint(mats, srgb_to_lin(srgb('#FFB899')))
            for pl in plates:
                pl.hide_render = True
            arm.scale = (0.35, 0.35, 0.35)
            set_pose(arm, 'Idle', 0)
            arm.location = (0, 0, 1.0)
            bpy.context.view_layer.update()
            R.aim((0, -7.0, 1.6), (0, 0, 1.9), 58)
            R.render(os.path.join(out, 'whelp_corridor.png'), (1280, 720))
            arm.scale = (1, 1, 1)
            arm.location = (0, 0, 0)
            R.set_tint(mats, (1, 1, 1))
            for pl in plates:
                pl.hide_render = False
        R.set_emission(mats, 3.0)
        set_pose(arm, None)
        R.clear_stage()
