using System.Collections.Generic;
using UnityEngine;

namespace Patr.Viewer
{
    /// <summary>
    /// Small procedural mesh builder used for drones, vehicles, buildings and trees.
    /// UVs are in metres (times UvScale) so photo textures tile at their real-world size,
    /// and every material slot becomes its own submesh.
    /// Points are given in a local frame and transformed by <see cref="M"/> as they are added.
    /// </summary>
    public sealed class MeshBuilder
    {
        readonly List<Vector3> verts = new List<Vector3>();
        readonly List<Vector3> norms = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<List<int>> subs = new List<List<int>>();

        public Matrix4x4 M = Matrix4x4.identity;
        public float UvScale = 1f;

        public int VertexCount { get { return verts.Count; } }

        List<int> Tris(int slot)
        {
            while (subs.Count <= slot) subs.Add(new List<int>());
            return subs[slot];
        }

        int AddVertex(Vector3 p, Vector3 n, Vector2 uv)
        {
            verts.Add(M.MultiplyPoint3x4(p));
            norms.Add(M.MultiplyVector(n).normalized);
            uvs.Add(uv * UvScale);
            return verts.Count - 1;
        }

        // ------------------------------------------------------------------ primitives

        /// <summary>Flat quad. Winding is fixed automatically so the face points along <paramref name="outward"/>.</summary>
        public void Quad(int slot, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 outward,
            Vector2 u0, Vector2 u1, Vector2 u2, Vector2 u3)
        {
            if (Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), outward) < 0f)
            {
                Vector3 tp = p1; p1 = p3; p3 = tp;
                Vector2 tu = u1; u1 = u3; u3 = tu;
            }
            Vector3 n = outward.normalized;
            int a = AddVertex(p0, n, u0), b = AddVertex(p1, n, u1), c = AddVertex(p2, n, u2), d = AddVertex(p3, n, u3);
            List<int> t = Tris(slot);
            t.Add(a); t.Add(b); t.Add(c);
            t.Add(a); t.Add(c); t.Add(d);
        }

        /// <summary>Quad with planar UVs in metres, projected on the plane of the face.</summary>
        public void Quad(int slot, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 outward)
        {
            Vector3 n = outward.normalized;
            Vector3 ua = Mathf.Abs(n.y) > 0.9f ? Vector3.right : Vector3.Cross(Vector3.up, n).normalized;
            Vector3 va = Vector3.Cross(n, ua).normalized;
            Quad(slot, p0, p1, p2, p3, outward,
                new Vector2(Vector3.Dot(p0, ua), Vector3.Dot(p0, va)), new Vector2(Vector3.Dot(p1, ua), Vector3.Dot(p1, va)),
                new Vector2(Vector3.Dot(p2, ua), Vector3.Dot(p2, va)), new Vector2(Vector3.Dot(p3, ua), Vector3.Dot(p3, va)));
        }

        public void Tri(int slot, Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f) { Vector3 t = b; b = c; c = t; }
            Vector3 n = Vector3.Cross(b - a, c - a).normalized;
            Vector3 ua = Mathf.Abs(n.y) > 0.9f ? Vector3.right : Vector3.Cross(Vector3.up, n).normalized;
            Vector3 va = Vector3.Cross(n, ua).normalized;
            int i0 = AddVertex(a, n, new Vector2(Vector3.Dot(a, ua), Vector3.Dot(a, va)));
            int i1 = AddVertex(b, n, new Vector2(Vector3.Dot(b, ua), Vector3.Dot(b, va)));
            int i2 = AddVertex(c, n, new Vector2(Vector3.Dot(c, ua), Vector3.Dot(c, va)));
            List<int> tr = Tris(slot);
            tr.Add(i0); tr.Add(i1); tr.Add(i2);
        }

        /// <summary>Axis-aligned box (in the local frame) given its centre, size and an optional local rotation.</summary>
        public void Box(int slot, Vector3 center, Vector3 size, Quaternion rot)
        {
            Vector3 h = size * 0.5f;
            Vector3 X = rot * Vector3.right, Y = rot * Vector3.up, Z = rot * Vector3.forward;
            Vector3[] c = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                float sx = (i & 1) == 0 ? -1 : 1, sy = (i & 2) == 0 ? -1 : 1, sz = (i & 4) == 0 ? -1 : 1;
                c[i] = center + X * (sx * h.x) + Y * (sy * h.y) + Z * (sz * h.z);
            }
            Quad(slot, c[1], c[3], c[7], c[5], X);   // +x
            Quad(slot, c[0], c[4], c[6], c[2], -X);  // -x
            Quad(slot, c[2], c[6], c[7], c[3], Y);   // +y
            Quad(slot, c[0], c[1], c[5], c[4], -Y);  // -y
            Quad(slot, c[4], c[5], c[7], c[6], Z);   // +z
            Quad(slot, c[0], c[2], c[3], c[1], -Z);  // -z
        }

        public void Box(int slot, Vector3 center, Vector3 size) { Box(slot, center, size, Quaternion.identity); }

        /// <summary>Box spanning from point a to point b with the given cross-section (width, height).</summary>
        public void Beam(int slot, Vector3 a, Vector3 b, float width, float height)
        {
            Vector3 d = b - a;
            if (d.sqrMagnitude < 1e-8f) return;
            Quaternion r = Quaternion.LookRotation(d.normalized, Mathf.Abs(Vector3.Dot(d.normalized, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up);
            Box(slot, (a + b) * 0.5f, new Vector3(width, height, d.magnitude), r);
        }

        /// <summary>Cylinder or cone frustum from a to b with radii r0 (at a) and r1 (at b).</summary>
        public void Cylinder(int slot, Vector3 a, Vector3 b, float r0, float r1, int seg, bool capA = true, bool capB = true)
        {
            Vector3 axis = b - a;
            float len = axis.magnitude;
            if (len < 1e-5f) return;
            Vector3 w = axis / len;
            Vector3 u = Vector3.Cross(w, Mathf.Abs(w.y) < 0.95f ? Vector3.up : Vector3.right).normalized;
            Vector3 v = Vector3.Cross(w, u);
            float slope = (r0 - r1) / len;
            float circ = 2f * Mathf.PI * Mathf.Max(r0, r1);
            List<int> t = Tris(slot);
            int start = verts.Count;
            for (int i = 0; i <= seg; i++)
            {
                float ang = i * 2f * Mathf.PI / seg;
                Vector3 radial = u * Mathf.Cos(ang) + v * Mathf.Sin(ang);
                Vector3 n = (radial + w * slope).normalized;
                float uc = circ * i / seg;
                AddVertex(a + radial * r0, n, new Vector2(uc, 0f));
                AddVertex(b + radial * r1, n, new Vector2(uc, len));
            }
            for (int i = 0; i < seg; i++)
            {
                int i0 = start + i * 2, i1 = i0 + 1, i2 = i0 + 2, i3 = i0 + 3;
                // winding checked so the side faces outwards
                AddTriOutward(t, i0, i1, i3, i0, i3, i2);
            }
            if (capA && r0 > 1e-4f) Disc(slot, a, -w, u, v, r0, seg);
            if (capB && r1 > 1e-4f) Disc(slot, b, w, u, v, r1, seg);
        }

        void AddTriOutward(List<int> t, int a, int b, int c, int d, int e, int f)
        {
            // use both triangles: one of them is degenerate at cone tips and sphere poles
            Vector3 n = norms[a] + norms[b] + norms[c] + norms[f];
            Vector3 cr = Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]) + Vector3.Cross(verts[e] - verts[d], verts[f] - verts[d]);
            if (Vector3.Dot(cr, n) >= 0f) { t.Add(a); t.Add(b); t.Add(c); t.Add(d); t.Add(e); t.Add(f); }
            else { t.Add(a); t.Add(c); t.Add(b); t.Add(d); t.Add(f); t.Add(e); }
        }

        void Disc(int slot, Vector3 center, Vector3 normal, Vector3 u, Vector3 v, float r, int seg)
        {
            List<int> t = Tris(slot);
            int c = AddVertex(center, normal, new Vector2(0, 0));
            int first = verts.Count;
            for (int i = 0; i <= seg; i++)
            {
                float ang = i * 2f * Mathf.PI / seg;
                Vector3 p = center + (u * Mathf.Cos(ang) + v * Mathf.Sin(ang)) * r;
                AddVertex(p, normal, new Vector2(Mathf.Cos(ang) * r, Mathf.Sin(ang) * r));
            }
            Vector3 wn = M.MultiplyVector(normal);
            for (int i = 0; i < seg; i++)
            {
                int a = first + i, b = first + i + 1;
                Vector3 cr = Vector3.Cross(verts[a] - verts[c], verts[b] - verts[c]);
                if (Vector3.Dot(cr, wn) >= 0f) { t.Add(c); t.Add(a); t.Add(b); }
                else { t.Add(c); t.Add(b); t.Add(a); }
            }
        }

        /// <summary>Ellipsoid (UV sphere). jitter &gt; 0 displaces vertices with smooth noise for organic shapes.</summary>
        public void Sphere(int slot, Vector3 center, Vector3 radii, int segU, int segV, float jitter = 0f, int seed = 0)
        {
            List<int> t = Tris(slot);
            int start = verts.Count;
            for (int j = 0; j <= segV; j++)
            {
                float th = Mathf.PI * j / segV;
                for (int i = 0; i <= segU; i++)
                {
                    float ph = 2f * Mathf.PI * i / segU;
                    Vector3 d = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                    float k = 1f;
                    if (jitter > 0f && j > 0 && j < segV)
                    {
                        int ii = i % segU;
                        k += jitter * (Hash01(seed, ii, j) * 2f - 1f);
                    }
                    Vector3 p = center + Vector3.Scale(d, radii) * k;
                    Vector3 n = new Vector3(d.x / radii.x, d.y / radii.y, d.z / radii.z).normalized;
                    AddVertex(p, n, new Vector2((float)i / segU * 2f * Mathf.PI * radii.x, (float)j / segV * Mathf.PI * radii.y));
                }
            }
            int row = segU + 1;
            for (int j = 0; j < segV; j++)
            {
                for (int i = 0; i < segU; i++)
                {
                    int a = start + j * row + i, b = a + 1, c = a + row, d = c + 1;
                    AddTriOutward(t, a, b, d, a, d, c);
                }
            }
        }

        /// <summary>Gable roof over a w x d footprint (local x = width, z = depth, ridge along z).</summary>
        public void GableRoof(int slot, int gableSlot, Vector3 baseCenter, float w, float d, float rise, float overhang)
        {
            // roof planes pass through the wall tops (height 0 at x = +-w/2) and the ridge (height rise at x = 0)
            float gw = w * 0.5f;
            float k = rise / gw;
            float hw = gw + overhang, hd = d * 0.5f + overhang;
            float eaveY = -overhang * k;
            Vector3 b = baseCenter;
            Vector3 l0 = b + new Vector3(-hw, eaveY, -hd), l1 = b + new Vector3(-hw, eaveY, hd);
            Vector3 r0 = b + new Vector3(hw, eaveY, -hd), r1 = b + new Vector3(hw, eaveY, hd);
            Vector3 t0 = b + new Vector3(0, rise, -hd), t1 = b + new Vector3(0, rise, hd);
            Vector3 nl = new Vector3(-k, 1f, 0f).normalized;
            Vector3 nr = new Vector3(k, 1f, 0f).normalized;
            float slopeLen = Mathf.Sqrt(hw * hw + (rise - eaveY) * (rise - eaveY));
            Quad(slot, l0, t0, t1, l1, nl, new Vector2(0, 0), new Vector2(0, slopeLen), new Vector2(2 * hd, slopeLen), new Vector2(2 * hd, 0));
            Quad(slot, r0, r1, t1, t0, nr, new Vector2(0, 0), new Vector2(2 * hd, 0), new Vector2(2 * hd, slopeLen), new Vector2(0, slopeLen));
            // undersides of the roof (visible under the overhang)
            Quad(gableSlot, l0, l1, t1, t0, -nl);
            Quad(gableSlot, r0, t0, t1, r1, -nr);
            // gable walls
            Tri(gableSlot, b + new Vector3(-gw, 0, -d * 0.5f), b + new Vector3(gw, 0, -d * 0.5f), b + new Vector3(0, rise, -d * 0.5f), Vector3.back);
            Tri(gableSlot, b + new Vector3(-gw, 0, d * 0.5f), b + new Vector3(gw, 0, d * 0.5f), b + new Vector3(0, rise, d * 0.5f), Vector3.forward);
        }

        // ------------------------------------------------------------------ output

        public Mesh ToMesh(string name)
        {
            Mesh m = new Mesh();
            m.name = name;
            if (verts.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetUVs(0, uvs);
            m.subMeshCount = Mathf.Max(1, subs.Count);
            for (int i = 0; i < subs.Count; i++) m.SetTriangles(subs[i], i, false);
            m.RecalculateBounds();
            m.RecalculateTangents();
            return m;
        }

        public int SubmeshCount { get { return subs.Count; } }

        // ------------------------------------------------------------------ helpers

        public static float Hash01(int seed, int a, int b)
        {
            unchecked
            {
                uint h = (uint)seed * 374761393u + (uint)a * 668265263u + (uint)b * 2147483647u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }
    }
}
