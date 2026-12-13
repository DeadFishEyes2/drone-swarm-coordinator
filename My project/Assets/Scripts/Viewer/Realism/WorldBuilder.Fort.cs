using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Patr.Viewer
{
    /// <summary>
    /// The enemy strongpoint at the target: a company position on a hill crest facing the friendly side (south),
    /// with a zigzag fire trench, communication trenches, two machine-gun nests, a concrete pillbox, log-and-earth
    /// dugouts, dug-in tanks and vehicles, a supply dump under a camouflage net, and soldiers.
    ///
    /// The 4 m main terrain is too coarse for 1.5 m trenches, so the 256 m around the target is a second terrain
    /// at 0.5 m resolution, with a matching hole cut in the main terrain. Its edges follow the main terrain's
    /// heights exactly, and it uses the same ground layers (plus trench soil and mud), resampled from the main
    /// splat map, so the seam is invisible.
    /// </summary>
    public static partial class WorldBuilder
    {
        const float TileSize = 256f;
        const int TileRes = 513, TileSplat = 512, TileLayers = 9;
        const int L_Soil = 7, L_Mud = 8;
        static Vector2 tileOrigin;
        static TerrainLayer[] mainLayers;

        sealed class Trench
        {
            public Vector2[] P;
            public float Half = 0.7f, Depth = 1.8f;
            public float Spoil = 0.45f;
            public Vector4 Box;
        }

        /// <summary>Oriented pit: vehicle revetment (with exit ramp and U-shaped berm) or a round nest.</summary>
        struct Pit
        {
            public Vector2 C, F;          // centre, forward (unit)
            public float HalfL, HalfW, Depth;
            public float Ramp;            // ramp length behind the pit (0 = none)
            public float BermH;           // berm height around front and sides (0 = none)
            public bool Round;
        }

        /// <summary>Ramp dug down from the surface at A to depth D at B (bunker and pillbox entrances).</summary>
        struct Ramp
        {
            public Vector2 A, B;
            public float Half, Depth;
        }

        sealed class Placed
        {
            public string Kind;           // "tank", "Launcher", "Radar", "Truck", "AaGun"
            public int AssetId;           // id in the core's enemy layout
            public int VehicleKind;
            public Vector2 P;
            public float Yaw;
        }

        sealed class Walker
        {
            public Transform T;
            public MeshFilter F;
            public Vector3[] Path;
            public float[] Cum;
            public float Speed, Offset;
        }

        static readonly List<Trench> trenches = new List<Trench>();
        static readonly List<Pit> pits = new List<Pit>();
        static readonly List<Ramp> ramps = new List<Ramp>();
        static readonly List<Vector4> fortCraters = new List<Vector4>();
        static readonly List<Vector2[]> paths = new List<Vector2[]>();          // trampled footpaths
        static readonly List<Vector3[]> tracks = new List<Vector3[]>();         // vehicle tracks: points + gauge in z of [0]
        static readonly List<Placed> vehicles = new List<Placed>();
        static Vector2 bunkerA, bunkerB, bunkerHQ, pillbox, dump, mgA, mgB;
        static float mgYawA, mgYawB;

        static Vector2 T(float x, float z) { return target + new Vector2(x, z); }

        static Vector2 Bearing(float deg, float r)
        {
            float a = deg * Mathf.Deg2Rad;
            return target + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * r;
        }

        /// <summary>The hill the strongpoint sits on (added to the terrain everywhere).</summary>
        static float FortHill(float x, float z)
        {
            return (float)Patr.Core.TerrainModel.FortHill(x, z);
        }

        // =====================================================================================
        // Layout

        static void MakeFortLayout()
        {
            trenches.Clear(); pits.Clear(); ramps.Clear(); fortCraters.Clear(); paths.Clear(); tracks.Clear(); vehicles.Clear();
            // positions come from the simulation core's layout (Patr.Core.Battlefield): what is drawn here is
            // what the core's weapons shoot from and what its Kamikaze drones are sent against
            layout = Patr.Core.Battlefield.Enemy();

            // fire trench: zigzag arc on the forward (south) slope
            List<Vector2> fire = new List<Vector2>();
            int n = 0;
            for (float b = 106f; b <= 254f; b += 5.8f, n++)
                fire.Add(Bearing(b, 84f + ((n & 1) == 0 ? 2.3f : -2.3f)));
            AddTrench(fire.ToArray(), 0.7f, 1.8f, 0.5f);

            // dugouts behind the line, entrances facing south
            bunkerA = At(Patr.Core.AssetKind.Dugout, 0); bunkerB = At(Patr.Core.AssetKind.Dugout, 1); bunkerHQ = At(Patr.Core.AssetKind.Dugout, 2);
            foreach (Vector2 b in new[] { bunkerA, bunkerB, bunkerHQ })
                ramps.Add(new Ramp { A = b + new Vector2(0f, -5.0f), B = b + new Vector2(0f, -2.25f), Half = 0.58f, Depth = 1.1f });

            // communication trenches from the dugouts to the fire trench
            AddTrench(new[] { T(44f, -9f), T(47f, -20f), T(45f, -32f), T(50f, -46f), T(52.5f, -57f), Bearing(140f, 83f) }, 0.6f, 1.6f, 0.35f);
            AddTrench(new[] { T(-46f, -7f), T(-49f, -18f), T(-46f, -30f), T(-52f, -44f), T(-54f, -56f), Bearing(220f, 83f) }, 0.6f, 1.6f, 0.35f);

            // machine-gun nests forward of the trench, joined by short stubs
            mgA = At(Patr.Core.AssetKind.MgNest, 0); mgB = At(Patr.Core.AssetKind.MgNest, 1);
            mgYawA = (float)Nth(Patr.Core.AssetKind.MgNest, 0).YawDeg; mgYawB = (float)Nth(Patr.Core.AssetKind.MgNest, 1).YawDeg;
            pits.Add(new Pit { C = mgA, Round = true, HalfL = 1.3f, HalfW = 1.3f, Depth = 0.62f });
            pits.Add(new Pit { C = mgB, Round = true, HalfL = 1.3f, HalfW = 1.3f, Depth = 0.62f });
            AddTrench(new[] { Bearing(mgYawA, 85f), Bearing(mgYawA, 89f) }, 0.55f, 1.2f, 0.2f);
            AddTrench(new[] { Bearing(mgYawB, 85f), Bearing(mgYawB, 89f) }, 0.55f, 1.2f, 0.2f);

            // concrete pillbox at the front salient, rear entrance towards the trench
            pillbox = At(Patr.Core.AssetKind.Pillbox, 0);
            ramps.Add(new Ramp { A = pillbox + new Vector2(0f, 4.3f), B = pillbox + new Vector2(0f, 1.9f), Half = 0.55f, Depth = 0.9f });
            AddTrench(new[] { pillbox + new Vector2(0f, 4.2f), Bearing(180f, 84.5f) }, 0.55f, 1.4f, 0.2f);

            // dug-in tanks (hull-down, facing south) and the other vehicles of the position
            foreach (Patr.Core.EnemyAsset a in layout)
            {
                Vector2 p = new Vector2((float)a.X, (float)a.Z);
                switch (a.Kind)
                {
                    case Patr.Core.AssetKind.Tank: AddVehicle("tank", 0, p, (float)a.YawDeg, true, a.Id); break;
                    case Patr.Core.AssetKind.Launcher: AddVehicle("Launcher", 0, p, (float)a.YawDeg, false, a.Id); break;
                    case Patr.Core.AssetKind.Radar: AddVehicle("Radar", 1, p, (float)a.YawDeg, false, a.Id); break;
                    case Patr.Core.AssetKind.Truck: AddVehicle("Truck", 2, p, (float)a.YawDeg, false, a.Id); break;
                    case Patr.Core.AssetKind.AaGun: AddVehicle("AaGun", 3, p, (float)a.YawDeg, false, a.Id); break;
                }
            }

            // supply dump north-east of the vehicles
            dump = At(Patr.Core.AssetKind.SupplyDump, 0);

            // artillery craters: in front of the trench and a few inside the position
            System.Random rng = new System.Random(808);
            for (int i = 0; i < 26; i++)
            {
                bool inside = i < 6;
                float b = inside ? 100f + (float)rng.NextDouble() * 160f : 112f + (float)rng.NextDouble() * 136f;
                float r = inside ? 50f + (float)rng.NextDouble() * 22f : 96f + (float)rng.NextDouble() * 26f;
                Vector2 p = Bearing(b, r);
                float rad = 1.0f + (float)rng.NextDouble() * (inside ? 1.4f : 2.2f);
                fortCraters.Add(new Vector4(p.x, p.y, rad, rad * 0.42f));
            }

            // footpaths between the dugouts, vehicles and the dump
            paths.Add(new[] { T(44f, -9f), T(30f, -14f), T(22f, -22f), T(4f, -30f), T(-14f, -26f), T(-24f, -27f), T(-46f, -7f) });
            paths.Add(new[] { T(-12f, 36f), T(-20f, 22f), T(-31f, 7f), T(-40f, -2f), T(-46f, -7f) });
            paths.Add(new[] { T(-12f, 36f), T(4f, 32f), T(18f, 34f), dump });
            paths.Add(new[] { T(4f, 30f), T(6f, 10f), T(8f, -6f), T(4f, -24f) });
        }

        static void AddTrench(Vector2[] p, float half, float depth, float spoil)
        {
            Trench t = new Trench { P = p, Half = half, Depth = depth, Spoil = spoil };
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (Vector2 q in p) { x0 = Mathf.Min(x0, q.x); z0 = Mathf.Min(z0, q.y); x1 = Mathf.Max(x1, q.x); z1 = Mathf.Max(z1, q.y); }
            float m = half + 4f;
            t.Box = new Vector4(x0 - m, z0 - m, x1 + m, z1 + m);
            trenches.Add(t);
        }

        static List<Patr.Core.EnemyAsset> layout;

        static Patr.Core.EnemyAsset Nth(Patr.Core.AssetKind kind, int n)
        {
            foreach (Patr.Core.EnemyAsset a in layout)
                if (a.Kind == kind && n-- == 0) return a;
            return null;
        }

        static Vector2 At(Patr.Core.AssetKind kind, int n)
        {
            Patr.Core.EnemyAsset a = Nth(kind, n);
            return new Vector2((float)a.X, (float)a.Z);
        }

        static void AddVehicle(string kind, int vk, Vector2 p, float yaw, bool tank, int assetId)
        {
            vehicles.Add(new Placed { Kind = kind, VehicleKind = vk, P = p, Yaw = yaw, AssetId = assetId });
            float a = yaw * Mathf.Deg2Rad;
            Vector2 f = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
            pits.Add(new Pit
            {
                C = p, F = f, HalfL = tank ? 4.3f : 4.6f, HalfW = tank ? 2.15f : 1.7f, Depth = tank ? 0.95f : 0.7f,
                Ramp = tank ? 7f : 6f, BermH = tank ? 1.3f : 1.0f
            });
            // tracks from the access road to the rear of the pit
            Vector2 rear = p - f * ((tank ? 4.3f : 4.6f) + (tank ? 7f : 6f));
            Vector2 mid = Vector2.Lerp(rear, T(6f, 26f), 0.5f) + new Vector2(0f, 4f);
            tracks.Add(new[] { new Vector3(rear.x, tank ? 1.4f : 0.95f, rear.y), new Vector3(mid.x, 0f, mid.y), new Vector3(target.x + 6f, 0f, target.y + 26f),
                               new Vector3(target.x + 8f, 0f, target.y + 50f), new Vector3(target.x + 10f, 0f, target.y + 72f) });
        }

        // =====================================================================================
        // Carving

        static float DistToPolyline(Vector2[] p, float x, float z)
        {
            float best = float.MaxValue;
            Vector2 q = new Vector2(x, z);
            for (int i = 0; i + 1 < p.Length; i++)
            {
                Vector2 a = p[i], ab = p[i + 1] - a;
                float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                float d = (a + ab * t - q).sqrMagnitude;
                if (d < best) best = d;
            }
            return Mathf.Sqrt(best);
        }

        /// <summary>How much the fortifications lower (carve) and raise (spoil, berms) the ground at (x, z).</summary>
        static void FortShape(float x, float z, out float carve, out float raise)
        {
            carve = 0f; raise = 0f;
            for (int i = 0; i < trenches.Count; i++)
            {
                Trench t = trenches[i];
                if (x < t.Box.x || x > t.Box.z || z < t.Box.y || z > t.Box.w) continue;
                float d = DistToPolyline(t.P, x, z);
                carve = Mathf.Max(carve, t.Depth * (1f - Noise.Smooth(t.Half, t.Half + 0.45f, d)));
                float s = (d - (t.Half + 1.5f)) / 0.9f;
                raise = Mathf.Max(raise, t.Spoil * Mathf.Exp(-s * s));
            }
            for (int i = 0; i < pits.Count; i++)
            {
                Pit p = pits[i];
                Vector2 q = new Vector2(x, z) - p.C;
                if (q.sqrMagnitude > 400f) continue;
                if (p.Round)
                {
                    float d = q.magnitude;
                    carve = Mathf.Max(carve, p.Depth * (1f - Noise.Smooth(p.HalfL, p.HalfL + 0.4f, d)));
                    continue;
                }
                Vector2 r = new Vector2(p.F.y, -p.F.x);
                float u = Vector2.Dot(q, p.F), v = Vector2.Dot(q, r);
                float inW = 1f - Noise.Smooth(p.HalfW, p.HalfW + 0.6f, Mathf.Abs(v));
                float inL = 1f - Noise.Smooth(p.HalfL, p.HalfL + 0.6f, u);
                float rampF = u >= -p.HalfL ? 1f : Mathf.Clamp01(1f + (u + p.HalfL) / Mathf.Max(0.1f, p.Ramp));
                carve = Mathf.Max(carve, p.Depth * inW * inL * rampF);
                if (p.BermH > 0f)
                {
                    // U-shaped wall of excavated earth: in front of the pit and along its sides
                    float front = (u - (p.HalfL + 1.6f)) / 1.1f;
                    float fw = Mathf.Exp(-front * front) * (1f - Noise.Smooth(p.HalfW + 1.0f, p.HalfW + 2.6f, Mathf.Abs(v)));
                    float side = (Mathf.Abs(v) - (p.HalfW + 1.5f)) / 1.0f;
                    float sw = Mathf.Exp(-side * side) * Noise.Smooth(-p.HalfL - 0.5f, -p.HalfL + 2.5f, u) * (1f - Noise.Smooth(p.HalfL + 1.6f, p.HalfL + 2.8f, u));
                    raise = Mathf.Max(raise, p.BermH * Mathf.Max(fw, sw * 0.85f));
                }
            }
            for (int i = 0; i < ramps.Count; i++)
            {
                Ramp rp = ramps[i];
                Vector2 ab = rp.B - rp.A;
                float L = ab.magnitude;
                Vector2 dir = ab / L, nrm = new Vector2(-dir.y, dir.x);
                Vector2 q = new Vector2(x, z) - rp.A;
                float u = Vector2.Dot(q, dir), v = Mathf.Abs(Vector2.Dot(q, nrm));
                if (u < -1f || u > L + 0.3f || v > rp.Half + 1f) continue;
                float depth = rp.Depth * Mathf.Clamp01(u / L) * (1f - Noise.Smooth(rp.Half, rp.Half + 0.35f, v)) * (u > L ? 1f - Noise.Smooth(L, L + 0.3f, u) : 1f);
                carve = Mathf.Max(carve, depth);
            }
            {
                // earth banked against the pillbox's sides and back, its front (south) face left open
                Vector2 q = new Vector2(x, z) - pillbox;
                float d = q.magnitude;
                if (d < 7f)
                {
                    float front = d > 0.01f ? -q.y / d : 0f;
                    raise = Mathf.Max(raise, 1.0f * (1f - Noise.Smooth(2.1f, 5.2f, d)) * (1f - Noise.Smooth(0.25f, 0.75f, front)));
                }
            }
            for (int i = 0; i < fortCraters.Count; i++)
            {
                Vector4 c = fortCraters[i];
                float dx = x - c.x, dz = z - c.y;
                float d2 = dx * dx + dz * dz;
                if (d2 > c.z * c.z * 5f) continue;
                float d = Mathf.Sqrt(d2) / c.z;
                if (d < 1f) carve = Mathf.Max(carve, c.w * (1f - d * d));
                float rim = (d - 1.05f) / 0.3f;
                raise = Mathf.Max(raise, 0.4f * c.w * Mathf.Exp(-rim * rim));
            }
        }

        // =====================================================================================
        // Detail terrain over the strongpoint

        static void BuildFortTile(Transform root, World w)
        {
            MakeFortLayout();
            // tile aligned to the main terrain's 4 m grid (so its hole cells line up exactly)
            float step = TerrainSize / (HeightRes - 1);
            tileOrigin = new Vector2(Origin.x + Mathf.Round((target.x - TileSize * 0.5f - Origin.x) / step) * step,
                                     Origin.y + Mathf.Round((target.y - TileSize * 0.5f + 2f - Origin.y) / step) * step);
            Terrain main = w.Terrain;

            float[,] hm = new float[TileRes, TileRes];
            float hs = TileSize / (TileRes - 1);
            for (int j = 0; j < TileRes; j++)
            {
                float z = tileOrigin.y + j * hs;
                for (int i = 0; i < TileRes; i++)
                {
                    float x = tileOrigin.x + i * hs;
                    float border = Mathf.Min(Mathf.Min(i, TileRes - 1 - i), Mathf.Min(j, TileRes - 1 - j)) * hs;
                    float hMain = main.SampleHeight(new Vector3(x, 0f, z));
                    float h = Mathf.Lerp(hMain, Height(x, z), Noise.Smooth(0f, 8f, border));
                    if (border > 0.01f)
                    {
                        float carve, raise;
                        FortShape(x, z, out carve, out raise);
                        h += raise * (1f - Noise.Smooth(0f, 0.3f, carve)) - carve;
                    }
                    hm[j, i] = Mathf.Clamp01(h / HeightRange);
                }
            }

            // ground layers: the main splat resampled, plus trench soil and mud
            TerrainLayer[] layers = new TerrainLayer[TileLayers];
            for (int k = 0; k < Layers; k++) layers[k] = mainLayers[k];
            layers[L_Soil] = Layer("excavated_soil_wall", 3f, new Color(0.9f, 0.86f, 0.8f), 0.08f);
            layers[L_Mud] = Layer("brown_mud_02", 3.5f, new Color(0.85f, 0.8f, 0.74f), 0.18f);

            TerrainData mtd = main.terrainData;
            int texel0x = Mathf.FloorToInt((tileOrigin.x - Origin.x) / TerrainSize * SplatRes) - 1;
            int texel0z = Mathf.FloorToInt((tileOrigin.y - Origin.y) / TerrainSize * SplatRes) - 1;
            int span = Mathf.CeilToInt(TileSize / TerrainSize * SplatRes) + 3;
            float[,,] src = mtd.GetAlphamaps(texel0x, texel0z, span, span);
            float mt = TerrainSize / SplatRes;

            float[,,] splat = new float[TileSplat, TileSplat, TileLayers];
            float[] wts = new float[TileLayers];
            float ts = TileSize / TileSplat;
            for (int j = 0; j < TileSplat; j++)
            {
                float z = tileOrigin.y + (j + 0.5f) * ts;
                for (int i = 0; i < TileSplat; i++)
                {
                    float x = tileOrigin.x + (i + 0.5f) * ts;
                    // bilinear sample of the main splat (texel centres at (k + 0.5) * mt)
                    float fx = (x - Origin.x) / mt - 0.5f - texel0x, fz = (z - Origin.y) / mt - 0.5f - texel0z;
                    int ix = Mathf.Clamp(Mathf.FloorToInt(fx), 0, span - 2), iz = Mathf.Clamp(Mathf.FloorToInt(fz), 0, span - 2);
                    float ax = Mathf.Clamp01(fx - ix), az = Mathf.Clamp01(fz - iz);
                    for (int k = 0; k < TileLayers; k++) wts[k] = 0f;
                    for (int k = 0; k < Layers; k++)
                        wts[k] = Mathf.Lerp(Mathf.Lerp(src[iz, ix, k], src[iz, ix + 1, k], ax), Mathf.Lerp(src[iz + 1, ix, k], src[iz + 1, ix + 1, k], ax), az);

                    float border = Mathf.Min(Mathf.Min(x - tileOrigin.x, tileOrigin.x + TileSize - x), Mathf.Min(z - tileOrigin.y, tileOrigin.y + TileSize - z));
                    float inner = Noise.Smooth(2f, 10f, border);
                    if (inner > 0f)
                    {
                        float carve, raise;
                        FortShape(x, z, out carve, out raise);
                        float churn = Noise.Fbm(x * 0.35f, z * 0.35f, 2);
                        Over(wts, L_Dirt, Noise.Smooth(0.03f, 0.25f, raise) * Mathf.Lerp(0.5f, 0.9f, churn) * inner);
                        Over(wts, L_Soil, Noise.Smooth(0.12f, 0.45f, carve) * inner);
                        Over(wts, L_Mud, Noise.Smooth(1.0f, 1.45f, carve) * 0.9f * inner);
                        float fp = PathWeight(x, z);
                        Over(wts, L_Dirt, fp * Mathf.Lerp(0.45f, 0.85f, churn) * inner);
                        Over(wts, L_Mud, TrackWeight(x, z) * 0.55f * inner);
                    }
                    float sum = 0f;
                    for (int k = 0; k < TileLayers; k++) sum += wts[k];
                    if (sum < 1e-5f) { wts[L_Green] = 1f; sum = 1f; }
                    for (int k = 0; k < TileLayers; k++) splat[j, i, k] = wts[k] / sum;
                }
            }

            TerrainData td = new TerrainData();
            td.heightmapResolution = TileRes;
            td.alphamapResolution = TileSplat;
            td.baseMapResolution = 512;
            td.size = new Vector3(TileSize, HeightRange, TileSize);
            td.SetHeights(0, 0, hm);
            td.terrainLayers = layers;
            td.SetAlphamaps(0, 0, splat);
            GameObject tg = Terrain.CreateTerrainGameObject(td);
            tg.name = "Terrain (strongpoint detail)";
            tg.transform.SetParent(root, false);
            tg.transform.position = new Vector3(tileOrigin.x, 0f, tileOrigin.y);
            Terrain t = tg.GetComponent<Terrain>();
            t.materialTemplate = main.materialTemplate;
            t.allowAutoConnect = false;   // its border is matched to the main terrain by hand; auto-neighbouring warns about the resolution
            t.heightmapPixelError = 1f;
            t.basemapDistance = 600f;
            t.drawInstanced = true;
            t.shadowCastingMode = ShadowCastingMode.Off;
            t.drawTreesAndFoliage = false;

            // cut the matching hole into the main terrain
            int cells = Mathf.RoundToInt(TileSize / step);
            bool[,] holes = new bool[cells, cells];
            mtd.SetHoles(Mathf.RoundToInt((tileOrigin.x - Origin.x) / step), Mathf.RoundToInt((tileOrigin.y - Origin.y) / step), holes);

            w.Detail = t;
            w.DetailRect = new Rect(tileOrigin.x, tileOrigin.y, TileSize, TileSize);
            BuildTileSkirt(root, w);
        }

        static float PathWeight(float x, float z)
        {
            float best = float.MaxValue;
            for (int i = 0; i < paths.Count; i++) best = Mathf.Min(best, DistToPolyline(paths[i], x, z));
            return 1f - Noise.Smooth(0.5f, 1.3f, best);
        }

        static float TrackWeight(float x, float z)
        {
            float wgt = 0f;
            Vector2 q = new Vector2(x, z);
            for (int i = 0; i < tracks.Count; i++)
            {
                Vector3[] p = tracks[i];
                float gauge = p[0].y;
                for (int k = 0; k + 1 < p.Length; k++)
                {
                    Vector2 a = new Vector2(p[k].x, p[k].z), b = new Vector2(p[k + 1].x, p[k + 1].z), ab = b - a;
                    float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                    float d = (a + ab * t - q).magnitude;
                    if (d > gauge + 1f) continue;
                    float lane = Mathf.Abs(d - gauge);
                    wgt = Mathf.Max(wgt, 1f - Noise.Smooth(0.2f, 0.42f, lane));
                }
            }
            return wgt;
        }

        /// <summary>A short vertical skirt under the tile's border hides hairline cracks where the main terrain's
        /// distance LOD differs from the tile's.</summary>
        static void BuildTileSkirt(Transform root, World w)
        {
            MeshBuilder mb = new MeshBuilder();
            float x0 = tileOrigin.x, z0 = tileOrigin.y, x1 = x0 + TileSize, z1 = z0 + TileSize;
            const float seg = 4f;
            for (float s = 0f; s < TileSize - 0.01f; s += seg)
            {
                SkirtQuad(mb, w, new Vector2(x0 + s, z0), new Vector2(x0 + s + seg, z0), Vector3.back);
                SkirtQuad(mb, w, new Vector2(x0 + s, z1), new Vector2(x0 + s + seg, z1), Vector3.forward);
                SkirtQuad(mb, w, new Vector2(x0, z0 + s), new Vector2(x0, z0 + s + seg), Vector3.left);
                SkirtQuad(mb, w, new Vector2(x1, z0 + s), new Vector2(x1, z0 + s + seg), Vector3.right);
            }
            Material m = Mats.Photo("forrest_ground_01", new Color(0.55f, 0.6f, 0.45f), 6f, 0.05f);
            GameObject g = MeshObject(root, "Terrain seam skirt", mb, m);
            g.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        static void SkirtQuad(MeshBuilder mb, World w, Vector2 a, Vector2 b, Vector3 outward)
        {
            float ha = w.Terrain.SampleHeight(new Vector3(a.x, 0, a.y)) - 0.02f, hb = w.Terrain.SampleHeight(new Vector3(b.x, 0, b.y)) - 0.02f;
            mb.Quad(0, new Vector3(a.x, ha, a.y), new Vector3(b.x, hb, b.y), new Vector3(b.x, hb - 3f, b.y), new Vector3(a.x, ha - 3f, a.y), outward);
            mb.Quad(0, new Vector3(a.x, ha, a.y), new Vector3(b.x, hb, b.y), new Vector3(b.x, hb - 3f, b.y), new Vector3(a.x, ha - 3f, a.y), -outward);
        }

        // =====================================================================================
        // Objects

        static void BuildFortifications(Transform root, World w, InstancedTrees inst)
        {
            InitMaterials();
            Transform pos = new GameObject("Enemy strongpoint (target)").transform;
            pos.SetParent(root, false);
            bool assets = MilitaryAssets.Available;

            // every asset of the core's layout gets a view: where it is hit, where its fire comes from
            foreach (Patr.Core.EnemyAsset a in layout)
            {
                World.AssetView v = new World.AssetView();
                v.Asset = a;
                float ax = (float)a.X, az = (float)a.Z;
                float surface = Height(ax, az);
                v.Aim = new Vector3(ax, surface + 0.8f, az);
                v.Muzzle = new Vector3(ax, surface + (a.Kind == Patr.Core.AssetKind.Squad ? 0.4f : 1.2f), az);
                w.Assets[a.Id] = v;
            }

            // ---- vehicles: the strike targets
            foreach (Placed v in vehicles)
            {
                float gy = w.Ground(v.P.x, v.P.y);
                GameObject g = null;
                bool tank = v.Kind == "tank";
                if (tank && assets)
                    g = MilitaryAssets.Spawn(pos, "Tank", "tank", null, new Vector3(v.P.x, gy - 0.03f, v.P.y), v.Yaw,
                                             MilitaryAssets.Pbr("tank", new Color(0.8f, 0.82f, 0.78f)));
                if (g == null)
                {
                    g = Vehicles.Military(pos, v.VehicleKind, w.TargetRenderers.Count);
                    g.transform.position = new Vector3(v.P.x, gy - 0.05f, v.P.y);
                    g.transform.rotation = Quaternion.Euler(0f, v.Yaw, 0f);
                }
                Renderer r = g.GetComponent<Renderer>();
                w.TargetRenderers.Add(r);
                w.TargetMaterials.Add(r.sharedMaterials);
                w.AimPoints.Add(new Vector3(v.P.x, gy + (tank ? 1.9f : 2.6f), v.P.y));
                w.TargetAssetIds.Add(v.AssetId);
                World.AssetView view = Attach(w, v.AssetId, g);
                view.Aim = new Vector3(v.P.x, gy + (tank ? 1.9f : 2.6f), v.P.y);
                // tank: the commander's machine gun on the turret roof; gun truck: the twin barrels
                view.Muzzle = new Vector3(v.P.x, gy + (tank ? 2.5f : 3.0f), v.P.y);
            }
            if (!assets) return;

            Material planks = Mats.Photo("raw_plank_wall", new Color(0.58f, 0.54f, 0.48f), 1.6f, 0.06f);
            BuildTrenchDressing(pos, w, planks);

            // ---- sandbag parapets at firing bays of the fire trench, MG nests, pillbox, dugouts
            Trench fire = trenches[0];
            for (int i = 2; i + 1 < fire.P.Length; i += 4)
            {
                Vector2 a = fire.P[i], b = fire.P[i + 1], mid = (a + b) * 0.5f, dir = (b - a).normalized;
                Vector2 outward = (mid - target).normalized;
                Vector2 p = mid + outward * (fire.Half + 1.25f);
                float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg + 90f;
                if (Vector2.Dot(new Vector2(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad)), outward) < 0f) yaw += 180f;
                MilitaryAssets.Spawn(pos, "Sandbag parapet", "sandbag_wall", null, new Vector3(p.x, w.Ground(p.x, p.y) - 0.08f, p.y), yaw, MilitaryAssets.Pbr("sandbag_wall"));
            }
            for (int n = 0; n < 2; n++)
            {
                Patr.Core.EnemyAsset nest = Nth(Patr.Core.AssetKind.MgNest, n);
                Attach(w, nest.Id, MilitaryAssets.Spawn(pos, "MG nest", "mg_nest", null, Ground3(w, n == 0 ? mgA : mgB, -0.12f, true),
                                                        (float)nest.YawDeg, MilitaryAssets.Pbr("mg_nest")));
            }
            Patr.Core.EnemyAsset pb = Nth(Patr.Core.AssetKind.Pillbox, 0);
            World.AssetView pbv = Attach(w, pb.Id, MilitaryAssets.Spawn(pos, "Pillbox", "pillbox", null, Ground3(w, pillbox, 0f, true), 180f, MilitaryAssets.Pbr("pillbox")));
            pbv.Muzzle = Ground3(w, pillbox + new Vector2(0f, -1.7f), 1.0f, true);
            pbv.Aim = Ground3(w, pillbox, 1.6f, true);
            for (int n = 0; n < 3; n++)
            {
                Patr.Core.EnemyAsset dug = Nth(Patr.Core.AssetKind.Dugout, n);
                Vector2 b = new Vector2((float)dug.X, (float)dug.Z);
                Attach(w, dug.Id, MilitaryAssets.Spawn(pos, "Dugout", "bunker", null, Ground3(w, b + new Vector2(0f, 0.3f), 0f, true), 180f,
                                                       MilitaryAssets.Pbr("bunker", new Color(0.8f, 0.78f, 0.74f))));
            }

            Transform dumpRoot = new GameObject("Supply dump").transform;
            dumpRoot.SetParent(pos, false);
            BuildSupplyDump(dumpRoot, w);
            Attach(w, Nth(Patr.Core.AssetKind.SupplyDump, 0).Id, dumpRoot.gameObject);
            BuildSoldiers(pos, w);
        }

        /// <summary>Links the object drawn for an enemy asset to its view (for the burnt-out look once destroyed).</summary>
        static World.AssetView Attach(World w, int assetId, GameObject g)
        {
            World.AssetView v = w.Assets[assetId];
            if (g == null) return v;
            foreach (Renderer r in g.GetComponentsInChildren<Renderer>())
            {
                v.Renderers.Add(r);
                v.Original.Add(r.sharedMaterials);
            }
            return v;
        }

        /// <summary>Ground point; surface = true samples the uncarved surface (for objects that sit over a dug area).</summary>
        static Vector3 Ground3(World w, Vector2 p, float dy, bool surface = false)
        {
            float y = surface ? Height(p.x, p.y) : w.Ground(p.x, p.y);
            return new Vector3(p.x, y + dy, p.y);
        }

        /// <summary>Plank revetments on the trench walls (most sections) and duckboards on the floor.</summary>
        static void BuildTrenchDressing(Transform parent, World w, Material planks)
        {
            MeshBuilder mb = new MeshBuilder();
            System.Random rng = new System.Random(31);
            for (int ti = 0; ti < trenches.Count; ti++)
            {
                Trench t = trenches[ti];
                for (int i = 0; i + 1 < t.P.Length; i++)
                {
                    Vector2 a = t.P[i], b = t.P[i + 1];
                    float L = Vector2.Distance(a, b);
                    if (L < 0.5f) continue;
                    Vector2 dir = (b - a) / L, nrm = new Vector2(-dir.y, dir.x);
                    bool revet = rng.NextDouble() < 0.75;
                    int pieces = Mathf.Max(1, Mathf.CeilToInt(L / 1.2f));
                    for (int k = 0; k < pieces; k++)
                    {
                        float s0 = L * k / pieces + 0.15f, s1 = L * (k + 1) / pieces - 0.15f;
                        if (s1 <= s0) continue;
                        for (int side = -1; side <= 1; side += 2)
                        {
                            if (!revet) continue;
                            // the revetment leans back with the dug wall: foot at the trench floor, top at the edge
                            Vector2 offB = nrm * side * (t.Half + 0.04f), offT = nrm * side * (t.Half + 0.42f);
                            Vector2 b0 = a + dir * s0 + offB, b1 = a + dir * s1 + offB;
                            Vector2 t0 = a + dir * s0 + offT, t1 = a + dir * s1 + offT;
                            float top0 = Height(t0.x, t0.y) + 0.04f, top1 = Height(t1.x, t1.y) + 0.04f;
                            float floor0 = Height(b0.x, b0.y) - t.Depth - 0.1f, floor1 = Height(b1.x, b1.y) - t.Depth - 0.1f;
                            Vector3 inward = new Vector3(-offB.x, 0.25f, -offB.y);
                            mb.Quad(0, new Vector3(b0.x, floor0, b0.y), new Vector3(b1.x, floor1, b1.y), new Vector3(t1.x, top1, t1.y), new Vector3(t0.x, top0, t0.y), inward);
                            // stake on the inside face, ending just above the edge
                            Vector2 sb = b0 - nrm * side * 0.05f, st = t0 - nrm * side * 0.05f;
                            mb.Beam(0, new Vector3(sb.x, floor0, sb.y), new Vector3(st.x, top0 + 0.06f, st.y), 0.08f, 0.08f);
                        }
                        // duckboard across the floor
                        Vector2 c = a + dir * ((s0 + s1) * 0.5f);
                        float fy = w.Ground(c.x, c.y) + 0.05f;
                        float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
                        mb.Box(0, new Vector3(c.x, fy, c.y), new Vector3(t.Half * 1.6f, 0.05f, (s1 - s0) * 0.92f), Quaternion.Euler(0f, yaw, 0f));
                    }
                }
            }
            GameObject g = MeshObject(parent, "Trench revetments", mb, planks);
            g.isStatic = true;
        }

        static void BuildSupplyDump(Transform parent, World w)
        {
            Material crate = MilitaryAssets.Pbr("old_military_crate"), ammo = MilitaryAssets.Pbr("ammo_box"), can = MilitaryAssets.Pbr("metal_jerrycan_green");
            System.Random rng = new System.Random(12);
            float baseYaw = 15f;
            Quaternion q = Quaternion.Euler(0f, baseYaw, 0f);
            for (int row = 0; row < 3; row++)
                for (int stack = 0; stack < 3; stack++)
                {
                    int h = 1 + rng.Next(3);
                    for (int k = 0; k < h; k++)
                    {
                        Vector3 local = new Vector3(-2.2f + stack * 2.05f, 0f, -1.4f + row * 1.1f);
                        Vector3 p = new Vector3(dump.x, 0f, dump.y) + q * local;
                        p.y = Height(p.x, p.z) + k * 0.3f;
                        MilitaryAssets.Spawn(parent, "Ammunition crate", "old_military_crate", null, p, baseYaw + (float)rng.NextDouble() * 6f - 3f, crate);
                    }
                }
            for (int i = 0; i < 10; i++)
            {
                Vector3 p = new Vector3(dump.x, 0f, dump.y) + q * new Vector3(3.6f + (i % 5) * 0.4f, 0f, -1.2f + (i / 5) * 0.6f);
                p.y = Height(p.x, p.z);
                MilitaryAssets.Spawn(parent, "Jerrycan", "metal_jerrycan_green", null, p, baseYaw + 90f + (float)rng.NextDouble() * 20f, can);
            }
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = new Vector3(dump.x, 0f, dump.y) + q * new Vector3(-3.4f + (float)rng.NextDouble() * 0.8f, 0f, -1.0f + i * 0.28f);
                p.y = Height(p.x, p.z);
                MilitaryAssets.Spawn(parent, "Ammo box", "ammo_box", null, p, baseYaw + (float)rng.NextDouble() * 30f, ammo);
            }
            CamoNet(parent, new Vector3(dump.x, Height(dump.x, dump.y), dump.y), baseYaw, 9.5f, 6.5f, 2.3f);
            // MG ammunition next to the nests, a few crates at the dugouts
            foreach (Vector2 b in new[] { bunkerA, bunkerB, bunkerHQ })
            {
                Vector2 p = b + new Vector2(2.2f, -3.0f);
                MilitaryAssets.Spawn(parent, "Ammunition crate", "old_military_crate", null, new Vector3(p.x, Height(p.x, p.y), p.y), 80f + (float)rng.NextDouble() * 20f, crate);
                Vector2 c = b + new Vector2(-2.0f, -3.2f);
                MilitaryAssets.Spawn(parent, "Jerrycan", "metal_jerrycan_green", null, new Vector3(c.x, Height(c.x, c.y), c.y), (float)rng.NextDouble() * 360f, can);
            }
        }

        // ---- camouflage net: a sagging sheet on poles, leaf-garnish texture with alpha cut-out
        static Material camoMat;

        static void CamoNet(Transform parent, Vector3 center, float yaw, float sizeX, float sizeZ, float height)
        {
            if (camoMat == null)
            {
                camoMat = Mats.Solid(Color.white, 0.05f);
                Texture2D tex = CamoTexture();
                camoMat.mainTexture = tex;
                camoMat.SetTexture("_BaseMap", tex);
                camoMat.SetFloat("_AlphaClip", 1f);
                camoMat.SetFloat("_Cutoff", 0.5f);
                camoMat.EnableKeyword("_ALPHATEST_ON");
                camoMat.SetFloat("_Cull", 0f);
                camoMat.renderQueue = (int)RenderQueue.AlphaTest;
                camoMat.SetOverrideTag("RenderType", "TransparentCutout");
            }
            const int N = 24;
            Quaternion q = Quaternion.Euler(0f, yaw, 0f);
            Vector3[] v = new Vector3[(N + 1) * (N + 1)];
            Vector2[] uv = new Vector2[v.Length];
            Vector3[] nr = new Vector3[v.Length];
            for (int j = 0; j <= N; j++)
                for (int i = 0; i <= N; i++)
                {
                    float u = i / (float)N - 0.5f, t = j / (float)N - 0.5f;
                    // two poles along the long axis; the net sags between them and slopes to the pegs at the edges
                    float poleD = Mathf.Min(new Vector2(u - (-0.22f), t).magnitude, new Vector2(u - 0.22f, t).magnitude);
                    float ridge = 1f - Mathf.Abs(t) * 2f;
                    float h = height * Mathf.Clamp01(ridge) * (1f - 0.18f * Noise.Smooth(0.0f, 0.3f, poleD) * (1f - Mathf.Abs(t)))
                              + 0.12f * Mathf.Sin(u * 17f + t * 9f);
                    float edge = Mathf.Min(0.5f - Mathf.Abs(u), 0.5f - Mathf.Abs(t));
                    h *= Noise.Smooth(0f, 0.12f, edge) * 0.85f + 0.15f;
                    Vector3 local = new Vector3(u * sizeX, h, t * sizeZ);
                    Vector3 p = center + q * local;
                    p.y = Height(p.x, p.z) + Mathf.Max(0.05f, h);
                    v[j * (N + 1) + i] = p;
                    uv[j * (N + 1) + i] = new Vector2(u * sizeX / 2.5f, t * sizeZ / 2.5f);
                    nr[j * (N + 1) + i] = Vector3.up;
                }
            int[] tris = new int[N * N * 6];
            int k = 0;
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    int a = j * (N + 1) + i, b = a + 1, c = a + N + 1, d = c + 1;
                    tris[k++] = a; tris[k++] = c; tris[k++] = b;
                    tris[k++] = b; tris[k++] = c; tris[k++] = d;
                }
            Mesh m = new Mesh();
            m.name = "camo net";
            m.vertices = v; m.uv = uv; m.triangles = tris;
            m.RecalculateNormals();
            m.RecalculateBounds();
            GameObject g = new GameObject("Camouflage net");
            g.transform.SetParent(parent, false);
            g.AddComponent<MeshFilter>().sharedMesh = m;
            g.AddComponent<MeshRenderer>().sharedMaterial = camoMat;
            // poles
            MeshBuilder pb = new MeshBuilder();
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 p = center + q * new Vector3(s * 0.22f * sizeX, 0f, 0f);
                float gy = Height(p.x, p.z);
                pb.Cylinder(0, new Vector3(p.x, gy, p.z), new Vector3(p.x, gy + height + 0.05f, p.z), 0.05f, 0.04f, 6);
            }
            MeshObject(parent, "Net poles", pb, mWood);
        }

        static Texture2D CamoTexture()
        {
            const int S = 256;
            Texture2D t = new Texture2D(S, S, TextureFormat.RGBA32, true);
            Color[] px = new Color[S * S];
            Color[] pal = { new Color(0.20f, 0.24f, 0.13f), new Color(0.27f, 0.30f, 0.16f), new Color(0.33f, 0.31f, 0.20f), new Color(0.16f, 0.18f, 0.11f) };
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float fx = x / (float)S, fy = y / (float)S;
                    float leaf = Noise.TileFbm(fx * 9f, fy * 9f, 9f, 3);
                    float mesh = Mathf.Min(Mathf.Abs(Mathf.Repeat(fx * 24f, 1f) - 0.5f), Mathf.Abs(Mathf.Repeat(fy * 24f, 1f) - 0.5f));
                    bool cord = mesh > 0.44f;
                    float a = leaf > 0.47f || cord ? 1f : 0f;
                    float pick = Noise.TileFbm(fx * 4f + 11f, fy * 4f, 4f, 2);
                    Color c = pal[Mathf.Clamp((int)(pick * 4f * 1.4f - 1.2f), 0, 3)];
                    c *= 0.85f + 0.3f * Noise.TileFbm(fx * 30f, fy * 30f, 30f, 2);
                    c.a = a;
                    px[y * S + x] = c;
                }
            t.SetPixels(px);
            t.Apply(true);
            t.wrapMode = TextureWrapMode.Repeat;
            return t;
        }

        // ---- soldiers
        static readonly List<Walker> walkers = new List<Walker>();
        static Mesh[] walkFrames;

        static void BuildSoldiers(Transform parent, World w)
        {
            Material skin = MilitaryAssets.Pbr("soldier");
            Material gun = Mats.Solid(new Color(0.06f, 0.06f, 0.055f), 0.35f, 0.4f);
            Transform root = new GameObject("Soldiers").transform;
            root.SetParent(parent, false);
            System.Random rng = new System.Random(64);
            Trench fire = trenches[0];

            // riflemen in the fire trench, standing on the fire step
            int[] bays = { 1, 4, 7, 10, 13, 15, 18, 21, 24 };
            foreach (int bi in bays)
            {
                if (bi + 1 >= fire.P.Length) continue;
                Vector2 p = Vector2.Lerp(fire.P[bi], fire.P[bi + 1], 0.35f + (float)rng.NextDouble() * 0.3f);
                Vector2 outward = (p - target).normalized;
                float yaw = Mathf.Atan2(outward.x, outward.y) * Mathf.Rad2Deg + (float)rng.NextDouble() * 30f - 15f;
                string pose = rng.NextDouble() < 0.7 ? "stand_aim" : "stand_ready";
                Soldier(root, pose, new Vector3(p.x, w.Ground(p.x, p.y) + 0.55f, p.y), yaw, skin, gun);
            }
            // machine-gun crews: gunner at the gun, a second man kneeling beside
            foreach (Vector2 nest in new[] { mgA, mgB })
            {
                Vector2 outward = (nest - target).normalized, side = new Vector2(outward.y, -outward.x);
                float yaw = Mathf.Atan2(outward.x, outward.y) * Mathf.Rad2Deg;
                Vector2 g1 = nest - outward * 0.55f, g2 = nest + side * 0.75f - outward * 0.2f;
                World.AssetView nestView = w.Assets[Nth(Patr.Core.AssetKind.MgNest, nest == mgA ? 0 : 1).Id];
                nestView.Crew.Add(Soldier(root, "stand_aim", new Vector3(g1.x, w.Ground(g1.x, g1.y) - 0.05f, g1.y), yaw, skin, gun));
                nestView.Crew.Add(Soldier(root, "kneel_aim", new Vector3(g2.x, w.Ground(g2.x, g2.y), g2.y), yaw + 25f, skin, gun));
                nestView.Muzzle = new Vector3(nest.x + outward.x * 1.1f, Height(nest.x, nest.y) + 0.75f, nest.y + outward.y * 1.1f);
            }
            // the AA gun's crew
            {
                Patr.Core.EnemyAsset aa = Nth(Patr.Core.AssetKind.AaGun, 0);
                if (aa != null)
                {
                float ay = (float)aa.YawDeg * Mathf.Deg2Rad;
                Vector2 side = new Vector2(Mathf.Cos(ay), -Mathf.Sin(ay));
                Vector2 c1 = new Vector2((float)aa.X, (float)aa.Z) + side * 2.6f, c2 = new Vector2((float)aa.X, (float)aa.Z) - side * 2.8f;
                w.Assets[aa.Id].Crew.Add(Soldier(root, "stand_ready", new Vector3(c1.x, w.Ground(c1.x, c1.y), c1.y), (float)aa.YawDeg + 20f, skin, gun));
                w.Assets[aa.Id].Crew.Add(Soldier(root, "kneel_aim", new Vector3(c2.x, w.Ground(c2.x, c2.y), c2.y), (float)aa.YawDeg - 15f, skin, gun));
                }
            }
            // forward observers lying on the slope in front of the trench
            foreach (float b in new[] { 160f, 203f })
            {
                Vector2 p = Bearing(b, 103f);
                Soldier(root, "prone_aim", new Vector3(p.x, Height(p.x, p.y) - 0.05f, p.y), b + 5f, skin, gun);
            }
            // at the dugouts and the vehicles
            Soldier(root, "idle", Ground3(w, bunkerA + new Vector2(1.6f, -3.6f), 0f, true), 200f, skin, gun);
            Soldier(root, "stand_ready", Ground3(w, bunkerB + new Vector2(-1.5f, -3.8f), 0f, true), 150f, skin, gun);
            Soldier(root, "idle", Ground3(w, bunkerHQ + new Vector2(1.4f, -3.4f), 0f, true), 170f, skin, gun);
            Soldier(root, "stand_ready", Ground3(w, bunkerHQ + new Vector2(-1.8f, -3.9f), 0f, true), 10f, skin, gun);
            Soldier(root, "idle", Ground3(w, pillbox + new Vector2(1.2f, 5.0f), 0f, true), 30f, skin, gun);
            Soldier(root, "idle", Ground3(w, dump + new Vector2(-1.0f, -3.6f), 0f, true), 60f, skin, gun);
            Placed t0 = vehicles[0];
            Vector2 crew = t0.P + new Vector2(2.9f, 2.0f);
            Soldier(root, "stand_ready", new Vector3(crew.x, w.Ground(crew.x, crew.y), crew.y), t0.Yaw + 70f, skin, gun);
            Placed t1 = vehicles[1];
            float a1 = t1.Yaw * Mathf.Deg2Rad;
            Vector2 deck = t1.P - new Vector2(Mathf.Sin(a1), Mathf.Cos(a1)) * 2.3f;
            Soldier(root, "idle", new Vector3(deck.x, w.Ground(t1.P.x, t1.P.y) + 1.45f, deck.y), t1.Yaw + 160f, skin, gun);

            // patrols walking along the footpaths (animated on the replay clock)
            walkFrames = new Mesh[12];
            for (int i = 0; i < 12; i++) walkFrames[i] = MilitaryAssets.Mesh("soldier", "walk_" + i.ToString("00"));
            if (walkFrames[0] == null) return;
            walkers.Clear();
            AddWalker(root, w, paths[0], 1.35f, 0f, skin, gun);
            AddWalker(root, w, paths[1], 1.25f, 0.4f, skin, gun);
            AddWalker(root, w, paths[2], 1.4f, 0.1f, skin, gun);
            AddWalker(root, w, paths[2], 1.4f, 0.1f + 1.6f / 30f, skin, gun);
            AddWalker(root, w, paths[3], 1.3f, 0.7f, skin, gun);
            w.Animate = AnimateWalkers;
        }

        static GameObject Soldier(Transform parent, string pose, Vector3 p, float yaw, Material skin, Material gun)
        {
            GameObject g = MilitaryAssets.Spawn(parent, "Soldier (" + pose + ")", "soldier", pose, p, yaw, skin, gun);
            if (g != null) g.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.On;
            return g;
        }

        static void AddWalker(Transform parent, World w, Vector2[] path, float speed, float offset, Material skin, Material gun)
        {
            GameObject g = MilitaryAssets.Spawn(parent, "Soldier (walking)", "soldier", "walk_00", Vector3.zero, 0f, skin, gun);
            if (g == null) return;
            Walker k = new Walker { T = g.transform, F = g.GetComponent<MeshFilter>(), Speed = speed };
            k.Path = new Vector3[path.Length];
            k.Cum = new float[path.Length];
            for (int i = 0; i < path.Length; i++)
            {
                k.Path[i] = new Vector3(path[i].x, 0f, path[i].y);
                if (i > 0) k.Cum[i] = k.Cum[i - 1] + Vector3.Distance(k.Path[i - 1], k.Path[i]);
            }
            k.Offset = offset * k.Cum[path.Length - 1] * 2f;
            walkers.Add(k);
            worldForWalkers = w;
            AnimateWalkers(0.0);
        }

        static World worldForWalkers;

        /// <summary>Walks every patrol back and forth along its path; position and step follow the replay time.</summary>
        static void AnimateWalkers(double time)
        {
            World w = worldForWalkers;
            if (w == null) return;
            const float Stride = 1.5f;   // metres per walk cycle (12 frames)
            for (int i = 0; i < walkers.Count; i++)
            {
                Walker k = walkers[i];
                if (k.T == null) continue;
                float L = k.Cum[k.Cum.Length - 1];
                float s = Mathf.Repeat((float)time * k.Speed + k.Offset, 2f * L);
                bool back = s > L;
                float d = back ? 2f * L - s : s;
                int seg = 0;
                while (seg + 2 < k.Cum.Length && k.Cum[seg + 1] < d) seg++;
                float segLen = Mathf.Max(1e-4f, k.Cum[seg + 1] - k.Cum[seg]);
                Vector3 a = k.Path[seg], b = k.Path[seg + 1];
                Vector3 p = Vector3.Lerp(a, b, Mathf.Clamp01((d - k.Cum[seg]) / segLen));
                Vector3 dir = (back ? a - b : b - a).normalized;
                p.y = w.Ground(p.x, p.z) - 0.02f;
                k.T.position = p;
                k.T.rotation = Quaternion.LookRotation(dir, Vector3.up);
                int frame = Mathf.FloorToInt(Mathf.Repeat((float)time * k.Speed / Stride, 1f) * 12f) % 12;
                k.F.sharedMesh = walkFrames[frame];
            }
        }
    }
}
