# FBX export for Unity (DESIGN 14.1): one NLA track and strip per clip so the takes are named Idle, Roar, ...
# Beside the FBX goes Dragon.clips.json, the one source of the clip timing for the game (game spec 6.2).
import os, json
import bpy
import dg_spec as S
from dg_common import FPS


def write_clips_json(clips, folder):
    """Name, first and last frame (30 fps), loop flag and the key times (seconds) of every clip in the FBX."""
    rows = []
    for name, frames, loop in S.CLIPS:
        if name not in clips:
            continue
        rows.append(dict(name=name, firstFrame=0, lastFrame=frames, length=round(frames / FPS, 4), loop=bool(loop),
                         contract=name in S.CONTRACT, keyTimes=S.CLIP_KEYS.get(name, {})))
    doc = dict(model='Dragon.fbx', fps=FPS, note='Written by kinect/art/dragon/build_dragon.py on every export. Times in seconds '
               'from the clip\'s first frame; every take starts at frame 0.', clips=rows)
    path = os.path.join(folder, 'Dragon.clips.json')
    with open(path, 'w') as fh:
        json.dump(doc, fh, indent=2)
        fh.write('\n')
    return path


def export(arm, objs, clips, path):
    ad = arm.animation_data
    ad.action = None
    for tr in list(ad.nla_tracks):
        ad.nla_tracks.remove(tr)
    for pb in arm.pose.bones:
        pb.location = (0, 0, 0)
        pb.rotation_quaternion = (1, 0, 0, 0)
        pb.scale = (1, 1, 1)
    arm.location = (0, 0, 0)
    arm.scale = (1, 1, 1)
    for name in clips:
        act = bpy.data.actions[name]
        tr = ad.nla_tracks.new()
        tr.name = name
        st = tr.strips.new(name, 0, act)
        st.name = name
        if st.action_slot is None and act.slots:
            st.action_slot = act.slots[0]
    bpy.context.scene.frame_set(0)
    for o in bpy.context.scene.objects:
        o.hide_set(False)
        o.hide_render = False
    bpy.ops.object.select_all(action='DESELECT')
    for o in [arm] + list(objs):
        o.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={'ARMATURE', 'MESH', 'EMPTY'},
        axis_forward='-Z', axis_up='Y', apply_scale_options='FBX_SCALE_UNITS', bake_space_transform=False,
        add_leaf_bones=False, use_armature_deform_only=True, mesh_smooth_type='FACE', use_tspace=False,
        bake_anim=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.0, bake_anim_use_nla_strips=True,
        bake_anim_use_all_actions=False, bake_anim_use_all_bones=True, bake_anim_force_startend_keying=True,
        path_mode='AUTO', embed_textures=False)
    for tr in list(ad.nla_tracks):
        ad.nla_tracks.remove(tr)
    write_clips_json(clips, os.path.dirname(path))
    return path
