using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Patr.Viewer
{
    /// <summary>
    /// Plant cover: trees with leafy crowns, bushes and reeds (all GPU-instanced), grass on the terrain
    /// (Unity terrain details, with wind), and the wire obstacle in front of the enemy trench.
    /// </summary>
    public static partial class WorldBuilder
    {
        static void BuildVegetation(Transform root, World w, InstancedTrees inst)
        {
            BuildTrees(w, inst);
            BuildScrub(w, inst);
            BuildGrass(w.Terrain, 2048, 11f);
            if (w.Detail != null) BuildGrass(w.Detail, 512, 2.4f);
            BuildWire(root, w);
        }

        // ------------------------------------------------------------------ leafy crowns

        /// <summary>
        /// Leaf-cluster cards scattered over an ellipsoid. Their normals point away from the crown centre, so the
        /// crown is shaded as one rounded volume while its outline is made of leaves.
        /// </summary>
        static void LeafCards(MeshBuilder mb, int slot, Vector3 c, Vector3 radii, int count, float size, int seed)
        {
            System.Random r = new System.Random(seed);
            for (int i = 0; i < count; i++)
            {
                float u = (float)r.NextDouble() * 2f - 1f, a = (float)r.NextDouble() * Mathf.PI * 2f;
                float s = Mathf.Sqrt(1f - u * u);
                Vector3 dir = new Vector3(s * Mathf.Cos(a), u * 0.85f + 0.15f, s * Mathf.Sin(a)).normalized;
                Vector3 p = c + Vector3.Scale(dir, radii) * (0.72f + 0.33f * (float)r.NextDouble());
                // the card faces outwards with a random tilt and roll
                Vector3 n = (dir + new Vector3((float)r.NextDouble() - 0.5f, (float)r.NextDouble() - 0.5f, (float)r.NextDouble() - 0.5f) * 0.9f).normalized;
                Vector3 right = Vector3.Cross(Mathf.Abs(n.y) > 0.9f ? Vector3.right : Vector3.up, n).normalized;
                Vector3 up = Vector3.Cross(n, right);
                Quaternion roll = Quaternion.AngleAxis((float)r.NextDouble() * 360f, n);
                right = roll * right; up = roll * up;
                float h = size * (0.75f + 0.5f * (float)r.NextDouble()) * 0.5f;
                mb.Quad(slot, p - right * h - up * h, p + right * h - up * h, p + right * h + up * h, p - right * h + up * h, dir,
                        new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1));
            }
        }

        // ------------------------------------------------------------------ bushes and reeds

        static Mesh BushMesh()
        {
            MeshBuilder mb = new MeshBuilder();
            for (int k = 0; k < 3; k++)
            {
                float a = k * Mathf.PI / 3f + 0.2f;
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.5f;
                Vector3 n = (Vector3.up * 1.4f + new Vector3(-d.z, 0f, d.x)).normalized;
                mb.Quad(0, -d, d, d + Vector3.up, -d + Vector3.up, n, new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1));
            }
            // a tilted card on top, so the bush is also there when seen from above
            mb.Quad(0, new Vector3(-0.42f, 0.5f, -0.42f), new Vector3(0.42f, 0.62f, -0.42f), new Vector3(0.42f, 0.5f, 0.42f), new Vector3(-0.42f, 0.38f, 0.42f),
                    Vector3.up, new Vector2(0, 0.2f), new Vector2(1, 0.2f), new Vector2(1, 1), new Vector2(0, 1));
            return mb.ToMesh("bush");
        }

        static Mesh ReedMesh()
        {
            MeshBuilder mb = new MeshBuilder();
            for (int k = 0; k < 2; k++)
            {
                float a = k * Mathf.PI / 2f + 0.4f;
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.5f;
                mb.Quad(0, -d, d, d + Vector3.up, -d + Vector3.up, Vector3.up, new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1));
            }
            return mb.ToMesh("reeds");
        }

        static void BuildScrub(World w, InstancedTrees inst)
        {
            Mesh bush = BushMesh(), reed = ReedMesh();
            Material scrubA = Mats.Cutout(ProcTex.BrambleScrub, new Color(0.9f, 0.95f, 0.8f), 0.4f, 0.05f);
            Material scrubB = Mats.Cutout(ProcTex.BrambleScrub, new Color(1.0f, 0.9f, 0.62f), 0.4f, 0.05f);
            Material reedM = Mats.Cutout(ProcTex.SteppeReed, new Color(0.95f, 0.92f, 0.75f), 0.35f, 0.05f);
            int kA = inst.AddKind(bush, bush, new[] { scrubA }, 1500f, 260f, 250f);
            int kB = inst.AddKind(bush, bush, new[] { scrubB }, 1500f, 260f, 250f);
            int kReed = inst.AddKind(reed, reed, new[] { reedM }, 700f, 0f, 250f);

            System.Random rng = new System.Random(2718);
            float half = TerrainSize * 0.5f - 150f;
            Vector2 c0 = Origin + new Vector2(TerrainSize * 0.5f, TerrainSize * 0.5f);
            Vector2 gcs = Vector2.zero;
            int placed = 0;
            for (int n = 0; n < 520000; n++)
            {
                float x = c0.x + ((float)rng.NextDouble() * 2f - 1f) * half, z = c0.y + ((float)rng.NextDouble() * 2f - 1f) * half;
                double pick = rng.NextDouble();
                Vector2 q = new Vector2(x, z);
                if (q.magnitude < 60f) continue;
                float nearestRoad;
                if (RoadWeight(x, z, out nearestRoad) > 0f || nearestRoad < 4.5f) continue;
                float dT = Vector2.Distance(q, target), dO = Vector2.Distance(q, OutpostXZ);
                if (dT < 108f) continue;                       // the strongpoint itself is kept clear (fields of fire)
                if (dO < 16f) continue;
                float dMain;
                bool village = InVillage(x, z, out dMain);
                if (village && dMain < 14f) continue;

                FieldCell f = Field(x, z);
                float forest = ForestMask(x, z), rav = Ravine(x, z);
                float chance = 0f;
                bool reeds = false;
                if (rav > 0.35f) { chance = 0.5f; reeds = pick < 0.55; }
                else if (forest > 0.2f && forest < 0.6f) chance = 0.55f;             // forest edge
                else if (forest >= 0.6f) chance = 0.08f;                             // undergrowth
                else if (f.Windbreak && f.LeftEdge < 9f) chance = 0.7f;
                else if (f.EdgeDist < 2.6f && !(f.Track && f.RightEdge < 5f)) { chance = 0.55f; reeds = pick < 0.35; }
                else if (village) chance = 0.05f;
                else if (f.Layer == L_Dry) { chance = 0.035f; reeds = pick < 0.5; }  // rough pasture
                if (dT < 260f) chance = Mathf.Max(chance, 0.05f);                    // scrub on the hill's slopes
                if (dO < 70f) chance = Mathf.Max(chance, 0.4f);                      // the outpost hides in it
                if (chance <= 0f || rng.NextDouble() > chance) continue;

                float y = w.Ground(x, z) - 0.05f;
                float yaw = (float)rng.NextDouble() * 360f;
                if (reeds)
                {
                    float h = 1.1f + (float)rng.NextDouble() * 0.9f;
                    inst.Add(kReed, new Vector3(x, y, z), h, h * (0.9f + (float)rng.NextDouble() * 0.5f), yaw);
                }
                else
                {
                    float h = 0.9f + (float)rng.NextDouble() * (forest > 0.2f || rav > 0.35f ? 2.2f : 1.3f);
                    inst.Add(rng.NextDouble() < 0.6 ? kA : kB, new Vector3(x, y, z), h, h * (1.2f + (float)rng.NextDouble() * 0.6f), yaw);
                }
                placed++;
            }
        }

        // ------------------------------------------------------------------ grass (terrain details)

        static DetailPrototype GrassProto(Texture2D tex, float w0, float w1, float h0, float h1, Color healthy, Color dry)
        {
            DetailPrototype p = new DetailPrototype();
            p.usePrototypeMesh = false;
            p.prototypeTexture = tex;
            p.renderMode = DetailRenderMode.Grass;
            p.minWidth = w0; p.maxWidth = w1;
            p.minHeight = h0; p.maxHeight = h1;
            p.noiseSpread = 0.35f;
            p.healthyColor = healthy;
            p.dryColor = dry;
            return p;
        }

        /// <summary>
        /// Grass tufts wherever the ground texture is grass: lush on the green fields, dry and tall on rough
        /// pasture and field margins, thin under trees, none on ploughed land, roads, mud and dug earth.
        /// perCell = tufts per detail cell on full grass.
        /// </summary>
        static void BuildGrass(Terrain t, int res, float perCell)
        {
            TerrainData td = t.terrainData;
            td.SetDetailResolution(res, 32);
            td.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
            td.detailPrototypes = new[]
            {
                GrassProto(ProcTex.GrassTuft, 0.55f, 1.0f, 0.3f, 0.6f, new Color(0.62f, 0.70f, 0.46f), new Color(0.72f, 0.72f, 0.46f)),
                GrassProto(ProcTex.GrassTuft, 0.55f, 1.0f, 0.35f, 0.7f, new Color(0.95f, 0.88f, 0.55f), new Color(0.86f, 0.78f, 0.48f)),
                GrassProto(ProcTex.SteppeReed, 0.7f, 1.2f, 0.9f, 1.5f, new Color(0.95f, 0.9f, 0.68f), new Color(0.85f, 0.8f, 0.6f)),
            };
            int aw = td.alphamapWidth, ah = td.alphamapHeight;
            float[,,] alpha = td.GetAlphamaps(0, 0, aw, ah);
            int layers = td.alphamapLayers;
            int[,] green = new int[res, res], dry = new int[res, res], tall = new int[res, res];
            for (int j = 0; j < res; j++)
            {
                int aj = Mathf.Min(ah - 1, j * ah / res);
                for (int i = 0; i < res; i++)
                {
                    int ai = Mathf.Min(aw - 1, i * aw / res);
                    float wGreen = alpha[aj, ai, L_Green], wDry = alpha[aj, ai, L_Dry], wStubble = alpha[aj, ai, L_Stubble], wForest = alpha[aj, ai, L_Forest];
                    float bare = alpha[aj, ai, L_Dirt] + alpha[aj, ai, L_Plowed] + alpha[aj, ai, L_Rock];
                    if (layers > L_Mud) bare += alpha[aj, ai, L_Soil] + alpha[aj, ai, L_Mud];
                    if (bare > 0.55f) continue;
                    float h = MeshBuilder.Hash01(401, i, j), h2 = MeshBuilder.Hash01(733, i, j);
                    float keep = 1f - bare;
                    green[j, i] = Mathf.RoundToInt(wGreen * perCell * keep * (0.5f + h));
                    dry[j, i] = Mathf.RoundToInt((wDry * 0.9f + wStubble * 0.45f + wForest * 0.25f) * perCell * keep * (0.5f + h2));
                    tall[j, i] = wDry > 0.45f && h < 0.07f ? 1 : 0;
                }
            }
            td.SetDetailLayer(0, 0, 0, green);
            td.SetDetailLayer(0, 0, 1, dry);
            td.SetDetailLayer(0, 0, 2, tall);
            td.wavingGrassStrength = 0.35f;
            td.wavingGrassAmount = 0.28f;
            td.wavingGrassSpeed = 0.45f;
            td.wavingGrassTint = new Color(0.78f, 0.78f, 0.72f);
            t.detailObjectDistance = 170f;
            t.detailObjectDensity = 1f;
            t.drawTreesAndFoliage = true;
        }

        // ------------------------------------------------------------------ wire obstacle

        /// <summary>Concertina wire on pickets, 14 m in front of the fire trench, with gaps at the MG nests' lanes.</summary>
        static void BuildWire(Transform root, World w)
        {
            MeshBuilder wire = new MeshBuilder(), posts = new MeshBuilder();
            Vector2 prev = Vector2.zero;
            bool havePrev = false;
            for (float b = 104f; b <= 256f; b += 1.6f)
            {
                Vector2 p = Bearing(b, 99f + 1.2f * Mathf.Sin(b * 0.35f));
                bool gap = Mathf.Abs(b - mgYawA) < 5f || Mathf.Abs(b - mgYawB) < 5f || Mathf.Abs(b - 180f) < 4f;
                if (gap) { havePrev = false; continue; }
                float y = Height(p.x, p.y);
                posts.Box(0, new Vector3(p.x, y + 0.5f, p.y), new Vector3(0.05f, 1.1f, 0.05f));
                if (havePrev)
                {
                    float y0 = Height(prev.x, prev.y);
                    Vector3 a = new Vector3(prev.x, y0, prev.y), c = new Vector3(p.x, y, p.y);
                    Vector3 along = (c - a).normalized, side = Vector3.Cross(Vector3.up, along).normalized;
                    float len = Vector3.Distance(a, c) / 0.9f;
                    // two leaning coils and a flat one: the obstacle reads from the side and from above
                    foreach (float lean in new[] { -0.45f, 0.45f })
                        wire.Quad(0, a - side * lean, c - side * lean, c + side * lean + Vector3.up * 0.9f, a + side * lean + Vector3.up * 0.9f, Vector3.up,
                                  new Vector2(0, 0), new Vector2(len, 0), new Vector2(len, 1), new Vector2(0, 1));
                    wire.Quad(0, a - side * 0.45f + Vector3.up * 0.45f, c - side * 0.45f + Vector3.up * 0.45f, c + side * 0.45f + Vector3.up * 0.45f,
                              a + side * 0.45f + Vector3.up * 0.45f, Vector3.up, new Vector2(0, 0), new Vector2(len, 0), new Vector2(len, 1), new Vector2(0, 1));
                }
                prev = p;
                havePrev = true;
            }
            Texture2D tex = ProcTex.RazorWire;
            tex.wrapMode = TextureWrapMode.Repeat;
            Material m = Mats.Cutout(tex, new Color(0.62f, 0.62f, 0.6f), 0.4f, 0.55f, 0.8f);
            GameObject g = MeshObject(root, "Wire obstacle", wire, m);
            g.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            MeshObject(root, "Wire pickets", posts, mGalv);
        }
    }
}
