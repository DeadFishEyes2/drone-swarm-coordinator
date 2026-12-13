"""
Tank v2: the make_military.py tank plus a second detail pass (weld seams, bolts, hatches, stowage, splash board,
rangefinder windows, gun bands, ...). Nothing in make_military.py is changed; output goes to <out>/tank_v2.*.

  blender --background --factory-startup --python make_tank_v2.py -- <outdir> <previewdir> [shape]
Without "shape" it bakes the 2K/4K atlas too (several minutes).
"""
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
import milkit as K  # noqa: E402
import make_military as M  # noqa: E402
from mathutils import Euler, Vector  # noqa: E402

RES = int(os.environ.get("TANK_RES", "4096"))


def hull_top(y):
    return 1.45 - (y + 2.25) * (0.03 / 5.67)


def seam(b, p0, p1, r=0.010, mat=K.PAINT):
    b.cylinder(mat, p0, p1, r, segments=6, cap=False, smooth=True)


def polyline(b, pts, r=0.010, mat=K.PAINT, closed=False):
    n = len(pts)
    for i in range(n if closed else n - 1):
        seam(b, pts[i], pts[(i + 1) % n], r, mat)


def bolt(b, p, r=0.016, h=0.014, axis=(0, 0, 1)):
    p = Vector(p)
    b.cylinder(K.STEEL, p, p + Vector(axis) * h, r, segments=6, smooth=False)


def bolt_row(b, a, c, n, r=0.015, axis=(0, 0, 1)):
    a, c = Vector(a), Vector(c)
    for i in range(n):
        bolt(b, a.lerp(c, i / max(1, n - 1)), r, axis=axis)


def details():
    rng = random.Random(72)
    d = K.Builder()

    # ---- hull front: splash board (wave breaker), tow cable eyes, lifting hooks
    glac = math.radians(18.9)
    d.box(K.PAINT, (0, -3.30, 1.26), (2.0, 0.035, 0.34), Euler((glac + math.radians(25), 0, 0)))
    for s in (1, -1):
        d.box(K.PAINT, (s * 1.01, -3.30, 1.26), (0.03, 0.12, 0.34), Euler((glac + math.radians(25), 0, 0)))
    bolt_row(d, (-0.9, -3.355, 1.22), (0.9, -3.355, 1.22), 9, axis=(0, -1, 0))
    for s in (1, -1):
        # tow shackles
        for y, z in ((-3.40, 0.85), (3.44, 0.72)):
            c = Vector((s * 0.85, y, z))
            d.cylinder(K.STEEL, c + Vector((-0.07, 0, 0)), c + Vector((0.07, 0, 0)), 0.04, segments=12, cap=False)
        # lifting eyes at the hull corners
        for y in (-2.9, 3.0):
            d.box(K.STEEL, (s * 1.78, y, 1.30), (0.05, 0.12, 0.10))
        # fender edge flange and braces
        d.box(K.PAINT, (s * 1.79, 0.0, 1.17), (0.03, 6.2, 0.06))
        for y in (-2.6, -1.6, -0.6, 0.4, 1.4, 2.4):
            d.box(K.PAINT, (s * 1.62, y, 1.12), (0.30, 0.035, 0.05))
        bolt_row(d, (s * 1.76, -2.9, 1.205), (s * 1.76, 3.0, 1.205), 20, r=0.012)
        # wheel-station mud scrapers behind the skirts
        for y in ROAD_Y_SAMPLE:
            d.box(K.RUBBER, (s * 1.80, y, 0.66), (0.018, 0.5, 0.22))

    # ---- hull top: weld seams along plate joints + bolt rows
    top = []
    for y in (-2.25, -1.0, 0.45, 1.65, 3.05):
        top.append(y)
    for y in top:
        for s in (1, -1):
            seam(d, (s * 0.02, y, hull_top(y) + 0.003), (s * 1.10, y, hull_top(y) + 0.003), 0.011)
    polyline(d, [(-1.10, -2.25, 1.452), (-1.10, 3.38, 1.425)], 0.011)
    polyline(d, [(1.10, -2.25, 1.452), (1.10, 3.38, 1.425)], 0.011)
    bolt_row(d, (-1.02, -2.20, 1.454), (-1.02, 3.30, 1.426), 32)
    bolt_row(d, (1.02, -2.20, 1.454), (1.02, 3.30, 1.426), 32)
    # driver's hatch: raised rim, hinge, handle, bolts
    dc = Vector((0, -2.0, 1.50))
    d.cylinder(K.PAINT, dc, dc + Vector((0, 0, 0.035)), 0.31, segments=28)
    for k in range(10):
        t = 2 * math.pi * k / 10
        bolt(d, dc + Vector((0.27 * math.cos(t), 0.27 * math.sin(t), 0.035)), 0.013)
    d.box(K.STEEL, dc + Vector((0, 0.30, 0.02)), (0.22, 0.05, 0.06))
    d.box(K.STEEL, dc + Vector((0, -0.05, 0.055)), (0.18, 0.025, 0.025))
    for x in (-0.07, 0.07):
        d.box(K.STEEL, dc + Vector((x, -0.05, 0.04)), (0.02, 0.025, 0.03))
    # driver's three periscopes
    for x in (-0.20, 0.0, 0.20):
        d.box(K.PAINT, (x, -2.35, 1.51), (0.11, 0.09, 0.07))
        d.box(K.GLASS, (x, -2.395, 1.515), (0.08, 0.012, 0.04))

    # ---- engine deck: bolts on louvre panels, round fan hatches, grille mesh frame
    for gx in (-0.75, 0.75):
        for i in range(2):
            for j in range(5):
                bolt(d, (gx - 0.48 + j * 0.24, 1.66 + i * 1.12, 1.46), 0.014)
        d.cylinder(K.PAINT, (gx, 3.02, 1.44), (gx, 3.02, 1.47), 0.20, segments=24)
        for k in range(8):
            t = 2 * math.pi * k / 8
            bolt(d, (gx + 0.17 * math.cos(t), 3.02 + 0.17 * math.sin(t), 1.47), 0.011)
        d.box(K.STEEL, (gx, 3.02, 1.485), (0.30, 0.025, 0.012))
        d.box(K.STEEL, (gx, 3.02, 1.485), (0.025, 0.30, 0.012))
    polyline(d, [(-1.38, 1.60, 1.46), (1.38, 1.60, 1.46), (1.38, 2.90, 1.46), (-1.38, 2.90, 1.46)], 0.012, closed=True)
    # exhaust stack stub on the left deck
    d.cylinder(K.GUNMETAL, (1.60, 1.60, 1.20), (1.60, 1.60, 1.50), 0.09, segments=14)
    d.cylinder(K.DARK, (1.60, 1.60, 1.50), (1.60, 1.60, 1.505), 0.07, segments=14)

    # ---- fender stowage: spare track links, jerry cans, shovel, tow cable coil
    for i in range(7):
        d.box(K.STEEL, (-1.50, -2.55, 1.205 + i * 0.034), (0.52, 0.14, 0.03))
        d.box(K.STEEL, (-1.50 + 0.2, -2.55, 1.205 + i * 0.034 + 0.017), (0.02, 0.16, 0.014))
    for y in (0.30, 0.68):
        d.box(K.PAINT, (1.52, y, 1.40), (0.30, 0.16, 0.44))
        d.box(K.STEEL, (1.52, y, 1.635), (0.18, 0.025, 0.03))           # handle
        d.box(K.STEEL, (1.52, y, 1.40), (0.31, 0.018, 0.02))            # strap
        d.box(K.STEEL, (1.52, y, 1.50), (0.31, 0.018, 0.02))
    d.box(K.STEEL, (1.72, 0.49, 1.50), (0.03, 0.9, 0.04))               # rail strap
    d.cylinder(K.WOOD, (-1.60, 2.70, 1.22), (-1.60, 3.45, 1.22), 0.018, segments=8)        # shovel
    d.box(K.STEEL, (-1.60, 3.52, 1.215), (0.20, 0.17, 0.012))
    d.cylinder(K.WOOD, (-1.50, 2.80, 1.23), (-1.50, 3.35, 1.23), 0.016, segments=8)        # axe
    d.box(K.STEEL, (-1.50, 3.40, 1.245), (0.012, 0.15, 0.10))
    # canvas tarpaulin roll on the engine deck behind the turret
    d.cylinder(K.CANVAS, (-0.90, 1.02, 1.66), (0.90, 1.02, 1.66), 0.145, segments=20)
    for x in (-0.55, 0.0, 0.55):
        d.cylinder(K.RUBBER, (x - 0.02, 1.02, 1.66), (x + 0.02, 1.02, 1.66), 0.150, segments=20)
    d.box(K.STEEL, (-1.0, 1.02, 1.54), (0.05, 0.12, 0.12))
    d.box(K.STEEL, (1.0, 1.02, 1.54), (0.05, 0.12, 0.12))

    # ---- turret: casting parting line, base ring weld, rangefinder windows, antenna base, gun bands
    pts = [M.turret_point(2 * math.pi * k / 72, 0.30, 1.012) for k in range(72)]
    polyline(d, pts, 0.014, closed=True)
    pts = [M.turret_point(2 * math.pi * k / 72, 0.012, 1.01) for k in range(72)]
    polyline(d, pts, 0.016, closed=True)
    for s in (1, -1):
        th = s * math.radians(24)
        p = M.turret_point(th, 0.60, 1.0)
        d.box(K.PAINT, p, (0.20, 0.14, 0.14), Euler((0, 0, th)))
        d.box(K.GLASS, p + Vector((math.sin(th) * 0.0, -0.075, 0.0)), (0.12, 0.014, 0.075), Euler((0, 0, th)))
        # grab handles on the turret sides
        for dd in (-0.14, 0.14):
            q = M.turret_point(s * math.radians(100) + dd, 0.45, 1.0)
            d.box(K.STEEL, q, (0.025, 0.2, 0.025), Euler((0, 0, s * math.radians(100) + dd)))
    ac = M.TURRET_C + Vector((-0.75, 0.75, M.TURRET_H - 0.1))
    d.cylinder(K.GUNMETAL, ac + Vector((0, 0, -0.04)), ac + Vector((0, 0, 0.12)), 0.055, segments=12)
    for y in (-3.50, -3.62, -3.74):
        d.cylinder(K.STEEL, (0, y, 1.81), (0, y - 0.025, 1.81), 0.152, segments=24)
    for k in range(8):
        t = 2 * math.pi * k / 8
        bolt(d, (0.255 * math.cos(t), -1.66, 1.81 + 0.255 * math.sin(t)), 0.012, axis=(0, -1, 0))
    # commander's hatch lid hinge + gunner hatch handle
    cup = M.TURRET_C + Vector((-0.42, 0.25, M.TURRET_H))
    d.box(K.STEEL, cup + Vector((0.0, 0.34, 0.20)), (0.2, 0.05, 0.06))
    gh = M.TURRET_C + Vector((0.45, 0.30, M.TURRET_H))
    d.box(K.STEEL, gh + Vector((0, 0.0, 0.085)), (0.2, 0.03, 0.03))
    for k in range(8):
        t = 2 * math.pi * k / 8
        bolt(d, gh + Vector((0.23 * math.cos(t), 0.23 * math.sin(t), 0.06)), 0.012)
    ob = d.to_object("tank_details")
    return ob


ROAD_Y_SAMPLE = M.ROAD_Y


def build_tank_v2():
    base = M.build_tank()
    extra = details()
    ob = M.join([base, extra], "tank_v2")
    K.smooth_by_angle(ob, 35)
    return ob


VIEWS = M.ASSETS["tank"][1] + [((-3.2, -6.2, 2.6), (0, -2.6, 1.3), 45), ((2.8, 5.6, 2.8), (0.0, 2.2, 1.4), 40)]

if __name__ == "__main__":
    M.process("tank_v2", build_tank_v2, VIEWS, RES)
