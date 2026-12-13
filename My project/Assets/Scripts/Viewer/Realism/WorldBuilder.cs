using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Patr.Viewer
{
    /// <summary>What the replay viewer needs to know about the generated world.</summary>
    public sealed class World
    {
        public Terrain Terrain;
        public Terrain Detail;              // 0.5 m terrain over the enemy strongpoint (trenches), null if absent
        public Rect DetailRect;
        public System.Action<double> Animate;   // per-frame animation of the world (walking soldiers), replay time
        public Vector3 Gcs;                 // ground point of the ground control station (the "server")
        public Vector3 MastTop;             // radio antenna, origin of the channel beams
        public Vector3 Target;              // ground point at the centre of the enemy position
        public readonly List<Vector3> AimPoints = new List<Vector3>();       // impact points on the target vehicles
        public readonly List<Renderer> TargetRenderers = new List<Renderer>();             // the enemy vehicles (ground truth for CV)
        public readonly List<Material[]> TargetMaterials = new List<Material[]>();
        public readonly List<int> TargetAssetIds = new List<int>();                        // core asset id of each target vehicle
        public readonly List<Renderer> CivilianRenderers = new List<Renderer>();           // distractors
        public Material Burnt;

        /// <summary>What the viewer needs to show one enemy asset of the core's layout.</summary>
        public sealed class AssetView
        {
            public Patr.Core.EnemyAsset Asset;
            public Vector3 Aim;          // where a Kamikaze hits it
            public Vector3 Muzzle;       // where its fire comes from
            public readonly List<Renderer> Renderers = new List<Renderer>();
            public readonly List<Material[]> Original = new List<Material[]>();
            public readonly List<GameObject> Crew = new List<GameObject>();   // hidden once it is destroyed
            public bool Destroyed;
        }

        public readonly Dictionary<int, AssetView> Assets = new Dictionary<int, AssetView>();
        public Vector3 Outpost, DropZone, MortarPos;                                        // the friendly outpost
        public readonly List<GameObject> SupplyCrates = new List<GameObject>();             // shown as deliveries arrive

        /// <summary>Shows an enemy asset intact or burnt out.</summary>
        public void SetAssetDestroyed(int assetId, bool destroyed)
        {
            AssetView v;
            if (!Assets.TryGetValue(assetId, out v) || v.Destroyed == destroyed) return;
            v.Destroyed = destroyed;
            for (int i = 0; i < v.Renderers.Count; i++)
            {
                if (v.Renderers[i] == null) continue;
                if (!destroyed) { v.Renderers[i].sharedMaterials = v.Original[i]; continue; }
                Material[] b = new Material[v.Original[i].Length];
                for (int k = 0; k < b.Length; k++) b[k] = Burnt;
                v.Renderers[i].sharedMaterials = b;
            }
            for (int i = 0; i < v.Crew.Count; i++) if (v.Crew[i] != null) v.Crew[i].SetActive(!destroyed);
        }
        public InstancedTrees Instancer;

        public float Ground(float x, float z)
        {
            if (Detail != null && DetailRect.Contains(new Vector2(x, z)))
                return Detail.SampleHeight(new Vector3(x, 0f, z)) + Detail.transform.position.y;
            return Terrain.SampleHeight(new Vector3(x, 0f, z)) + Terrain.transform.position.y;
        }

        readonly List<bool> destroyedState = new List<bool>();

        /// <summary>Shows target vehicle i intact or burnt out.</summary>
        public void SetDestroyed(int i, bool destroyed)
        {
            if (i < 0 || i >= TargetRenderers.Count) return;
            while (destroyedState.Count < TargetRenderers.Count) destroyedState.Add(false);
            if (destroyedState[i] == destroyed) return;
            destroyedState[i] = destroyed;
            Material[] orig = TargetMaterials[i];
            if (!destroyed) { TargetRenderers[i].sharedMaterials = orig; return; }
            Material[] b = new Material[orig.Length];
            for (int k = 0; k < b.Length; k++) b[k] = Burnt;
            TargetRenderers[i].sharedMaterials = b;
        }
    }

    /// <summary>
    /// Builds a realistic rural landscape around the scenario: rolling steppe terrain with a wooded ravine,
    /// a patchwork of fields with windbreak tree lines, dirt roads, a village, the enemy position at the
    /// target and the ground control station (the server of the project) with its radio mast.
    /// Everything is generated from fixed seeds, so the world is identical on every run.
    /// </summary>
    public static partial class WorldBuilder
    {
        // ---- layout, metres. The simulator puts the server at the origin and the target at (0, 700).
        public const float TerrainSize = 4096f;                          // ~4 m per splat texel
        static readonly Vector2 Origin = new Vector2(-2048f, -1698f);   // terrain corner (x, z), centred on (0, 350)
        const float HeightRange = 300f;
        const int HeightRes = 1025, SplatRes = 1024;
        const float EdgeHeight = 42f;

        // ---- terrain layers
        const int L_Green = 0, L_Dry = 1, L_Plowed = 2, L_Stubble = 3, L_Dirt = 4, L_Forest = 5, L_Rock = 6, Layers = 7;

        // ---- fields
        const float FieldAngle = 0.21f, ColW = 190f, RowL = 360f, WindbreakP = 0.32f;

        static Vector2 target;
        static readonly Vector2 OutpostXZ = new Vector2((float)Patr.Core.Battlefield.OutpostX, (float)Patr.Core.Battlefield.OutpostZ);
        static float hGcs, hTarget;
        static readonly List<Vector4> craters = new List<Vector4>();        // x, z, radius, depth
        static readonly List<Vector3> berms = new List<Vector3>();          // x, z, facing angle (rad)
        static readonly List<Road> roads = new List<Road>();
        static Road mainRoad;

        sealed class Road
        {
            public Vector2[] P;
            public float Width;
            public Vector4 Box;   // xmin, zmin, xmax, zmax incl. margin
        }

        // =====================================================================================

        public static World Build(Transform root, Vector3 targetPos)
        {
            target = new Vector2(targetPos.x, targetPos.z);
            hGcs = RawHeight(0f, 0f);
            hTarget = RawHeight(target.x, target.y);
            MakeLayout();

            World w = new World();
            float[,] heights = BuildHeights();
            w.Terrain = BuildTerrain(root, heights);
            BuildFortTile(root, w);
            w.Gcs = new Vector3(0f, w.Ground(0f, 0f), 0f);
            w.Target = new Vector3(target.x, w.Ground(target.x, target.y), target.y);
            w.Burnt = Mats.Solid(new Color(0.045f, 0.04f, 0.035f), 0.08f);

            BuildFarGround(root);
            BuildGcs(root, w);
            BuildVillage(root, w);

            InstancedTrees instancer = new GameObject("Trees").AddComponent<InstancedTrees>();
            instancer.transform.SetParent(root, false);
            w.Instancer = instancer;

            BuildFortifications(root, w, instancer);
            BuildOutpost(root, w);
            BuildVegetation(root, w, instancer);
            instancer.Finish();
            return w;
        }

        // =====================================================================================
        // Layout: roads, craters, berms

        static void MakeLayout()
        {
            roads.Clear(); craters.Clear(); berms.Clear();
            mainRoad = AddRoad(8f, new Vector2(-3100, 830), new Vector2(-2200, 905), new Vector2(-1400, 860), new Vector2(-800, 790),
                new Vector2(-300, 772), new Vector2(300, 768), new Vector2(800, 800), new Vector2(1500, 720), new Vector2(2300, 760), new Vector2(3100, 690));
            AddRoad(5f, new Vector2(0, 14), new Vector2(110, 210), new Vector2(250, 420), new Vector2(315, 600), new Vector2(330, 771));
            AddRoad(5f, new Vector2(0, -14), new Vector2(-40, -200), new Vector2(-30, -420), new Vector2(60, -900), new Vector2(40, -1700), new Vector2(-120, -2700));
            AddRoad(4.5f, new Vector2(target.x + 4, target.y + 30), new Vector2(target.x + 10, target.y + 70));
            AddRoad(5f, new Vector2(-1500, 860), new Vector2(-1350, 300), new Vector2(-1500, -500), new Vector2(-1300, -1400), new Vector2(-1500, -2700));
            AddRoad(5f, new Vector2(1500, 720), new Vector2(1650, 1500), new Vector2(1500, 2400), new Vector2(1700, 3400));

            System.Random rng = new System.Random(4242);
            for (int i = 0; i < 46; i++)
            {
                float a = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float d = 140f + (float)rng.NextDouble() * 900f;
                Vector2 p = target + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * d;
                if (p.magnitude < 250f) continue;
                if (DistToRoad(mainRoad, p.x, p.y) < 40f) continue;
                float r = 2f + (float)rng.NextDouble() * 4f;
                craters.Add(new Vector4(p.x, p.y, r, r * 0.35f));
            }

        }

        static Road AddRoad(float width, params Vector2[] pts)
        {
            Road r = new Road();
            r.P = pts;
            r.Width = width;
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (Vector2 p in pts) { x0 = Mathf.Min(x0, p.x); z0 = Mathf.Min(z0, p.y); x1 = Mathf.Max(x1, p.x); z1 = Mathf.Max(z1, p.y); }
            float m = width + 30f;
            r.Box = new Vector4(x0 - m, z0 - m, x1 + m, z1 + m);
            roads.Add(r);
            return r;
        }

        static float DistToRoad(Road r, float x, float z)
        {
            float best = float.MaxValue;
            Vector2 q = new Vector2(x, z);
            for (int i = 0; i + 1 < r.P.Length; i++)
            {
                Vector2 a = r.P[i], b = r.P[i + 1], ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / ab.sqrMagnitude);
                float d = (a + ab * t - q).sqrMagnitude;
                if (d < best) best = d;
            }
            return Mathf.Sqrt(best);
        }

        /// <summary>Closest-point road blend weight (1 on the road, fading over a metre or two at the edge).</summary>
        static float RoadWeight(float x, float z, out float nearest)
        {
            float w = 0f;
            nearest = float.MaxValue;
            for (int i = 0; i < roads.Count; i++)
            {
                Road r = roads[i];
                if (x < r.Box.x || x > r.Box.z || z < r.Box.y || z > r.Box.w) continue;
                float d = DistToRoad(r, x, z);
                if (d < nearest) nearest = d;
                w = Mathf.Max(w, 1f - Noise.Smooth(r.Width * 0.5f - 1f, r.Width * 0.5f + 2.5f, d));
            }
            return w;
        }

        // =====================================================================================
        // Heights

        static float RawHeight(float x, float z)
        {
            float h = 55f, rl = (float)Patr.Core.TerrainModel.Relief, vo = Patr.Core.TerrainModel.Variant * 53.1f;   // the map's relief and noise shift
            h += 26f * rl * (Noise.Fbm(x * 0.00042f + 31.7f + vo, z * 0.00042f + 12.9f + vo, 4) - 0.5f) * 2f;
            h += 7f * rl * (Noise.Fbm(x * 0.0017f + 5.3f + vo, z * 0.0017f + 77.1f + vo, 3) - 0.5f) * 2f;
            h += 1.2f * rl * (Noise.Fbm(x * 0.008f + 1.1f, z * 0.008f + 2.2f, 2) - 0.5f) * 2f;
            h -= 22f * Ravine(x, z);
            // the hills that matter for radio links and enemy fire: the same list the simulation core uses
            // (the strongpoint's own hill is added in Height)
            Patr.Core.Hill[] hills = Patr.Core.TerrainModel.Hills;
            for (int i = 0; i < hills.Length; i++)
            {
                float dx = x - (float)hills[i].X, dz = z - (float)hills[i].Z;
                float r = (float)hills[i].Radius;
                if (dx * dx + dz * dz > r * r * 1.2f) continue;
                // a slightly irregular outline, so the hills do not look like perfect cones from above
                float wob = 1f + 0.07f * (Noise.Fbm(x * 0.0021f + (float)hills[i].X * 0.001f, z * 0.0021f, 2) - 0.5f) * 2f;
                h += (float)Patr.Core.TerrainModel.HillHeight(hills[i], x, z, wob);
            }
            return h;
        }

        /// <summary>A meandering ravine ("balka") south of the GCS; 1 at the bottom, 0 outside.</summary>
        static float Ravine(float x, float z)
        {
            float zc = -430f + 140f * Mathf.Sin(x * 0.0021f) + 60f * Mathf.Sin(x * 0.0063f + 1.3f);
            float d = Mathf.Abs(z - zc);
            return 1f - Noise.Smooth(14f, 105f, d);
        }

        static float Height(float x, float z)
        {
            float h = RawHeight(x, z);
            h = Flatten(h, x, z, 0f, 0f, 45f, 170f, hGcs);
            h = Flatten(h, x, z, target.x, target.y, 120f, 280f, hTarget);
            h += FortHill(x, z);

            for (int i = 0; i < berms.Count; i++)
            {
                Vector3 b = berms[i];
                float dx = x - b.x, dz = z - b.y;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d > 14f) continue;
                float ring = Mathf.Exp(-((d - 7.5f) / 1.6f) * ((d - 7.5f) / 1.6f));
                float ang = Mathf.Atan2(dx, dz) - b.z;
                float open = Noise.Smooth(0.55f, 0.95f, Mathf.Cos(ang));
                h += 1.7f * ring * (1f - open);
            }
            for (int i = 0; i < craters.Count; i++)
            {
                Vector4 c = craters[i];
                float dx = x - c.x, dz = z - c.y;
                float d2 = dx * dx + dz * dz;
                float r = c.z;
                if (d2 > r * r * 4f) continue;
                float d = Mathf.Sqrt(d2) / r;
                if (d < 1f) h -= c.w * (1f - d * d);
                h += 0.35f * c.w * Mathf.Exp(-((d - 1f) / 0.3f) * ((d - 1f) / 0.3f));
            }

            float edge = Mathf.Min(Mathf.Min(x - Origin.x, Origin.x + TerrainSize - x), Mathf.Min(z - Origin.y, Origin.y + TerrainSize - z));
            h = Mathf.Lerp(EdgeHeight, h, Noise.Smooth(0f, 450f, edge));
            return h;
        }

        static float Flatten(float h, float x, float z, float cx, float cz, float r0, float r1, float flat)
        {
            float d = Mathf.Sqrt((x - cx) * (x - cx) + (z - cz) * (z - cz));
            return Mathf.Lerp(flat, h, Noise.Smooth(r0, r1, d));
        }

        static float[,] BuildHeights()
        {
            float[,] hm = new float[HeightRes, HeightRes];
            float step = TerrainSize / (HeightRes - 1);
            for (int j = 0; j < HeightRes; j++)
            {
                float z = Origin.y + j * step;
                for (int i = 0; i < HeightRes; i++)
                {
                    float x = Origin.x + i * step;
                    hm[j, i] = Mathf.Clamp01(Height(x, z) / HeightRange);
                }
            }
            return hm;
        }

        // =====================================================================================
        // Fields

        struct FieldCell
        {
            public int Layer;
            public float EdgeDist;     // to the nearest field boundary
            public float LeftEdge;     // to the boundary where windbreaks are planted
            public float RightEdge;    // to the boundary where field tracks run
            public bool Windbreak;
            public bool Track;
        }

        static FieldCell Field(float x, float z)
        {
            float ca = Mathf.Cos(FieldAngle), sa = Mathf.Sin(FieldAngle);
            float u = x * ca + z * sa, w = -x * sa + z * ca;
            int col = Mathf.FloorToInt(u / ColW);
            float off = MeshBuilder.Hash01(11, col, 0) * RowL;
            int row = Mathf.FloorToInt((w + off) / RowL);
            float du = u - col * ColW;
            float dw = (w + off) - row * RowL;
            FieldCell f;
            f.LeftEdge = du;
            f.RightEdge = ColW - du;
            f.EdgeDist = Mathf.Min(Mathf.Min(du, ColW - du), Mathf.Min(dw, RowL - dw));
            float h = MeshBuilder.Hash01(3, col, row);
            f.Layer = h < 0.30f ? L_Green : h < 0.60f ? L_Plowed : h < 0.86f ? L_Stubble : L_Dry;
            f.Windbreak = MeshBuilder.Hash01(77, col, 0) < WindbreakP && MeshBuilder.Hash01(5, col, row) < 0.65f;
            f.Track = (col % 4 + 4) % 4 == 0;
            return f;
        }

        static float ForestMask(float x, float z)
        {
            float n = Noise.Fbm(x * 0.0009f + 3.1f, z * 0.0009f + 9.7f, 4);
            float forest = Noise.Smooth(0.60f, 0.66f, n);
            float rav = Ravine(x, z);
            forest = Mathf.Max(forest, Noise.Smooth(0.15f, 0.45f, rav) * Noise.Smooth(0.3f, 0.45f, Noise.Fbm(x * 0.004f, z * 0.004f + 50f, 2)));
            // keep the immediate surroundings of the scenario open
            float dG = Mathf.Sqrt(x * x + z * z);
            float dT = Vector2.Distance(new Vector2(x, z), target);
            forest *= Noise.Smooth(200f, 320f, dG) * Noise.Smooth(260f, 380f, dT);
            forest *= Noise.Smooth(70f, 140f, Vector2.Distance(new Vector2(x, z), OutpostXZ));
            return forest;
        }

        static bool InVillage(float x, float z, out float dMain)
        {
            dMain = DistToRoad(mainRoad, x, z);
            return Mathf.Abs(x) < 720f && dMain < 80f;
        }

        // =====================================================================================
        // Terrain

        static Terrain BuildTerrain(Transform root, float[,] heights)
        {
            TerrainLayer[] layers = new TerrainLayer[Layers];
            layers[L_Green] = Layer("forrest_ground_01", 7f, new Color(0.62f, 0.74f, 0.5f), 0.05f);
            layers[L_Dry] = Layer("sparse_grass", 6f, new Color(0.84f, 0.84f, 0.72f), 0.05f);
            layers[L_Plowed] = Layer("farm_furrows", 3.5f, new Color(0.82f, 0.78f, 0.74f), 0.08f);
            layers[L_Stubble] = Layer("grass_ground", 6f, new Color(0.86f, 0.8f, 0.62f), 0.05f);
            layers[L_Dirt] = Layer("dry_mud_field_001", 5f, new Color(0.88f, 0.84f, 0.78f), 0.1f);
            layers[L_Forest] = Layer("forest_leaves_04", 5f, new Color(0.72f, 0.76f, 0.66f), 0.05f);
            layers[L_Rock] = Layer("rocky_terrain_02", 9f, new Color(0.95f, 0.95f, 0.92f), 0.1f);

            TerrainData td = new TerrainData();
            td.heightmapResolution = HeightRes;
            td.alphamapResolution = SplatRes;
            td.baseMapResolution = 1024;
            td.size = new Vector3(TerrainSize, HeightRange, TerrainSize);
            td.SetHeights(0, 0, heights);
            td.terrainLayers = layers;
            td.SetAlphamaps(0, 0, BuildSplat(heights));
            mainLayers = layers;

            GameObject tg = Terrain.CreateTerrainGameObject(td);
            tg.name = "Terrain";
            tg.transform.SetParent(root, false);
            tg.transform.position = new Vector3(Origin.x, 0f, Origin.y);
            Terrain t = tg.GetComponent<Terrain>();
            Material tm = new Material(Mats.TerrainLit);
            tm.EnableKeyword("_NORMALMAP");
            t.materialTemplate = tm;
            t.allowAutoConnect = false;   // the strongpoint tile next to it has another heightmap resolution
            t.heightmapPixelError = 3f;
            t.basemapDistance = 2500f;
            t.drawInstanced = true;
            // The hills are gentle, so terrain self-shadowing adds nothing, and the terrain's lower-LOD shadow
            // mesh would print large dark blotches on itself. Objects on the terrain still cast shadows on it.
            t.shadowCastingMode = ShadowCastingMode.Off;
            t.drawTreesAndFoliage = false;
            return t;
        }

        static TerrainLayer Layer(string name, float tile, Color tint, float smooth)
        {
            TerrainLayer l = new TerrainLayer();
            l.name = name;
            Texture2D d = Mats.Tex(name + "_diff_1k");
            if (d == null)
            {
                d = new Texture2D(4, 4);
                Color[] c = new Color[16];
                for (int i = 0; i < 16; i++) c[i] = tint * 0.45f;
                d.SetPixels(c); d.Apply();
                tint = Color.white;
            }
            l.diffuseTexture = d;
            l.normalMapTexture = Mats.Tex(name + "_nor_gl_1k");
            l.normalScale = 1f;
            l.tileSize = new Vector2(tile, tile);
            l.diffuseRemapMin = Vector4.zero;
            l.diffuseRemapMax = new Vector4(tint.r, tint.g, tint.b, 1f);
            l.smoothness = smooth;
            l.metallic = 0f;
            return l;
        }

        static float[,,] BuildSplat(float[,] heights)
        {
            float[,,] s = new float[SplatRes, SplatRes, Layers];
            float[] w = new float[Layers], ws = new float[Layers];
            float texel = TerrainSize / SplatRes;
            float hstep = TerrainSize / (HeightRes - 1);
            for (int j = 0; j < SplatRes; j++)
            {
                float z = Origin.y + (j + 0.5f) * texel;
                for (int i = 0; i < SplatRes; i++)
                {
                    float x = Origin.x + (i + 0.5f) * texel;
                    for (int k = 0; k < Layers; k++) w[k] = 0f;

                    // 1. field patchwork with grass margins, 2x2 supersampled so field edges are not stair-stepped
                    float macro = Noise.Fbm(x * 0.006f + 40f, z * 0.006f + 13f, 3);
                    float windbreak = 0f;
                    for (int ss = 0; ss < 4; ss++)
                    {
                        float sx = x + ((ss & 1) == 0 ? -0.25f : 0.25f) * texel, sz = z + ((ss & 2) == 0 ? -0.25f : 0.25f) * texel;
                        FieldCell f = Field(sx, sz);
                        for (int k = 0; k < Layers; k++) ws[k] = 0f;
                        ws[f.Layer] = 1f;
                        if (f.Layer == L_Green) Over(ws, L_Dry, Noise.Smooth(0.55f, 0.75f, macro) * 0.6f);
                        if (f.Layer == L_Stubble) Over(ws, L_Dirt, Noise.Smooth(0.6f, 0.8f, macro) * 0.35f);
                        Over(ws, L_Dry, 1f - Noise.Smooth(2f, 5f, f.EdgeDist));
                        if (f.Track) Over(ws, L_Dirt, 1f - Noise.Smooth(1.5f, 3.5f, f.RightEdge));
                        for (int k = 0; k < Layers; k++) w[k] += ws[k] * 0.25f;
                        if (f.Windbreak) windbreak += 0.25f * (1f - Noise.Smooth(5f, 8f, f.LeftEdge));
                    }

                    // 2. village gardens
                    float dMain;
                    if (InVillage(x, z, out dMain))
                    {
                        int plot = Mathf.FloorToInt((x + 2000f) / 34f);
                        int side = z > 780f ? 1 : 0;
                        bool garden = dMain > 30f && MeshBuilder.Hash01(9, plot, side) < 0.6f;
                        float vill = 1f - Noise.Smooth(70f, 80f, dMain);
                        Over(w, garden ? L_Plowed : L_Dry, vill);
                    }

                    // 3. forests and windbreak strips
                    float forest = Mathf.Max(ForestMask(x, z), windbreak);
                    Over(w, L_Forest, forest);

                    // 4. bare ground: enemy position, around the GCS pad, craters
                    float dT = Vector2.Distance(new Vector2(x, z), target);
                    float churn = Noise.Fbm(x * 0.05f, z * 0.05f, 2);
                    Over(w, L_Dirt, (1f - Noise.Smooth(25f, 60f, dT)) * Mathf.Lerp(0.55f, 1f, churn));
                    float dG = Mathf.Sqrt(x * x + z * z);
                    Over(w, L_Dirt, (1f - Noise.Smooth(16f, 26f, dG)) * 0.8f);
                    float dO = Vector2.Distance(new Vector2(x, z), OutpostXZ + new Vector2(-12f, -10f));
                    Over(w, L_Dirt, (1f - Noise.Smooth(12f, 30f, dO)) * Mathf.Lerp(0.45f, 0.9f, churn));
                    for (int c = 0; c < craters.Count; c++)
                    {
                        Vector4 cr = craters[c];
                        float dc = Mathf.Sqrt((x - cr.x) * (x - cr.x) + (z - cr.y) * (z - cr.y));
                        if (dc < cr.z * 2.2f) Over(w, L_Dirt, 1f - Noise.Smooth(cr.z * 0.9f, cr.z * 2.2f, dc));
                    }

                    // 5. roads
                    float nearestRoad;
                    Over(w, L_Dirt, RoadWeight(x, z, out nearestRoad));

                    // 6. rock on steep slopes
                    float hx = (x - Origin.x) / hstep, hz = (z - Origin.y) / hstep;
                    int ix = Mathf.Clamp((int)hx, 0, HeightRes - 2), iz = Mathf.Clamp((int)hz, 0, HeightRes - 2);
                    float gx = (heights[iz, ix + 1] - heights[iz, ix]) * HeightRange / hstep;
                    float gz = (heights[iz + 1, ix] - heights[iz, ix]) * HeightRange / hstep;
                    float slopeDeg = Mathf.Atan(Mathf.Sqrt(gx * gx + gz * gz)) * Mathf.Rad2Deg;
                    Over(w, L_Rock, Noise.Smooth(17f, 27f, slopeDeg));

                    float sum = 0f;
                    for (int k = 0; k < Layers; k++) sum += w[k];
                    if (sum < 1e-5f) { w[L_Green] = 1f; sum = 1f; }
                    for (int k = 0; k < Layers; k++) s[j, i, k] = w[k] / sum;
                }
            }
            return s;
        }

        static void Over(float[] w, int layer, float amount)
        {
            if (amount <= 0f) return;
            amount = Mathf.Clamp01(amount);
            for (int k = 0; k < w.Length; k++) w[k] *= 1f - amount;
            w[layer] += amount;
        }

        // =====================================================================================
        // Distant ground beyond the terrain (fades into the haze)

        static void BuildFarGround(Transform root)
        {
            // A flat ring around the terrain (not under it: the terrain dips below the border height in places)
            // at the height the terrain border fades to.
            const float R = 20000f;
            float y = EdgeHeight - 0.05f;
            float x0 = Origin.x, x1 = Origin.x + TerrainSize, z0 = Origin.y, z1 = Origin.y + TerrainSize;
            float cx = (x0 + x1) * 0.5f, cz = (z0 + z1) * 0.5f;
            MeshBuilder mb = new MeshBuilder();
            mb.UvScale = 1f / 3000f;   // one repetition of the field patchwork per 3 km
            FlatQuad(mb, cx - R, cx + R, cz - R, z0, y);
            FlatQuad(mb, cx - R, cx + R, z1, cz + R, y);
            FlatQuad(mb, cx - R, x0, z0, z1, y);
            FlatQuad(mb, x1, cx + R, z0, z1, y);

            Material m = Mats.Solid(Color.white, 0.05f);
            Texture2D fields = ProcTex.FieldsMacro;
            m.mainTexture = fields;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", fields);
            GameObject g = MeshObject(root, "FarGround", mb, m);
            Renderer r = g.GetComponent<Renderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        static void FlatQuad(MeshBuilder mb, float xa, float xb, float za, float zb, float y)
        {
            mb.Quad(0, new Vector3(xa, y, za), new Vector3(xa, y, zb), new Vector3(xb, y, zb), new Vector3(xb, y, za), Vector3.up);
        }

        // =====================================================================================
        // Ground control station: concrete pad, guyed lattice mast with antennas, shelter, generator, truck

        static Material mConcrete, mGalv, mOlive, mRubber, mGlassDark, mWood, mCanvas;

        static void InitMaterials()
        {
            if (mConcrete != null) return;
            mConcrete = Mats.Photo("concrete_floor_02", new Color(0.82f, 0.82f, 0.8f), 3f, 0.15f);
            mGalv = Mats.Solid(new Color(0.62f, 0.64f, 0.66f), 0.45f, 0.7f);
            mOlive = Mats.Photo("green_metal_rust", new Color(0.95f, 1f, 0.8f), 2f, 0.3f);
            mRubber = Mats.Solid(new Color(0.05f, 0.05f, 0.05f), 0.2f);
            mGlassDark = Mats.Solid(new Color(0.03f, 0.04f, 0.05f), 0.9f);
            mWood = Mats.Solid(new Color(0.34f, 0.25f, 0.17f), 0.15f);
            mCanvas = Mats.Solid(new Color(0.30f, 0.32f, 0.22f), 0.1f);
        }

        static GameObject MeshObject(Transform parent, string name, MeshBuilder mb, params Material[] mats)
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

        static void BuildGcs(Transform root, World w)
        {
            InitMaterials();
            Transform gcs = new GameObject("Ground Control Station (server)").transform;
            gcs.SetParent(root, false);
            Vector3 g = w.Gcs;

            // pad
            MeshBuilder pad = new MeshBuilder();
            pad.Box(0, new Vector3(0, -0.4f, 0), new Vector3(26f, 1f, 22f));
            MeshObject(gcs, "Pad", pad, mConcrete).transform.position = g;

            // guyed lattice mast, 30 m
            const float H = 30f;
            MeshBuilder mast = new MeshBuilder();
            Vector3[] legBase = new Vector3[3];
            for (int i = 0; i < 3; i++)
            {
                float a = i * 120f * Mathf.Deg2Rad;
                legBase[i] = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            }
            System.Func<int, float, Vector3> leg = (i, y) => legBase[i] * Mathf.Lerp(0.55f, 0.32f, y / H) + new Vector3(0f, y, 0f);
            for (int i = 0; i < 3; i++) mast.Cylinder(0, leg(i, 0f), leg(i, H), 0.045f, 0.035f, 6);
            for (float y = 0f; y < H - 0.1f; y += 1.5f)
            {
                for (int i = 0; i < 3; i++)
                {
                    int n = (i + 1) % 3;
                    mast.Cylinder(0, leg(i, y), leg(n, y), 0.015f, 0.015f, 4, false, false);
                    mast.Cylinder(0, leg(i, y), leg(n, y + 1.5f), 0.012f, 0.012f, 4, false, false);
                }
            }
            // antennas: omni whips, sector panels, a dish aimed at the operating area
            mast.Cylinder(0, new Vector3(0, H, 0), new Vector3(0, H + 3.2f, 0), 0.03f, 0.015f, 6);
            mast.Cylinder(1, new Vector3(0, H + 1.2f, 0), new Vector3(0, H + 2.6f, 0), 0.045f, 0.045f, 8);
            for (int k = 0; k < 3; k++)
            {
                Quaternion q = Quaternion.Euler(0f, k * 120f + 60f, 0f);
                mast.Box(1, q * new Vector3(0, H - 1.2f, 0.62f), new Vector3(0.32f, 1.3f, 0.12f), q);
                mast.Cylinder(0, q * new Vector3(0, H - 1.2f, 0.3f), q * new Vector3(0, H - 1.2f, 0.56f), 0.02f, 0.02f, 4);
            }
            Vector3 dishC = new Vector3(0.0f, H - 4f, 0.75f);
            mast.Cylinder(1, dishC + new Vector3(0, 0, 0.25f), dishC, 0.7f, 0.08f, 20);
            mast.Cylinder(0, dishC + new Vector3(0, 0, 0.25f), dishC + new Vector3(0, 0, 0.9f), 0.015f, 0.015f, 4);
            mast.Cylinder(0, new Vector3(0, H - 4f, 0.2f), dishC, 0.03f, 0.03f, 4);
            // guy wires to three ground anchors
            for (int i = 0; i < 3; i++)
            {
                float a = (i * 120f + 60f) * Mathf.Deg2Rad;
                Vector3 anchor = new Vector3(Mathf.Sin(a) * 17f, -0.1f, Mathf.Cos(a) * 17f);
                mast.Cylinder(0, anchor, new Vector3(0f, H * 0.66f, 0f) + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * 0.4f, 0.012f, 0.012f, 3, false, false);
                mast.Cylinder(0, anchor, new Vector3(0f, H * 0.33f, 0f) + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * 0.45f, 0.012f, 0.012f, 3, false, false);
                mast.Box(2, anchor, new Vector3(0.6f, 0.3f, 0.6f));
            }
            MeshObject(gcs, "Mast", mast, mGalv, mOlive, mConcrete).transform.position = g;
            w.MastTop = g + new Vector3(0f, H + 2.5f, 0f);

            // 20 ft container shelter with door and air conditioner
            MeshBuilder shelter = new MeshBuilder();
            shelter.Box(0, new Vector3(0, 1.3f, 0), new Vector3(2.44f, 2.6f, 6.06f));
            for (float z = -2.8f; z <= 2.81f; z += 0.4f) shelter.Box(0, new Vector3(1.235f, 1.3f, z), new Vector3(0.03f, 2.4f, 0.12f));
            shelter.Box(1, new Vector3(1.25f, 1.05f, 1.6f), new Vector3(0.04f, 2.0f, 0.9f));
            shelter.Box(2, new Vector3(-1.4f, 1.6f, -1.5f), new Vector3(0.35f, 0.8f, 1.0f));
            shelter.Box(3, new Vector3(1.24f, 1.7f, -1.2f), new Vector3(0.05f, 0.6f, 0.9f));
            GameObject sh = MeshObject(gcs, "Shelter", shelter, mOlive, mRubber, mGalv, mGlassDark);
            sh.transform.position = g + new Vector3(-8.5f, 0f, 3.5f);
            sh.transform.rotation = Quaternion.Euler(0f, 8f, 0f);

            // generator and fuel drums
            MeshBuilder gen = new MeshBuilder();
            gen.Box(0, new Vector3(0, 0.7f, 0), new Vector3(1.2f, 1.4f, 2.1f));
            gen.Cylinder(1, new Vector3(0.3f, 1.4f, -0.7f), new Vector3(0.3f, 2.0f, -0.7f), 0.05f, 0.05f, 6);
            for (int i = 0; i < 4; i++) gen.Cylinder(2, new Vector3(-1.5f + (i % 2) * 0.62f, 0f, 0.2f + (i / 2) * 0.62f), new Vector3(-1.5f + (i % 2) * 0.62f, 0.88f, 0.2f + (i / 2) * 0.62f), 0.29f, 0.29f, 14);
            GameObject ge = MeshObject(gcs, "Generator", gen, mOlive, mRubber, mGalv);
            ge.transform.position = g + new Vector3(-8f, 0f, -5f);

            GameObject truck = Vehicles.Military(gcs, 2);
            truck.transform.position = g + new Vector3(7f, 0f, -5f);
            truck.transform.rotation = Quaternion.Euler(0f, 200f, 0f);

            // operator tent
            MeshBuilder tent = new MeshBuilder();
            tent.GableRoof(0, 0, new Vector3(0, 1.0f, 0), 3.2f, 4.5f, 1.2f, 0.1f);
            tent.Box(0, new Vector3(0, 0.5f, 0), new Vector3(3.2f, 1.0f, 4.5f));
            GameObject te = MeshObject(gcs, "Tent", tent, mCanvas);
            te.transform.position = g + new Vector3(8f, 0f, 6f);
            te.transform.rotation = Quaternion.Euler(0f, -15f, 0f);
        }

        // =====================================================================================
        // Village along the main road

        static void BuildVillage(Transform root, World w)
        {
            InitMaterials();
            Material plasterW = Mats.Photo("painted_plaster_wall", new Color(0.93f, 0.91f, 0.86f), 3f, 0.1f);
            Material plasterC = Mats.Photo("clay_plaster", new Color(1f, 0.93f, 0.82f), 3f, 0.1f);
            Material slate = Mats.Photo("grey_roof_01", new Color(0.78f, 0.8f, 0.82f), 2.5f, 0.25f);
            Material tiles = Mats.Photo("roof_07", new Color(0.95f, 0.85f, 0.8f), 2.5f, 0.2f);
            Material plinth = Mats.Photo("concrete_floor_02", new Color(0.6f, 0.6f, 0.58f), 2f, 0.1f);
            Material frame = Mats.Solid(new Color(0.85f, 0.85f, 0.82f), 0.3f);
            // slots: 0 white plaster, 1 clay plaster, 2 slate, 3 tiles, 4 wood, 5 glass, 6 plinth, 7 window frames
            MeshBuilder mb = new MeshBuilder();
            System.Random rng = new System.Random(777);
            int houses = 0;
            for (int side = -1; side <= 1; side += 2)
            {
                float x = -700f + (float)rng.NextDouble() * 20f;
                while (x < 700f)
                {
                    float step = 30f + (float)rng.NextDouble() * 14f;
                    x += step;
                    if (rng.NextDouble() < 0.12) continue;   // empty plot
                    Vector2 p, dir;
                    RoadPoint(mainRoad, x, out p, out dir);
                    Vector2 nrm = new Vector2(-dir.y, dir.x) * side;
                    float setback = 15f + (float)rng.NextDouble() * 4f;
                    Vector2 c = p + nrm * setback;
                    if (Vector2.Distance(c, target) < 115f) continue;
                    if (DistToRoad(roads[1], c.x, c.y) < 16f) continue;
                    // house frame: local +z points away from the road, local x runs along it
                    float yaw = Mathf.Atan2(nrm.x, nrm.y) * Mathf.Rad2Deg;
                    House(mb, rng, new Vector3(c.x, w.Ground(c.x, c.y), c.y), yaw);
                    houses++;
                    // a car parked in the front yard of some houses
                    if (rng.NextDouble() < 0.35)
                    {
                        Vector2 cp = p + nrm * (setback - 9f) + dir * ((float)rng.NextDouble() * 8f - 4f);
                        AddCivilian(root, w, rng.NextDouble() < 0.75 ? 0 : 1, rng.Next(Vehicles.CarColorCount), cp,
                            Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg + (rng.NextDouble() < 0.5 ? 0f : 180f) + (float)rng.NextDouble() * 20f - 10f);
                    }
                }
            }
            GameObject v = MeshObject(root, "Village", mb, plasterW, plasterC, slate, tiles, mWood, mGlassDark, plinth, frame);
            v.isStatic = true;

            // civilian traffic near the target: what a careless detector would confuse with the target
            Vector2 rp, rd;
            RoadPoint(mainRoad, target.x - 55f, out rp, out rd);
            AddCivilian(root, w, 0, 1, rp + new Vector2(-rd.y, rd.x) * 2.5f, Mathf.Atan2(rd.x, rd.y) * Mathf.Rad2Deg);
            RoadPoint(mainRoad, target.x + 70f, out rp, out rd);
            AddCivilian(root, w, 1, 3, rp - new Vector2(-rd.y, rd.x) * 2.5f, Mathf.Atan2(rd.x, rd.y) * Mathf.Rad2Deg + 180f);
            // tractors working in fields
            System.Random fr = new System.Random(4711);
            int tractors = 0;
            for (int tries = 0; tries < 400 && tractors < 4; tries++)
            {
                Vector2 q = target + new Vector2((float)fr.NextDouble() * 1400f - 700f, (float)fr.NextDouble() * 1400f - 900f);
                if (Vector2.Distance(q, target) < 180f || !IsOpenGround(q.x, q.y)) continue;
                AddCivilian(root, w, 2, fr.Next(Vehicles.CarColorCount), q, (float)fr.NextDouble() * 360f);
                tractors++;
            }
        }

        static void AddCivilian(Transform root, World w, int kind, int color, Vector2 pos, float yaw)
        {
            GameObject car = Vehicles.Civilian(root, kind, color);
            car.transform.position = new Vector3(pos.x, w.Ground(pos.x, pos.y) - 0.02f, pos.y);
            car.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            w.CivilianRenderers.Add(car.GetComponent<Renderer>());
        }

        /// <summary>Open, flat-ish ground away from forests, windbreaks, roads and the village (for placing vehicles).</summary>
        public static bool IsOpenGround(float x, float z)
        {
            if (x < Origin.x + 400f || x > Origin.x + TerrainSize - 400f || z < Origin.y + 400f || z > Origin.y + TerrainSize - 400f) return false;
            if (ForestMask(x, z) > 0.1f || Ravine(x, z) > 0.2f) return false;
            float dMain;
            if (InVillage(x, z, out dMain)) return false;
            FieldCell f = Field(x, z);
            if (f.Windbreak && f.LeftEdge < 20f) return false;
            float nearestRoad;
            if (RoadWeight(x, z, out nearestRoad) > 0f && nearestRoad < 6f) return false;
            return true;
        }

        public static float GroundHeightRaw(float x, float z) { return Height(x, z); }

        static void RoadPoint(Road r, float x, out Vector2 p, out Vector2 dir)
        {
            for (int i = 0; i + 1 < r.P.Length; i++)
            {
                Vector2 a = r.P[i], b = r.P[i + 1];
                if (x >= a.x && x <= b.x)
                {
                    float t = (x - a.x) / (b.x - a.x);
                    p = Vector2.Lerp(a, b, t);
                    dir = (b - a).normalized;
                    return;
                }
            }
            p = r.P[0]; dir = Vector2.right;
        }

        static void House(MeshBuilder mb, System.Random rng, Vector3 basePos, float yaw)
        {
            float W = 7.5f + (float)rng.NextDouble() * 3f;    // along the road
            float D = 8f + (float)rng.NextDouble() * 3f;
            float H = 2.9f + (float)rng.NextDouble() * 0.5f;
            float rise = 2.0f + (float)rng.NextDouble() * 1.2f;
            int wall = rng.NextDouble() < 0.6 ? 0 : 1;
            int roof = rng.NextDouble() < 0.55 ? 2 : 3;
            Matrix4x4 saved = mb.M;
            mb.M = Matrix4x4.TRS(basePos, Quaternion.Euler(0f, yaw, 0f), Vector3.one);

            mb.Box(6, new Vector3(0, -0.3f, 0), new Vector3(W + 0.3f, 1.2f, D + 0.3f));
            mb.Box(wall, new Vector3(0, H * 0.5f + 0.3f, 0), new Vector3(W, H, D));
            // ridge runs along the road (local x): build the roof in a frame rotated by 90 degrees
            Matrix4x4 houseM = mb.M;
            mb.M = houseM * Matrix4x4.Rotate(Quaternion.Euler(0f, 90f, 0f));
            mb.GableRoof(roof, wall, new Vector3(0, H + 0.3f, 0), D, W, rise, 0.45f);
            mb.M = houseM;
            // chimney
            mb.Box(6, new Vector3(W * 0.22f, H + 0.3f + rise * 0.75f, D * 0.12f), new Vector3(0.5f, 1.6f, 0.5f));
            // windows on the street side (local -z faces the road) and on the gable ends
            float faceZ = -D * 0.5f;
            int nw = W > 9f ? 3 : 2;
            for (int i = 0; i < nw; i++)
            {
                float x = -W * 0.5f + W * (i + 0.5f) / nw;
                Window(mb, new Vector3(x, 0.3f + H * 0.55f, faceZ), Vector3.back);
            }
            Window(mb, new Vector3(W * 0.5f, 0.3f + H * 0.55f, -D * 0.15f), Vector3.right);
            Window(mb, new Vector3(-W * 0.5f, 0.3f + H * 0.55f, D * 0.2f), Vector3.left);
            Window(mb, new Vector3(W * 0.2f, 0.3f + H * 0.55f, D * 0.5f), Vector3.forward);
            // door on a gable end, small porch roof
            mb.Box(4, new Vector3(W * 0.5f + 0.04f, 0.3f + 1.05f, D * 0.25f), new Vector3(0.1f, 2.1f, 1.0f));
            mb.Box(4, new Vector3(W * 0.5f + 0.7f, 0.3f + 2.4f, D * 0.25f), new Vector3(1.4f, 0.08f, 1.8f), Quaternion.Euler(0, 0, -8f));
            // shed behind the house
            float sx = ((float)rng.NextDouble() - 0.5f) * W, sz = D * 0.5f + 7f + (float)rng.NextDouble() * 6f;
            mb.Box(4, new Vector3(sx, 1.1f, sz), new Vector3(4f, 2.4f, 3f));
            mb.GableRoof(2, 4, new Vector3(sx, 2.3f, sz), 4f, 3f, 0.8f, 0.3f);
            // street fence
            float fz = -D * 0.5f - 3.5f;
            mb.Box(4, new Vector3(0, 0.6f, fz), new Vector3(W + 14f, 1.2f, 0.06f));
            for (float fx = -(W + 14f) * 0.5f; fx <= (W + 14f) * 0.5f; fx += 2.5f) mb.Box(4, new Vector3(fx, 0.7f, fz), new Vector3(0.12f, 1.4f, 0.12f));
            mb.M = saved;
        }

        static void Window(MeshBuilder mb, Vector3 c, Vector3 outward)
        {
            Quaternion q = Quaternion.LookRotation(outward);
            mb.Box(7, c + outward * 0.03f, new Vector3(1.3f, 1.45f, 0.08f), q);
            mb.Box(5, c + outward * 0.06f, new Vector3(1.05f, 1.2f, 0.06f), q);
            mb.Box(7, c + outward * 0.1f + Vector3.down * 0.66f, new Vector3(1.4f, 0.06f, 0.18f), q);
        }

        // =====================================================================================
        // Trees: forests, ravine woods, windbreaks, village gardens (GPU-instanced)

        static void BuildTrees(World w, InstancedTrees forest)
        {
            Mesh conifer = ConiferMesh(false), broad = BroadleafMesh(false), poplar = PoplarMesh(false);
            Mesh coniferLod = ConiferMesh(true), broadLod = BroadleafMesh(true), poplarLod = PoplarMesh(true);
            Material bark = Mats.Solid(new Color(0.22f, 0.18f, 0.14f), 0.1f);
            Material needles = Mats.Solid(new Color(0.85f, 0.9f, 0.85f), 0.08f);
            needles.mainTexture = ProcTex.Needles; needles.SetTexture("_BaseMap", ProcTex.Needles);
            Material leavesA = Mats.Solid(new Color(0.8f, 0.82f, 0.74f), 0.08f);
            leavesA.mainTexture = ProcTex.Foliage; leavesA.SetTexture("_BaseMap", ProcTex.Foliage);
            Material leavesB = Mats.Solid(new Color(0.72f, 0.76f, 0.56f), 0.08f);
            leavesB.mainTexture = ProcTex.Foliage; leavesB.SetTexture("_BaseMap", ProcTex.Foliage);

            // crowns: a dark inner volume plus leaf-cluster cards that give the leafy outline
            Material cardsA = Mats.Cutout(ProcTex.BrambleScrub, new Color(0.82f, 0.95f, 0.62f), 0.4f, 0.05f);
            Material cardsB = Mats.Cutout(ProcTex.BrambleScrub, new Color(0.95f, 0.98f, 0.55f), 0.4f, 0.05f);
            int kConifer = forest.AddKind(conifer, coniferLod, bark, needles);
            int kBroadA = forest.AddKind(broad, broadLod, new[] { bark, leavesA, cardsA }, 5200f, 1100f, 750f);
            int kBroadB = forest.AddKind(broad, broadLod, new[] { bark, leavesB, cardsB }, 5200f, 1100f, 750f);
            int kPoplar = forest.AddKind(poplar, poplarLod, new[] { bark, leavesB, cardsB }, 5200f, 1100f, 750f);

            System.Random rng = new System.Random(99);
            float half = TerrainSize * 0.5f - 120f;
            Vector2 c0 = Origin + new Vector2(TerrainSize * 0.5f, TerrainSize * 0.5f);

            // forests and ravine woods: jittered grid
            const float sp = 10.5f;
            for (float z = c0.y - half; z < c0.y + half; z += sp)
            {
                for (float x = c0.x - half; x < c0.x + half; x += sp)
                {
                    float px = x + ((float)rng.NextDouble() - 0.5f) * sp * 0.9f;
                    float pz = z + ((float)rng.NextDouble() - 0.5f) * sp * 0.9f;
                    float f = ForestMask(px, pz);
                    if (f < 0.5f || rng.NextDouble() > f) continue;
                    float dist = Vector2.Distance(new Vector2(px, pz), c0);
                    if (dist > 2400f && rng.NextDouble() < 0.4) continue;    // thinner far away, hidden by haze anyway
                    float nearestRoad;
                    if (RoadWeight(px, pz, out nearestRoad) > 0f || nearestRoad < 9f) continue;
                    float dMain;
                    if (InVillage(px, pz, out dMain)) continue;
                    bool con = Noise.Fbm(px * 0.003f + 70f, pz * 0.003f, 2) > 0.52f;
                    float h = con ? 15f + (float)rng.NextDouble() * 9f : 11f + (float)rng.NextDouble() * 7f;
                    float wd = h * (con ? 0.95f : 0.9f) * (0.85f + (float)rng.NextDouble() * 0.3f);
                    forest.Add(con ? kConifer : (rng.NextDouble() < 0.5 ? kBroadA : kBroadB),
                        new Vector3(px, w.Ground(px, pz) - 0.3f, pz), h, wd, (float)rng.NextDouble() * 360f);
                }
            }

            // windbreaks: rows of poplars or broadleaves along field edges
            float ca = Mathf.Cos(FieldAngle), sa = Mathf.Sin(FieldAngle);
            for (int col = -30; col <= 30; col++)
            {
                if (MeshBuilder.Hash01(77, col, 0) >= WindbreakP) continue;
                float u = col * ColW + 3.5f;
                for (float wv = -3200f; wv < 3200f; wv += 7f)
                {
                    {
                        float uu = u + ((float)rng.NextDouble() - 0.5f) * 1.5f;
                        float px = uu * ca - wv * sa, pz = uu * sa + wv * ca;
                        if (Mathf.Abs(px - c0.x) > half || Mathf.Abs(pz - c0.y) > half) continue;
                        FieldCell fc = Field(px, pz);
                        if (!fc.Windbreak || fc.LeftEdge > 7f) continue;
                        if (rng.NextDouble() < 0.12) continue;   // gaps
                        float nearestRoad;
                        if (RoadWeight(px, pz, out nearestRoad) > 0f || nearestRoad < 8f) continue;
                        float dMain;
                        if (InVillage(px, pz, out dMain)) continue;
                        if (Mathf.Sqrt(px * px + pz * pz) < 160f || Vector2.Distance(new Vector2(px, pz), target) < 160f) continue;
                        if (Vector2.Distance(new Vector2(px, pz), OutpostXZ) < 55f) continue;
                        bool pop = MeshBuilder.Hash01(31, col, 0) < 0.5f;
                        float h = pop ? 17f + (float)rng.NextDouble() * 7f : 9f + (float)rng.NextDouble() * 5f;
                        float wd = pop ? h * 0.45f : h * 0.8f;
                        forest.Add(pop ? kPoplar : kBroadB, new Vector3(px, w.Ground(px, pz) - 0.3f, pz), h, wd, (float)rng.NextDouble() * 360f);
                    }
                }
            }

            // village gardens: fruit trees behind the houses
            for (int i = 0; i < 420; i++)
            {
                float px = -700f + (float)rng.NextDouble() * 1400f;
                Vector2 p, dir;
                RoadPoint(mainRoad, px, out p, out dir);
                float side = rng.NextDouble() < 0.5 ? -1f : 1f;
                Vector2 q = p + new Vector2(-dir.y, dir.x) * side * (32f + (float)rng.NextDouble() * 40f) + dir * ((float)rng.NextDouble() * 10f);
                if (Vector2.Distance(q, target) < 120f || DistToRoad(roads[1], q.x, q.y) < 10f) continue;
                float h = 5f + (float)rng.NextDouble() * 4f;
                forest.Add(rng.NextDouble() < 0.5 ? kBroadA : kBroadB, new Vector3(q.x, w.Ground(q.x, q.y) - 0.2f, q.y), h, h * 1.0f, (float)rng.NextDouble() * 360f);
            }

        }

        // Unit-height tree meshes (scaled per instance). Submesh 0 = trunk, 1 = crown. lod = far version.
        static Mesh ConiferMesh(bool lod)
        {
            MeshBuilder mb = new MeshBuilder();
            mb.Cylinder(0, Vector3.zero, new Vector3(0, 0.3f, 0), 0.03f, 0.02f, lod ? 4 : 6, false, false);
            mb.UvScale = 6f;
            int tiers = lod ? 2 : 4;
            for (int k = 0; k < tiers; k++)
            {
                float y0 = lod ? 0.14f + k * 0.38f : 0.14f + k * 0.2f;
                float r = lod ? 0.3f * (1f - k * 0.4f) : 0.3f * (1f - k * 0.2f);
                float len = lod ? 0.5f : 0.36f;
                mb.Cylinder(1, new Vector3(0, y0, 0), new Vector3(0, y0 + len, 0), r, 0f, lod ? 6 : 9, true, false);
            }
            return mb.ToMesh(lod ? "conifer_lod" : "conifer");
        }

        static Mesh BroadleafMesh(bool lod)
        {
            MeshBuilder mb = new MeshBuilder();
            mb.Cylinder(0, Vector3.zero, new Vector3(0.02f, 0.5f, 0), 0.045f, 0.03f, lod ? 4 : 6, false, false);
            mb.UvScale = 5f;
            if (lod)
            {
                mb.Sphere(1, new Vector3(0f, 0.66f, 0f), new Vector3(0.33f, 0.26f, 0.33f), 7, 4, 0.1f, 1);
                mb.UvScale = 1f;
                LeafCards(mb, 2, new Vector3(0f, 0.68f, 0f), new Vector3(0.36f, 0.28f, 0.36f), 12, 0.42f, 11);
                return mb.ToMesh("broadleaf_lod");
            }
            mb.Cylinder(0, new Vector3(0.02f, 0.35f, 0), new Vector3(0.14f, 0.6f, 0.05f), 0.02f, 0.012f, 4, false, false);
            mb.Cylinder(0, new Vector3(0.02f, 0.4f, 0), new Vector3(-0.12f, 0.62f, -0.06f), 0.02f, 0.012f, 4, false, false);
            mb.Sphere(1, new Vector3(0f, 0.66f, 0f), new Vector3(0.3f, 0.24f, 0.3f), 9, 6, 0.12f, 1);
            mb.Sphere(1, new Vector3(0.16f, 0.58f, 0.08f), new Vector3(0.2f, 0.17f, 0.2f), 7, 5, 0.12f, 2);
            mb.Sphere(1, new Vector3(-0.14f, 0.6f, -0.1f), new Vector3(0.21f, 0.18f, 0.2f), 7, 5, 0.12f, 3);
            mb.Sphere(1, new Vector3(0.02f, 0.82f, -0.02f), new Vector3(0.19f, 0.15f, 0.19f), 7, 5, 0.12f, 4);
            mb.UvScale = 1f;
            LeafCards(mb, 2, new Vector3(0f, 0.68f, 0f), new Vector3(0.37f, 0.29f, 0.37f), 40, 0.3f, 12);
            return mb.ToMesh("broadleaf");
        }

        static Mesh PoplarMesh(bool lod)
        {
            MeshBuilder mb = new MeshBuilder();
            mb.Cylinder(0, Vector3.zero, new Vector3(0, 0.4f, 0), 0.03f, 0.02f, lod ? 4 : 6, false, false);
            mb.UvScale = 6f;
            mb.Sphere(1, new Vector3(0f, 0.6f, 0f), new Vector3(0.2f, 0.4f, 0.2f), lod ? 6 : 9, lod ? 5 : 8, 0.1f, 7);
            mb.UvScale = 1f;
            LeafCards(mb, 2, new Vector3(0f, 0.6f, 0f), new Vector3(0.22f, 0.43f, 0.22f), lod ? 10 : 30, lod ? 0.3f : 0.2f, 13);
            return mb.ToMesh(lod ? "poplar_lod" : "poplar");
        }
    }

    /// <summary>
    /// Draws many trees with GPU instancing, grouped in spatial cells: near cells use the detailed mesh
    /// and cast shadows, far cells use a low-poly mesh without shadows, very far cells are skipped (haze).
    /// </summary>
    public sealed class InstancedTrees : MonoBehaviour
    {
        const float CellSize = 750f;
        const float LodDistance = 900f, ShadowDistance = 1100f, MaxDistance = 5200f;

        sealed class Kind
        {
            public Mesh Mesh, Lod;
            public Material[] Mats;
            public float MaxDist, ShadowDist, Cell;
            public readonly Dictionary<long, List<Matrix4x4>> Cells = new Dictionary<long, List<Matrix4x4>>();
        }

        sealed class Batch
        {
            public Mesh Mesh, Lod;
            public Material Mat;
            public int Submesh;
            public Matrix4x4[] Data;
            public Bounds Bounds;
            public float MaxDist, ShadowDist;
        }

        readonly List<Kind> kinds = new List<Kind>();
        readonly List<Batch> batches = new List<Batch>();
        public int Count { get; private set; }

        public int AddKind(Mesh mesh, Mesh lod, Material trunk, Material crown)
        {
            return AddKind(mesh, lod, new[] { trunk, crown }, MaxDistance, ShadowDistance, CellSize);
        }

        /// <summary>One material per submesh. Smaller things get a shorter draw distance and smaller cells.</summary>
        public int AddKind(Mesh mesh, Mesh lod, Material[] mats, float maxDistance, float shadowDistance, float cellSize)
        {
            for (int i = 0; i < mats.Length; i++) mats[i].enableInstancing = true;
            Kind k = new Kind();
            k.Mesh = mesh;
            k.Lod = lod;
            k.Mats = mats;
            k.MaxDist = maxDistance; k.ShadowDist = shadowDistance; k.Cell = cellSize;
            kinds.Add(k);
            return kinds.Count - 1;
        }

        public void Add(int kind, Vector3 pos, float height, float width, float yaw)
        {
            float cell = kinds[kind].Cell;
            long key = ((long)Mathf.FloorToInt(pos.x / cell) << 32) ^ (uint)Mathf.FloorToInt(pos.z / cell);
            List<Matrix4x4> list;
            if (!kinds[kind].Cells.TryGetValue(key, out list)) { list = new List<Matrix4x4>(); kinds[kind].Cells[key] = list; }
            list.Add(Matrix4x4.TRS(pos, Quaternion.Euler(0f, yaw, 0f), new Vector3(width, height, width)));
            Count++;
        }

        public void Finish()
        {
            foreach (Kind k in kinds)
            {
                foreach (KeyValuePair<long, List<Matrix4x4>> cell in k.Cells)
                {
                    List<Matrix4x4> all = cell.Value;
                    for (int start = 0; start < all.Count; start += 1023)
                    {
                        int n = Mathf.Min(1023, all.Count - start);
                        Matrix4x4[] data = all.GetRange(start, n).ToArray();
                        Bounds b = new Bounds(data[0].GetColumn(3), Vector3.zero);
                        for (int i = 0; i < n; i++) b.Encapsulate(data[i].GetColumn(3));
                        b.Expand(new Vector3(30f, 60f, 30f));
                        for (int s = 0; s < k.Mesh.subMeshCount && s < k.Lod.subMeshCount && s < k.Mats.Length; s++)
                        {
                            Batch bt = new Batch();
                            bt.Mesh = k.Mesh; bt.Lod = k.Lod; bt.Mat = k.Mats[s]; bt.Submesh = s; bt.Data = data; bt.Bounds = b;
                            bt.MaxDist = k.MaxDist; bt.ShadowDist = k.ShadowDist;
                            batches.Add(bt);
                        }
                    }
                }
            }
        }

        void LateUpdate()
        {
            Camera cam = Camera.main;
            Submit(cam != null ? cam.transform.position : Vector3.zero);
        }

        /// <summary>
        /// Queues this frame's tree draws. Called right before a manual Camera.Render with that camera as
        /// onlyFor, so feed and Recon cameras get trees without drawing them twice in the main view.
        /// </summary>
        public void Submit(Vector3 cp, Camera onlyFor = null)
        {
            for (int i = 0; i < batches.Count; i++)
            {
                Batch b = batches[i];
                float d2 = b.Bounds.SqrDistance(cp);
                if (d2 > b.MaxDist * b.MaxDist) continue;
                RenderParams rp = new RenderParams(b.Mat);
                rp.camera = onlyFor;
                rp.worldBounds = b.Bounds;
                rp.shadowCastingMode = d2 < b.ShadowDist * b.ShadowDist ? ShadowCastingMode.On : ShadowCastingMode.Off;
                rp.receiveShadows = true;
                Graphics.RenderMeshInstanced(rp, d2 < LodDistance * LodDistance ? b.Mesh : b.Lod, b.Submesh, b.Data);
            }
        }
    }
}
