using System.Collections.Generic;
using UnityEngine;
using Patr.Core;

namespace Patr.Viewer
{
    /// <summary>A drone's scene objects: root (positioned by the viewer), model (scaled), spinning rotors.</summary>
    public sealed class DroneRig
    {
        public GameObject Root;
        public Transform Model;              // child of Root; its localScale is the display scale
        public readonly List<Transform> Blades = new List<Transform>();   // visible when the rotor turns slowly
        public readonly List<Renderer> Discs = new List<Renderer>();      // motion-blur discs, visible when spinning
        public readonly List<Vector3> SpinAxis = new List<Vector3>();
        public readonly List<float> SpinDir = new List<float>();
        public readonly List<Renderer> Strobes = new List<Renderer>();
        public readonly List<Renderer> AllRenderers = new List<Renderer>();
        public bool FixedWing;
        public float Span;                   // metres, real size
        public Vector3 FpvMount;             // local position of the nose camera
        public float FpvTilt;                // degrees of camera up-tilt (FPV quads fly nose-down)
    }

    /// <summary>
    /// Procedural, real-scale drone models for every type in the project document:
    /// Recon (fixed-wing twin-boom), Kamikaze (10" FPV with RPG-type warhead), Bomber (heavy hexacopter),
    /// Interceptor (streamlined fast quad), Logistics (heavy-lift quad with cargo pod),
    /// Relay (hexacopter with antenna mast), Decoy (small delta wing).
    /// A prefab in Resources/PatrRealism/Drones/&lt;Type&gt; replaces the procedural model if present.
    /// </summary>
    public static class DroneModels
    {
        // material slots
        const int Body = 0, Carbon = 1, Metal = 2, Accent = 3, Glass = 4, Rubber = 5;

        static Material mCarbon, mMetal, mGlass, mRubber, mDisc, mRed, mGreen, mWhite;
        static readonly Dictionary<DroneType, Material> bodyMats = new Dictionary<DroneType, Material>();
        static readonly Dictionary<DroneType, Material> accentMats = new Dictionary<DroneType, Material>();

        static void InitMaterials()
        {
            if (mCarbon != null) return;
            mCarbon = Mats.Solid(new Color(0.06f, 0.06f, 0.065f), 0.55f);
            mMetal = Mats.Solid(new Color(0.55f, 0.56f, 0.58f), 0.65f, 0.85f);
            mGlass = Mats.Solid(new Color(0.02f, 0.025f, 0.03f), 0.92f);
            mRubber = Mats.Solid(new Color(0.04f, 0.04f, 0.04f), 0.25f);
            mDisc = Mats.Transparent(new Color(0.05f, 0.05f, 0.05f, 0.22f), 0.4f);
            mRed = Mats.Emissive(new Color(1f, 0.08f, 0.05f), 6f);
            mGreen = Mats.Emissive(new Color(0.1f, 1f, 0.2f), 6f);
            mWhite = Mats.Emissive(new Color(1f, 1f, 1f), 10f);

            bodyMats[DroneType.Kamikaze] = Mats.Solid(new Color(0.09f, 0.09f, 0.1f), 0.45f);
            accentMats[DroneType.Kamikaze] = Mats.Photo("green_metal_rust", new Color(0.55f, 0.58f, 0.42f), 0.5f, 0.35f);
            bodyMats[DroneType.Recon] = Mats.Solid(new Color(0.60f, 0.62f, 0.63f), 0.35f);
            accentMats[DroneType.Recon] = Mats.Solid(new Color(0.30f, 0.32f, 0.33f), 0.35f);
            bodyMats[DroneType.Relay] = Mats.Solid(new Color(0.24f, 0.27f, 0.19f), 0.3f);
            accentMats[DroneType.Relay] = Mats.Solid(new Color(0.12f, 0.12f, 0.12f), 0.4f);
            bodyMats[DroneType.Logistics] = Mats.Solid(new Color(0.27f, 0.29f, 0.21f), 0.3f);
            accentMats[DroneType.Logistics] = Mats.Solid(new Color(0.45f, 0.40f, 0.28f), 0.2f);
            bodyMats[DroneType.Bomber] = Mats.Solid(new Color(0.11f, 0.12f, 0.11f), 0.35f);
            accentMats[DroneType.Bomber] = Mats.Solid(new Color(0.32f, 0.34f, 0.24f), 0.3f);
            bodyMats[DroneType.Interceptor] = Mats.Solid(new Color(0.42f, 0.45f, 0.48f), 0.55f);
            accentMats[DroneType.Interceptor] = Mats.Solid(new Color(0.75f, 0.32f, 0.08f), 0.5f);
            bodyMats[DroneType.Decoy] = Mats.Solid(new Color(0.78f, 0.78f, 0.74f), 0.25f);
            accentMats[DroneType.Decoy] = Mats.Solid(new Color(0.35f, 0.36f, 0.32f), 0.3f);
        }

        /// <summary>
        /// blender = use the low-poly models from Tools/Blender/make_models.py (Resources/Models/*.fbx;
        /// parts named Body* are tinted, Rotor* spin about local Y, RotorFwd* about local Z) instead of the
        /// detailed procedural ones. yawOffset fixes their heading if they appear to fly sideways.
        /// </summary>
        public static DroneRig Create(DroneType type, Transform parent, string name, bool blender = false, float yawOffset = 0f)
        {
            InitMaterials();
            DroneRig rig = new DroneRig();
            rig.Root = new GameObject(name);
            rig.Root.transform.SetParent(parent, false);
            GameObject model = new GameObject("Model");
            model.transform.SetParent(rig.Root.transform, false);
            rig.Model = model.transform;

            if (blender && BuildBlender(rig, type, yawOffset)) return rig;

            GameObject prefab = Resources.Load<GameObject>("PatrRealism/Drones/" + type);
            if (prefab != null)
            {
                GameObject inst = Object.Instantiate(prefab, rig.Model, false);
                inst.name = "Custom " + type;
                Bounds b = new Bounds(inst.transform.position, Vector3.zero);
                foreach (Renderer r in inst.GetComponentsInChildren<Renderer>()) { b.Encapsulate(r.bounds); rig.AllRenderers.Add(r); }
                rig.Span = Mathf.Max(0.3f, Mathf.Max(b.size.x, b.size.z));
                rig.FixedWing = type == DroneType.Recon || type == DroneType.Decoy;
                rig.FpvMount = new Vector3(0f, 0f, rig.Span * 0.4f);
                return rig;
            }

            switch (type)
            {
                case DroneType.Kamikaze: BuildFpv(rig, type); break;
                case DroneType.Recon: BuildFixedWing(rig, type); break;
                case DroneType.Relay: BuildMultirotor(rig, type, 6, 0.62f, 0.21f, true, false, false); break;
                case DroneType.Logistics: BuildMultirotor(rig, type, 4, 0.82f, 0.33f, false, true, false); break;
                case DroneType.Bomber: BuildMultirotor(rig, type, 6, 0.78f, 0.30f, false, false, true); break;
                case DroneType.Interceptor: BuildInterceptor(rig, type); break;
                case DroneType.Decoy: BuildDelta(rig, type); break;
                default: BuildFpv(rig, type); break;
            }
            return rig;
        }

        // ------------------------------------------------------------------ Blender low-poly models

        public static bool BlenderModelsAvailable
        {
            get { return Resources.Load<GameObject>("Models/drone_fpv") != null; }
        }

        static string BlenderName(DroneType t)
        {
            switch (t)
            {
                case DroneType.Kamikaze: return "drone_fpv";
                case DroneType.Relay: return "drone_relay";
                case DroneType.Logistics: return "drone_heavy";
                case DroneType.Bomber: return "drone_heavy";
                case DroneType.Interceptor: return "drone_wing";
                case DroneType.Decoy: return "drone_decoy";
                default: return "drone_recon";
            }
        }

        static Color TypeColor(DroneType t)
        {
            switch (t)
            {
                case DroneType.Kamikaze: return new Color(1f, 0.55f, 0.1f);
                case DroneType.Recon: return new Color(0.2f, 0.8f, 1f);
                case DroneType.Relay: return new Color(0.7f, 0.5f, 1f);
                case DroneType.Logistics: return new Color(0.7f, 0.9f, 0.3f);
                default: return Color.white;
            }
        }

        static Material bFrame, bRotor;

        static bool BuildBlender(DroneRig rig, DroneType type, float yawOffset)
        {
            string file = BlenderName(type);
            GameObject prefab = Resources.Load<GameObject>("Models/" + file);
            if (prefab == null) return false;
            if (bFrame == null) bFrame = Mats.Solid(new Color(0.12f, 0.12f, 0.14f), 0.4f);
            if (bRotor == null) bRotor = Mats.Solid(new Color(0.04f, 0.04f, 0.05f), 0.4f);
            Material body = Mats.Solid(TypeColor(type), 0.35f);

            GameObject inst = Object.Instantiate(prefab, rig.Model, false);
            inst.name = file;
            inst.transform.localRotation = Quaternion.Euler(0f, yawOffset, 0f);
            Bounds b = new Bounds(rig.Root.transform.position, Vector3.zero);
            foreach (Renderer r in inst.GetComponentsInChildren<Renderer>())
            {
                string n = r.gameObject.name;
                if (n.StartsWith("Rotor"))
                {
                    r.sharedMaterial = bRotor;
                    rig.Blades.Add(r.transform);
                    rig.SpinAxis.Add(n.StartsWith("RotorFwd") ? Vector3.forward : Vector3.up);
                    rig.SpinDir.Add(1f);
                }
                else r.sharedMaterial = n.StartsWith("Body") ? body : bFrame;
                rig.AllRenderers.Add(r);
                b.Encapsulate(r.bounds);
            }
            rig.Span = Mathf.Max(0.3f, Mathf.Max(b.size.x, b.size.z));
            rig.FixedWing = file == "drone_wing" || file == "drone_decoy";
            rig.FpvMount = new Vector3(0f, 0f, rig.Span * 0.45f);
            rig.FpvTilt = rig.FixedWing ? 0f : 15f;
            return true;
        }

        static Material[] Slots(DroneType t)
        {
            return new Material[] { bodyMats[t], mCarbon, mMetal, accentMats[t], mGlass, mRubber };
        }

        static void Attach(DroneRig rig, MeshBuilder mb, Material[] mats, string name)
        {
            GameObject g = new GameObject(name);
            g.transform.SetParent(rig.Model, false);
            g.AddComponent<MeshFilter>().sharedMesh = mb.ToMesh(name);
            MeshRenderer r = g.AddComponent<MeshRenderer>();
            Material[] used = new Material[mb.SubmeshCount];
            for (int i = 0; i < used.Length; i++) used[i] = mats[Mathf.Min(i, mats.Length - 1)];
            r.sharedMaterials = used;
            rig.AllRenderers.Add(r);
        }

        /// <summary>A rotor: blades (shown when slow) and a translucent disc (shown when spinning).</summary>
        static void AddRotor(DroneRig rig, Vector3 pos, Vector3 axis, float radius, int blades, float dir)
        {
            GameObject hub = new GameObject("Rotor");
            hub.transform.SetParent(rig.Model, false);
            hub.transform.localPosition = pos;
            hub.transform.localRotation = Quaternion.FromToRotation(Vector3.up, axis);

            MeshBuilder bm = new MeshBuilder();
            for (int i = 0; i < blades; i++)
            {
                Quaternion q = Quaternion.Euler(0f, i * 360f / blades, 0f);
                bm.Box(0, q * new Vector3(0f, 0f, radius * 0.5f), new Vector3(radius * 0.16f, radius * 0.025f, radius), q * Quaternion.Euler(0f, 0f, 12f * dir));
            }
            bm.Cylinder(0, new Vector3(0, -radius * 0.03f, 0), new Vector3(0, radius * 0.06f, 0), radius * 0.08f, radius * 0.05f, 8);
            GameObject bl = new GameObject("Blades");
            bl.transform.SetParent(hub.transform, false);
            bl.AddComponent<MeshFilter>().sharedMesh = bm.ToMesh("blades");
            MeshRenderer br = bl.AddComponent<MeshRenderer>();
            br.sharedMaterial = mCarbon;
            rig.AllRenderers.Add(br);

            MeshBuilder dm = new MeshBuilder();
            dm.Cylinder(0, Vector3.zero, new Vector3(0f, radius * 0.01f, 0f), radius, radius, 28);
            GameObject disc = new GameObject("Disc");
            disc.transform.SetParent(hub.transform, false);
            disc.AddComponent<MeshFilter>().sharedMesh = dm.ToMesh("disc");
            MeshRenderer dr = disc.AddComponent<MeshRenderer>();
            dr.sharedMaterial = mDisc;
            dr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            rig.Blades.Add(bl.transform);
            rig.Discs.Add(dr);
            rig.SpinAxis.Add(Vector3.up);
            rig.SpinDir.Add(dir);
        }

        static void AddLight(DroneRig rig, Vector3 pos, Material m, float size, bool strobe)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.Destroy(g.GetComponent<Collider>());
            g.name = "NavLight";
            g.transform.SetParent(rig.Model, false);
            g.transform.localPosition = pos;
            g.transform.localScale = Vector3.one * size;
            Renderer r = g.GetComponent<Renderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (strobe) rig.Strobes.Add(r);
        }

        // ------------------------------------------------------------------ Kamikaze: 10" FPV quad + warhead

        static void BuildFpv(DroneRig rig, DroneType type)
        {
            MeshBuilder mb = new MeshBuilder();
            float arm = 0.215f;
            // X frame: two crossing carbon arms, top/bottom plates
            for (int i = 0; i < 2; i++)
            {
                float a = 45f + i * 90f;
                Quaternion q = Quaternion.Euler(0f, a, 0f);
                mb.Box(Carbon, Vector3.zero, new Vector3(0.028f, 0.006f, arm * 2f + 0.03f), q);
            }
            mb.Box(Carbon, new Vector3(0, 0.004f, 0), new Vector3(0.075f, 0.004f, 0.16f));
            mb.Box(Carbon, new Vector3(0, 0.032f, 0), new Vector3(0.07f, 0.003f, 0.12f));
            for (int s = -1; s <= 1; s += 2)
                for (int f = -1; f <= 1; f += 2)
                    mb.Cylinder(Metal, new Vector3(s * 0.03f, 0.006f, f * 0.05f), new Vector3(s * 0.03f, 0.031f, f * 0.05f), 0.003f, 0.003f, 6);
            // stack, battery strapped on top, camera at the nose, VTX antenna at the back
            mb.Box(Rubber, new Vector3(0, 0.018f, 0), new Vector3(0.036f, 0.022f, 0.036f));
            mb.Box(Body, new Vector3(0, 0.055f, -0.005f), new Vector3(0.045f, 0.038f, 0.14f));
            mb.Box(Accent, new Vector3(0, 0.075f, -0.005f), new Vector3(0.047f, 0.004f, 0.02f));
            mb.Box(Body, new Vector3(0, 0.02f, 0.085f), new Vector3(0.024f, 0.022f, 0.022f), Quaternion.Euler(-30f, 0, 0));
            mb.Cylinder(Glass, new Vector3(0, 0.024f, 0.094f), new Vector3(0, 0.029f, 0.104f), 0.007f, 0.007f, 10);
            mb.Cylinder(Rubber, new Vector3(0, 0.034f, -0.075f), new Vector3(0, 0.1f, -0.12f), 0.0025f, 0.0025f, 5);
            mb.Sphere(Rubber, new Vector3(0, 0.102f, -0.122f), new Vector3(0.008f, 0.012f, 0.008f), 8, 5);
            // RPG-type warhead slung under the frame, nose forward
            mb.Cylinder(Accent, new Vector3(0, -0.035f, -0.17f), new Vector3(0, -0.035f, 0.05f), 0.022f, 0.022f, 14);
            mb.Cylinder(Accent, new Vector3(0, -0.035f, 0.05f), new Vector3(0, -0.035f, 0.12f), 0.042f, 0.042f, 16);
            mb.Cylinder(Accent, new Vector3(0, -0.035f, 0.12f), new Vector3(0, -0.035f, 0.21f), 0.042f, 0.012f, 16);
            mb.Cylinder(Metal, new Vector3(0, -0.035f, 0.21f), new Vector3(0, -0.035f, 0.245f), 0.008f, 0.004f, 8);
            mb.Box(Rubber, new Vector3(0, -0.012f, 0.0f), new Vector3(0.05f, 0.012f, 0.012f));
            mb.Box(Rubber, new Vector3(0, -0.012f, -0.1f), new Vector3(0.05f, 0.012f, 0.012f));
            // motors
            Vector3[] m = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                float a = (45f + i * 90f) * Mathf.Deg2Rad;
                m[i] = new Vector3(Mathf.Sin(a) * arm, 0.003f, Mathf.Cos(a) * arm);
                mb.Cylinder(Metal, m[i], m[i] + new Vector3(0, 0.026f, 0), 0.017f, 0.016f, 12);
                mb.Cylinder(Carbon, m[i] + new Vector3(0, 0.012f, 0), m[i] + new Vector3(0, 0.024f, 0), 0.0175f, 0.0175f, 12, false, false);
            }
            Attach(rig, mb, Slots(type), "Airframe");
            for (int i = 0; i < 4; i++) AddRotor(rig, m[i] + new Vector3(0, 0.032f, 0), Vector3.up, 0.127f, 3, (i % 2 == 0) ? 1f : -1f);
            AddLight(rig, new Vector3(0, 0.03f, -0.08f), mRed, 0.008f, true);
            rig.Span = 0.68f;
            rig.FpvMount = new Vector3(0f, 0.03f, 0.11f);
            rig.FpvTilt = 25f;
        }

        // ------------------------------------------------------------------ Recon: twin-boom pusher fixed-wing

        static void BuildFixedWing(DroneRig rig, DroneType type)
        {
            MeshBuilder mb = new MeshBuilder();
            // fuselage pod with rounded nose and tapered tail
            mb.Cylinder(Body, new Vector3(0, 0, -0.35f), new Vector3(0, 0, 0.35f), 0.11f, 0.11f, 18, false, false);
            mb.Sphere(Body, new Vector3(0, 0, 0.35f), new Vector3(0.11f, 0.11f, 0.22f), 18, 10);
            mb.Cylinder(Body, new Vector3(0, 0, -0.35f), new Vector3(0, 0.01f, -0.6f), 0.11f, 0.05f, 18, false, true);
            // gimbal camera ball under the nose
            mb.Cylinder(Accent, new Vector3(0, -0.09f, 0.3f), new Vector3(0, -0.12f, 0.3f), 0.05f, 0.05f, 12);
            mb.Sphere(Accent, new Vector3(0, -0.17f, 0.3f), new Vector3(0.065f, 0.065f, 0.065f), 14, 10);
            mb.Cylinder(Glass, new Vector3(0, -0.17f, 0.35f), new Vector3(0, -0.175f, 0.37f), 0.03f, 0.03f, 12);
            // wing: two panels with slight dihedral, aerofoil approximated by a thin box + rounded leading edge
            for (int s = -1; s <= 1; s += 2)
            {
                Quaternion dihedral = Quaternion.Euler(0f, 0f, s * -3f);
                Vector3 c = new Vector3(s * 0.68f, 0.07f, 0.0f);
                mb.Box(Body, c, new Vector3(1.3f, 0.028f, 0.26f), dihedral);
                mb.Cylinder(Body, c + dihedral * new Vector3(-0.65f, 0, 0.13f), c + dihedral * new Vector3(0.65f, 0, 0.13f), 0.016f, 0.016f, 8);
                mb.Box(Accent, c + dihedral * new Vector3(0.35f, 0f, -0.14f), new Vector3(0.45f, 0.012f, 0.05f), dihedral);
                // tail booms
                Vector3 bf = new Vector3(s * 0.42f, 0.06f, 0.15f), bb = new Vector3(s * 0.42f, 0.06f, -1.05f);
                mb.Cylinder(Accent, bf, bb, 0.022f, 0.018f, 10);
                // vertical fins on the booms
                mb.Box(Body, new Vector3(s * 0.42f, 0.18f, -0.98f), new Vector3(0.012f, 0.24f, 0.18f), Quaternion.Euler(-12f, 0, 0));
            }
            // horizontal stabiliser between the boom ends
            mb.Box(Body, new Vector3(0, 0.27f, -1.02f), new Vector3(0.86f, 0.012f, 0.16f));
            // engine and pusher spinner
            mb.Cylinder(Metal, new Vector3(0, 0.01f, -0.6f), new Vector3(0, 0.01f, -0.66f), 0.05f, 0.045f, 12);
            mb.Cylinder(Accent, new Vector3(0, 0.01f, -0.66f), new Vector3(0, 0.01f, -0.74f), 0.04f, 0.0f, 12);
            // pitot and antenna
            mb.Cylinder(Metal, new Vector3(0, 0.06f, 0.45f), new Vector3(0, 0.06f, 0.62f), 0.004f, 0.003f, 6);
            mb.Box(Accent, new Vector3(0, 0.13f, -0.1f), new Vector3(0.01f, 0.09f, 0.06f), Quaternion.Euler(-20f, 0, 0));
            Attach(rig, mb, Slots(type), "Airframe");
            AddRotor(rig, new Vector3(0, 0.01f, -0.68f), Vector3.back, 0.24f, 2, 1f);
            AddLight(rig, new Vector3(-1.33f, 0.04f, 0.0f), mRed, 0.025f, false);
            AddLight(rig, new Vector3(1.33f, 0.04f, 0.0f), mGreen, 0.025f, false);
            AddLight(rig, new Vector3(0f, 0.29f, -1.08f), mWhite, 0.025f, true);
            rig.FixedWing = true;
            rig.Span = 2.7f;
            rig.FpvMount = new Vector3(0f, -0.17f, 0.36f);
            rig.FpvTilt = -10f;
        }

        // ------------------------------------------------------------------ Relay / Logistics / Bomber: multirotors

        static void BuildMultirotor(DroneRig rig, DroneType type, int arms, float armLen, float propR, bool relayMast, bool cargo, bool bombs)
        {
            MeshBuilder mb = new MeshBuilder();
            // centre hub: two plates + rounded canopy
            mb.Cylinder(Carbon, new Vector3(0, -0.02f, 0), new Vector3(0, 0.0f, 0), armLen * 0.32f, armLen * 0.32f, arms * 4);
            mb.Cylinder(Carbon, new Vector3(0, 0.09f, 0), new Vector3(0, 0.105f, 0), armLen * 0.3f, armLen * 0.3f, arms * 4);
            mb.Cylinder(Body, new Vector3(0, 0.0f, 0), new Vector3(0, 0.09f, 0), armLen * 0.22f, armLen * 0.22f, 16);
            mb.Sphere(Body, new Vector3(0, 0.105f, 0.02f), new Vector3(armLen * 0.24f, armLen * 0.12f, armLen * 0.3f), 16, 8);
            // GNSS puck and antenna
            mb.Cylinder(Accent, new Vector3(0, 0.105f + armLen * 0.11f, -armLen * 0.12f), new Vector3(0, 0.2f + armLen * 0.11f, -armLen * 0.12f), 0.006f, 0.006f, 6);
            mb.Cylinder(Rubber, new Vector3(0, 0.2f + armLen * 0.11f, -armLen * 0.12f), new Vector3(0, 0.22f + armLen * 0.11f, -armLen * 0.12f), 0.035f, 0.03f, 12);
            Vector3[] motors = new Vector3[arms];
            for (int i = 0; i < arms; i++)
            {
                float a = (180f / arms + i * 360f / arms) * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                motors[i] = dir * armLen + new Vector3(0, 0.05f, 0);
                mb.Cylinder(Carbon, dir * armLen * 0.2f + new Vector3(0, 0.05f, 0), motors[i], 0.018f, 0.016f, 10);
                mb.Box(Accent, dir * armLen * 0.3f + new Vector3(0, 0.05f, 0), new Vector3(0.05f, 0.045f, 0.05f), Quaternion.LookRotation(dir));
                mb.Cylinder(Metal, motors[i] + new Vector3(0, -0.01f, 0), motors[i] + new Vector3(0, 0.045f, 0), propR * 0.14f, propR * 0.13f, 14);
                mb.Cylinder(Carbon, motors[i] + new Vector3(0, 0.0f, 0), motors[i] + new Vector3(0, 0.02f, 0), propR * 0.145f, propR * 0.145f, 14, false, false);
            }
            // landing gear: two skids
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 top0 = new Vector3(s * armLen * 0.18f, -0.01f, armLen * 0.18f), top1 = new Vector3(s * armLen * 0.18f, -0.01f, -armLen * 0.18f);
                Vector3 bot0 = new Vector3(s * armLen * 0.34f, -armLen * 0.42f, armLen * 0.22f), bot1 = new Vector3(s * armLen * 0.34f, -armLen * 0.42f, -armLen * 0.22f);
                mb.Cylinder(Carbon, top0, bot0, 0.012f, 0.012f, 8);
                mb.Cylinder(Carbon, top1, bot1, 0.012f, 0.012f, 8);
                mb.Cylinder(Carbon, bot0 + new Vector3(0, 0, armLen * 0.12f), bot1 - new Vector3(0, 0, armLen * 0.12f), 0.014f, 0.014f, 8);
            }
            if (relayMast)
            {
                // radio relay: payload box under the hub, sector antennas and an omni mast
                mb.Box(Accent, new Vector3(0, -0.09f, 0), new Vector3(0.2f, 0.12f, 0.24f));
                mb.Cylinder(Rubber, new Vector3(0, -0.15f, 0), new Vector3(0, -0.55f, 0), 0.012f, 0.008f, 8);
                for (int k = 0; k < 4; k++)
                {
                    Quaternion q = Quaternion.Euler(0f, k * 90f + 45f, 0f);
                    mb.Box(Accent, q * new Vector3(0, -0.12f, 0.15f), new Vector3(0.09f, 0.16f, 0.02f), q);
                }
                mb.Cylinder(Rubber, new Vector3(0.08f, -0.03f, -0.1f), new Vector3(0.08f, -0.42f, -0.12f), 0.006f, 0.004f, 6);
                mb.Cylinder(Rubber, new Vector3(-0.08f, -0.03f, -0.1f), new Vector3(-0.08f, -0.42f, -0.12f), 0.006f, 0.004f, 6);
            }
            if (cargo)
            {
                // cargo pod with straps
                mb.Box(Accent, new Vector3(0, -0.22f, 0), new Vector3(0.36f, 0.26f, 0.5f));
                mb.Box(Rubber, new Vector3(0, -0.22f, 0.12f), new Vector3(0.37f, 0.27f, 0.03f));
                mb.Box(Rubber, new Vector3(0, -0.22f, -0.12f), new Vector3(0.37f, 0.27f, 0.03f));
                mb.Box(Metal, new Vector3(0, -0.06f, 0), new Vector3(0.06f, 0.07f, 0.06f));
            }
            if (bombs)
            {
                // drop rack with four small munitions
                mb.Box(Carbon, new Vector3(0, -0.07f, 0), new Vector3(0.36f, 0.025f, 0.12f));
                for (int k = 0; k < 4; k++)
                {
                    float x = -0.135f + k * 0.09f;
                    mb.Cylinder(Accent, new Vector3(x, -0.12f, -0.1f), new Vector3(x, -0.12f, 0.08f), 0.028f, 0.028f, 10);
                    mb.Cylinder(Accent, new Vector3(x, -0.12f, 0.08f), new Vector3(x, -0.12f, 0.13f), 0.028f, 0.0f, 10);
                    mb.Box(Metal, new Vector3(x, -0.12f, -0.12f), new Vector3(0.07f, 0.004f, 0.04f));
                }
                mb.Cylinder(Glass, new Vector3(0, -0.05f, armLen * 0.25f), new Vector3(0, -0.07f, armLen * 0.25f), 0.03f, 0.03f, 10);
            }
            Attach(rig, mb, Slots(type), "Airframe");
            for (int i = 0; i < arms; i++) AddRotor(rig, motors[i] + new Vector3(0, 0.05f, 0), Vector3.up, propR, 2, (i % 2 == 0) ? 1f : -1f);
            float a0 = (180f / arms) * Mathf.Deg2Rad;
            AddLight(rig, new Vector3(-Mathf.Sin(a0) * armLen, 0.03f, Mathf.Cos(a0) * armLen), mRed, 0.025f, false);
            AddLight(rig, new Vector3(Mathf.Sin(a0) * armLen, 0.03f, Mathf.Cos(a0) * armLen), mGreen, 0.025f, false);
            AddLight(rig, new Vector3(0, -0.02f, -armLen * 0.25f), mWhite, 0.02f, true);
            rig.Span = 2f * (armLen + propR);
            rig.FpvMount = new Vector3(0f, -0.05f, armLen * 0.3f);
            rig.FpvTilt = 0f;
        }

        // ------------------------------------------------------------------ Interceptor: fast streamlined quad

        static void BuildInterceptor(DroneRig rig, DroneType type)
        {
            MeshBuilder mb = new MeshBuilder();
            mb.Cylinder(Body, new Vector3(0, 0, -0.22f), new Vector3(0, 0, 0.12f), 0.05f, 0.055f, 16, true, false);
            mb.Cylinder(Accent, new Vector3(0, 0, 0.12f), new Vector3(0, 0, 0.3f), 0.055f, 0.0f, 16);
            mb.Cylinder(Glass, new Vector3(0, 0.0f, 0.18f), new Vector3(0, 0.0f, 0.215f), 0.035f, 0.027f, 12, false, true);
            float arm = 0.19f;
            Vector3[] m = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                float a = (45f + i * 90f) * Mathf.Deg2Rad;
                Vector3 d = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a) * 1.15f).normalized;
                m[i] = d * arm + new Vector3(0, 0.02f, -0.04f);
                mb.Box(Carbon, (m[i] + new Vector3(0, 0.0f, -0.04f)) * 0.5f, new Vector3(0.02f, 0.008f, arm), Quaternion.LookRotation(d));
                mb.Cylinder(Metal, m[i], m[i] + new Vector3(0, 0.022f, 0), 0.015f, 0.014f, 10);
            }
            mb.Box(Body, new Vector3(0, 0.07f, -0.2f), new Vector3(0.006f, 0.08f, 0.06f), Quaternion.Euler(-25f, 0, 0));
            Attach(rig, mb, Slots(type), "Airframe");
            for (int i = 0; i < 4; i++) AddRotor(rig, m[i] + new Vector3(0, 0.028f, 0), Vector3.up, 0.1f, 3, (i % 2 == 0) ? 1f : -1f);
            AddLight(rig, new Vector3(0, 0.05f, -0.22f), mWhite, 0.01f, true);
            rig.Span = 0.6f;
            rig.FpvMount = new Vector3(0f, 0f, 0.22f);
            rig.FpvTilt = 15f;
        }

        // ------------------------------------------------------------------ Decoy: cheap foam delta wing

        static void BuildDelta(DroneRig rig, DroneType type)
        {
            MeshBuilder mb = new MeshBuilder();
            Vector3 nose = new Vector3(0, 0, 0.55f);
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 tip = new Vector3(s * 0.75f, 0.0f, -0.35f), root = new Vector3(0, 0, -0.35f);
                mb.Tri(Body, nose + Vector3.up * 0.015f, tip + Vector3.up * 0.008f, root + Vector3.up * 0.015f, Vector3.up);
                mb.Tri(Body, nose - Vector3.up * 0.015f, tip - Vector3.up * 0.008f, root - Vector3.up * 0.015f, Vector3.down);
                mb.Quad(Body, nose + Vector3.up * 0.015f, tip + Vector3.up * 0.008f, tip - Vector3.up * 0.008f, nose - Vector3.up * 0.015f,
                    new Vector3(s, 0, 0.7f));
                mb.Quad(Body, root + Vector3.up * 0.015f, tip + Vector3.up * 0.008f, tip - Vector3.up * 0.008f, root - Vector3.up * 0.015f, Vector3.back);
                mb.Box(Accent, new Vector3(s * 0.45f, 0, -0.33f), new Vector3(0.45f, 0.01f, 0.06f));
                mb.Box(Body, new Vector3(s * 0.72f, 0.06f, -0.3f), new Vector3(0.01f, 0.12f, 0.12f), Quaternion.Euler(-20f, 0, 0));
            }
            mb.Cylinder(Accent, new Vector3(0, 0.02f, 0.4f), new Vector3(0, 0.02f, -0.35f), 0.045f, 0.035f, 12);
            mb.Cylinder(Metal, new Vector3(0, 0.02f, -0.35f), new Vector3(0, 0.02f, -0.4f), 0.03f, 0.02f, 10);
            Attach(rig, mb, Slots(type), "Airframe");
            AddRotor(rig, new Vector3(0, 0.02f, -0.42f), Vector3.back, 0.14f, 2, 1f);
            rig.FixedWing = true;
            rig.Span = 1.5f;
            rig.FpvMount = new Vector3(0f, 0.04f, 0.42f);
            rig.FpvTilt = -5f;
        }
    }
}
