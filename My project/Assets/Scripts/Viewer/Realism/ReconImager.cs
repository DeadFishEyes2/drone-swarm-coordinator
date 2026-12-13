using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Patr.Viewer
{
    /// <summary>A ground-truth box in pixel coordinates (origin top-left), used for labels and scoring.</summary>
    public struct GtBox
    {
        public int Cls;              // 0 military vehicle, 1 civilian vehicle
        public Rect Px;              // clipped to the frame
        public float Visible;        // fraction of the box inside the frame
        public Renderer Renderer;
    }

    /// <summary>
    /// The Recon gimbal camera: renders the square EO frame a Recon image set contains, with the same
    /// lighting and post-processing as the main view, and computes exact bounding boxes of vehicles from
    /// their meshes. Overlays (drones, channel beams, markers) live on OverlayLayer and are not seen by it.
    /// </summary>
    public sealed class ReconImager
    {
        public const int OverlayLayer = 30;

        readonly Camera cam;
        RenderTexture rt;
        int rtSize;
        static readonly Dictionary<Mesh, Vector3[]> vertexCache = new Dictionary<Mesh, Vector3[]>();

        public Camera Camera { get { return cam; } }

        public ReconImager()
        {
            GameObject g = new GameObject("Recon EO camera");
            cam = g.AddComponent<Camera>();
            cam.enabled = false;
            cam.allowHDR = true;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 8000f;
            cam.cullingMask = ~(1 << OverlayLayer);
            UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
            if (data != null)
            {
                data.renderPostProcessing = true;
                data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                data.antialiasingQuality = AntialiasingQuality.High;
                data.renderShadows = true;
            }
        }

        public static void SetLayerRecursive(GameObject g, int layer)
        {
            g.layer = layer;
            foreach (Transform t in g.transform) SetLayerRecursive(t.gameObject, layer);
        }

        /// <summary>Points the camera from camPos at lookAt, then applies the gimbal error (degrees).</summary>
        public void Aim(Vector3 camPos, Vector3 lookAt, float panErrDeg, float tiltErrDeg, float hfovDeg)
        {
            cam.transform.position = camPos;
            cam.transform.rotation = Quaternion.LookRotation(lookAt - camPos) * Quaternion.Euler(tiltErrDeg, panErrDeg, 0f);
            cam.fieldOfView = hfovDeg;   // square frame: vertical = horizontal field of view
            cam.aspect = 1f;
        }

        /// <summary>Renders the current view into a new square Texture2D (RGB24).</summary>
        public Texture2D Render(int px)
        {
            if (rt == null || rtSize != px)
            {
                if (rt != null) rt.Release();
                rt = new RenderTexture(px, px, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                rt.antiAliasing = 4;
                rtSize = px;
            }
            cam.targetTexture = rt;
            InstancedTrees trees = Object.FindObjectOfType<InstancedTrees>();
            if (trees != null) trees.Submit(cam.transform.position, cam);
            cam.Render();
            cam.targetTexture = null;
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            Texture2D tex = new Texture2D(px, px, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, px, px), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            return tex;
        }

        /// <summary>Exact pixel box of a renderer's mesh in the current view (false if not in the frame).</summary>
        public bool Box(Renderer r, int px, out Rect clipped, out float visible)
        {
            clipped = new Rect(); visible = 0f;
            if (r == null || !r.gameObject.activeInHierarchy) return false;
            MeshFilter mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return false;
            Vector3[] verts;
            if (!vertexCache.TryGetValue(mf.sharedMesh, out verts)) { verts = mf.sharedMesh.vertices; vertexCache[mf.sharedMesh] = verts; }
            Transform t = r.transform;
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 v = cam.WorldToViewportPoint(t.TransformPoint(verts[i]));
                if (v.z <= 0f) return false;
                if (v.x < x0) x0 = v.x; if (v.x > x1) x1 = v.x;
                if (v.y < y0) y0 = v.y; if (v.y > y1) y1 = v.y;
            }
            // viewport (origin bottom-left) -> pixels (origin top-left)
            float fx0 = x0 * px, fx1 = x1 * px, fy0 = (1f - y1) * px, fy1 = (1f - y0) * px;
            float full = Mathf.Max(1e-3f, (fx1 - fx0) * (fy1 - fy0));
            float cx0 = Mathf.Clamp(fx0, 0, px), cx1 = Mathf.Clamp(fx1, 0, px), cy0 = Mathf.Clamp(fy0, 0, px), cy1 = Mathf.Clamp(fy1, 0, px);
            float area = Mathf.Max(0f, cx1 - cx0) * Mathf.Max(0f, cy1 - cy0);
            visible = area / full;
            clipped = Rect.MinMaxRect(cx0, cy0, cx1, cy1);
            return area > 0f;
        }

        public List<GtBox> Boxes(IList<Renderer> military, IList<Renderer> civilian, int px, float minVisible, float minSidePx)
        {
            List<GtBox> list = new List<GtBox>();
            AddBoxes(list, military, 0, px, minVisible, minSidePx);
            AddBoxes(list, civilian, 1, px, minVisible, minSidePx);
            return list;
        }

        void AddBoxes(List<GtBox> list, IList<Renderer> rs, int cls, int px, float minVisible, float minSidePx)
        {
            if (rs == null) return;
            for (int i = 0; i < rs.Count; i++)
            {
                Rect b; float vis;
                if (!Box(rs[i], px, out b, out vis)) continue;
                if (vis < minVisible || b.width < minSidePx || b.height < minSidePx) continue;
                GtBox g = new GtBox();
                g.Cls = cls; g.Px = b; g.Visible = vis; g.Renderer = rs[i];
                list.Add(g);
            }
        }

        public static float IoU(Rect a, Rect b)
        {
            float ix = Mathf.Max(0f, Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin));
            float iy = Mathf.Max(0f, Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin));
            float inter = ix * iy;
            float uni = a.width * a.height + b.width * b.height - inter;
            return uni <= 0f ? 0f : inter / uni;
        }
    }
}
