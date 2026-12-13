"""
Converts CC0 Poly Haven prop models (glTF, 1k) into the FBX + texture layout the PATR viewer loads
(Resources/PatrRealism/Military: <name>.fbx, <name>_albedo.png, <name>_nor_gl.png, <name>_ms.png).

  blender --background --factory-startup --python convert_props.py -- <out_dir> <model_dir> [<model_dir> ...]

Each <model_dir> holds one Poly Haven model as downloaded (the .gltf, .bin and textures/ folder); the output
name is the folder name. Poly Haven's ARM map (R occlusion, G roughness, B metallic) becomes the _ms map
(R metallic, G occlusion, A smoothness).
"""
import bpy
import glob
import os
import sys

import numpy as np

argv = sys.argv[sys.argv.index("--") + 1:]
OUT = argv[0]
os.makedirs(OUT, exist_ok=True)


def save(im, path, convert=None, res=1024):
    im2 = im.copy()
    if im2.size[0] != res:
        im2.scale(res, res)
    if convert is not None:
        a = np.empty(res * res * 4, dtype=np.float32)
        im2.pixels.foreach_get(a)
        im2.pixels.foreach_set(convert(a.reshape(res, res, 4)).ravel())
    im2.filepath_raw = path
    im2.file_format = "PNG"
    im2.save()


def arm_to_ms(a):
    o = np.zeros_like(a)
    o[..., 0] = a[..., 2]
    o[..., 1] = a[..., 0]
    o[..., 3] = 1.0 - a[..., 1]
    return o


def mr_to_ms(a):
    """glTF metallic-roughness (G roughness, B metallic), no occlusion"""
    o = np.zeros_like(a)
    o[..., 0] = a[..., 2]
    o[..., 1] = 1.0
    o[..., 3] = 1.0 - a[..., 1]
    return o


for d in argv[1:]:
    name = os.path.basename(os.path.normpath(d))
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=glob.glob(os.path.join(d, "*.gltf"))[0])
    meshes = [o for o in bpy.data.objects if o.type == "MESH"]
    bpy.ops.object.select_all(action="DESELECT")
    for o in meshes:
        o.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    if len(meshes) > 1:
        bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    ob.name = name
    imgs = {}
    for m in ob.data.materials:
        for n in m.node_tree.nodes:
            if n.type == "TEX_IMAGE" and n.image:
                imgs[n.image.name.lower()] = n.image
    for key, im in imgs.items():
        if "diff" in key or "col" in key:
            save(im, os.path.join(OUT, name + "_albedo.png"))
        elif "nor" in key:
            save(im, os.path.join(OUT, name + "_nor_gl.png"))
        elif "metal-" in key:
            save(im, os.path.join(OUT, name + "_ms.png"), mr_to_ms)
        elif "arm" in key:
            save(im, os.path.join(OUT, name + "_ms.png"), arm_to_ms)
    mat = ob.data.materials[0]
    mat.name = name
    while len(ob.data.materials) > 1:
        ob.data.materials.pop(index=1)
    for p in ob.data.polygons:
        p.material_index = 0
    zmin = min((ob.matrix_world @ v.co).z for v in ob.data.vertices)
    ob.data.transform(__import__("mathutils").Matrix.Translation((0, 0, -zmin)))
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, name + ".fbx"), use_selection=True, axis_forward="-Z", axis_up="Y",
                             apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True, object_types={"MESH"},
                             mesh_smooth_type="FACE", use_tspace=False, path_mode="STRIP", embed_textures=False)
    ob.data.calc_loop_triangles()
    print("prop", name, "triangles", len(ob.data.loop_triangles), "dims", tuple(round(x, 2) for x in ob.dimensions),
          "textures", sorted(imgs))
