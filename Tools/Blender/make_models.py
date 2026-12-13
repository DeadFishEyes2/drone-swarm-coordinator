"""
Generates the low-poly models used by the PATR 3D viewer and exports them as FBX for Unity.

Run (no Blender window needed):
  blender --background --python make_models.py -- <fbx_output_dir> [<preview_png_dir>]

Naming convention (the Unity viewer relies on it):
  Body*      -> tinted with the drone-type colour
  Frame*     -> dark neutral material
  Rotor*     -> spinning part (axis = local Y, or local Z if the name starts with RotorFwd)
Units: metres. Blender +Y is the model's forward direction.
"""
import bpy
import math
import os
import sys

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
FBX_DIR = argv[0] if len(argv) > 0 else os.path.join(os.getcwd(), "models")
PREVIEW_DIR = argv[1] if len(argv) > 1 else None
os.makedirs(FBX_DIR, exist_ok=True)
if PREVIEW_DIR:
    os.makedirs(PREVIEW_DIR, exist_ok=True)

COLORS = {
    "Body": (0.9, 0.9, 0.9, 1.0),
    "Frame": (0.12, 0.12, 0.14, 1.0),
    "Rotor": (0.04, 0.04, 0.05, 1.0),
}


def clear_scene():
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete()
    for coll in (bpy.data.meshes, bpy.data.materials, bpy.data.cameras, bpy.data.lights):
        for block in list(coll):
            if block.users == 0:
                coll.remove(block)


def material(kind):
    name = "M_" + kind
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        m.diffuse_color = COLORS[kind]
    return m


def finish(obj, name, kind):
    obj.name = name
    obj.data.name = name
    obj.data.materials.clear()
    obj.data.materials.append(material(kind))
    return obj


def box(name, kind, loc, size, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc, rotation=rot)
    o = bpy.context.active_object
    o.scale = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    return finish(o, name, kind)


def cylinder(name, kind, loc, radius, depth, rot=(0, 0, 0), verts=16):
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=radius, depth=depth, location=loc, rotation=rot)
    return finish(bpy.context.active_object, name, kind)


def sphere(name, kind, loc, scale):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=16, ring_count=10, radius=1, location=loc)
    o = bpy.context.active_object
    o.scale = scale
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    return finish(o, name, kind)


def cone(name, kind, loc, r1, r2, depth, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cone_add(vertices=20, radius1=r1, radius2=r2, depth=depth, location=loc, rotation=rot)
    return finish(bpy.context.active_object, name, kind)


def join(objs, name, kind):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    return finish(bpy.context.active_object, name, kind)


# ---------------------------------------------------------------- models

def quad(body_size=(0.30, 0.30, 0.08), arm=0.30, rotor_r=0.12, camera=True, legs=True):
    """Four-rotor drone. Returns the list of objects that make up the model."""
    objs = []
    body_parts = [box("b0", "Body", (0, 0, 0), body_size),
                  box("b1", "Body", (0, 0.02, body_size[2] * 0.6), (body_size[0] * 0.6, body_size[1] * 0.6, 0.04))]
    objs.append(join(body_parts, "Body", "Body"))

    frame = []
    for sign in (1, -1):
        frame.append(box("a", "Frame", (0, 0, 0), (arm * 2.0, 0.035, 0.025), rot=(0, 0, math.radians(45 * sign))))
    d = arm * 0.707
    for i, (sx, sy) in enumerate(((1, 1), (-1, 1), (1, -1), (-1, -1))):
        frame.append(cylinder("m", "Frame", (sx * d, sy * d, 0.03), 0.028, 0.05, verts=10))
    if camera:
        frame.append(sphere("cam", "Frame", (0, body_size[1] * 0.5, -body_size[2] * 0.7), (0.045, 0.045, 0.045)))
    if legs:
        for sx in (1, -1):
            frame.append(box("leg", "Frame", (sx * 0.09, 0, -0.075), (0.012, 0.22, 0.012)))
    objs.append(join(frame, "Frame", "Frame"))

    for i, (sx, sy) in enumerate(((1, 1), (-1, 1), (1, -1), (-1, -1))):
        r = cylinder("Rotor_%d" % i, "Rotor", (sx * d, sy * d, 0.065), rotor_r, 0.004, verts=24)
        objs.append(r)
    return objs


def build_quad_recon():
    return quad()


def build_fpv():
    return quad(body_size=(0.12, 0.18, 0.05), arm=0.17, rotor_r=0.07, camera=False, legs=False)


def build_relay():
    objs = quad(body_size=(0.34, 0.34, 0.09), arm=0.32, rotor_r=0.12, camera=False, legs=True)
    mast = [cylinder("mast", "Frame", (0, 0, 0.26), 0.014, 0.40, verts=8),
            cylinder("dish", "Body", (0, 0, 0.47), 0.10, 0.015, rot=(math.radians(20), 0, 0), verts=24)]
    objs.append(join(mast, "Frame_mast", "Frame"))
    return objs


def build_heavy():
    objs = []
    parts = [cylinder("b0", "Body", (0, 0, 0), 0.20, 0.10, verts=6),
             cylinder("b1", "Body", (0, 0, 0.06), 0.12, 0.05, verts=6)]
    objs.append(join(parts, "Body", "Body"))
    frame = []
    for i in range(6):
        a = math.radians(60 * i)
        frame.append(box("arm", "Frame", (math.cos(a) * 0.22, math.sin(a) * 0.22, 0), (0.44, 0.03, 0.025),
                         rot=(0, 0, a)))
        frame.append(cylinder("m", "Frame", (math.cos(a) * 0.44, math.sin(a) * 0.44, 0.03), 0.03, 0.05, verts=10))
    frame.append(box("cargo", "Frame", (0, 0, -0.14), (0.22, 0.26, 0.14)))
    for sx in (1, -1):
        frame.append(box("leg", "Frame", (sx * 0.14, 0, -0.24), (0.012, 0.34, 0.012)))
    objs.append(join(frame, "Frame", "Frame"))
    for i in range(6):
        a = math.radians(60 * i)
        objs.append(cylinder("Rotor_%d" % i, "Rotor", (math.cos(a) * 0.44, math.sin(a) * 0.44, 0.065), 0.14, 0.004,
                             verts=24))
    return objs


def build_wing():
    objs = []
    body = [sphere("fus", "Body", (0, 0, 0), (0.07, 0.42, 0.065)),
            box("wing", "Body", (0, 0.04, 0.01), (1.20, 0.20, 0.015)),
            box("tail", "Body", (0, -0.36, 0.01), (0.38, 0.10, 0.012)),
            box("fin", "Body", (0, -0.36, 0.08), (0.012, 0.11, 0.14))]
    objs.append(join(body, "Body", "Body"))
    objs.append(cylinder("Frame_nose", "Frame", (0, 0.40, 0), 0.03, 0.05, rot=(math.radians(90), 0, 0), verts=10))
    objs.append(cylinder("RotorFwd_0", "Rotor", (0, -0.47, 0), 0.11, 0.004, rot=(math.radians(90), 0, 0), verts=24))
    return objs


def build_decoy():
    objs = []
    bpy.ops.mesh.primitive_cylinder_add(vertices=3, radius=0.28, depth=0.03, location=(0, 0, 0),
                                        rotation=(0, 0, math.radians(90)))
    delta = finish(bpy.context.active_object, "delta", "Body")
    fin = box("fin", "Body", (0, -0.12, 0.05), (0.012, 0.10, 0.10))
    objs.append(join([delta, fin], "Body", "Body"))
    objs.append(cylinder("RotorFwd_0", "Rotor", (0, -0.17, 0), 0.07, 0.004, rot=(math.radians(90), 0, 0), verts=20))
    return objs


def build_station():
    objs = []
    parts = [box("base", "Body", (0, 0, 1.5), (6, 6, 3)),
             box("roof", "Body", (0, 0, 3.15), (6.4, 6.4, 0.3)),
             cylinder("mast", "Frame", (0, 0, 11.5), 0.3, 17, verts=10),
             cone("dish", "Frame", (0, 0, 20.5), 2.0, 0.3, 1.0)]
    objs.append(join(parts, "Body", "Body"))
    return objs


MODELS = [
    ("drone_recon", build_quad_recon, (1.1, -1.3, 0.8)),
    ("drone_fpv", build_fpv, (0.7, -0.9, 0.55)),
    ("drone_relay", build_relay, (1.1, -1.3, 0.9)),
    ("drone_heavy", build_heavy, (1.5, -1.8, 1.1)),
    ("drone_wing", build_wing, (1.7, -1.9, 1.0)),
    ("drone_decoy", build_decoy, (0.9, -1.0, 0.7)),
    ("station", build_station, (14, -16, 11)),
]


def render_preview(name, cam_loc, target_z):
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.color_type = "MATERIAL"
    scene.display.shading.light = "STUDIO"
    scene.render.resolution_x = 480
    scene.render.resolution_y = 360
    scene.render.filepath = os.path.join(PREVIEW_DIR, name + ".png")
    scene.world = bpy.data.worlds.new("w") if scene.world is None else scene.world
    scene.world.color = (0.35, 0.4, 0.5)

    cam_data = bpy.data.cameras.new("cam")
    cam = bpy.data.objects.new("cam", cam_data)
    bpy.context.collection.objects.link(cam)
    cam.location = cam_loc
    target = bpy.data.objects.new("t", None)
    bpy.context.collection.objects.link(target)
    target.location = (0, 0, target_z)
    track = cam.constraints.new("TRACK_TO")
    track.target = target
    track.track_axis = "TRACK_NEGATIVE_Z"
    track.up_axis = "UP_Y"
    scene.camera = cam
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam)
    bpy.data.objects.remove(target)


for name, builder, cam_loc in MODELS:
    clear_scene()
    objs = builder()

    if PREVIEW_DIR:
        render_preview(name, cam_loc, 0.0 if name != "station" else 8.0)

    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(
        filepath=os.path.join(FBX_DIR, name + ".fbx"),
        use_selection=True,
        axis_forward="-Z",
        axis_up="Y",
        apply_scale_options="FBX_SCALE_ALL",
        bake_space_transform=True,
        object_types={"MESH"},
        add_leaf_bones=False,
    )
    print("exported", name, [o.name for o in objs])
