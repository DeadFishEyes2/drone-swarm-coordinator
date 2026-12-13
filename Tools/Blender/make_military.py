"""
Builds the military assets of the PATR viewer's enemy position and bakes their textures.

  blender --background --factory-startup --python make_military.py -- <out_dir> <preview_dir> [asset ...]

Assets: tank, bunker, pillbox, sandbag, mg, rifle (default: all).
For every asset <name> it writes into <out_dir>:
  <name>.fbx           mesh, metres, front = Unity +Z, one material
  <name>_albedo.png    base colour (sRGB)
  <name>_nor_gl.png    tangent-space normal map (OpenGL convention, like Unity)
  <name>_ms.png        R metallic, G ambient occlusion, A smoothness (URP Lit mask layout)
and a Cycles preview render into <preview_dir>.

Everything is procedural: geometry from code, paint / dust / mud / wear from shader nodes baked into a
unique UV atlas, so the assets need no external files (CC0 by construction).
"""
import bpy
import math
import os
import sys
import time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import milkit as K  # noqa: E402
from mathutils import Euler, Matrix, Vector  # noqa: E402

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if len(argv) > 0 else os.path.join(os.getcwd(), "military")
PREVIEW = argv[1] if len(argv) > 1 else None
ONLY = set(argv[2:])
HDRI = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "My project", "Assets", "Resources",
                    "PatrRealism", "Sky")
os.makedirs(OUT, exist_ok=True)
if PREVIEW:
    os.makedirs(PREVIEW, exist_ok=True)


# =====================================================================================================
# Tank: a generic T-72-class main battle tank (6.9 m hull, 3.5 m wide, 2.2 m to the turret roof)

TRACK_X = 1.44          # track centre line
ROAD_Y = [-2.35 + i * 0.89 for i in range(6)]
ROAD_Z, ROAD_R = 0.43, 0.375
IDLER = (-3.03, 0.60, 0.27)
SPROCKET = (3.00, 0.62, 0.30)
RETURN = [(-1.60, 1.00, 0.115), (-0.30, 1.00, 0.115), (1.00, 1.00, 0.115)]
LINK_T = 0.035          # plate thickness
TURRET_C = Vector((0.0, -0.25, 1.45))
TURRET_H = 0.76


def turret_radius(theta, h):
    c = math.cos(theta)
    r0 = 1.12 + 0.22 * max(0.0, c) ** 1.5 - 0.14 * max(0.0, -c)
    k = 0.30 + 0.14 * max(0.0, c)
    return r0 * (1.0 - k * (h / TURRET_H) ** 2.6)


def turret_point(theta, h, r_scale=1.0):
    r = turret_radius(theta, h) * r_scale
    return TURRET_C + Vector((r * math.sin(theta), -r * math.cos(theta), h))


def road_wheel(b, x_center, y, z, outward):
    """Double road wheel: two dished discs with a gap for the guide horns. outward = +1 left, -1 right."""
    disc = [(0.0, 0.02), (0.31, 0.02), (0.33, 0.0), (ROAD_R, 0.008), (ROAD_R, 0.122), (0.33, 0.13), (0.30, 0.112),
            (0.24, 0.075), (0.15, 0.065), (0.125, 0.10), (0.07, 0.115), (0.0, 0.115)]
    mats = [K.PAINT, K.PAINT, K.RUBBER, K.RUBBER, K.RUBBER, K.PAINT, K.PAINT, K.PAINT, K.PAINT, K.PAINT, K.PAINT]
    for side in (1, -1):        # outer disc (side=+1 pointing away from the hull) and inner disc
        s = side * outward
        prof = [(r, 0.075 * s + a * s) for r, a in disc]
        if s < 0:
            prof = list(reversed(prof))
            m = list(reversed(mats))
        else:
            m = mats
        b.lathe(m, prof, 28, axis="X", center=(x_center, y, z), smooth=True)
    # hub bolts on the outer face
    for k in range(6):
        t = 2 * math.pi * k / 6
        p = Vector((x_center + outward * 0.19, y + 0.05 * math.cos(t), z + 0.05 * math.sin(t)))
        b.cylinder(K.STEEL, p, p + Vector((outward * 0.025, 0, 0)), 0.012, segments=6, smooth=False)


def sprocket(b, x_center, outward):
    y, z, r = SPROCKET
    for s in (1, -1):
        a0 = x_center + outward * s * 0.09
        b.cylinder(K.PAINT, (a0, y, z), (a0 + outward * s * 0.05, y, z), r - 0.03, segments=24, smooth=True)
        teeth = 13
        for k in range(teeth):
            t = 2 * math.pi * (k + 0.5 * (s > 0)) / teeth
            c = Vector((a0 + outward * s * 0.025, y + (r - 0.01) * math.cos(t), z + (r - 0.01) * math.sin(t)))
            rot = Euler((t, 0, 0))
            b.box(K.STEEL, c, (0.05, 0.075, 0.07), rot)
    b.cylinder(K.PAINT, (x_center - 0.2, y, z), (x_center + 0.2, y, z), 0.12, segments=16)
    b.cylinder(K.STEEL, (x_center + outward * 0.2, y, z), (x_center + outward * 0.26, y, z), 0.09, segments=12)


def idler(b, x_center, outward):
    y, z, r = IDLER
    prof = [(0.0, -0.2), (0.2, -0.2), (r - 0.02, -0.17), (r, -0.12), (r, 0.12), (r - 0.02, 0.17), (0.2, 0.2), (0.0, 0.2)]
    b.lathe(K.PAINT, prof, 24, axis="X", center=(x_center, y, z))
    b.cylinder(K.STEEL, (x_center + outward * 0.2, y, z), (x_center + outward * 0.27, y, z), 0.08, segments=10)


def track(b, x_center):
    circles = [(y, ROAD_Z, ROAD_R) for y in ROAD_Y] + [IDLER, SPROCKET] + list(RETURN)
    pts = []
    for (cy, cz, r) in circles:
        rr = r + LINK_T * 0.5
        for k in range(72):
            t = 2 * math.pi * k / 72
            pts.append((round(cy + rr * math.cos(t), 5), round(cz + rr * math.sin(t), 5)))
    hull = K.convex_hull_2d(pts)                     # counter-clockwise in (y, z)
    # slight sag of the upper run between the return rollers
    poly = []
    for (y, z) in hull:
        if z > 1.05 and -1.6 < y < 1.0:
            ph = (y + 1.6) / 1.3
            z -= 0.025 * math.sin(math.pi * (ph - math.floor(ph)))
        poly.append((y, z))
    P, T, pitch = K.resample_closed(poly, 0.152)
    for p, t in zip(P, T):
        ty, tz = t.x, t.y
        ny, nz = -tz, ty                              # inward normal (left of a CCW tangent)
        u = Vector((1, 0, 0))
        v = Vector((0, ty, tz))
        w = Vector((0, ny, nz))
        R = Matrix((u, v, w)).transposed().to_4x4()
        c = Vector((x_center, p.x, p.y))
        saved = b.M
        b.M = saved @ Matrix.Translation(c) @ R
        b.box(K.STEEL, (0, 0, 0), (0.58, pitch * 0.9, LINK_T))
        b.box(K.STEEL, (0, 0, LINK_T * 0.5 + 0.04), (0.055, pitch * 0.55, 0.08))         # guide horn
        b.box(K.STEEL, (0.15, 0, -LINK_T * 0.5 - 0.008), (0.24, 0.035, 0.016))          # grousers
        b.box(K.STEEL, (-0.15, 0, -LINK_T * 0.5 - 0.008), (0.24, 0.035, 0.016))
        b.box(K.STEEL, (0.3, 0, 0), (0.03, pitch * 0.35, LINK_T * 1.4))                 # end connectors
        b.box(K.STEEL, (-0.3, 0, 0), (0.03, pitch * 0.35, LINK_T * 1.4))
        b.M = saved


def glacis_z(y):
    return 1.05 + (y + 3.42) * (0.40 / 1.17)


def build_tank():
    armor = K.Builder()
    # ---- hull
    armor.prism(K.PAINT, [(-3.0, 0.47), (3.12, 0.47), (3.38, 0.80), (3.42, 1.42), (-2.25, 1.45), (-3.42, 1.05)], -1.10, 1.10)
    for s in (1, -1):
        x0, x1 = (1.10, 1.76) if s > 0 else (-1.76, -1.10)
        armor.prism(K.PAINT, [(-3.04, 1.18), (3.40, 1.18), (3.42, 1.42), (-2.25, 1.45)], x0, x1)
        # front mudguard over the idler, rear fender
        xm = s * 1.43
        armor.box(K.PAINT, (xm, -3.30, 1.10), (0.66, 0.55, 0.025), Euler((math.radians(-20), 0, 0)))
        armor.box(K.PAINT, (xm, 3.55, 1.20), (0.66, 0.30, 0.025))
        # side skirts: rubber panels (one missing on the right, one bent on the left: battle wear)
        for i in range(6):
            if s < 0 and i == 3:
                continue
            y0 = -2.95 + i * 1.02
            tilt = math.radians(9) if (s > 0 and i == 4) else math.radians(1.5)
            armor.box(K.RUBBER, (s * 1.785 + s * 0.02 * (i == 4 and s > 0), y0 + 0.5, 0.96), (0.02, 0.98, 0.48),
                      Euler((0, -s * tilt, 0)))
        # reactive armour boxes on the front skirt panels
        for i in range(2):
            for row in range(2):
                armor.box(K.PAINT, (s * 1.815, -2.62 + i * 0.95 + row * 0.12, 1.06 - row * 0.24), (0.07, 0.86, 0.2))
        # stowage boxes along the fenders
        ys = [0.1, 0.95, 1.8] if s < 0 else [-1.9, -1.05]
        for y in ys:
            armor.box(K.PAINT, (s * 1.48, y, 1.57), (0.50, 0.78, 0.28))
            armor.box(K.STEEL, (s * 1.48, y - 0.395, 1.62), (0.3, 0.02, 0.04))
    # glacis reactive armour (two rows of plates)
    for row, d in enumerate((0.33, 0.86)):
        y = -3.42 + d * math.cos(math.radians(18.9))
        z = glacis_z(y) + 0.045
        for i in range(5):
            x = -1.26 + i * 0.63
            if row == 1 and i == 2:
                continue        # driver's vision block
            armor.box(K.PAINT, (x, y, z), (0.58, 0.5, 0.07), Euler((math.radians(18.9), 0, 0)))
    # driver's hatch and periscope
    armor.cylinder(K.PAINT, (0, -2.0, 1.44), (0, -2.0, 1.50), 0.28, segments=20)
    armor.box(K.GLASS, (0, -2.22, 1.50), (0.30, 0.06, 0.07))
    # engine deck: louvres and the raised centre panel
    for gx in (-0.75, 0.75):
        armor.box(K.PAINT, (gx, 2.2, 1.44), (1.05, 1.15, 0.03))
        for k in range(9):
            armor.box(K.STEEL, (gx, 1.72 + k * 0.12, 1.47), (0.95, 0.045, 0.035), Euler((math.radians(25), 0, 0)))
    armor.box(K.PAINT, (0, 0.95, 1.47), (1.5, 0.75, 0.06))
    # exhaust grille on the left side
    armor.box(K.STEEL, (1.775, 2.05, 1.30), (0.02, 0.55, 0.18))
    # rear fuel drums and the unditching log
    for s in (1, -1):
        armor.cylinder(K.PAINT, (s * 0.12, 3.72, 1.28), (s * 1.08, 3.72, 1.28), 0.29, segments=24)
        for xb in (0.42, 0.78):
            armor.cylinder(K.PAINT, (s * (xb - 0.015), 3.72, 1.28), (s * (xb + 0.015), 3.72, 1.28), 0.300, segments=24)
        armor.box(K.STEEL, (s * 0.6, 3.50, 1.05), (0.9, 0.06, 0.08))
    armor.cylinder(K.WOOD, (-1.65, 3.62, 1.70), (1.65, 3.62, 1.70), 0.125, segments=12)
    for s in (1, -1):
        armor.box(K.STEEL, (s * 1.2, 3.55, 1.70), (0.04, 0.3, 0.3))
    # headlights and tow hooks
    for s in (1, -1):
        armor.cylinder(K.PAINT, (s * 1.45, -3.0, 1.30), (s * 1.45, -3.12, 1.30), 0.075, segments=12, cap_mat=K.GLASS)
        armor.box(K.STEEL, (s * 0.85, -3.36, 0.85), (0.1, 0.16, 0.12))
        armor.box(K.STEEL, (s * 0.85, 3.42, 0.72), (0.1, 0.16, 0.12))

    # ---- turret (cast dome, smooth, built separately so the bevel pass leaves it alone)
    dome = K.Builder()
    rows = []
    NH, NT = 16, 72
    for i in range(NH + 1):
        h = TURRET_H * (1.0 - (1.0 - i / NH) ** 1.6)        # rows denser near the rounded roof edge
        rows.append([turret_point(2 * math.pi * k / NT, h) for k in range(NT)])
    dome.grid_faces(K.PAINT, rows, smooth=True, closed_u=True)
    # roof: slightly domed cap
    roof = rows[-1]
    rr = [[TURRET_C + (p - TURRET_C) * f + Vector((0, 0, TURRET_H * 0 + 0.03 * (1 - f * f)))
           for p in roof] for f in (0.75, 0.45, 0.2)]
    rr = [[Vector((p.x, p.y, TURRET_C.z + TURRET_H + (0.03 * (1 - f * f)))) for p in row] for row, f in zip(rr, (0.75, 0.45, 0.2))]
    dome.grid_faces(K.PAINT, [roof] + rr, smooth=True, closed_u=True)
    top = [dome.bm.verts.new(p) for p in rr[-1]]
    cen = dome.bm.verts.new(TURRET_C + Vector((0, 0, TURRET_H + 0.03)))
    bot = [dome.bm.verts.new(p) for p in rows[0]]
    cen0 = dome.bm.verts.new(TURRET_C)
    for k in range(NT):
        k2 = (k + 1) % NT
        f = dome.bm.faces.new([top[k], top[k2], cen]); f.material_index = K.PAINT; f.smooth = True
        f = dome.bm.faces.new([bot[k2], bot[k], cen0]); f.material_index = K.PAINT
    ob_dome = dome.to_object("tank_turret")
    armor.cylinder(K.PAINT, TURRET_C + Vector((0, 0, -0.06)), TURRET_C + Vector((0, 0, 0.02)), 1.0, segments=40)
    # reactive armour "horseshoe" on the turret front, following the dome
    for s in (1, -1):
        for j, deg in enumerate((20, 35, 50, 65)):
            th = s * math.radians(deg)
            p = turret_point(th, 0.50, 1.0)
            armor.box(K.PAINT, p + Vector((0, 0, 0.05)), (0.40, 0.32, 0.17), Euler((math.radians(28), 0, th)))
        # IR searchlight right of the gun
    armor.cylinder(K.PAINT, TURRET_C + Vector((-0.62, -1.18, 0.45)), TURRET_C + Vector((-0.62, -1.42, 0.45)), 0.16, segments=18,
                   cap_mat=K.GLASS)
    for s in (1, -1):
        # smoke grenade launchers
        for j in range(4):
            th = s * math.radians(78 + j * 7)
            p = turret_point(th, 0.38, 1.0)
            d = Vector((math.sin(th), -math.cos(th), 0)) * 0.6 + Vector((0, -0.55, 0.65))
            armor.cylinder(K.PAINT, p, p + d.normalized() * 0.24, 0.045, segments=10, cap_mat=K.STEEL)
    # stowage boxes and snorkel on the turret rear
    for s in (1, -1):
        th = math.pi + s * math.radians(42)
        p = turret_point(th, 0.30, 1.04)
        armor.box(K.PAINT, p, (0.46, 0.34, 0.30), Euler((0, 0, th)))
    armor.cylinder(K.PAINT, TURRET_C + Vector((-0.95, 1.08, 0.38)), TURRET_C + Vector((1.05, 1.08, 0.38)), 0.09, segments=14)
    # commander's cupola with the heavy machine gun (right = -X), gunner's hatch and sight (left)
    cup = TURRET_C + Vector((-0.42, 0.25, TURRET_H))
    armor.cylinder(K.PAINT, cup, cup + Vector((0, 0, 0.14)), 0.34, segments=28)
    armor.cylinder(K.PAINT, cup + Vector((0, 0, 0.14)), cup + Vector((0, 0, 0.19)), 0.29, segments=28)
    for k in range(5):
        t = math.radians(-60 + k * 30)
        p = cup + Vector((0.31 * math.sin(t), -0.31 * math.cos(t), 0.09))
        armor.box(K.GLASS, p, (0.12, 0.05, 0.05), Euler((0, 0, t)))
    armor.box(K.STEEL, cup + Vector((0, -0.18, 0.30)), (0.12, 0.45, 0.12))
    armor.cylinder(K.STEEL, cup + Vector((0, -0.38, 0.32)), cup + Vector((0, -1.55, 0.34)), 0.026, segments=8)
    armor.box(K.PAINT, cup + Vector((0.13, -0.1, 0.27)), (0.12, 0.25, 0.18))
    gh = TURRET_C + Vector((0.45, 0.30, TURRET_H))
    armor.cylinder(K.PAINT, gh, gh + Vector((0, 0, 0.06)), 0.27, segments=24)
    sight = TURRET_C + Vector((0.50, -0.55, TURRET_H + 0.14))
    armor.box(K.PAINT, sight, (0.34, 0.46, 0.34))
    armor.box(K.GLASS, sight + Vector((0, -0.235, 0.04)), (0.22, 0.02, 0.16))
    # antenna
    armor.cylinder(K.STEEL, TURRET_C + Vector((-0.75, 0.75, TURRET_H - 0.1)), TURRET_C + Vector((-0.80, 0.90, TURRET_H + 2.1)),
                   0.009, 0.004, segments=6)
    # tow cables along the hull sides
    for s in (1, -1):
        for zc in (1.27, 1.33):
            armor.cylinder(K.STEEL, (s * 1.775, -2.8, zc), (s * 1.775, 2.9, zc), 0.016, segments=6)

    ob_armor = armor.to_object("tank_armor")
    K.bevel(ob_armor, width=0.012, segments=2, angle=38)
    K.apply_modifiers(ob_armor)

    # ---- gun (lathe along -Y), mantlet canvas cover
    gun = K.Builder()
    prof = [(0.0, -1.30), (0.23, -1.30), (0.25, -1.46), (0.21, -1.66), (0.112, -1.72), (0.112, -2.38), (0.124, -2.39),
            (0.124, -2.43), (0.106, -2.44), (0.106, -3.22), (0.146, -3.38), (0.146, -3.86), (0.102, -3.98),
            (0.102, -4.98), (0.114, -4.99), (0.114, -5.03), (0.096, -5.04), (0.096, -6.02), (0.090, -6.03),
            (0.090, -6.10), (0.062, -6.10), (0.062, -5.95), (0.0, -5.95)]
    mats = [K.CANVAS] * 4 + [K.PAINT] * 14 + [K.STEEL] * 4
    gun.lathe(mats, [(r, -a) for r, a in prof][::-1] if False else prof, 28, axis="Y", center=(0, 0, 1.81))
    ob_gun = gun.to_object("tank_gun")

    # ---- running gear
    gear = K.Builder()
    for s in (1, -1):
        xc = s * TRACK_X
        for y in ROAD_Y:
            road_wheel(gear, xc, y, ROAD_Z, s)
        for (y, z, r) in RETURN:
            gear.cylinder(K.PAINT, (xc - 0.15, y, z), (xc + 0.15, y, z), r, segments=16)
        sprocket(gear, xc, s)
        idler(gear, xc, s)
        track(gear, xc)
    ob_gear = gear.to_object("tank_gear")

    ob = join([ob_armor, ob_dome, ob_gun, ob_gear], "tank")
    K.smooth_by_angle(ob, 35)
    return ob


def join(objs, name):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    ob.name = name
    ob.data.name = name
    return ob


# =====================================================================================================
# Sandbags, MG nest, machine gun, bunker, pillbox

import random  # noqa: E402


def sandbag(b, center, yaw, rng, length=0.56, width=0.33, height=0.15, mat=K.BURLAP):
    """One filled sandbag: a squashed, slightly sagging pillow with pinched (tied) ends."""
    L, W, H = length * rng.uniform(0.94, 1.06), width * rng.uniform(0.94, 1.06), height * rng.uniform(0.9, 1.1)
    NU, NV = 14, 10
    phase = rng.uniform(0, 6.28)
    rows = []
    for i in range(NV + 1):
        th = math.pi * i / NV                         # 0 = top, pi = bottom
        row = []
        for k in range(NU):
            ph = 2 * math.pi * k / NU
            cx, sx = math.cos(ph), math.sin(ph)
            ct, st = math.cos(th), math.sin(th)
            # superellipsoid: boxy in plan, rounded in section
            x = math.copysign(abs(st * cx) ** 0.45, cx) * L * 0.5
            y = math.copysign(abs(st * sx) ** 0.6, sx) * W * 0.5
            z = math.copysign(abs(ct) ** 0.75, ct) * H * 0.5
            u = abs(x) / (L * 0.5)
            pinch = 1.0 - 0.45 * max(0.0, (u - 0.8) / 0.2) ** 2
            y *= pinch
            z *= pinch
            z -= 0.18 * H * u * u                     # ends sag
            z = max(z, -H * 0.42)                     # flattened where it rests
            z += 0.012 * math.sin(3.1 * x / L * 6.28 + phase) * (1 - u)   # lumps
            row.append(Vector((x, y, z)))
        rows.append(row)
    R = Matrix.Rotation(yaw, 4, "Z")
    saved = b.M
    b.M = saved @ Matrix.Translation(Vector(center) + Vector((0, 0, H * 0.42))) @ R
    b.grid_faces(mat, rows, smooth=True, closed_u=True)
    b.M = saved


def sandbag_course(b, rng, path, layers, depth_rows=2, bag=0.56, gap=0.02):
    """Running-bond wall along a polyline [(x, y)], layers high, depth_rows bags thick."""
    pts = [Vector((p[0], p[1], 0)) for p in path]
    segs = []
    total = 0.0
    for i in range(len(pts) - 1):
        d = (pts[i + 1] - pts[i]).length
        segs.append((pts[i], pts[i + 1], total, d))
        total += d
    for layer in range(layers):
        z = layer * 0.125
        off = (bag * 0.5) * (layer % 2)
        s = off + bag * 0.5
        while s < total - bag * 0.3:
            for (a, c, s0, d) in segs:
                if s0 <= s <= s0 + d:
                    t = (s - s0) / d
                    p = a.lerp(c, t)
                    tang = (c - a).normalized()
                    break
            nrm = Vector((-tang.y, tang.x, 0))
            yaw = math.atan2(tang.y, tang.x)
            for r in range(depth_rows):
                q = p + nrm * ((r - (depth_rows - 1) * 0.5) * 0.34) + Vector((rng.uniform(-0.02, 0.02), rng.uniform(-0.02, 0.02), 0))
                if depth_rows > 1 and layer == layers - 1 and r == 0 and rng.random() < 0.15:
                    continue
                sandbag(b, q + Vector((0, 0, z + rng.uniform(-0.01, 0.01))), yaw + rng.uniform(-0.07, 0.07), rng)
            s += bag + gap


def machine_gun(b, origin, yaw):
    """PKM-type general-purpose machine gun on its bipod. origin = muzzle end of the receiver, on the ground."""
    saved = b.M
    b.M = saved @ Matrix.Translation(Vector(origin)) @ Matrix.Rotation(yaw, 4, "Z")
    G = K.GUNMETAL
    h = 0.30
    b.box(G, (0, 0.12, h), (0.06, 0.30, 0.10))                         # receiver
    b.box(G, (0, 0.10, h + 0.065), (0.05, 0.22, 0.03))                 # feed cover
    b.cylinder(G, (0, -0.03, h + 0.02), (0, -0.66, h + 0.02), 0.012, segments=8)       # barrel
    b.cylinder(G, (0, -0.62, h + 0.02), (0, -0.72, h + 0.02), 0.018, segments=8)       # flash hider
    b.cylinder(G, (0, -0.03, h - 0.015), (0, -0.40, h - 0.015), 0.011, segments=8)     # gas tube
    b.box(G, (0, -0.06, h + 0.07), (0.02, 0.12, 0.04))                 # carry handle
    b.box(G, (0, 0.44, h - 0.01), (0.035, 0.32, 0.07), Euler((math.radians(-6), 0, 0)))   # skeleton stock
    b.box(G, (0, 0.26, h - 0.07), (0.03, 0.045, 0.11), Euler((math.radians(-20), 0, 0)))  # pistol grip
    b.box(K.PAINT, (0.07, 0.10, h - 0.07), (0.08, 0.20, 0.13))         # ammunition box
    for s in (1, -1):                                                  # bipod
        b.cylinder(G, (0, -0.38, h - 0.01), (s * 0.17, -0.52, 0.0), 0.008, segments=6)
    b.M = saved


def build_sandbag_wall():
    """Straight 3 m parapet section, 3 courses, 2 bags deep (for trench firing points)."""
    b = K.Builder()
    rng = random.Random(7)
    sandbag_course(b, rng, [(-1.5, 0), (1.5, 0)], 3, depth_rows=2)
    return b.to_object("sandbag_wall")


def build_mg_nest():
    """Horseshoe of sandbags (inner radius 1.25 m, open at the back), a PKM on the front, an ammo box."""
    b = K.Builder()
    rng = random.Random(11)
    arc = []
    for i in range(23):
        a = math.radians(-125 + i * 250 / 22)          # 0 = front (-Y)
        r = 1.45
        arc.append((r * math.sin(a), -r * math.cos(a)))
    sandbag_course(b, rng, arc, 4, depth_rows=2)
    machine_gun(b, (0.0, -1.05, 0.48), 0.0)
    b.box(K.PAINT, (0.85, -0.2, 0.12), (0.28, 0.16, 0.20))
    b.box(K.PAINT, (0.85, 0.15, 0.12), (0.28, 0.16, 0.20), Euler((0, 0, 0.3)))
    return b.to_object("mg_nest")


def mound(b, mat, rx, ry, height, center=(0, 0, 0), flat=0.55, n=40, rings=12, below=0.25):
    """Earth mound: superelliptic dome that meets the ground at its rim and continues below it."""
    c = Vector(center)
    rows = []
    for i in range(rings + 1):
        t = i / rings                                  # 0 = rim, 1 = top
        r = 1.0 - t
        zz = height * (1.0 - r ** 2.2) if t < 1 else height
        if i == 0:
            zz = -below
        row = []
        for k in range(n):
            a = 2 * math.pi * k / n
            ca, sa = math.cos(a), math.sin(a)
            e = 0.6
            x = math.copysign(abs(ca) ** e, ca) * rx * max(r, 0.0001 if i < rings else 0.0)
            y = math.copysign(abs(sa) ** e, sa) * ry * max(r, 0.0001 if i < rings else 0.0)
            if i == 0:
                x *= 1.08
                y *= 1.08
            row.append(c + Vector((x, y, zz + 0.04 * math.sin(3 * a + i))))
        rows.append(row)
    rows[-1] = [c + Vector((0, 0, height))] * n
    vr = b.grid_faces(mat, rows[:-1], smooth=True, closed_u=True)
    top = b.bm.verts.new(b.M @ (c + Vector((0, 0, height))))
    last = vr[-1]
    for k in range(n):
        f = b.bm.faces.new([last[k], last[(k + 1) % n], top])
        f.material_index = mat
        f.smooth = True


def build_bunker():
    """Log-and-earth dugout: earth-covered log roof, log front wall with a doorway, entrance sandbags,
    stovepipe. Front = -Y. Ground at z = 0; the doorway reaches down into the entrance trench (-1.1 m)."""
    b = K.Builder()
    rng = random.Random(5)
    mound(b, K.EARTH, 3.4, 2.9, 0.95, center=(0, 0.3, 0))
    # roof logs: ends visible along the front edge
    for i in range(13):
        x = -2.4 + i * 0.4
        r = rng.uniform(0.11, 0.14)
        y0 = -2.45 + rng.uniform(-0.06, 0.06)
        b.cylinder(K.WOOD, (x, y0, 0.10 + r), (x + rng.uniform(-0.05, 0.05), -0.6, 0.10 + r), r, segments=10)
    # a cross log laid on top of the beam ends along the front edge
    b.cylinder(K.WOOD, (-2.6, -2.25, 0.49), (2.6, -2.25 + rng.uniform(-0.05, 0.05), 0.49), 0.13, segments=10)
    # front wall: horizontal logs below ground level, doorway in the middle
    for j in range(6):
        z = -1.05 + j * 0.24
        for side in (-1, 1):
            x0, x1 = (0.45, 2.5) if side > 0 else (-2.5, -0.45)
            b.cylinder(K.WOOD, (x0, -2.25, z + 0.12), (x1, -2.25 + rng.uniform(-0.03, 0.03), z + 0.12), 0.12, segments=10)
    b.cylinder(K.WOOD, (-0.75, -2.3, 0.22), (0.75, -2.3, 0.22), 0.14, segments=10)            # lintel
    for s in (-1, 1):
        b.cylinder(K.WOOD, (s * 0.52, -2.3, -1.1), (s * 0.52, -2.3, 0.3), 0.11, segments=10)  # door posts
    b.box(K.DARK, (0, -2.12, -0.45), (0.9, 0.3, 1.35))                                         # doorway (interior)
    b.box(K.CANVAS, (0.18, -2.4, -0.4), (0.6, 0.03, 1.2), Euler((0, 0, 0.25)))                 # canvas door flap
    # entrance trench revetment: plank walls either side of the ramp
    for s in (-1, 1):
        b.box(K.PLANKS, (s * 0.62, -3.6, -0.55), (0.05, 2.6, 1.1))
    # sandbags flanking the entrance on the ground
    sandbag_course(b, rng, [(-1.9, -2.6), (-0.75, -3.4)], 2, depth_rows=1)
    sandbag_course(b, rng, [(0.75, -3.4), (1.9, -2.6)], 2, depth_rows=1)
    # stovepipe and a firewood pile
    b.cylinder(K.STEEL, (1.2, 0.8, 0.6), (1.2, 0.8, 1.55), 0.06, segments=10)
    b.cylinder(K.STEEL, (1.2, 0.8, 1.5), (1.2, 0.8, 1.58), 0.09, segments=10)
    for i in range(6):
        y = 1.0 + (i % 3) * 0.2
        z = 0.1 + (i // 3) * 0.18
        b.cylinder(K.WOOD, (-3.2, y, z), (-2.4, y + rng.uniform(-0.05, 0.05), z), 0.08, segments=8)
    return b.to_object("bunker")


def build_pillbox():
    """Hexagonal concrete MG casemate with a front embrasure, banked with earth on the sides and back.
    Front = -Y. Ground at z = 0."""
    b = K.Builder()
    R, H = 1.9, 1.35
    pts = [(R * math.sin(math.radians(30 + 60 * k)), -R * math.cos(math.radians(30 + 60 * k))) for k in range(6)]
    ring_lo = [Vector((x, y, -0.6)) for x, y in pts]
    ring_hi = [Vector((x, y, H)) for x, y in pts]
    b.grid_faces(K.CONCRETE, [ring_lo, ring_hi], smooth=False, closed_u=True)
    # roof slab with overhang
    ro = [(x * 1.12, y * 1.12) for x, y in pts]
    b.grid_faces(K.CONCRETE, [[Vector((x, y, H)) for x, y in ro], [Vector((x, y, H + 0.38)) for x, y in ro]], smooth=False, closed_u=True)
    top = b.bm.verts.new(b.M @ Vector((0, 0, H + 0.42)))
    rt = [b.bm.verts.new(b.M @ Vector((x, y, H + 0.38))) for x, y in ro]
    for k in range(6):
        f = b.bm.faces.new([rt[k], rt[(k + 1) % 6], top]); f.material_index = K.CONCRETE
    bot = [b.bm.verts.new(b.M @ Vector((x, y, H))) for x, y in ro]
    c0 = b.bm.verts.new(b.M @ Vector((0, 0, H)))
    for k in range(6):
        f = b.bm.faces.new([bot[(k + 1) % 6], bot[k], c0]); f.material_index = K.CONCRETE
    # front embrasure: recessed dark slit with a splayed concrete frame
    fy = -R * math.cos(math.radians(30))
    b.box(K.DARK, (0, fy - 0.01, 0.95), (1.1, 0.06, 0.24))
    b.box(K.CONCRETE, (0, fy - 0.08, 1.12), (1.4, 0.18, 0.12))
    b.box(K.CONCRETE, (0, fy - 0.08, 0.78), (1.4, 0.18, 0.12))
    machine_gun(b, (0, fy + 0.1, 0.62), 0.0)
    # (the earth banked against its sides and back is part of the viewer's terrain)
    # rear entrance (dark doorway) with a short revetted ramp
    b.box(K.DARK, (0, R * 0.86 + 0.02, 0.1), (0.8, 0.08, 1.2))
    for s in (-1, 1):
        b.box(K.PLANKS, (s * 0.55, R + 1.0, -0.2), (0.05, 2.0, 1.0))
    ob = b.to_object("pillbox")
    K.bevel(ob, width=0.035, segments=2, angle=40)
    K.apply_modifiers(ob)
    return ob


def build_props_sandbags():
    """A single loose sandbag (for scattering)."""
    b = K.Builder()
    sandbag(b, (0, 0, 0), 0.0, random.Random(3))
    return b.to_object("sandbag")


# =====================================================================================================
# Bake shaders: one node tree per material slot. Each produces colour, roughness, metallic and a bump
# height; the bake passes route one of them to an Emission shader.

def sock(sockets, ident):
    for s in sockets:
        if s.identifier == ident:
            return s
    return sockets[ident]


class Tree:
    def __init__(self, mat):
        mat.use_nodes = True
        self.mat = mat
        self.nt = mat.node_tree
        self.nt.nodes.clear()
        self.out = self.nt.nodes.new("ShaderNodeOutputMaterial")
        self.tc = self.nt.nodes.new("ShaderNodeTexCoord")
        self.geo = self.nt.nodes.new("ShaderNodeNewGeometry")

    def link(self, a, b):
        self.nt.links.new(a, b)

    def node(self, kind, **props):
        n = self.nt.nodes.new(kind)
        for k, v in props.items():
            setattr(n, k, v)
        return n

    def noise(self, scale, detail=4.0, rough=0.55, vec=None, distortion=0.0, w_stretch=None):
        n = self.node("ShaderNodeTexNoise")
        n.inputs["Scale"].default_value = scale
        n.inputs["Detail"].default_value = detail
        n.inputs["Roughness"].default_value = rough
        if "Distortion" in n.inputs:
            n.inputs["Distortion"].default_value = distortion
        v = vec if vec is not None else self.tc.outputs["Object"]
        if w_stretch is not None:
            m = self.node("ShaderNodeVectorMath", operation="MULTIPLY")
            self.link(v, m.inputs[0])
            m.inputs[1].default_value = w_stretch
            v = m.outputs[0]
        self.link(v, n.inputs["Vector"])
        return n.outputs["Fac"]

    def math(self, op, a, b=None, clamp=False):
        n = self.node("ShaderNodeMath", operation=op)
        n.use_clamp = clamp
        for i, x in enumerate((a, b)):
            if x is None:
                continue
            if isinstance(x, (int, float)):
                n.inputs[i].default_value = x
            else:
                self.link(x, n.inputs[i])
        return n.outputs[0]

    def ramp(self, fac, lo, hi):
        """Smooth step of fac from lo to hi -> 0..1"""
        n = self.node("ShaderNodeMapRange")
        n.inputs["From Min"].default_value = lo
        n.inputs["From Max"].default_value = hi
        n.interpolation_type = "SMOOTHSTEP"
        self.link(fac, n.inputs["Value"])
        return n.outputs["Result"]

    def mix(self, fac, a, b):
        n = self.node("ShaderNodeMix", data_type="RGBA", blend_type="MIX")
        n.clamp_factor = True
        if isinstance(fac, (int, float)):
            sock(n.inputs, "Factor_Float").default_value = fac
        else:
            self.link(fac, sock(n.inputs, "Factor_Float"))
        for ident, x in (("A_Color", a), ("B_Color", b)):
            if isinstance(x, tuple):
                sock(n.inputs, ident).default_value = x + (1.0,) if len(x) == 3 else x
            else:
                self.link(x, sock(n.inputs, ident))
        return sock(n.outputs, "Result_Color")

    def mixmul(self, fac, a, b):
        """a multiplied by colour b, blended in by fac"""
        n = self.node("ShaderNodeMix", data_type="RGBA", blend_type="MULTIPLY")
        n.clamp_factor = True
        if isinstance(fac, (int, float)):
            sock(n.inputs, "Factor_Float").default_value = fac
        else:
            self.link(fac, sock(n.inputs, "Factor_Float"))
        self.link(a, sock(n.inputs, "A_Color"))
        sock(n.inputs, "B_Color").default_value = tuple(b) + (1.0,)
        return sock(n.outputs, "Result_Color")

    def mixf(self, fac, a, b):
        n = self.node("ShaderNodeMix", data_type="FLOAT")
        n.clamp_factor = True
        if isinstance(fac, (int, float)):
            sock(n.inputs, "Factor_Float").default_value = fac
        else:
            self.link(fac, sock(n.inputs, "Factor_Float"))
        for ident, x in (("A_Float", a), ("B_Float", b)):
            if isinstance(x, (int, float)):
                sock(n.inputs, ident).default_value = x
            else:
                self.link(x, sock(n.inputs, ident))
        return sock(n.outputs, "Result_Float")

    def z(self):
        sep = self.node("ShaderNodeSeparateXYZ")
        self.link(self.tc.outputs["Object"], sep.inputs[0])
        return sep.outputs["Z"]

    def up(self):
        sep = self.node("ShaderNodeSeparateXYZ")
        self.link(self.geo.outputs["Normal"], sep.inputs[0])
        return sep.outputs["Z"]

    def ao(self, distance, inside=False):
        n = self.node("ShaderNodeAmbientOcclusion")
        n.inside = inside
        n.samples = 16
        n.inputs["Distance"].default_value = distance
        return n.outputs["AO"]

    def image(self, path, scale, colorspace="sRGB"):
        img = bpy.data.images.load(path, check_existing=True)
        img.colorspace_settings.name = colorspace
        n = self.node("ShaderNodeTexImage")
        n.image = img
        n.projection = "BOX"
        n.projection_blend = 0.25
        m = self.node("ShaderNodeVectorMath", operation="SCALE")
        self.link(self.tc.outputs["Object"], m.inputs[0])
        sock(m.inputs, "Scale").default_value = scale
        self.link(m.outputs[0], n.inputs["Vector"])
        return n.outputs["Color"]

    def finish(self, color, rough, metal, height, bump_strength=0.3):
        self.color, self.rough, self.metal = color, rough, metal
        self.emit = self.node("ShaderNodeEmission")
        self.bsdf = self.node("ShaderNodeBsdfPrincipled")
        self.bump = self.node("ShaderNodeBump")
        self.bump.inputs["Strength"].default_value = bump_strength
        self.bump.inputs["Distance"].default_value = 0.01
        if height is not None:
            self.link(height, self.bump.inputs["Height"])
        self.link(self.bump.outputs["Normal"], self.bsdf.inputs["Normal"])
        self.link(color, self.bsdf.inputs["Base Color"])
        for val, name in ((rough, "Roughness"), (metal, "Metallic")):
            if isinstance(val, float):
                self.bsdf.inputs[name].default_value = val
            else:
                self.link(val, self.bsdf.inputs[name])
        self.bake_target = self.node("ShaderNodeTexImage")
        self.show("bsdf")

    def show(self, what):
        links = self.nt.links
        for l in list(self.out.inputs["Surface"].links):
            links.remove(l)
        for l in list(self.emit.inputs["Color"].links):
            links.remove(l)
        if what == "bsdf":
            links.new(self.bsdf.outputs[0], self.out.inputs["Surface"])
            return
        src = {"color": self.color, "rough": self.rough, "metal": self.metal}[what]
        if isinstance(src, float):
            self.emit.inputs["Color"].default_value = (src, src, src, 1.0)
        else:
            links.new(src, self.emit.inputs["Color"])
        links.new(self.emit.outputs[0], self.out.inputs["Surface"])


def srgb(r, g, b):
    def c(v):
        v /= 255.0
        return v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4
    return (c(r), c(g), c(b))


DUST = srgb(150, 136, 112)
MUD = srgb(78, 62, 44)
OLIVE = srgb(84, 90, 56)


def weathering(t, base_color, base_rough, dust_amount=1.0, mud_height=0.75, edge_wear=True, scale=1.0):
    """Dust on top surfaces and low parts, mud near the ground, chipped edges. Returns (color, rough, height)."""
    z = t.z()
    n_big = t.noise(1.2 * scale, 3.0, 0.5)
    n_mid = t.noise(6.0 * scale, 5.0, 0.6)
    n_fine = t.noise(55.0 * scale, 3.0, 0.7)
    up = t.up()
    occl = t.ao(0.35)
    # faded paint: large soft patches, a fine mottle
    if isinstance(base_color, tuple):
        col = t.mix(t.math("MULTIPLY", t.ramp(n_big, 0.3, 0.7), 0.35), base_color, tuple(c * 1.18 for c in base_color[:3]))
        col = t.mix(t.math("MULTIPLY", t.ramp(n_fine, 0.4, 0.7), 0.10), col, tuple(c * 0.85 for c in base_color[:3]))
    else:
        col = t.mixmul(t.math("MULTIPLY", t.ramp(n_big, 0.3, 0.7), 0.5), base_color, (0.78, 0.76, 0.72))
    # grime in crevices and under overhangs
    col = t.mixmul(t.math("MULTIPLY", t.math("SUBTRACT", 1.0, occl), 0.55), col, (0.45, 0.42, 0.38))
    # dust: a light film on horizontal surfaces, heavier on the lower parts
    dust = t.math("ADD", t.math("MULTIPLY", t.ramp(up, 0.6, 0.95), 0.45), t.math("MULTIPLY", t.ramp(z, mud_height * 1.8, mud_height), 0.3))
    dust = t.math("MULTIPLY", dust, t.ramp(t.math("ADD", n_mid, t.math("MULTIPLY", n_fine, 0.25)), 0.38, 0.72))
    dust = t.math("MULTIPLY", dust, dust_amount, clamp=True)
    col = t.mix(dust, col, DUST)
    rough = t.mixf(dust, base_rough, 0.9)
    # mud splashes near the ground
    mud = t.math("MULTIPLY", t.ramp(z, mud_height * 1.25, mud_height * 0.45),
                 t.ramp(t.math("ADD", n_mid, t.math("MULTIPLY", n_fine, 0.35)), 0.36, 0.56))
    col = t.mix(mud, col, MUD)
    rough = t.mixf(mud, rough, 0.95)
    height = t.math("ADD", t.math("MULTIPLY", n_fine, 0.4), t.math("MULTIPLY", mud, 0.6))
    if edge_wear:
        edge = t.math("SUBTRACT", 1.0, t.ao(0.012, inside=True))
        wear = t.math("MULTIPLY", t.ramp(edge, 0.25, 0.6), t.ramp(n_fine, 0.45, 0.6))
        col = t.mix(wear, col, srgb(70, 68, 62))
        rough = t.mixf(wear, rough, 0.45)
    return col, rough, height


def build_materials():
    sky = os.path.join(HDRI, "kloofendal_48d_partly_cloudy_puresky_4k.hdr")
    for i, name in enumerate(K.SLOT_NAMES):
        m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
        t = Tree(m)
        if i == K.PAINT:
            c, r, h = weathering(t, OLIVE, 0.62)
            t.finish(c, r, 0.0, h, 0.25)
        elif i == K.RUBBER:
            c, r, h = weathering(t, srgb(38, 38, 37), 0.85, edge_wear=False)
            t.finish(c, r, 0.0, h, 0.2)
        elif i == K.STEEL:
            rust = t.ramp(t.noise(9.0, 5.0, 0.6), 0.45, 0.7)
            base = t.mix(rust, srgb(62, 60, 56), srgb(96, 66, 44))
            z = t.z()
            mud = t.math("MULTIPLY", t.ramp(z, 0.9, 0.2), t.ramp(t.noise(5.0, 4.0, 0.6), 0.35, 0.6))
            col = t.mix(mud, base, MUD)
            shine = t.math("MULTIPLY", t.math("SUBTRACT", 1.0, mud), t.math("SUBTRACT", 1.0, rust))
            rough = t.mixf(shine, 0.85, 0.5)
            metal = t.math("MULTIPLY", shine, 0.75)
            t.finish(col, rough, metal, t.math("ADD", t.noise(60.0, 3.0, 0.7), t.math("MULTIPLY", mud, 0.8)), 0.35)
        elif i == K.GLASS:
            t.finish(t.mix(0.0, srgb(12, 14, 16), srgb(12, 14, 16)), 0.08, 0.0, None)
        elif i == K.WOOD:
            bark = t.image(K.polyhaven_texture("bark_brown_02"), 1.6)
            c, r, h = weathering(t, t.mixmul(0.25, bark, (0.85, 0.8, 0.75)), 0.88, dust_amount=0.2, mud_height=0.2, edge_wear=False)
            t.finish(c, r, 0.0, t.math("ADD", h, lum(t, bark)), 0.6)
        elif i == K.CANVAS:
            c, r, h = weathering(t, srgb(80, 82, 58), 0.92, edge_wear=False)
            t.finish(c, r, 0.0, t.math("ADD", h, t.noise(40.0, 2.0, 0.5)), 0.5)
        elif i == K.BURLAP:
            hes = t.image(K.polyhaven_texture("hessian_230", "2k"), 2.2)
            tint = t.mixmul(0.55, hes, (0.92, 0.86, 0.72))
            c, r, h = weathering(t, tint, 0.93, dust_amount=0.8, mud_height=0.35, edge_wear=False)
            t.finish(c, r, 0.0, t.math("ADD", t.math("MULTIPLY", lum(t, hes), 1.5), h), 0.6)
        elif i == K.EARTH:
            soil = t.image(K.polyhaven_texture("forrest_ground_01"), 0.45)
            grass = t.image(K.polyhaven_texture("sparse_grass"), 0.35)
            g = t.math("MULTIPLY", t.ramp(t.noise(0.9, 4.0, 0.6), 0.45, 0.62), t.ramp(t.up(), 0.6, 0.9))
            col = t.mix(g, soil, grass)
            t.finish(col, 0.95, 0.0, t.math("ADD", lum(t, soil), t.noise(3.0, 4.0, 0.6)), 0.8)
        elif i == K.CONCRETE:
            con = t.image(K.polyhaven_texture("concrete_wall_008"), 0.7)
            streak = t.ramp(t.noise(2.5, 5.0, 0.6, w_stretch=(3.0, 3.0, 0.25)), 0.5, 0.75)
            col = t.mixmul(t.math("MULTIPLY", streak, 0.6), con, (0.55, 0.53, 0.5))
            moss = t.math("MULTIPLY", t.ramp(t.z(), 0.5, 0.0), t.ramp(t.noise(4.0, 4.0, 0.6), 0.4, 0.6))
            col = t.mix(moss, col, srgb(70, 78, 48))
            c, r, h = weathering(t, col, 0.85, dust_amount=0.5, mud_height=0.3, edge_wear=False)
            t.finish(c, r, 0.0, t.math("ADD", lum(t, con), h), 0.5)
        elif i == K.PLANKS:
            pl = t.image(K.polyhaven_texture("raw_plank_wall"), 0.9)
            c, r, h = weathering(t, pl, 0.85, dust_amount=0.6, mud_height=0.0, edge_wear=False)
            t.finish(c, r, 0.0, t.math("ADD", lum(t, pl), h), 0.6)
        elif i == K.GRASS:
            gr = t.image(K.polyhaven_texture("sparse_grass"), 0.35)
            t.finish(gr, 0.95, 0.0, lum(t, gr), 0.5)
        elif i == K.GUNMETAL:
            n = t.noise(30.0, 4.0, 0.6)
            col = t.mix(t.ramp(n, 0.3, 0.7), srgb(30, 30, 29), srgb(44, 43, 40))
            t.finish(col, t.mixf(t.ramp(n, 0.3, 0.7), 0.42, 0.6), 0.55, n, 0.15)
        elif i == K.DARK:
            t.finish(t.mix(0.0, srgb(10, 9, 8), srgb(10, 9, 8)), 0.95, 0.0, None)
        else:
            t.finish(t.mix(0.0, srgb(128, 128, 128), srgb(128, 128, 128)), 0.8, 0.0, None)


def lum(t, color_socket):
    n = t.node("ShaderNodeRGBToBW")
    t.link(color_socket, n.inputs[0])
    return n.outputs[0]


# =====================================================================================================
# UV unwrap, bake, save

def unwrap(ob, margin=0.003):
    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=margin, area_weight=0.0, correct_aspect=True,
                             scale_to_bounds=False)
    bpy.ops.object.mode_set(mode="OBJECT")


def bake(ob, name, res=2048):
    import numpy as np
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.render.bake.margin = 12
    if scene.world is None:
        scene.world = bpy.data.worlds.new("bake_world")
    scene.world.light_settings.distance = 0.6

    def img(tag, colorspace):
        im = bpy.data.images.new(name + "_" + tag, res, res, alpha=False, float_buffer=False)
        im.colorspace_settings.name = colorspace
        return im

    trees = []
    for slot in ob.material_slots:
        m = slot.material
        trees.append(m)

    def set_target(im):
        for m in trees:
            node = m.node_tree.nodes.get("BAKE")
            if node is None:
                node = m.node_tree.nodes.new("ShaderNodeTexImage")
                node.name = "BAKE"
            node.image = im
            for x in m.node_tree.nodes:
                x.select = False
            node.select = True
            m.node_tree.nodes.active = node

    def show(what):
        for m in trees:
            TREES[m.name].show(what)

    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob

    out = {}
    for tag, what, colorspace, kind, samples in (("albedo", "color", "sRGB", "EMIT", 1),
                                                 ("rough", "rough", "Non-Color", "EMIT", 1),
                                                 ("metal", "metal", "Non-Color", "EMIT", 1),
                                                 ("ao", "bsdf", "Non-Color", "AO", 48),
                                                 ("normal", "bsdf", "Non-Color", "NORMAL", 4)):
        t0 = time.time()
        im = img(tag, colorspace)
        set_target(im)
        show(what)
        scene.cycles.samples = samples
        if kind == "NORMAL":
            bpy.ops.object.bake(type="NORMAL", normal_space="TANGENT", normal_r="POS_X", normal_g="POS_Y", normal_b="POS_Z",
                                margin=12, use_clear=True)
        else:
            bpy.ops.object.bake(type=kind, margin=12, use_clear=True)
        out[tag] = im
        print("  baked", tag, "%.1fs" % (time.time() - t0))
    show("bsdf")

    def px(im):
        a = np.empty(res * res * 4, dtype=np.float32)
        im.pixels.foreach_get(a)
        return a.reshape(res, res, 4)

    alb = out["albedo"]
    alb.filepath_raw = os.path.join(OUT, name + "_albedo.png")
    alb.file_format = "PNG"
    alb.save()
    nor = out["normal"]
    nor.filepath_raw = os.path.join(OUT, name + "_nor_gl.png")
    nor.file_format = "PNG"
    nor.save()
    rough, metal, ao = px(out["rough"]), px(out["metal"]), px(out["ao"])
    ms = np.zeros((res, res, 4), dtype=np.float32)
    ms[..., 0] = metal[..., 0]
    ms[..., 1] = ao[..., 0]
    ms[..., 2] = 0.0
    ms[..., 3] = 1.0 - rough[..., 0]
    msi = bpy.data.images.new(name + "_ms", res, res, alpha=True, float_buffer=False)
    msi.colorspace_settings.name = "Non-Color"
    msi.alpha_mode = "STRAIGHT"
    msi.pixels.foreach_set(ms.ravel())
    msi.filepath_raw = os.path.join(OUT, name + "_ms.png")
    msi.file_format = "PNG"
    msi.save()
    return out


def preview_material(name, out):
    """A plain material using the baked maps, for the preview render (and as the exported material)."""
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    a = nt.nodes.new("ShaderNodeTexImage"); a.image = out["albedo"]
    nt.links.new(a.outputs["Color"], bsdf.inputs["Base Color"])
    r = nt.nodes.new("ShaderNodeTexImage"); r.image = out["rough"]
    nt.links.new(r.outputs["Color"], bsdf.inputs["Roughness"])
    mt = nt.nodes.new("ShaderNodeTexImage"); mt.image = out["metal"]
    nt.links.new(mt.outputs["Color"], bsdf.inputs["Metallic"])
    n = nt.nodes.new("ShaderNodeTexImage"); n.image = out["normal"]
    nm = nt.nodes.new("ShaderNodeNormalMap")
    nt.links.new(n.outputs["Color"], nm.inputs["Color"])
    nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
    # multiply AO into the base colour for the preview only (Unity uses the occlusion map)
    ao = nt.nodes.new("ShaderNodeTexImage"); ao.image = out["ao"]
    mul = nt.nodes.new("ShaderNodeMix"); mul.data_type = "RGBA"; mul.blend_type = "MULTIPLY"
    sock(mul.inputs, "Factor_Float").default_value = 0.8
    nt.links.new(a.outputs["Color"], sock(mul.inputs, "A_Color"))
    nt.links.new(ao.outputs["Color"], sock(mul.inputs, "B_Color"))
    nt.links.new(sock(mul.outputs, "Result_Color"), bsdf.inputs["Base Color"])
    return m


def use_single_material(ob, m):
    me = ob.data
    for p in me.polygons:
        p.material_index = 0
    me.materials.clear()
    me.materials.append(m)


def export_fbx(ob, name):
    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, name + ".fbx"), use_selection=True, axis_forward="-Z", axis_up="Y",
                             apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True, object_types={"MESH"},
                             mesh_smooth_type="FACE", use_tspace=False, path_mode="STRIP", embed_textures=False,
                             add_leaf_bones=False)


def render_preview(ob, name, views):
    if not PREVIEW:
        return
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 48
    scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y = 960, 600
    scene.view_settings.view_transform = "AgX"
    w = scene.world
    w.use_nodes = True
    nt = w.node_tree
    nt.nodes.clear()
    env = nt.nodes.new("ShaderNodeTexEnvironment")
    env.image = bpy.data.images.load(os.path.join(HDRI, "kloofendal_48d_partly_cloudy_puresky_4k.hdr"), check_existing=True)
    bg = nt.nodes.new("ShaderNodeBackground")
    bg.inputs["Strength"].default_value = 1.0
    o = nt.nodes.new("ShaderNodeOutputWorld")
    nt.links.new(env.outputs["Color"], bg.inputs["Color"])
    nt.links.new(bg.outputs[0], o.inputs["Surface"])
    sun = bpy.data.objects.get("preview_sun")
    if sun is None:
        ld = bpy.data.lights.new("preview_sun", "SUN")
        ld.energy = 4.0
        ld.angle = math.radians(1.5)
        sun = bpy.data.objects.new("preview_sun", ld)
        scene.collection.objects.link(sun)
        sun.rotation_euler = Euler((math.radians(50), 0, math.radians(35)))
    gp = bpy.data.objects.get("preview_ground")
    if gp is None:
        bpy.ops.mesh.primitive_plane_add(size=60, location=(0, 0, 0))
        gp = bpy.context.active_object
        gp.name = "preview_ground"
        gm = bpy.data.materials.new("preview_ground")
        gm.use_nodes = True
        b = gm.node_tree.nodes["Principled BSDF"]
        b.inputs["Base Color"].default_value = srgb(110, 98, 78) + (1,)
        b.inputs["Roughness"].default_value = 0.95
        gp.data.materials.append(gm)
    cam = bpy.data.objects.get("preview_cam")
    if cam is None:
        cd = bpy.data.cameras.new("preview_cam")
        cam = bpy.data.objects.new("preview_cam", cd)
        scene.collection.objects.link(cam)
    scene.camera = cam
    for vi, (loc, target, lens) in enumerate(views):
        cam.location = loc
        d = Vector(target) - Vector(loc)
        cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
        cam.data.lens = lens
        scene.render.filepath = os.path.join(PREVIEW, "%s_%d.png" % (name, vi))
        bpy.ops.render.render(write_still=True)


TREES = {}


SHAPE_ONLY = "shape" in ONLY
ONLY.discard("shape")


def shape_preview(ob, name, views):
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.light = "STUDIO"
    scene.display.shading.color_type = "MATERIAL"
    scene.display.shading.show_cavity = True
    scene.display.shading.show_shadows = True
    scene.render.resolution_x, scene.render.resolution_y = 960, 600
    cols = [(0.33, 0.36, 0.22), (0.1, 0.1, 0.1), (0.35, 0.33, 0.3), (0.05, 0.08, 0.1), (0.4, 0.3, 0.2), (0.4, 0.42, 0.3),
            (0.6, 0.6, 0.58), (0.4, 0.32, 0.22), (0.55, 0.47, 0.33), (0.45, 0.36, 0.25), (0.3, 0.42, 0.2)]
    for i, m in enumerate(ob.data.materials):
        m.diffuse_color = cols[i % len(cols)] + (1.0,)
    cd = bpy.data.cameras.new("cam")
    cam = bpy.data.objects.new("cam", cd)
    scene.collection.objects.link(cam)
    scene.camera = cam
    for vi, (loc, target, lens) in enumerate(views):
        cam.location = loc
        cam.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        cd.lens = lens
        scene.render.filepath = os.path.join(PREVIEW, "%s_shape_%d.png" % (name, vi))
        bpy.ops.render.render(write_still=True)


def process(name, builder, views, res=2048):
    K.clear_scene()
    t0 = time.time()
    ob = builder()
    print(name, "triangles:", K.tri_count(ob), "build %.1fs" % (time.time() - t0))
    if SHAPE_ONLY:
        shape_preview(ob, name, views)
        return
    build_materials()
    for m in bpy.data.materials:
        if m.node_tree is not None and m.name in K.SLOT_NAMES:
            pass
    unwrap(ob)
    # the Tree objects were created inside build_materials; rebuild the lookup
    out = bake(ob, name, res)
    pm = preview_material(name, out)
    use_single_material(ob, pm)
    export_fbx(ob, name)
    render_preview(ob, name, views)
    print(name, "done in %.1fs" % (time.time() - t0))


# Tree registry (filled by build_materials through a wrapper)
_orig_finish = Tree.finish


def _finish(self, *a, **k):
    _orig_finish(self, *a, **k)
    TREES[self.mat.name] = self


Tree.finish = _finish


ASSETS = {
    "tank": (build_tank, [((9.5, -8.5, 4.2), (0, -0.5, 1.0), 40), ((0.5, -16.0, 22.0), (0, 0, 0.8), 50),
                          ((-7.5, 7.0, 2.3), (0, 0.5, 1.2), 35)], 2048),
    "mg_nest": (build_mg_nest, [((3.2, -4.2, 2.4), (0, -0.4, 0.3), 35), ((0.2, -2.0, 7.5), (0, 0, 0), 35)], 2048),
    "sandbag_wall": (build_sandbag_wall, [((2.5, -3.5, 1.6), (0, 0, 0.2), 35)], 1024),
    "bunker": (build_bunker, [((5.5, -8.5, 3.0), (0, -1, 0), 32), ((0.5, -3.0, 12.0), (0, 0, 0), 30)], 2048),
    "pillbox": (build_pillbox, [((4.5, -7.5, 2.5), (0, 0, 0.6), 32), ((-6, 6, 4), (0, 0, 0.6), 32)], 2048),
    "sandbag": (build_props_sandbags, [((0.9, -0.9, 0.6), (0, 0, 0.05), 50)], 512),
}

if __name__ == "__main__":
    for nm, (fn, views, res) in ASSETS.items():
        if ONLY and nm not in ONLY:
            continue
        process(nm, fn, views, res)
