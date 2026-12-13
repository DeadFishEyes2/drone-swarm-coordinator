using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using UnityEngine;
using Patr.Core;

namespace Patr.Viewer
{
    [Serializable] public class CvDetection { public int cls; public string name; public float conf, x1, y1, x2, y2; }
    [Serializable] public class CvResult { public CvDetection[] detections; public float ms; }

    /// <summary>Client for Tools/CV/cv_server.py (localhost HTTP, JSON).</summary>
    public sealed class CvClient
    {
        public string Url = "http://127.0.0.1:8765";
        public bool Online { get; private set; }

        public bool CheckHealth(int timeoutMs = 600)
        {
            try
            {
                HttpWebRequest req = WebRequest.CreateHttp(Url + "/health");
                req.Proxy = null;
                req.Timeout = timeoutMs;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    Online = resp.StatusCode == HttpStatusCode.OK;
            }
            catch (Exception) { Online = false; }
            return Online;
        }

        public CvResult Detect(byte[] image, int timeoutMs = 8000)
        {
            HttpWebRequest req = WebRequest.CreateHttp(Url + "/detect");
            req.Proxy = null;
            req.Method = "POST";
            req.ContentType = "image/jpeg";
            req.Timeout = timeoutMs;
            req.ContentLength = image.Length;
            using (Stream s = req.GetRequestStream()) s.Write(image, 0, image.Length);
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader r = new StreamReader(resp.GetResponseStream()))
                return JsonUtility.FromJson<CvResult>(r.ReadToEnd());
        }

        public void MarkOffline() { Online = false; }
    }

    /// <summary>What the server saw in one Recon image set.</summary>
    public sealed class ShotRecord
    {
        public ReconShot Shot;
        public Texture2D Image;
        public List<GtBox> Truth;
        public CvDetection[] Detections;
        public Vector2[] Zone;          // the cued target area projected into the frame (pixels)
        public double Score;            // confidence the target is in this image set
        public int FalseAlarms;         // military detections outside the cued target area
        public bool Simulated;          // true when the CV server was not available
        public float Ms;
    }

    /// <summary>
    /// Server-side Recon detector backed by real computer vision: renders the frame the Recon drone
    /// uploaded (same viewpoint, zoom and pointing error) and sends it to the YOLO server.
    /// The image set's score is the highest military-vehicle confidence inside the cued target area
    /// (the only thing the server knows is where the target is suspected, not the ground truth);
    /// military detections elsewhere are counted as false alarms.
    /// Without the server it falls back to the calibrated StatisticalDetector and draws its boxes.
    /// </summary>
    public sealed class CvDetector : IReconDetector
    {
        public const int Px = 640;
        public const float ZoneRadius = 45f;   // m, cued target area around the suspected position

        readonly World world;
        readonly ReconImager imager;
        public readonly CvClient Client = new CvClient();
        readonly StatisticalDetector fallback = new StatisticalDetector();
        readonly Dictionary<string, ShotRecord> cache = new Dictionary<string, ShotRecord>();

        public CvDetector(World w, ReconImager im)
        {
            world = w;
            imager = im;
            Client.CheckHealth();
        }

        public string Name { get { return Client.Online ? "YOLO detector (CV server)" : "statistical (CV server offline)"; } }

        public ShotRecord Record(ReconShot s)
        {
            ShotRecord r;
            return cache.TryGetValue(s.Key, out r) ? r : null;
        }

        /// <summary>Forget cached analyses (e.g. after starting the CV server).</summary>
        public void Clear()
        {
            foreach (ShotRecord r in cache.Values) if (r.Image != null) UnityEngine.Object.Destroy(r.Image);
            cache.Clear();
        }

        public double Score(ReconShot s)
        {
            ShotRecord rec;
            if (cache.TryGetValue(s.Key, out rec)) return rec.Score;
            if (cache.Count > 120) Clear();
            rec = Analyse(s);
            cache[s.Key] = rec;
            return rec.Score;
        }

        public ShotRecord Analyse(ReconShot s)
        {
            ShotRecord rec = new ShotRecord();
            rec.Shot = s;
            Vector3 camPos = world.Target + new Vector3((float)s.X, (float)s.Y, (float)s.Z);
            camPos.y = Mathf.Max(camPos.y, world.Ground(camPos.x, camPos.z) + 15f);
            imager.Aim(camPos, world.Target + Vector3.up * 1.5f, (float)s.PanErrDeg, (float)s.TiltErrDeg, (float)s.HfovDeg);
#if UNITY_EDITOR
            // the frame must show real materials, not placeholders for shader variants still compiling
            bool async = UnityEditor.ShaderUtil.allowAsyncCompilation;
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
            rec.Image = imager.Render(Px);
            UnityEditor.ShaderUtil.allowAsyncCompilation = async;
#else
            rec.Image = imager.Render(Px);
#endif
            rec.Truth = imager.Boxes(world.TargetRenderers, world.CivilianRenderers, Px, 0.3f, 3f);
            rec.Zone = ProjectZone();

            CvResult res = null;
            if (Client.Online)
            {
                try { res = Client.Detect(rec.Image.EncodeToJPG(92)); }
                catch (Exception e) { Debug.LogWarning("CV server stopped answering (" + e.Message + "); using the statistical detector."); Client.MarkOffline(); }
            }

            if (res != null)
            {
                rec.Detections = res.detections ?? new CvDetection[0];
                rec.Ms = res.ms;
            }
            else
            {
                // simulated detector: confidence from the calibrated model, boxes from the ground truth
                rec.Simulated = true;
                double q = fallback.Score(s);
                List<CvDetection> sim = new List<CvDetection>();
                foreach (GtBox g in rec.Truth)
                {
                    if (g.Cls != 0) continue;
                    CvDetection d = new CvDetection();
                    d.cls = 0; d.name = "military_vehicle";
                    d.conf = (float)(q * Mathf.Lerp(0.85f, 1f, g.Visible));
                    d.x1 = g.Px.xMin; d.y1 = g.Px.yMin; d.x2 = g.Px.xMax; d.y2 = g.Px.yMax;
                    sim.Add(d);
                }
                rec.Detections = sim.ToArray();
            }

            double best = 0;
            foreach (CvDetection d in rec.Detections)
            {
                if (d.cls != 0) continue;
                Vector2 c = new Vector2((d.x1 + d.x2) * 0.5f, (d.y1 + d.y2) * 0.5f);
                if (rec.Zone != null && InPolygon(c, rec.Zone)) best = Math.Max(best, d.conf);
                else if (d.conf >= 0.25f) rec.FalseAlarms++;
            }
            rec.Score = best;
            return rec;
        }

        /// <summary>The cued target area (circle of ZoneRadius around the suspected position) in pixels.</summary>
        Vector2[] ProjectZone()
        {
            Camera cam = imager.Camera;
            Vector2[] poly = new Vector2[24];
            for (int i = 0; i < poly.Length; i++)
            {
                float a = i * Mathf.PI * 2f / poly.Length;
                float x = world.Target.x + Mathf.Sin(a) * ZoneRadius, z = world.Target.z + Mathf.Cos(a) * ZoneRadius;
                Vector3 v = cam.WorldToViewportPoint(new Vector3(x, world.Ground(x, z) + 1f, z));
                if (v.z <= 0f) return null;
                poly[i] = new Vector2(v.x * Px, (1f - v.y) * Px);
            }
            return poly;
        }

        static bool InPolygon(Vector2 p, Vector2[] poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                if (((poly[i].y > p.y) != (poly[j].y > p.y)) &&
                    (p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x))
                    inside = !inside;
            }
            return inside;
        }
    }
}
