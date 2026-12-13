using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace Patr.Viewer
{
    /// <summary>
    /// Synthetic training data for the Recon detector, rendered by the simulator itself and labelled
    /// automatically (exact boxes from the vehicle meshes), in YOLO format:
    ///   images/{train,val}/*.jpg, labels/{train,val}/*.txt ("class cx cy w h", normalised), data.yaml
    /// Classes: 0 military_vehicle, 1 civilian_vehicle.
    /// Mix: 30% the real enemy position from Recon-like viewpoints, 60% random groups of military vehicles
    /// (trucks, launchers, radars, tanks), civilian vehicles and soldiers (unlabelled clutter) on open ground
    /// across the map, 10% negatives (civilian only or empty).
    /// Domain randomisation: slant range, look-down angle, azimuth, zoom, pointing, sun and haze.
    /// </summary>
    public static class DatasetGenerator
    {
        public const int Px = 640;

        public static IEnumerator Generate(World w, ReconImager im, string dir, int count, int seed)
        {
            foreach (string sub in new[] { "images/train", "images/val", "labels/train", "labels/val" })
                Directory.CreateDirectory(Path.Combine(dir, sub));

            System.Random rng = new System.Random(seed);
            Transform poolRoot = new GameObject("Dataset vehicles").transform;
            List<GameObject> milPool = new List<GameObject>(), civPool = new List<GameObject>();
            for (int i = 0; i < 10; i++) milPool.Add(Vehicles.Military(poolRoot, i % Vehicles.MilitaryKinds, i / Vehicles.MilitaryKinds));
            for (int i = 0; i < 8; i++) civPool.Add(Vehicles.Civilian(poolRoot, i < 4 ? 0 : i < 6 ? 1 : 2, i * 3));
            // tanks (labelled military) and soldiers (unlabelled clutter the detector must ignore)
            List<GameObject> crowd = new List<GameObject>();
            if (MilitaryAssets.Available)
            {
                for (int i = 0; i < 6; i++)
                {
                    GameObject t = MilitaryAssets.Spawn(poolRoot, "Tank", "tank", null, Vector3.zero, 0f, MilitaryAssets.Pbr("tank", new Color(0.8f, 0.82f, 0.78f)));
                    if (t != null) milPool.Add(t);
                }
                string[] poses = { "stand_ready", "idle", "walk_03", "stand_aim", "kneel_aim", "prone_aim", "walk_08", "idle" };
                Material gun = Mats.Solid(new Color(0.06f, 0.06f, 0.055f), 0.35f, 0.4f);
                foreach (string pose in poses)
                {
                    GameObject s = MilitaryAssets.Spawn(poolRoot, "Soldier", "soldier", pose, Vector3.zero, 0f, MilitaryAssets.Pbr("soldier"), gun);
                    if (s != null) crowd.Add(s);
                }
            }
            float baseSun = Atmosphere.Sun != null ? Atmosphere.Sun.intensity : 2f;
            float baseFog = RenderSettings.fogDensity;
            int boxesMil = 0, boxesCiv = 0, empty = 0;

            for (int n = 0; n < count; n++)
            {
                foreach (GameObject g in milPool) g.SetActive(false);
                foreach (GameObject g in civPool) g.SetActive(false);
                foreach (GameObject g in crowd) g.SetActive(false);

                double mode = rng.NextDouble();
                Vector3 center;
                if (mode < 0.3)
                {
                    center = w.Target;
                }
                else
                {
                    center = RandomOpenPoint(w, rng);
                    int nm = mode < 0.9 ? 1 + rng.Next(4) : 0;
                    int nc = rng.Next(mode < 0.9 ? 3 : 4);
                    float radius = 8f + (float)rng.NextDouble() * 35f;
                    List<Vector3> placed = new List<Vector3>();
                    Place(w, rng, milPool, nm, center, radius, placed);
                    Place(w, rng, civPool, nc, center, radius, placed);
                    Place(w, rng, crowd, rng.Next(4), center, radius, placed, 3f);
                }

                // Recon-like camera
                float slant = 150f + (float)rng.NextDouble() * 600f;
                float elev = (15f + (float)rng.NextDouble() * 65f) * Mathf.Deg2Rad;
                float az = (float)rng.NextDouble() * Mathf.PI * 2f;
                float hfov = 8f + (float)rng.NextDouble() * 16f;
                Vector3 pos = center + new Vector3(Mathf.Cos(elev) * Mathf.Sin(az), Mathf.Sin(elev), Mathf.Cos(elev) * Mathf.Cos(az)) * slant;
                pos.y = Mathf.Max(pos.y, w.Ground(pos.x, pos.z) + 25f);
                float foot = 2f * slant * Mathf.Tan(hfov * 0.5f * Mathf.Deg2Rad);
                Vector3 look = center + new Vector3(((float)rng.NextDouble() - 0.5f) * 0.6f * foot, 1.5f, ((float)rng.NextDouble() - 0.5f) * 0.6f * foot);
                im.Aim(pos, look, Gauss(rng) * 0.7f, Gauss(rng) * 0.7f, hfov);

                // lighting / haze jitter
                if (Atmosphere.Sun != null) Atmosphere.Sun.intensity = baseSun * (0.75f + (float)rng.NextDouble() * 0.5f);
                RenderSettings.fogDensity = baseFog * (0.5f + (float)rng.NextDouble() * 1.5f);

                Texture2D tex = im.Render(Px);
                List<Renderer> mil = new List<Renderer>(w.TargetRenderers), civ = new List<Renderer>(w.CivilianRenderers);
                foreach (GameObject g in milPool) if (g.activeSelf) mil.Add(g.GetComponent<Renderer>());
                foreach (GameObject g in civPool) if (g.activeSelf) civ.Add(g.GetComponent<Renderer>());
                List<GtBox> boxes = im.Boxes(mil, civ, Px, 0.4f, 4f);

                bool val = n % 7 == 0;
                string name = "patr_" + n.ToString("D5");
                File.WriteAllBytes(Path.Combine(dir, "images/" + (val ? "val" : "train") + "/" + name + ".jpg"), tex.EncodeToJPG(92));
                StringBuilder sb = new StringBuilder();
                foreach (GtBox b in boxes)
                {
                    sb.Append(b.Cls).Append(' ')
                      .Append(F(b.Px.center.x / Px)).Append(' ').Append(F(b.Px.center.y / Px)).Append(' ')
                      .Append(F(b.Px.width / Px)).Append(' ').Append(F(b.Px.height / Px)).Append('\n');
                    if (b.Cls == 0) boxesMil++; else boxesCiv++;
                }
                if (boxes.Count == 0) empty++;
                File.WriteAllText(Path.Combine(dir, "labels/" + (val ? "val" : "train") + "/" + name + ".txt"), sb.ToString());
                Object.Destroy(tex);
                if (n % 5 == 4) yield return null;
            }

            if (Atmosphere.Sun != null) Atmosphere.Sun.intensity = baseSun;
            RenderSettings.fogDensity = baseFog;
            Object.Destroy(poolRoot.gameObject);

            File.WriteAllText(Path.Combine(dir, "data.yaml"),
                "# PATR synthetic Recon dataset, generated by the Unity simulator (DatasetGenerator.cs)\n" +
                "path: " + dir.Replace('\\', '/') + "\n" +
                "train: images/train\nval: images/val\n" +
                "names:\n  0: military_vehicle\n  1: civilian_vehicle\n");
            Debug.Log("PATR dataset: " + count + " images, " + boxesMil + " military boxes, " + boxesCiv +
                      " civilian boxes, " + empty + " images without vehicles -> " + dir);
        }

        static Vector3 RandomOpenPoint(World w, System.Random rng)
        {
            for (int tries = 0; tries < 200; tries++)
            {
                float x = -1500f + (float)rng.NextDouble() * 3000f, z = -1150f + (float)rng.NextDouble() * 3000f;
                if (!WorldBuilder.IsOpenGround(x, z)) continue;
                if (x * x + z * z < 150f * 150f) continue;                                   // keep away from the GCS
                if (Vector2.Distance(new Vector2(x, z), new Vector2(w.Target.x, w.Target.z)) < 200f) continue;
                return new Vector3(x, w.Ground(x, z), z);
            }
            return w.Target + new Vector3(400f, 0f, -300f);
        }

        static void Place(World w, System.Random rng, List<GameObject> pool, int count, Vector3 center, float radius, List<Vector3> placed,
                          float spacing = 10f)
        {
            int used = 0;
            List<int> order = new List<int>();
            for (int i = 0; i < pool.Count; i++) order.Insert(rng.Next(order.Count + 1), i);
            foreach (int i in order)
            {
                if (used >= count) break;
                for (int tries = 0; tries < 30; tries++)
                {
                    float a = (float)rng.NextDouble() * Mathf.PI * 2f, r = Mathf.Sqrt((float)rng.NextDouble()) * radius;
                    Vector3 p = center + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                    bool clear = true;
                    foreach (Vector3 q in placed) if ((q - p).sqrMagnitude < spacing * spacing) { clear = false; break; }
                    if (!clear) continue;
                    p.y = w.Ground(p.x, p.z) - 0.03f;
                    GameObject g = pool[i];
                    g.SetActive(true);
                    g.transform.position = p;
                    g.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                    placed.Add(p);
                    used++;
                    break;
                }
            }
        }

        static string F(float v) { return v.ToString("F6", CultureInfo.InvariantCulture); }

        static float Gauss(System.Random rng)
        {
            double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble();
            return (float)(System.Math.Sqrt(-2.0 * System.Math.Log(u1)) * System.Math.Cos(2.0 * System.Math.PI * u2));
        }
    }
}
