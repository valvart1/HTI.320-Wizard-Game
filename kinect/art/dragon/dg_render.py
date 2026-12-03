# Preview materials, stages (neutral, night, corridor), cameras and contact sheets. EEVEE, Standard view transform.
import os, math
import bpy
import numpy as np
from mathutils import Vector

STAGE = 'STAGE_'


def _img(path, data=False, packed=False):
    im = bpy.data.images.load(path, check_existing=False)
    if data:
        im.colorspace_settings.name = 'Non-Color'
    if packed:
        im.alpha_mode = 'CHANNEL_PACKED'
    return im


def make_materials(paths):
    """Dragon_Body and Dragon_Wing as Principled materials that mirror the URP/Lit set-up of DESIGN 7.3."""
    mats = {}
    m = bpy.data.materials.new('Dragon_Body')
    m.use_nodes = True
    nt = m.node_tree
    b = nt.nodes['Principled BSDF']

    def tex(key, data=False, packed=False):
        n = nt.nodes.new('ShaderNodeTexImage')
        n.image = _img(paths[key], data, packed)
        return n
    base = tex('Dragon_Body_BaseColor')
    mask = tex('Dragon_Body_Mask', True, True)
    nrm = tex('Dragon_Body_Normal', True)
    emi = tex('Dragon_Body_Emission')
    sep = nt.nodes.new('ShaderNodeSeparateColor')
    nt.links.new(mask.outputs['Color'], sep.inputs['Color'])
    tint = nt.nodes.new('ShaderNodeMix')
    tint.data_type = 'RGBA'
    tint.blend_type = 'MULTIPLY'
    tint.name = 'Tint'
    tint.inputs[0].default_value = 1.0
    tint.inputs[7].default_value = (1, 1, 1, 1)
    nt.links.new(base.outputs['Color'], tint.inputs[6])
    occ = nt.nodes.new('ShaderNodeMix')
    occ.data_type = 'RGBA'
    occ.blend_type = 'MULTIPLY'
    occ.inputs[0].default_value = 0.5
    nt.links.new(tint.outputs[2], occ.inputs[6])
    nt.links.new(sep.outputs['Green'], occ.inputs[7])
    nt.links.new(occ.outputs[2], b.inputs['Base Color'])
    inv = nt.nodes.new('ShaderNodeMath')
    inv.operation = 'SUBTRACT'
    inv.inputs[0].default_value = 1.0
    nt.links.new(mask.outputs['Alpha'], inv.inputs[1])
    nt.links.new(inv.outputs[0], b.inputs['Roughness'])
    nm = nt.nodes.new('ShaderNodeNormalMap')
    nt.links.new(nrm.outputs['Color'], nm.inputs['Color'])
    nt.links.new(nm.outputs['Normal'], b.inputs['Normal'])
    nt.links.new(emi.outputs['Color'], b.inputs['Emission Color'])
    b.inputs['Emission Strength'].default_value = 3.0
    b.inputs['Metallic'].default_value = 0.0
    mats['body'] = m

    w = bpy.data.materials.new('Dragon_Wing')
    w.use_nodes = True
    nt = w.node_tree
    b = nt.nodes['Principled BSDF']
    wb = nt.nodes.new('ShaderNodeTexImage')
    wb.image = _img(paths['Dragon_Wing_BaseColor'])
    wn = nt.nodes.new('ShaderNodeTexImage')
    wn.image = _img(paths['Dragon_Wing_Normal'], True)
    tint = nt.nodes.new('ShaderNodeMix')
    tint.data_type = 'RGBA'
    tint.blend_type = 'MULTIPLY'
    tint.name = 'Tint'
    tint.inputs[0].default_value = 1.0
    tint.inputs[7].default_value = (1, 1, 1, 1)
    nt.links.new(wb.outputs['Color'], tint.inputs[6])
    nt.links.new(tint.outputs[2], b.inputs['Base Color'])
    clip = nt.nodes.new('ShaderNodeMath')
    clip.operation = 'GREATER_THAN'
    clip.inputs[1].default_value = 0.5
    nt.links.new(wb.outputs['Alpha'], clip.inputs[0])
    nt.links.new(clip.outputs[0], b.inputs['Alpha'])
    nm = nt.nodes.new('ShaderNodeNormalMap')
    nt.links.new(wn.outputs['Color'], nm.inputs['Color'])
    nt.links.new(nm.outputs['Normal'], b.inputs['Normal'])
    b.inputs['Roughness'].default_value = 0.65
    w.use_backface_culling = False
    try:
        w.surface_render_method = 'DITHERED'
    except Exception:
        pass
    mats['wing'] = w
    return mats


def set_emission(mats, strength):
    mats['body'].node_tree.nodes['Principled BSDF'].inputs['Emission Strength'].default_value = strength


def set_tint(mats, rgb):
    for m in mats.values():
        m.node_tree.nodes['Tint'].inputs[7].default_value = (rgb[0], rgb[1], rgb[2], 1)


def _flat_mat(name, col, rough=0.9):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes['Principled BSDF']
    b.inputs['Base Color'].default_value = (col[0], col[1], col[2], 1)
    b.inputs['Roughness'].default_value = rough
    return m


def clear_stage():
    for o in [o for o in bpy.data.objects if o.name.startswith(STAGE)]:
        bpy.data.objects.remove(o, do_unlink=True)


def _light(name, kind, loc, energy, color, target=None, radius=0.2):
    ld = bpy.data.lights.new(STAGE + name, kind)
    ld.energy = energy
    ld.color = color
    if kind == 'POINT':
        ld.shadow_soft_size = radius
    o = bpy.data.objects.new(STAGE + name, ld)
    bpy.context.collection.objects.link(o)
    o.location = loc
    if target is not None:
        o.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
    return o


def _plane(name, size, loc, mat, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_plane_add(size=size, location=loc, rotation=rot)
    o = bpy.context.object
    o.name = STAGE + name
    o.data.materials.append(mat)
    return o


def setup_stage(kind, samples=24):
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_EEVEE'
    sc.view_settings.view_transform = 'Standard'
    sc.view_settings.look = 'None'
    sc.eevee.taa_render_samples = samples
    sc.render.film_transparent = False
    clear_stage()
    if sc.world is None:
        sc.world = bpy.data.worlds.new('World')
        sc.world.use_nodes = True
    bg = sc.world.node_tree.nodes['Background']
    if kind == 'neutral':
        bg.inputs[0].default_value = (0.74, 0.76, 0.80, 1)
        bg.inputs[1].default_value = 1.0
        _light('Sun', 'SUN', (5, -8, 12), 3.2, (1, 1, 1), (0, 0, 2))
        _light('Fill', 'SUN', (-8, -3, 4), 0.8, (0.8, 0.85, 1.0), (0, 0, 2))
        _plane('Ground', 80, (0, 0, 0), _flat_mat(STAGE + 'ground', (0.30, 0.30, 0.32)))
    elif kind == 'night':
        bg.inputs[0].default_value = (0.0045, 0.0065, 0.013, 1)
        bg.inputs[1].default_value = 1.0
        # the moon from behind and above the player, 60 degrees down
        _light('Moon', 'SUN', (0, -10, 17.3), 4.7, (0.337, 0.479, 1.0), (0, 0, 0))
        _light('BrazierL', 'POINT', (5.2, 3.6, 1.4), 2200, (1.0, 0.33, 0.06), radius=0.4)
        _light('BrazierR', 'POINT', (-5.2, 3.6, 1.4), 2200, (1.0, 0.33, 0.06), radius=0.4)
        _plane('Ground', 80, (0, 0, 0), _flat_mat(STAGE + 'stone', (0.05, 0.052, 0.06), 0.85))
        _plane('Wall', 60, (0, 14, 10), _flat_mat(STAGE + 'wall', (0.02, 0.021, 0.026), 0.95), rot=(math.radians(90), 0, 0))
    elif kind == 'corridor':
        bg.inputs[0].default_value = (0.004, 0.004, 0.006, 1)
        bg.inputs[1].default_value = 1.0
        stone = _flat_mat(STAGE + 'cstone', (0.10, 0.085, 0.07), 0.9)
        _plane('Floor', 30, (0, 0, 0), stone)
        _plane('WallL', 30, (2.2, 0, 0), stone, rot=(0, math.radians(90), 0))
        _plane('WallR', 30, (-2.2, 0, 0), stone, rot=(0, math.radians(90), 0))
        _plane('Ceil', 30, (0, 0, 4.6), stone)
        _plane('Back', 30, (0, 6.0, 0), stone, rot=(math.radians(90), 0, 0))
        bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 0.2, 0.5))
        blk = bpy.context.object
        blk.name = STAGE + 'Ledge'
        blk.scale = (2.4, 2.6, 1.0)
        blk.data.materials.append(stone)
        for i, (x, y) in enumerate(((2.0, -2.5), (-2.0, -2.5), (2.0, 2.0), (-2.0, 2.0))):
            _light('Torch%d' % i, 'POINT', (x, y, 2.6), 170, (1.0, 0.33, 0.06), radius=0.15)
        _light('Fill', 'POINT', (0, -5.0, 2.2), 260, (1.0, 0.45, 0.16), radius=0.5)
    return sc


def portcullis(f=1.9, rail=2.2, width=5.0, top=8.2):
    """A mock portcullis for the prone renders: a flat-bottomed grid in the plane f, its bottom rail resting at height rail."""
    iron = _flat_mat(STAGE + 'iron', (0.16, 0.15, 0.14), 0.6)
    obs = []

    def box(x, z, sx, sz, sy=0.18):
        bpy.ops.mesh.primitive_cube_add(size=1, location=(x, -f, z))
        o = bpy.context.object
        o.name = STAGE + 'bar'
        o.scale = (sx, sy, sz)
        o.data.materials.append(iron)
        obs.append(o)
    box(0, rail + 0.14, width, 0.28, 0.24)
    z = rail + 1.0
    while z < top:
        box(0, z, width, 0.12)
        z += 1.0
    x = -width / 2 + 0.06
    while x <= width / 2:
        box(x, (rail + top) / 2, 0.12, top - rail)
        x += (width - 0.12) / 8
    return obs


def camera():
    cam = bpy.data.objects.get('ViewCam')
    if cam is None:
        cam = bpy.data.objects.new('ViewCam', bpy.data.cameras.new('ViewCam'))
        bpy.context.collection.objects.link(cam)
    bpy.context.scene.camera = cam
    cam.data.clip_end = 300
    return cam


def aim(loc, target, fov=None, ortho=None):
    cam = camera()
    cam.location = loc
    cam.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
    if ortho:
        cam.data.type = 'ORTHO'
        cam.data.sensor_fit = 'HORIZONTAL'
        cam.data.ortho_scale = ortho
    else:
        cam.data.type = 'PERSP'
        cam.data.sensor_fit = 'VERTICAL'
        cam.data.angle_y = math.radians(fov)
    return cam


def render(path, res=(1280, 720), jpg=False):
    sc = bpy.context.scene
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.resolution_percentage = 100
    sc.render.image_settings.file_format = 'JPEG' if jpg else 'PNG'
    if jpg:
        sc.render.image_settings.quality = 88
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    return path


# named cameras: (location, target, fov, ortho, resolution)
VIEWS = {
    'front': ((0, -40, 3.0), (0, 0, 3.0), None, 15.5, (1400, 700)),
    'side': ((40, -0.3, 2.9), (0, -0.3, 2.9), None, 11.5, (1400, 760)),
    'top': ((0, -0.4, 40), (0, -0.4, 0), None, 15.5, (1400, 900)),
    '34': ((7.8, -9.8, 4.4), (0, -0.6, 2.7), 40, None, (1280, 720)),
    'back34': ((-7.0, 9.0, 5.0), (0, 0.3, 2.6), 40, None, (1280, 720)),
    'player10': ((0, -10, 1.6), (0, 0, 3.0), 58, None, (1280, 720)),
    'player12': ((0, -12, 1.6), (0, 0, 3.0), 58, None, (1280, 720)),
    'player14': ((0, -14, 1.6), (0, 0, 3.0), 58, None, (1280, 720)),
}


def shot(name, view, outdir, res=None, jpg=False):
    loc, target, fov, ortho, r = VIEWS[view]
    aim(loc, target, fov, ortho)
    return render(os.path.join(outdir, name + ('.jpg' if jpg else '.png')), res or r, jpg)


def head_shot(name, arm, which, outdir, res=(1100, 800)):
    """Close-ups of the head in the current pose: '34', 'front', 'side'."""
    bpy.context.view_layer.update()
    pb = arm.pose.bones['Head']
    m = arm.matrix_world @ pb.matrix
    h = m.translation
    fw = (m.to_3x3() @ Vector((0, 1, 0))).normalized()
    up = (m.to_3x3() @ Vector((0, 0, 1))).normalized()
    sd = fw.cross(up).normalized()
    c = h + fw * 0.62 - up * 0.02
    if which == '34':
        loc = c + fw * 2.1 + sd * 1.7 + up * 0.5
    elif which == 'front':
        loc = c + fw * 3.0 + up * 0.05
    elif which == 'low':
        loc = c + fw * 2.6 - up * 1.3 + sd * 0.5
    else:
        loc = c + sd * 3.0
    aim(loc, c, 36)
    return render(os.path.join(outdir, name + '.png'), res)


def face_shot(name, arm, outdir, dist=10.0, res=(900, 700)):
    """The head from the player's eye (1.6 m high, on the centre line) through a long lens."""
    bpy.context.view_layer.update()
    m = arm.matrix_world @ arm.pose.bones['Head'].matrix
    fw = (m.to_3x3() @ Vector((0, 1, 0))).normalized()
    c = m.translation + fw * 0.55
    aim((0, -dist, 1.6), c, 11)
    return render(os.path.join(outdir, name + '.png'), res)


def load_pixels(path):
    im = bpy.data.images.load(path, check_existing=False)
    w, h = im.size
    a = np.empty(w * h * 4, np.float32)
    im.pixels.foreach_get(a)
    bpy.data.images.remove(im)
    return a.reshape(h, w, 4)[::-1]


def save_sheet(out, files, cols, pad=3):
    """Stitch equally sized PNG files into one PNG (numpy only; Blender has no Pillow)."""
    cells = [load_pixels(f) for f in files]
    ch, cw = cells[0].shape[:2]
    rows = (len(cells) + cols - 1) // cols
    sheet = np.zeros((rows * (ch + pad) + pad, cols * (cw + pad) + pad, 4), np.float32)
    sheet[..., 3] = 1
    for i, c in enumerate(cells):
        r, q = divmod(i, cols)
        y, x = pad + r * (ch + pad), pad + q * (cw + pad)
        sheet[y:y + ch, x:x + cw] = c
    from dg_common import write_png, to_u8
    write_png(out, to_u8(sheet[..., :3]))
    return out
