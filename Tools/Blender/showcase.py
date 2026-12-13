"""Photoreal lighting for the PATR .blend files (geometry untouched).

In Blender (Scripting tab, with a model open):  paste/open this file and Run Script -> adds HDRI sky, sun,
ground, AgX tonemapping and Cycles settings, and switches the 3D viewport to Rendered with the scene world.
Headless render (does not save the .blend):
  blender -b --factory-startup --python showcase.py -- <in.blend> <out.png> [samples] [view: front|side|top|close]
"""
import bpy, os, sys, math, mathutils

HDRI = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "My project",
        "Assets", "Resources", "PatrRealism", "Sky", "kloofendal_48d_partly_cloudy_puresky_4k.hdr"))
SUN_AZ, SUN_EL = 40.0, 48.0   # deg; roughly the sun position in that HDRI

def bounds(objs):
    mn = mathutils.Vector((1e9,) * 3); mx = -mn
    for o in objs:
        for c in o.bound_box:
            v = o.matrix_world @ mathutils.Vector(c)
            mn = mathutils.Vector(map(min, mn, v)); mx = mathutils.Vector(map(max, mx, v))
    return mn, mx

def setup(sc, samples=96):
    sc.render.engine = "CYCLES"; sc.cycles.samples = samples; sc.cycles.use_denoising = True
    sc.view_settings.view_transform = "AgX"; sc.view_settings.look = "AgX - Medium High Contrast"
    # sky
    w = bpy.data.worlds.new("PatrSky"); sc.world = w; w.use_nodes = True
    nt = w.node_tree; nt.nodes.clear()
    env = nt.nodes.new("ShaderNodeTexEnvironment"); env.image = bpy.data.images.load(HDRI)
    bg = nt.nodes.new("ShaderNodeBackground"); out = nt.nodes.new("ShaderNodeOutputWorld")
    mp = nt.nodes.new("ShaderNodeMapping"); tc = nt.nodes.new("ShaderNodeTexCoord")
    nt.links.new(tc.outputs["Generated"], mp.inputs["Vector"]); nt.links.new(mp.outputs["Vector"], env.inputs["Vector"])
    nt.links.new(env.outputs["Color"], bg.inputs["Color"]); nt.links.new(bg.outputs["Background"], out.inputs["Surface"])
    # sun (the HDRI "pure sky" has no sun disc)
    objs = [o for o in sc.objects if o.type == "MESH" and not o.name.startswith("PATR_")]
    mn, mx = bounds(objs) if objs else (mathutils.Vector((-1,) * 3), mathutils.Vector((1,) * 3))
    ld = bpy.data.lights.new("PATR_Sun", "SUN"); ld.energy = 3.5; ld.angle = math.radians(0.6); ld.color = (1.0, 0.95, 0.86)
    sun = bpy.data.objects.new("PATR_Sun", ld); sc.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(90 - SUN_EL), 0, math.radians(SUN_AZ + 180))
    # ground: dusty soil, size follows the model
    d = (mx - mn).length
    bpy.ops.mesh.primitive_plane_add(size=max(30, d * 12), location=((mn.x + mx.x) / 2, (mn.y + mx.y) / 2, mn.z))
    g = bpy.context.object; g.name = "PATR_Ground"
    m = bpy.data.materials.new("PATR_Soil"); m.use_nodes = True; b = m.node_tree.nodes["Principled BSDF"]
    nz = m.node_tree.nodes.new("ShaderNodeTexNoise"); nz.inputs["Scale"].default_value = 0.5 * 60 / max(d, 1); nz.inputs["Detail"].default_value = 12
    ramp = m.node_tree.nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].color = (0.06, 0.045, 0.027, 1); ramp.color_ramp.elements[1].color = (0.20, 0.155, 0.095, 1)
    m.node_tree.links.new(nz.outputs["Fac"], ramp.inputs["Fac"]); m.node_tree.links.new(ramp.outputs["Color"], b.inputs["Base Color"])
    b.inputs["Roughness"].default_value = 0.95
    bump = m.node_tree.nodes.new("ShaderNodeBump"); bump.inputs["Strength"].default_value = 0.4
    m.node_tree.links.new(nz.outputs["Fac"], bump.inputs["Height"]); m.node_tree.links.new(bump.outputs["Normal"], b.inputs["Normal"])
    g.data.materials.append(m)
    # viewport -> rendered, scene world
    try:
        for scr in bpy.data.screens:
            for a in scr.areas:
                if a.type == "VIEW_3D":
                    for s in a.spaces:
                        if s.type == "VIEW_3D": s.shading.type = "RENDERED"
    except Exception:
        pass
    return mn, mx

def add_camera(sc, mn, mx, view):
    c = (mn + mx) / 2; d = (mx - mn).length
    off = {"front": (0.0, -1.5, 0.35), "side": (1.5, 0.0, 0.3), "top": (0.3, -0.3, 1.6),
           "close": (0.55, -0.7, 0.3), "three": (0.75, -0.9, 0.38)}[view]
    k = d * (0.6 if view == "close" else 1.0)
    cam = bpy.data.objects.new("PATR_Cam", bpy.data.cameras.new("PATR_Cam")); sc.collection.objects.link(cam)
    cam.data.lens = 50; cam.location = c + mathutils.Vector(off) * k
    tgt = c + (mathutils.Vector((0, 0, d * 0.05)) if view != "close" else mathutils.Vector((0, 0, d * 0.1)))
    cam.rotation_euler = (tgt - cam.location).to_track_quat("-Z", "Y").to_euler()
    sc.camera = cam

if __name__ == "__main__" and "--" in sys.argv:
    a = sys.argv[sys.argv.index("--") + 1:]
    bpy.ops.wm.open_mainfile(filepath=a[0])
    sc = bpy.context.scene
    samples = int(a[2]) if len(a) > 2 else 96
    view = a[3] if len(a) > 3 else "three"
    mn, mx = setup(sc, samples)
    add_camera(sc, mn, mx, view)
    sc.render.resolution_x, sc.render.resolution_y = 1600, 900
    sc.render.filepath = a[1]; bpy.ops.render.render(write_still=True)
elif __name__ != "__main__" or "bpy" in sys.modules:
    # run from Blender's Text Editor: set up the open scene
    try:
        if "--" not in sys.argv: setup(bpy.context.scene)
    except Exception as e:
        print("showcase setup failed:", e)
