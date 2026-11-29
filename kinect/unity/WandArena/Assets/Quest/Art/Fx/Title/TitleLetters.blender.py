# The title screen's carved letters (the game's title, TITLE FX): run headless in Blender 4/5,
#   blender -b --python TitleLetters.blender.py -- <IMFeENsc28P.ttf> <IMFeENit28P.ttf> <output folder>
# It writes two OBJ meshes into the output folder:
#   TitleLetters.obj    "The Spell of the Crystals" in IM Fell English SC: extruded, bevelled, front faces flat (no backs)
#   TitleSubtitle.obj   "The Light of the Castle" in IM Fell English Italic: thin, no bevel
# Both are centred on the origin, metres, the text reading along +x and its face toward -z in Unity (the OBJ
# importer mirrors x, so the mesh is turned half round y here and written without axis conversion).
# The fonts are by Igino Marini, SIL Open Font License 1.1 (OFL.txt beside the meshes).
import math
import sys

import bmesh
import bpy
from mathutils import Matrix

argv = sys.argv[sys.argv.index("--") + 1:]
font_sc, font_it, out_dir = argv[0], argv[1], argv[2]

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def text_mesh(name, body, font_path, size, extrude, bevel, bevel_res, spacing, resolution, keep_points, keep_back):
    curve = bpy.data.curves.new(name, "FONT")
    curve.body = body
    curve.font = bpy.data.fonts.load(font_path)
    curve.size = size
    curve.space_character = spacing
    curve.align_x = "CENTER"
    curve.align_y = "CENTER"
    obj = bpy.data.objects.new(name, curve)
    scene.collection.objects.link(obj)

    # The font's inked outlines have many small curve points (about 2450 for the title): as curves, keep a part of
    # them (Blender's curve decimation keeps the shape; the rough ink edge stays), then let the curve resolution
    # round them again. This takes the title from 225 000 triangles to about 18 000.
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.object.convert(target="CURVE")
    obj = bpy.context.view_layer.objects.active
    points = sum(len(s.bezier_points) for s in obj.data.splines)
    if keep_points < 1.0:
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.curve.select_all(action="SELECT")
        bpy.ops.curve.decimate(ratio=keep_points)
        bpy.ops.object.mode_set(mode="OBJECT")
    kept = sum(len(s.bezier_points) for s in obj.data.splines)
    data = obj.data
    data.resolution_u = resolution
    data.extrude = extrude
    data.bevel_depth = bevel
    data.bevel_resolution = bevel_res
    data.offset = -bevel * 0.85           # the bevel grows the outline: draw it back in, so the letters keep their weight
    data.fill_mode = "BOTH"

    depsgraph = bpy.context.evaluated_depsgraph_get()
    mesh = bpy.data.meshes.new_from_object(obj.evaluated_get(depsgraph))
    bpy.data.objects.remove(obj)
    out = bpy.data.objects.new(name, mesh)
    scene.collection.objects.link(out)

    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=size * 1e-5)
    if not keep_back:
        # Nobody sees the letters' backs: everything behind the middle of the sides goes (the face is +z here).
        back = [f for f in bm.faces if f.calc_center_median().z < -1e-4]
        bmesh.ops.delete(bm, geom=back, context="FACES")
    # The big flat faces are ngons: triangulate them evenly.
    bmesh.ops.triangulate(bm, faces=bm.faces, quad_method="BEAUTY", ngon_method="BEAUTY")
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if not keep_back:
        # recalc_face_normals guesses on an open shell: make sure the face points out (+z)
        front = [f for f in bm.faces if abs(f.normal.z) > 0.9]
        if front and sum(f.normal.z * f.calc_area() for f in front) < 0:
            bmesh.ops.reverse_faces(bm, faces=bm.faces)
    # Centre: the middle of the letters' box, so the mesh's origin is the title's middle.
    xs = [v.co.x for v in bm.verts]; ys = [v.co.y for v in bm.verts]; zs = [v.co.z for v in bm.verts]
    cx, cy = (min(xs) + max(xs)) * 0.5, (min(ys) + max(ys)) * 0.5
    bmesh.ops.translate(bm, verts=bm.verts, vec=(-cx, -cy, 0.0))
    # Half round y: the face (+z in Blender) to -z, the text reading toward -x; Unity's OBJ import mirrors x back.
    bmesh.ops.rotate(bm, verts=bm.verts, cent=(0, 0, 0), matrix=Matrix.Rotation(math.pi, 3, "Y"))
    bm.to_mesh(mesh)
    bm.free()

    # Smooth shading with weighted normals: the large flat faces keep their own normal, the bevel's narrow faces
    # take the curve, so the edges catch the light like a cut chamfer without shading ripples on the face.
    for poly in mesh.polygons:
        poly.use_smooth = True
    wn = out.modifiers.new("Weighted", "WEIGHTED_NORMAL")
    wn.mode = "FACE_AREA"
    wn.weight = 100
    wn.keep_sharp = True
    wn.thresh = 0.01
    xs = [v.co.x for v in mesh.vertices]; ys = [v.co.y for v in mesh.vertices]; zs = [v.co.z for v in mesh.vertices]
    print("[title] %s: curve points %d -> %d, %d vertices, %d triangles, %.3f x %.3f x %.3f m" % (
        name, points, kept, len(mesh.vertices), len(mesh.polygons), max(xs) - min(xs), max(ys) - min(ys), max(zs) - min(zs)))
    return out


def export(obj, path):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.wm.obj_export(filepath=path, export_selected_objects=True, apply_modifiers=True,
                          forward_axis="Y", up_axis="Z", export_uv=False, export_normals=True,
                          export_materials=False, export_triangulated_mesh=True, export_smooth_groups=False)


# The title (one line; "Wizard Quest" until 29 Nov 2026): about 1 m cap height, the bevel a rounded chamfer of 3 cm, 8 cm deep (the back half is dropped).
# The subtitle: thin, a small bevel. Curve points kept 35 % and 40 %, curve resolution 3 and 2.
title = text_mesh("TitleLetters", "The Spell of the Crystals", font_sc, 1.35, 0.05, 0.03, 2, 1.04, 3, 0.35, False)
export(title, out_dir + "/TitleLetters.obj")
subtitle = text_mesh("TitleSubtitle", "The Light of the Castle", font_it, 0.5, 0.015, 0.0, 0, 1.06, 2, 0.35, False)
export(subtitle, out_dir + "/TitleSubtitle.obj")
