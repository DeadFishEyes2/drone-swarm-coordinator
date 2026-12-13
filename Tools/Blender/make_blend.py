"""Import generated FBX assets into Blender, wire up baked textures, save as .blend.
Usage: blender --background --factory-startup --python make_blend.py -- <fbx_dir> <out_dir> <name> [name...]
Textures looked up next to the FBX: <name>_albedo.jpg, _nor_gl.jpg, _ms.png (R metal, G AO, A smoothness).
"""
import bpy, os, sys
argv = sys.argv[sys.argv.index("--") + 1:]
FBX_DIR, OUT, names = argv[0], argv[1], argv[2:]
os.makedirs(OUT, exist_ok=True)

def tex(nt, path, cs):
    n = nt.nodes.new("ShaderNodeTexImage")
    n.image = bpy.data.images.load(path)
    n.image.colorspace_settings.name = cs
    return n

for name in names:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=os.path.join(FBX_DIR, name + ".fbx"), axis_forward="-Z", axis_up="Y")
    def find(suffix):
        for ext in (".jpg", ".png"):
            p = os.path.join(FBX_DIR, name + suffix + ext)
            if os.path.exists(p):
                return p
        return os.path.join(FBX_DIR, name + suffix + ".jpg")
    alb, nor, ms = find("_albedo"), find("_nor_gl"), find("_ms")
    if all(os.path.exists(p) for p in (alb, nor, ms)):
        for mat in {s.material for o in bpy.data.objects if o.type == "MESH" for s in o.material_slots if s.material}:
            mat.use_nodes = True
            nt = mat.node_tree
            nt.nodes.clear()
            out = nt.nodes.new("ShaderNodeOutputMaterial")
            bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
            a = tex(nt, alb, "sRGB"); nt.links.new(a.outputs["Color"], bsdf.inputs["Base Color"])
            n = tex(nt, nor, "Non-Color")
            nm = nt.nodes.new("ShaderNodeNormalMap")
            nt.links.new(n.outputs["Color"], nm.inputs["Color"]); nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
            m = tex(nt, ms, "Non-Color")
            sep = nt.nodes.new("ShaderNodeSeparateColor")
            nt.links.new(m.outputs["Color"], sep.inputs["Color"])
            nt.links.new(sep.outputs["Red"], bsdf.inputs["Metallic"])
            inv = nt.nodes.new("ShaderNodeMath"); inv.operation = "SUBTRACT"; inv.inputs[0].default_value = 1.0
            nt.links.new(m.outputs["Alpha"], inv.inputs[1]); nt.links.new(inv.outputs["Value"], bsdf.inputs["Roughness"])
    for im in list(bpy.data.images):
        if im.users == 0 or not os.path.exists(bpy.path.abspath(im.filepath)):
            bpy.data.images.remove(im)
        else:
            im.pack()
    path = os.path.join(OUT, name + ".blend")
    bpy.ops.wm.save_as_mainfile(filepath=path)
    print("SAVED", path, [o.name for o in bpy.data.objects][:8])
