using System.Collections.Generic;
using UnityEngine;

namespace Patr.Viewer
{
    /// <summary>
    /// Procedural ground vehicles. Military ones are what the Recon detector must find; civilian ones
    /// (cars, pickups, tractors) are distractors it must not confuse with them.
    /// Every vehicle is a single MeshRenderer (needed for exact bounding-box labels in the CV dataset).
    /// Local frame: +z = front, y = 0 on the ground.
    /// </summary>
    public static class Vehicles
    {
        public const int MilitaryKinds = 4;   // 0 rocket launcher, 1 radar, 2 covered cargo truck, 3 anti-aircraft gun truck
        public const int CivilianKinds = 3;   // 0 car, 1 pickup, 2 tractor

        static Material[] olive;
        static Material rubber, steel, glassDark, canvas, chrome;
        static readonly Dictionary<int, Material> paints = new Dictionary<int, Material>();

        static readonly Color[] CarColors =
        {
            new Color(0.85f, 0.85f, 0.83f), new Color(0.55f, 0.08f, 0.07f), new Color(0.12f, 0.2f, 0.42f),
            new Color(0.6f, 0.61f, 0.62f), new Color(0.08f, 0.08f, 0.09f), new Color(0.75f, 0.68f, 0.5f),
            new Color(0.25f, 0.35f, 0.22f), new Color(0.9f, 0.55f, 0.1f)
        };

        static void Init()
        {
            if (rubber != null) return;
            olive = new Material[]
            {
                Mats.Photo("green_metal_rust", new Color(0.95f, 1f, 0.8f), 2f, 0.3f),
                Mats.Photo("green_metal_rust", new Color(0.8f, 0.85f, 0.62f), 2f, 0.3f),
                Mats.Photo("green_metal_rust", new Color(1f, 0.95f, 0.75f), 2f, 0.25f)
            };
            rubber = Mats.Solid(new Color(0.05f, 0.05f, 0.05f), 0.2f);
            steel = Mats.Solid(new Color(0.62f, 0.64f, 0.66f), 0.45f, 0.7f);
            glassDark = Mats.Solid(new Color(0.03f, 0.04f, 0.05f), 0.9f);
            canvas = Mats.Solid(new Color(0.30f, 0.32f, 0.22f), 0.1f);
            chrome = Mats.Solid(new Color(0.8f, 0.8f, 0.8f), 0.8f, 0.9f);
        }

        static Material Paint(int colorIndex)
        {
            Material m;
            if (!paints.TryGetValue(colorIndex, out m))
            {
                m = Mats.Solid(CarColors[colorIndex % CarColors.Length], 0.75f, 0.2f);
                paints[colorIndex] = m;
            }
            return m;
        }

        static GameObject Make(Transform parent, string name, MeshBuilder mb, params Material[] mats)
        {
            GameObject g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.AddComponent<MeshFilter>().sharedMesh = mb.ToMesh(name);
            MeshRenderer r = g.AddComponent<MeshRenderer>();
            Material[] used = new Material[mb.SubmeshCount];
            for (int i = 0; i < used.Length; i++) used[i] = mats[Mathf.Min(i, mats.Length - 1)];
            r.sharedMaterials = used;
            return g;
        }

        // ---------------------------------------------------------------------------- military

        /// <summary>Military truck: 0 rocket-pod launcher, 1 radar, 2 canvas-covered cargo truck, 3 twin 23 mm anti-aircraft gun on the bed.</summary>
        public static GameObject Military(Transform parent, int kind, int paint = 0)
        {
            Init();
            bool launcher = kind == 0, radar = kind == 1, aaGun = kind == 3;
            MeshBuilder mb = new MeshBuilder();
            // slots: 0 olive, 1 rubber, 2 steel, 3 glass, 4 canvas
            mb.Box(0, new Vector3(0, 1.15f, -0.4f), new Vector3(2.3f, 0.35f, 7.6f));
            mb.Box(0, new Vector3(0, 2.0f, 2.35f), new Vector3(2.4f, 1.6f, 1.9f));
            mb.Box(0, new Vector3(0, 1.6f, 3.6f), new Vector3(2.2f, 0.85f, 0.8f));
            mb.Box(3, new Vector3(0, 2.35f, 3.31f), new Vector3(2.1f, 0.7f, 0.05f), Quaternion.Euler(-12f, 0, 0));
            mb.Box(3, new Vector3(1.21f, 2.35f, 2.5f), new Vector3(0.04f, 0.6f, 1.1f));
            mb.Box(3, new Vector3(-1.21f, 2.35f, 2.5f), new Vector3(0.04f, 0.6f, 1.1f));
            mb.Box(2, new Vector3(0, 1.45f, 4.02f), new Vector3(2.3f, 0.3f, 0.1f));
            float[] axles = { 2.7f, -1.4f, -3.0f };
            for (int a = 0; a < axles.Length; a++)
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3 c = new Vector3(s * 1.15f, 0.62f, axles[a]);
                    mb.Cylinder(1, c - new Vector3(0.24f, 0, 0), c + new Vector3(0.24f, 0, 0), 0.62f, 0.62f, 18);
                    mb.Cylinder(2, c + new Vector3(s * 0.24f, 0, 0), c + new Vector3(s * 0.26f, 0, 0), 0.3f, 0.3f, 10);
                }
            }
            if (launcher)
            {
                mb.Box(0, new Vector3(0, 1.6f, -1.6f), new Vector3(2.3f, 0.6f, 4.4f));
                mb.Cylinder(2, new Vector3(0, 1.9f, -1.2f), new Vector3(0, 2.15f, -1.2f), 0.9f, 0.9f, 16);
                Quaternion el = Quaternion.Euler(-22f, 0f, 0f);
                Vector3 podC = new Vector3(0, 2.75f, -1.8f);
                mb.Box(0, podC, new Vector3(2.0f, 1.1f, 4.6f), el);
                for (int r = 0; r < 2; r++)
                    for (int c = 0; c < 4; c++)
                    {
                        Vector3 o = el * new Vector3(-0.72f + c * 0.48f, -0.25f + r * 0.5f, 2.31f);
                        mb.Cylinder(1, podC + o, podC + o + el * new Vector3(0, 0, 0.02f), 0.17f, 0.17f, 10);
                    }
            }
            else if (radar)
            {
                mb.Box(0, new Vector3(0, 2.3f, -1.6f), new Vector3(2.4f, 2.0f, 4.4f));
                mb.Cylinder(2, new Vector3(0, 3.3f, -2.4f), new Vector3(0, 4.2f, -2.4f), 0.15f, 0.12f, 10);
                mb.Box(0, new Vector3(0, 5.1f, -2.4f), new Vector3(3.4f, 1.8f, 0.25f), Quaternion.Euler(-15f, 30f, 0f));
                mb.Box(1, new Vector3(0, 5.1f, -2.27f), new Vector3(3.2f, 1.6f, 0.05f), Quaternion.Euler(-15f, 30f, 0f));
            }
            else if (aaGun)
            {
                // flat bed with low drop sides, the gun on its turntable, barrels raised towards the sky
                mb.Box(0, new Vector3(0, 1.42f, -1.6f), new Vector3(2.4f, 0.2f, 4.4f));
                mb.Box(0, new Vector3(1.17f, 1.72f, -1.6f), new Vector3(0.06f, 0.4f, 4.4f));
                mb.Box(0, new Vector3(-1.17f, 1.72f, -1.6f), new Vector3(0.06f, 0.4f, 4.4f));
                mb.Cylinder(2, new Vector3(0, 1.52f, -1.7f), new Vector3(0, 1.72f, -1.7f), 0.85f, 0.85f, 18);
                mb.Box(0, new Vector3(0, 2.05f, -1.7f), new Vector3(0.9f, 0.7f, 1.1f));
                Quaternion el = Quaternion.Euler(-38f, 0f, 0f);
                Vector3 trunnion = new Vector3(0, 2.3f, -1.6f);
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3 o = new Vector3(s * 0.2f, 0f, 0f);
                    mb.Box(2, trunnion + o + el * new Vector3(0, 0, 0.35f), new Vector3(0.16f, 0.2f, 1.1f), el);
                    mb.Cylinder(2, trunnion + o + el * new Vector3(0, 0, 0.8f), trunnion + o + el * new Vector3(0, 0, 2.7f), 0.038f, 0.034f, 8);
                    mb.Cylinder(2, trunnion + o + el * new Vector3(0, 0, 2.7f), trunnion + o + el * new Vector3(0, 0, 2.95f), 0.06f, 0.05f, 8);
                    mb.Box(0, new Vector3(s * 0.72f, 2.0f, -1.7f), new Vector3(0.4f, 0.5f, 0.55f));     // ammunition boxes
                }
                mb.Box(1, new Vector3(0, 1.95f, -2.55f), new Vector3(0.5f, 0.12f, 0.45f));               // gunner's seat
                mb.Box(1, new Vector3(0, 2.3f, -2.8f), new Vector3(0.5f, 0.6f, 0.08f));
            }
            else
            {
                mb.Box(0, new Vector3(0, 1.75f, -1.6f), new Vector3(2.4f, 0.9f, 4.4f));
                mb.Cylinder(4, new Vector3(0, 2.2f, -3.8f), new Vector3(0, 2.2f, 0.6f), 1.2f, 1.2f, 16, true, true);
            }
            return Make(parent, launcher ? "Launcher" : radar ? "Radar" : aaGun ? "AA gun" : "Truck", mb,
                olive[Mathf.Abs(paint) % olive.Length], rubber, steel, glassDark, canvas);
        }

        // ---------------------------------------------------------------------------- civilian

        /// <summary>Civilian vehicle: 0 car, 1 pickup, 2 farm tractor. color picks the paint.</summary>
        public static GameObject Civilian(Transform parent, int kind, int color)
        {
            Init();
            MeshBuilder mb = new MeshBuilder();
            // slots: 0 paint, 1 rubber, 2 steel/chrome, 3 glass
            string name;
            if (kind == 2)
            {
                name = "Tractor";
                mb.Box(0, new Vector3(0, 1.25f, 0.9f), new Vector3(1.1f, 0.9f, 2.2f));            // engine hood
                mb.Box(0, new Vector3(0, 1.05f, -0.6f), new Vector3(1.2f, 0.6f, 1.2f));
                mb.Box(3, new Vector3(0, 2.2f, -0.6f), new Vector3(1.3f, 1.3f, 1.3f));            // glass cab
                mb.Box(0, new Vector3(0, 2.92f, -0.6f), new Vector3(1.45f, 0.1f, 1.45f));         // cab roof
                mb.Cylinder(2, new Vector3(0.35f, 1.7f, 1.6f), new Vector3(0.35f, 2.6f, 1.6f), 0.06f, 0.06f, 8);
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3 rear = new Vector3(s * 0.95f, 0.85f, -0.7f), front = new Vector3(s * 0.8f, 0.5f, 1.4f);
                    mb.Cylinder(1, rear - new Vector3(0.25f, 0, 0), rear + new Vector3(0.25f, 0, 0), 0.85f, 0.85f, 18);
                    mb.Cylinder(1, front - new Vector3(0.15f, 0, 0), front + new Vector3(0.15f, 0, 0), 0.5f, 0.5f, 14);
                }
            }
            else
            {
                bool pickup = kind == 1;
                name = pickup ? "Pickup" : "Car";
                float L = pickup ? 5.3f : 4.4f, W = pickup ? 1.9f : 1.78f;
                mb.Box(0, new Vector3(0, 0.62f, 0), new Vector3(W, 0.6f, L));                      // lower body
                if (pickup)
                {
                    mb.Box(0, new Vector3(0, 1.25f, 0.55f), new Vector3(W - 0.08f, 0.7f, 1.7f));   // cab
                    mb.Box(3, new Vector3(0, 1.3f, 1.42f), new Vector3(W - 0.2f, 0.55f, 0.05f), Quaternion.Euler(-25f, 0, 0));
                    mb.Box(0, new Vector3(0, 1.1f, -1.55f), new Vector3(W, 0.4f, 2.1f));           // bed sides
                }
                else
                {
                    mb.Box(0, new Vector3(0, 1.2f, -0.25f), new Vector3(W - 0.12f, 0.6f, 2.3f));   // cabin
                    mb.Box(3, new Vector3(0, 1.22f, 0.98f), new Vector3(W - 0.25f, 0.5f, 0.05f), Quaternion.Euler(-35f, 0, 0));
                    mb.Box(3, new Vector3(0, 1.22f, -1.45f), new Vector3(W - 0.25f, 0.45f, 0.05f), Quaternion.Euler(30f, 0, 0));
                }
                mb.Box(3, new Vector3(W * 0.5f - 0.04f, 1.22f, pickup ? 0.55f : -0.25f), new Vector3(0.04f, 0.45f, pickup ? 1.3f : 1.9f));
                mb.Box(3, new Vector3(-W * 0.5f + 0.04f, 1.22f, pickup ? 0.55f : -0.25f), new Vector3(0.04f, 0.45f, pickup ? 1.3f : 1.9f));
                mb.Box(2, new Vector3(0, 0.55f, L * 0.5f + 0.02f), new Vector3(W - 0.1f, 0.18f, 0.05f));
                float ax = L * 0.32f;
                for (int s = -1; s <= 1; s += 2)
                    for (int a = -1; a <= 1; a += 2)
                    {
                        Vector3 c = new Vector3(s * (W * 0.5f - 0.1f), 0.34f, a * ax);
                        mb.Cylinder(1, c - new Vector3(0.12f, 0, 0), c + new Vector3(0.12f, 0, 0), 0.34f, 0.34f, 14);
                    }
            }
            return Make(parent, name, mb, Paint(color), rubber, chrome, glassDark);
        }

        public static int CarColorCount { get { return CarColors.Length; } }
    }
}
