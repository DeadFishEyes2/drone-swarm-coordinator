"""
Shared helpers for the PATR military asset scripts (make_military.py, make_soldier.py).
Geometry is built with bmesh, units are metres, the model's front faces Blender -Y
(Unity +Z after FBX export with forward -Z / up Y), Z is up, origin on the ground.
"""
import bpy
import bmesh
import math
import os
from mathutils import Matrix, Vector

# material slots shared by every asset (the bake shader per slot is in make_military.py)
PAINT, RUBBER, STEEL, GLASS, WOOD, CANVAS, CONCRETE, EARTH, BURLAP, PLANKS, GRASS, GUNMETAL, DARK = range(13)
SLOT_NAMES = ["paint", "rubber", "steel", "glass", "wood", "canvas", "concrete", "earth", "burlap", "planks", "grass",
              "gunmetal", "dark"]


TEX_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "textures")


def polyhaven_texture(tex_id, res="1k", kind="diff"):
    """Path of a CC0 Poly Haven texture map (kind: diff, nor_gl, arm), downloaded on first use."""
    import json
    import urllib.request
    path = os.path.join(TEX_DIR, "%s_%s_%s.jpg" % (tex_id, kind, res))
    if os.path.exists(path):
        return path
    os.makedirs(TEX_DIR, exist_ok=True)
    ua = {"User-Agent": "patr-asset-build/1.0"}
    meta = json.loads(urllib.request.urlopen(urllib.request.Request("https://api.polyhaven.com/files/" + tex_id, headers=ua),
                                             timeout=60).read())
    key = {"diff": "Diffuse", "nor_gl": "nor_gl", "arm": "arm"}[kind]
    url = meta[key][res]["jpg"]["url"]
    data = urllib.request.urlopen(urllib.request.Request(url, headers=ua), timeout=120).read()
    with open(path, "wb") as f:
        f.write(data)
    return path


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


class Builder:
    """Accumulates geometry into one bmesh; every face carries a material slot index."""

    def __init__(self):
        self.bm = bmesh.new()
        self.M = Matrix.Identity(4)

    # ---------------------------------------------------------------- basic shapes
    def _add_faces(self, verts, faces, mat, smooth=False):
        bv = [self.bm.verts.new(self.M @ Vector(v)) for v in verts]
        out = []
        for f in faces:
            try:
                face = self.bm.faces.new([bv[i] for i in f])
            except ValueError:
                continue
            face.material_index = mat
            face.smooth = smooth
            out.append(face)
        return out

    def box(self, mat, center, size, rot=None, smooth=False):
        sx, sy, sz = (s * 0.5 for s in size)
        v = [(-sx, -sy, -sz), (sx, -sy, -sz), (sx, sy, -sz), (-sx, sy, -sz),
             (-sx, -sy, sz), (sx, -sy, sz), (sx, sy, sz), (-sx, sy, sz)]
        R = rot.to_matrix() if rot is not None else Matrix.Identity(3)
        v = [Vector(center) + R @ Vector(p) for p in v]
        f = [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]
        return self._add_faces(v, f, mat, smooth)

    def prism(self, mat, profile_yz, x0, x1, smooth=False):
        """Extrudes a convex or simple polygon in the YZ plane (counter-clockwise seen from +X) between x0 and x1."""
        n = len(profile_yz)
        v = [(x0, y, z) for y, z in profile_yz] + [(x1, y, z) for y, z in profile_yz]
        faces = [tuple(reversed(range(n))), tuple(range(n, 2 * n))]
        for i in range(n):
            j = (i + 1) % n
            faces.append((i, j, n + j, n + i))
        return self._add_faces(v, faces, mat, smooth)

    def lathe(self, mat_of_ring, profile, segments, axis="X", center=(0, 0, 0), cap=True, smooth=True):
        """Revolves a profile [(r, a), ...] (radius, position along the axis) around an axis.
        mat_of_ring: a slot index or a list with one slot per profile segment."""
        c = Vector(center)
        rings = []
        for r, a in profile:
            ring = []
            n = 1 if r < 1e-6 else segments          # a point on the axis is a single pole vertex
            for k in range(n):
                t = 2 * math.pi * k / segments
                if axis == "X":
                    p = Vector((a, r * math.cos(t), r * math.sin(t)))
                elif axis == "Y":
                    p = Vector((r * math.cos(t), a, r * math.sin(t)))
                else:
                    p = Vector((r * math.cos(t), r * math.sin(t), a))
                ring.append(self.bm.verts.new(self.M @ (c + p)))
            rings.append(ring)
        faces = []
        for i in range(len(rings) - 1):
            m = mat_of_ring[i] if isinstance(mat_of_ring, (list, tuple)) else mat_of_ring
            A, B = rings[i], rings[i + 1]
            for k in range(segments):
                k2 = (k + 1) % segments
                if len(A) == 1 and len(B) == 1:
                    continue
                if len(A) == 1:
                    vs = [A[0], B[k2], B[k]]
                elif len(B) == 1:
                    vs = [A[k], A[k2], B[0]]
                else:
                    vs = [A[k], A[k2], B[k2], B[k]]
                try:
                    f = self.bm.faces.new(vs)
                except ValueError:
                    continue
                f.material_index = m
                f.smooth = smooth
                faces.append(f)
        if cap:
            for ring, m in ((rings[0], mat_of_ring[0] if isinstance(mat_of_ring, (list, tuple)) else mat_of_ring),
                            (rings[-1], mat_of_ring[-1] if isinstance(mat_of_ring, (list, tuple)) else mat_of_ring)):
                if len(ring) > 2 and ring[0].co != ring[1].co:
                    try:
                        f = self.bm.faces.new(ring)
                        f.material_index = m
                        f.smooth = False
                        faces.append(f)
                    except ValueError:
                        pass
        return faces

    def cylinder(self, mat, a, b, r0, r1=None, segments=16, cap=True, smooth=True, cap_mat=None):
        """Cylinder (or cone) from point a to point b."""
        r1 = r0 if r1 is None else r1
        a, b = Vector(a), Vector(b)
        d = b - a
        L = d.length
        q = Vector((0, 0, 1)).rotation_difference(d.normalized())
        saved = self.M
        self.M = saved @ Matrix.Translation(a) @ q.to_matrix().to_4x4()
        faces = self.lathe(mat, [(r0, 0.0), (r1, L)], segments, axis="Z", cap=False, smooth=smooth)
        if cap:
            for z, r in ((0.0, r0), (L, r1)):
                ring = [self.bm.verts.new(self.M @ Vector((r * math.cos(2 * math.pi * k / segments), r * math.sin(2 * math.pi * k / segments), z)))
                        for k in range(segments)]
                if z == 0.0:
                    ring.reverse()
                try:
                    f = self.bm.faces.new(ring)
                    f.material_index = cap_mat if cap_mat is not None else mat
                    faces.append(f)
                except ValueError:
                    pass
        self.M = saved
        return faces

    def sphere(self, mat, center, radii, seg=16, rings=10, smooth=True):
        c = Vector(center)
        verts = []
        for i in range(rings + 1):
            th = math.pi * i / rings
            row = []
            for k in range(seg):
                ph = 2 * math.pi * k / seg
                p = Vector((radii[0] * math.sin(th) * math.cos(ph), radii[1] * math.sin(th) * math.sin(ph), radii[2] * math.cos(th)))
                row.append(self.bm.verts.new(self.M @ (c + p)))
            verts.append(row)
        for i in range(rings):
            for k in range(seg):
                k2 = (k + 1) % seg
                q = [verts[i][k], verts[i + 1][k], verts[i + 1][k2], verts[i][k2]]
                try:
                    f = self.bm.faces.new(q)
                    f.material_index = mat
                    f.smooth = smooth
                except ValueError:
                    pass

    def grid_faces(self, mat, rows, smooth=True, closed_u=False):
        """rows: list of lists of points (already in model space). Builds quads between consecutive rows."""
        vr = [[self.bm.verts.new(self.M @ Vector(p)) for p in row] for row in rows]
        n = len(vr[0])
        for i in range(len(vr) - 1):
            for k in range(n if closed_u else n - 1):
                k2 = (k + 1) % n
                try:
                    f = self.bm.faces.new([vr[i][k], vr[i][k2], vr[i + 1][k2], vr[i + 1][k]])
                    f.material_index = mat
                    f.smooth = smooth
                except ValueError:
                    pass
        return vr

    # ---------------------------------------------------------------- output
    def to_object(self, name, merge=0.0005):
        if merge > 0:
            bmesh.ops.remove_doubles(self.bm, verts=self.bm.verts, dist=merge)
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        me = bpy.data.meshes.new(name)
        self.bm.to_mesh(me)
        self.bm.free()
        ob = bpy.data.objects.new(name, me)
        bpy.context.scene.collection.objects.link(ob)
        for n in SLOT_NAMES:
            m = bpy.data.materials.get(n) or bpy.data.materials.new(n)
            me.materials.append(m)
        return ob


def bevel(ob, width=0.015, segments=2, angle=35.0):
    m = ob.modifiers.new("bevel", "BEVEL")
    m.width = width
    m.segments = segments
    m.limit_method = "ANGLE"
    m.angle_limit = math.radians(angle)
    m.harden_normals = True
    return m


def apply_modifiers(ob):
    bpy.context.view_layer.objects.active = ob
    for o in bpy.context.selected_objects:
        o.select_set(False)
    ob.select_set(True)
    for m in list(ob.modifiers):
        bpy.ops.object.modifier_apply(modifier=m.name)


def smooth_by_angle(ob, angle=40.0):
    me = ob.data
    try:
        me.set_sharp_from_angle(angle=math.radians(angle))
    except Exception:
        pass


def tri_count(ob):
    me = ob.data
    me.calc_loop_triangles()
    return len(me.loop_triangles)


def convex_hull_2d(points):
    pts = sorted(set(points))
    if len(pts) <= 2:
        return pts

    def cross(o, a, b):
        return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])

    lower, upper = [], []
    for p in pts:
        while len(lower) >= 2 and cross(lower[-2], lower[-1], p) <= 0:
            lower.pop()
        lower.append(p)
    for p in reversed(pts):
        while len(upper) >= 2 and cross(upper[-2], upper[-1], p) <= 0:
            upper.pop()
        upper.append(p)
    return lower[:-1] + upper[:-1]


def resample_closed(poly, step):
    """Uniformly resamples a closed polyline [(y, z)] -> (points, tangents, total length)."""
    segs = []
    L = 0.0
    n = len(poly)
    for i in range(n):
        a, b = Vector(poly[i]), Vector(poly[(i + 1) % n])
        segs.append((a, b, L))
        L += (b - a).length
    count = max(3, int(round(L / step)))
    step = L / count
    pts, tans = [], []
    si = 0
    for k in range(count):
        s = k * step
        while si + 1 < len(segs) and segs[si + 1][2] <= s:
            si += 1
        a, b, s0 = segs[si]
        t = (s - s0) / max(1e-9, (b - a).length)
        pts.append(a.lerp(b, t))
        tans.append((b - a).normalized())
    return pts, tans, step
