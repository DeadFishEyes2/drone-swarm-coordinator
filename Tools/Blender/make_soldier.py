"""
Turns the CC0 rigged soldier from Grab3D (https://grab3d.com/models/characters/soldier/, AI-assisted, see
CREDITS) into the posed static meshes used by the PATR viewer.

  blender --background --factory-startup --python make_soldier.py -- <soldier-rigged.glb> <out_dir> [<preview_dir>]

Writes <out_dir>/soldier.fbx with one mesh object per pose (stand_aim, stand_ready, kneel_aim, prone_aim,
prone_mg, idle, walk_00 .. walk_11), each with two materials (soldier, gun), plus soldier_albedo.png,
soldier_nor_gl.png and soldier_ms.png (R metallic, G occlusion, A smoothness).

The source rig has 24 humanoid bones whose tails point nowhere useful, so Blender's IK can't be used; the
poses are solved here: bones are aimed in armature space (two-bone IK for arms and legs), the rifle is
modelled and placed in the hands.
"""
import bpy
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import milkit as K  # noqa: E402
from mathutils import Matrix, Quaternion, Vector  # noqa: E402

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
SRC = argv[0]
OUT = argv[1]
PREVIEW = argv[2] if len(argv) > 2 else None
TARGET_TRIS = 12000
TEX = 1024
os.makedirs(OUT, exist_ok=True)

CHILD = {"Hips": "Spine02", "Spine02": "Spine01", "Spine01": "Spine", "Spine": "neck", "neck": "Head", "Head": "head_end",
         "LeftShoulder": "LeftArm", "LeftArm": "LeftForeArm", "LeftForeArm": "LeftHand",
         "RightShoulder": "RightArm", "RightArm": "RightForeArm", "RightForeArm": "RightHand",
         "LeftUpLeg": "LeftLeg", "LeftLeg": "LeftFoot", "LeftFoot": "LeftToeBase",
         "RightUpLeg": "RightLeg", "RightLeg": "RightFoot", "RightFoot": "RightToeBase"}


# ------------------------------------------------------------------------------------------------ load
K.clear_scene()
bpy.ops.import_scene.gltf(filepath=SRC)
for o in list(bpy.data.objects):
    if o.type == "MESH" and o.parent is None:
        bpy.data.objects.remove(o)
arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
body = next(o for o in bpy.data.objects if o.type == "MESH")
print("armature world matrix", [list(r) for r in arm.matrix_world])
action_walk = bpy.data.actions.get("walk")
if arm.animation_data:
    arm.animation_data.action = None

# ------------------------------------------------------------------------------------------------ decimate
me = body.data
me.calc_loop_triangles()
src_tris = len(me.loop_triangles)
dec = body.modifiers.new("dec", "DECIMATE")
dec.decimate_type = "COLLAPSE"
dec.ratio = TARGET_TRIS / src_tris
dec.use_collapse_triangulate = True
bpy.context.view_layer.objects.active = body
while body.modifiers[0].name != "dec":
    bpy.ops.object.modifier_move_up(modifier="dec")
bpy.ops.object.modifier_apply(modifier="dec")
body.data.calc_loop_triangles()
print("decimated", src_tris, "->", len(body.data.loop_triangles))

# ------------------------------------------------------------------------------------------------ textures
import numpy as np  # noqa: E402

mat = body.data.materials[0]
imgs = {n.image.name: n.image for n in mat.node_tree.nodes if n.type == "TEX_IMAGE" and n.image}


def find(sub):
    for k, v in imgs.items():
        if sub in k.lower():
            return v
    return None


def save_scaled(im, path, res, convert=None):
    im2 = im.copy()
    im2.scale(res, res)
    if convert is not None:
        a = np.empty(res * res * 4, dtype=np.float32)
        im2.pixels.foreach_get(a)
        a = convert(a.reshape(res, res, 4))
        im2.pixels.foreach_set(a.ravel())
    im2.filepath_raw = path
    im2.file_format = "PNG"
    im2.save()


def mr_to_ms(a):
    out = np.zeros_like(a)
    out[..., 0] = a[..., 2]            # metallic (glTF blue)
    out[..., 1] = 1.0                  # occlusion
    out[..., 3] = 1.0 - a[..., 1]      # smoothness = 1 - roughness (glTF green)
    return out


save_scaled(find("basecolor"), os.path.join(OUT, "soldier_albedo.png"), TEX)
save_scaled(find("normal"), os.path.join(OUT, "soldier_nor_gl.png"), TEX)
save_scaled(find("metallic"), os.path.join(OUT, "soldier_ms.png"), TEX, mr_to_ms)
mat.name = "soldier"

# ------------------------------------------------------------------------------------------------ rifle
gun_mat = bpy.data.materials.new("gun")


def rifle_bmesh(M):
    """AK-pattern assault rifle, metres. Origin at the top of the pistol grip, bore along -Y, sights up (+Z).
    M places it (applied to every vertex as it is created)."""
    b = K.Builder()
    b.M = M
    S, P = K.STEEL, K.PAINT
    b.box(S, (0, -0.075, 0.035), (0.042, 0.26, 0.07))                       # receiver
    b.box(S, (0, -0.08, 0.074), (0.036, 0.24, 0.012))                       # dust cover
    b.cylinder(S, (0, -0.205, 0.045), (0, -0.62, 0.045), 0.011, segments=8)  # barrel
    b.cylinder(S, (0, -0.60, 0.045), (0, -0.69, 0.045), 0.016, segments=8)   # muzzle brake
    b.cylinder(S, (0, -0.18, 0.074), (0, -0.44, 0.074), 0.011, segments=8)   # gas tube
    b.box(P, (0, -0.30, 0.036), (0.05, 0.19, 0.045))                        # lower handguard
    b.box(P, (0, -0.30, 0.076), (0.04, 0.16, 0.022))                        # upper handguard
    b.box(S, (0, -0.585, 0.082), (0.012, 0.012, 0.05))                      # front sight
    b.box(S, (0, -0.02, 0.083), (0.024, 0.05, 0.02))                        # rear sight
    for i, (y, z, a) in enumerate(((-0.13, -0.02, 10), (-0.15, -0.075, 22), (-0.18, -0.125, 34))):
        b.box(P, (0, y, z), (0.03, 0.068, 0.06), K_euler(a))                # curved magazine
    b.box(P, (0, 0.035, -0.045), (0.032, 0.04, 0.11), K_euler(-18))         # pistol grip
    b.box(P, (0, 0.17, 0.02), (0.04, 0.26, 0.055), K_euler(4))             # stock
    b.box(P, (0, 0.29, 0.0), (0.044, 0.02, 0.12))                           # butt plate
    return b


def K_euler(deg):
    from mathutils import Euler
    return Euler((math.radians(deg), 0, 0))


def rifle_object(name, M_cm):
    """Rifle placed with an armature-space matrix (cm). Returns a mesh object in armature space (cm)."""
    b = rifle_bmesh(M_cm @ Matrix.Scale(100.0, 4))
    ob = b.to_object(name, merge=0.0)
    # to_object adds the 11 shared slots; collapse them to the single gun material
    for p in ob.data.polygons:
        p.material_index = 0
    ob.data.materials.clear()
    ob.data.materials.append(gun_mat)
    return ob


def rifle_matrix(origin, bore_dir, up_hint):
    """Matrix mapping rifle space (bore -Y, sights +Z) into armature space (cm) at origin."""
    f = Vector(bore_dir).normalized()
    u = Vector(up_hint)
    u = (u - f * u.dot(f)).normalized()
    x = (-f).cross(u)          # rifle +X
    R = Matrix((x, -f, u)).transposed()
    return Matrix.Translation(Vector(origin)) @ R.to_4x4()


# ------------------------------------------------------------------------------------------------ posing
pb = arm.pose.bones
bones = arm.data.bones
REST_HEAD = {b.name: b.head_local.copy() for b in bones}
REST_ROT = {b.name: b.matrix_local.to_3x3() for b in bones}


def rest_tip(name):
    c = CHILD.get(name)
    if c:
        return REST_HEAD[c]
    if name.endswith("Hand"):
        fa = name.replace("Hand", "ForeArm")
        d = (REST_HEAD[name] - REST_HEAD[fa]).normalized()
        return REST_HEAD[name] + d * 18.0
    if name.endswith("ToeBase"):
        return REST_HEAD[name] + Vector((0, -10.0, 0))
    return REST_HEAD[name] + Vector((0, 0, 5))


def hierarchy():
    order = []

    def walk(b):
        order.append(b.name)
        for c in b.children:
            walk(c)
    for b in bones:
        if b.parent is None:
            walk(b)
    return order


ORDER = hierarchy()


def reset_pose():
    if arm.animation_data:
        arm.animation_data.action = None
    for p in pb:
        p.matrix_basis = Matrix.Identity(4)
    bpy.context.view_layer.update()


def apply_pose(deltas, hips_pos=None):
    """deltas: bone -> armature-space rotation (Quaternion) applied to the rest orientation. Bones without an
    entry inherit the delta of their parent (rigid). hips_pos: new Hips head (cm)."""
    reset_pose()
    D = {}
    for name in ORDER:
        b = bones[name]
        d = deltas.get(name)
        if d is None:
            d = D[b.parent.name] if b.parent else Quaternion()
        D[name] = d
        head = hips_pos if (b.parent is None and hips_pos is not None) else pb[name].head.copy()
        m = (d.to_matrix() @ REST_ROT[name]).to_4x4()
        m.translation = head
        pb[name].matrix = m
        bpy.context.view_layer.update()
    return D


def aim(name, direction, parent_delta=None):
    rest = rest_tip(name) - REST_HEAD[name]
    return rest.normalized().rotation_difference(Vector(direction).normalized())


def two_bone(root, L1, L2, target, pole):
    d = Vector(target) - Vector(root)
    dist = max(1e-3, min(d.length, L1 + L2 - 1e-3))
    dn = d.normalized()
    ca = (L1 * L1 + dist * dist - L2 * L2) / (2 * L1 * dist)
    a = math.acos(max(-1.0, min(1.0, ca)))
    p = Vector(pole)
    pn = (p - dn * p.dot(dn))
    pn = pn.normalized() if pn.length > 1e-6 else Vector((0, 0, -1))
    elbow = Vector(root) + dn * (L1 * math.cos(a)) + pn * (L1 * math.sin(a))
    end = Vector(root) + dn * dist
    return elbow, end


def seglen(a, b):
    return (REST_HEAD[b] - REST_HEAD[a]).length


L_UA = seglen("LeftArm", "LeftForeArm")
L_FA = seglen("LeftForeArm", "LeftHand")
L_TH = seglen("LeftUpLeg", "LeftLeg")
L_SH = seglen("LeftLeg", "LeftFoot")


def solve_limb(deltas, upper, lower, end_bone, target, pole, end_dir=None):
    """Adds deltas for a two-bone limb given the current posed root position."""
    bpy.context.view_layer.update()
    root = pb[upper].head.copy()
    L1 = seglen(upper, lower)
    L2 = seglen(lower, end_bone)
    elbow, end = two_bone(root, L1, L2, target, pole)
    deltas[upper] = aim(upper, elbow - root)
    deltas[lower] = aim(lower, end - elbow)
    if end_dir is not None:
        deltas[end_bone] = aim(end_bone, end_dir)


def rot(axis, deg):
    return Quaternion(Vector(axis), math.radians(deg))


def pose_torso(deltas, yaw=0.0, lean=0.0, head_yaw=0.0, head_pitch=0.0, base=None):
    base = base or Quaternion()
    t = base @ rot((0, 0, 1), yaw * 0.35) @ rot((1, 0, 0), lean * 0.4)
    deltas["Spine02"] = t
    t = base @ rot((0, 0, 1), yaw * 0.7) @ rot((1, 0, 0), lean * 0.75)
    deltas["Spine01"] = t
    t = base @ rot((0, 0, 1), yaw) @ rot((1, 0, 0), lean)
    deltas["Spine"] = t
    deltas["LeftShoulder"] = t
    deltas["RightShoulder"] = t
    h = base @ rot((0, 0, 1), yaw + head_yaw) @ rot((1, 0, 0), lean + head_pitch)
    deltas["neck"] = h
    deltas["Head"] = h


CUR_HIPS = [None]


def commit(deltas, hips_pos=None):
    """Applies the pose; the hips position persists for the whole pose being built."""
    if hips_pos is not None:
        CUR_HIPS[0] = hips_pos
    return apply_pose(deltas, CUR_HIPS[0])


def rifle_in_hands(deltas, origin, bore, up=(0, 0, 1), left_reach=-0.25, right_side=-1.0):
    """Places the rifle and solves both arms onto it. Returns the rifle matrix (cm)."""
    M = rifle_matrix(origin, bore, up)
    grip = M @ Vector((0.0, 0.055 * 100 / 100 * 1.0, -0.07)) if False else M @ Vector((0.0, 5.5, -7.0))
    guard = M @ Vector((1.5, left_reach * 100.0, -2.0))
    commit(deltas)
    solve_limb(deltas, "RightArm", "RightForeArm", "RightHand", grip, (-1.0, 0.4, -0.7),
               end_dir=(M.to_3x3() @ Vector((0, -1, -0.6))))
    commit(deltas)
    solve_limb(deltas, "LeftArm", "LeftForeArm", "LeftHand", guard, (0.5, 0.0, -1.0),
               end_dir=(M.to_3x3() @ Vector((-0.3, -1, 0.2))))
    return M


def legs_standing(deltas, left_fwd=12.0, right_back=10.0, spread=0.0):
    commit(deltas)
    for side, sx, dy in (("Left", 1, -left_fwd), ("Right", -1, right_back)):
        ank = REST_HEAD[side + "Foot"] + Vector((sx * spread, dy, 0))
        solve_limb(deltas, side + "UpLeg", side + "Leg", side + "Foot", ank, (0, -1, 0.1), end_dir=None)
        deltas[side + "Foot"] = Quaternion()
        deltas[side + "ToeBase"] = Quaternion()


POSES = {}


def build_pose(name):
    d = {}
    hips = None
    rifle = None
    CUR_HIPS[0] = None
    if name in ("stand_aim", "kneel_aim"):
        if name == "kneel_aim":
            hips = Vector((2.0, 8.0, 58.0))
        pose_torso(d, yaw=-28.0, lean=8.0, head_yaw=24.0, head_pitch=6.0)
        if name == "stand_aim":
            legs_standing(d, 14.0, 12.0, 4.0)
        else:
            commit(d, hips)
            solve_limb(d, "LeftUpLeg", "LeftLeg", "LeftFoot", Vector((15.0, -40.0, 13.0)), (0, -1, 0.4))
            d["LeftFoot"] = Quaternion()
            d["LeftToeBase"] = Quaternion()
            commit(d, hips)
            solve_limb(d, "RightUpLeg", "RightLeg", "RightFoot", Vector((-13.0, 40.0, 15.0)), (0, -0.7, -1.0),
                       end_dir=(0, 0.75, -0.65))
        commit(d, hips)
        sh = pb["RightArm"].head.copy()
        origin = sh + Vector((6.0, -33.0, 0.5))
        rifle = rifle_in_hands(d, origin, (0, -1, 0.0), left_reach=-0.24)
    elif name == "stand_ready":
        pose_torso(d, yaw=-12.0, lean=4.0, head_yaw=10.0, head_pitch=4.0)
        legs_standing(d, 6.0, 4.0, 2.0)
        commit(d)
        sh = pb["RightArm"].head.copy()
        origin = sh + Vector((9.0, -34.0, -20.0))
        rifle = rifle_in_hands(d, origin, (0.30, -0.80, -0.50), up=(0.2, -0.3, 1.0), left_reach=-0.22)
    elif name in ("prone_aim", "prone_mg"):
        base = rot((1, 0, 0), 90.0)
        hips = Vector((0.0, 0.0, 16.0))
        d["Hips"] = base
        pose_torso(d, yaw=-6.0, lean=-14.0, head_yaw=4.0, head_pitch=-42.0, base=base)
        commit(d, hips)
        for side, sx in (("Left", 1), ("Right", -1)):
            ank = Vector((sx * 22.0, 86.0, 9.0))
            solve_limb(d, side + "UpLeg", side + "Leg", side + "Foot", ank, (0, 0, -1), end_dir=(sx * 0.15, 0.45, -0.9))
        commit(d, hips)
        sh = pb["RightArm"].head.copy()
        if name == "prone_aim":
            origin = sh + Vector((7.0, -32.0, 4.0))
            rifle = rifle_in_hands(d, origin, (0, -1, 0.03), left_reach=-0.24)
        else:
            commit(d, hips)
            ls = pb["LeftArm"].head.copy()
            solve_limb(d, "RightArm", "RightForeArm", "RightHand", sh + Vector((8.0, -38.0, -4.0)), (-0.6, 0.2, -1.0))
            commit(d, hips)
            solve_limb(d, "LeftArm", "LeftForeArm", "LeftHand", ls + Vector((-6.0, -40.0, -6.0)), (0.6, 0.2, -1.0))
    elif name == "idle":
        pose_torso(d, yaw=0.0, lean=1.0, head_pitch=3.0)
        legs_standing(d, 3.0, 3.0, 0.0)
        commit(d)
        for side, sx in (("Left", 1), ("Right", -1)):
            sh = pb[side + "Arm"].head.copy()
            solve_limb(d, side + "Arm", side + "ForeArm", side + "Hand", sh + Vector((sx * 8.0, -8.0, -50.0)), (0, 1, 0))
        rifle = sling_matrix()
    commit(d, hips)
    return rifle


def sling_matrix():
    """Rifle slung across the back (rest skeleton, cm)."""
    sp = REST_HEAD["Spine01"]
    return rifle_matrix(sp + Vector((-6.0, 13.5, 6.0)), (0.55, 0.0, 0.83), (0, 1, 0))


# ------------------------------------------------------------------------------------------------ bake poses
def snapshot(name, rifle_M=None, follow_spine=False):
    dg = bpy.context.evaluated_depsgraph_get()
    ev = body.evaluated_get(dg)
    m = bpy.data.meshes.new_from_object(ev, preserve_all_data_layers=True, depsgraph=dg)
    m.transform(arm.matrix_world.inverted() @ body.matrix_world)
    ob = bpy.data.objects.new(name, m)
    bpy.context.scene.collection.objects.link(ob)
    parts = [ob]
    if rifle_M is not None:
        if follow_spine:
            sp = pb["Spine"]
            rifle_M = sp.matrix @ bones["Spine"].matrix_local.inverted() @ rifle_M
        parts.append(rifle_object(name + "_rifle", rifle_M))
    bpy.ops.object.select_all(action="DESELECT")
    for p in parts:
        p.select_set(True)
    bpy.context.view_layer.objects.active = ob
    if len(parts) > 1:
        bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    ob.data.transform(Matrix.Scale(0.01, 4))
    zmin = min(v.co.z for v in ob.data.vertices)
    ob.data.transform(Matrix.Translation((0, 0, -zmin)))
    ob.name = name
    ob.data.name = name
    return ob


outputs = []
for pname in ("stand_aim", "stand_ready", "kneel_aim", "prone_aim", "prone_mg", "idle"):
    M = build_pose(pname)
    outputs.append(snapshot(pname, M))
    print("pose", pname, "ok")

# walk cycle: 12 frames of the source animation, rifle slung, root motion removed
reset_pose()
if action_walk is not None:
    arm.animation_data_create()
    arm.animation_data.action = action_walk
    try:
        arm.animation_data.action_slot = action_walk.slots[0]
    except Exception:
        pass
    f0, f1 = action_walk.frame_range
    sling = sling_matrix()
    hips0 = None
    for i in range(12):
        f = f0 + (f1 - f0) * i / 12.0
        bpy.context.scene.frame_set(int(math.floor(f)), subframe=f - math.floor(f))
        bpy.context.view_layer.update()
        h = pb["Hips"].head.copy()
        if hips0 is None:
            hips0 = h
        ob = snapshot("walk_%02d" % i, sling, follow_spine=True)
        print("walk frame", i, "hips", tuple(round(c, 1) for c in h))
        outputs.append(ob)
    arm.animation_data.action = None

# ------------------------------------------------------------------------------------------------ export
for o in list(bpy.data.objects):
    if o not in outputs:
        bpy.data.objects.remove(o)
gun_mat.diffuse_color = (0.06, 0.06, 0.06, 1.0)
for i, o in enumerate(outputs):
    o.location.x = i * 1.6 if i < 8 else 100.0
    o.location.y = 0.0
bpy.ops.object.select_all(action="DESELECT")
for o in outputs:
    o.select_set(True)
bpy.context.view_layer.objects.active = outputs[0]
if PREVIEW:
    os.makedirs(PREVIEW, exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.light = "STUDIO"
    scene.display.shading.color_type = "TEXTURE"
    scene.display.shading.show_shadows = True
    scene.render.resolution_x, scene.render.resolution_y = 1400, 700
    cd = bpy.data.cameras.new("cam")
    cam = bpy.data.objects.new("cam", cd)
    scene.collection.objects.link(cam)
    scene.camera = cam
    for vi, (loc, tgt) in enumerate((((5.6, -11.0, 2.2), (5.6, 0.0, 0.7)), ((-0.6, -3.2, 1.5), (1.6, 0.0, 1.0)),
                                     ((8.5, -2.6, 1.0), (5.6, 0.0, 0.25)))):
        cam.location = loc
        cam.rotation_euler = (Vector(tgt) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        cd.lens = 30
        scene.render.filepath = os.path.join(PREVIEW, "soldier_%d.png" % vi)
        bpy.ops.render.render(write_still=True)
for o in outputs:
    o.location = (0, 0, 0)
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "soldier.fbx"), use_selection=True, axis_forward="-Z", axis_up="Y",
                         apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True, object_types={"MESH"},
                         mesh_smooth_type="FACE", use_tspace=False, path_mode="STRIP", embed_textures=False,
                         add_leaf_bones=False)
for o in outputs:
    o.data.calc_loop_triangles()
print("exported", [(o.name, len(o.data.loop_triangles)) for o in outputs])
