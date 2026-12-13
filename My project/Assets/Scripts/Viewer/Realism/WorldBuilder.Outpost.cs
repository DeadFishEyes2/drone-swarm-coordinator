using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Patr.Viewer
{
    /// <summary>
    /// The friendly outpost (positions from Patr.Core.Battlefield): an observation post facing the enemy hill,
    /// a mortar pit, a command spot under a camouflage net and the supply drop zone where the Logistics drones
    /// deliver. Its soldiers wear a lighter, sand-coloured uniform so the two sides can be told apart.
    /// </summary>
    public static partial class WorldBuilder
    {
        const int MaxSupplyCrates = 12;

        static void BuildOutpost(Transform root, World w)
        {
            InitMaterials();
            Transform post = new GameObject("Friendly outpost").transform;
            post.SetParent(root, false);

            Vector2 o = OutpostXZ;
            Vector2 m = new Vector2((float)Patr.Core.Battlefield.MortarX, (float)Patr.Core.Battlefield.MortarZ);
            Vector2 d = new Vector2((float)Patr.Core.Battlefield.DropX, (float)Patr.Core.Battlefield.DropZ);
            Vector2 e = (target - o).normalized, side = new Vector2(e.y, -e.x);     // towards the enemy, and to its right
            float bearing = Mathf.Atan2(e.x, e.y) * Mathf.Rad2Deg;
            w.Outpost = P3(w, o, 0f);
            w.MortarPos = P3(w, m, 0f);
            w.DropZone = P3(w, d, 0f);

            // ---- mortar: tube on a bipod and a baseplate, laid on the enemy hill
            MeshBuilder mortar = new MeshBuilder();
            Vector3 mp = P3(w, m, 0.05f);
            Vector3 dir = (new Vector3(e.x, 0f, e.y) * Mathf.Cos(62f * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(62f * Mathf.Deg2Rad)).normalized;
            mortar.Cylinder(0, mp, mp + Vector3.up * 0.04f, 0.3f, 0.3f, 14);
            mortar.Cylinder(0, mp + Vector3.up * 0.04f, mp + dir * 1.25f, 0.05f, 0.045f, 10);
            Vector3 collar = mp + dir * 0.85f, s3 = new Vector3(side.x, 0f, side.y), e3 = new Vector3(e.x, 0f, e.y);
            mortar.Cylinder(0, collar, new Vector3(collar.x, mp.y, collar.z) + e3 * 0.35f + s3 * 0.35f, 0.015f, 0.015f, 6);
            mortar.Cylinder(0, collar, new Vector3(collar.x, mp.y, collar.z) + e3 * 0.35f - s3 * 0.35f, 0.015f, 0.015f, 6);
            MeshObject(post, "Mortar", mortar, Mats.Solid(new Color(0.16f, 0.19f, 0.13f), 0.35f, 0.5f));
            w.MortarPos = mp + dir * 1.25f;

            if (!MilitaryAssets.Available) return;
            Material bags = MilitaryAssets.Pbr("sandbag_wall"), crate = MilitaryAssets.Pbr("old_military_crate"), ammo = MilitaryAssets.Pbr("ammo_box");
            Material skin = MilitaryAssets.Pbr("soldier", new Color(1.32f, 1.16f, 0.82f));
            Material gun = Mats.Solid(new Color(0.06f, 0.06f, 0.055f), 0.35f, 0.4f);

            // ---- observation post: a sandbag breastwork facing the enemy
            foreach (float off in new[] { -2.7f, 0f, 2.7f })
            {
                Vector2 p = o + e * (1.3f - Mathf.Abs(off) * 0.18f) + side * off;
                MilitaryAssets.Spawn(post, "Sandbag breastwork", "sandbag_wall", null, P3(w, p, -0.06f), bearing + off * 7f, bags);
            }
            Soldier(post, "kneel_aim", P3(w, o - e * 0.2f - side * 0.6f, 0f), bearing, skin, gun);
            Soldier(post, "stand_ready", P3(w, o - e * 0.5f + side * 1.9f, 0f), bearing - 12f, skin, gun);
            Soldier(post, "prone_aim", P3(w, o + e * 0.1f - side * 3.4f, -0.04f), bearing + 6f, skin, gun);

            // ---- mortar pit: a ring of sandbags, open to the rear; ready rounds; two men on the tube
            for (int k = 0; k < 6; k++)
            {
                float a = bearing + k * 60f;
                if (k == 3) continue;
                Vector2 p = m + new Vector2(Mathf.Sin(a * Mathf.Deg2Rad), Mathf.Cos(a * Mathf.Deg2Rad)) * 2.6f;
                MilitaryAssets.Spawn(post, "Mortar pit", "sandbag_wall", null, P3(w, p, -0.06f), a, bags);
            }
            Soldier(post, "kneel_aim", P3(w, m - side * 0.85f - e * 0.2f, 0f), bearing + 70f, skin, gun);
            Soldier(post, "stand_ready", P3(w, m + side * 1.0f - e * 0.7f, 0f), bearing - 60f, skin, gun);
            for (int k = 0; k < 4; k++)
                MilitaryAssets.Spawn(post, "Mortar rounds", "ammo_box", null, P3(w, m - e * 1.4f + side * (k * 0.3f - 0.45f), 0f), bearing + 90f, ammo);

            // ---- command spot behind the post, under a net
            Vector2 c = o - e * 10f + side * 4f;
            CamoNet(post, P3(w, c, 0f), bearing + 90f, 8.5f, 6f, 2.2f);
            MilitaryAssets.Spawn(post, "Crate", "old_military_crate", null, P3(w, c + side * 0.8f, 0f), bearing, crate);
            MilitaryAssets.Spawn(post, "Crate", "old_military_crate", null, P3(w, c + side * 0.8f, 0.3f), bearing + 8f, crate);
            Soldier(post, "idle", P3(w, c - side * 1.2f + e * 0.4f, 0f), bearing + 200f, skin, gun);
            Soldier(post, "stand_ready", P3(w, c - e * 3.6f, 0f), bearing + 170f, skin, gun);

            // ---- drop zone: a signal panel on the ground, the crates delivered so far (shown as they arrive)
            MeshBuilder panel = new MeshBuilder();
            Vector3 dp = P3(w, d, 0.03f);
            Quaternion pq = Quaternion.Euler(0f, bearing + 20f, 0f);
            panel.Quad(0, dp + pq * new Vector3(-0.9f, 0, -0.9f), dp + pq * new Vector3(0.9f, 0, -0.9f), dp + pq * new Vector3(0.9f, 0, 0.9f), dp + pq * new Vector3(-0.9f, 0, 0.9f), Vector3.up);
            GameObject pg = MeshObject(post, "Signal panel", panel, Mats.Solid(new Color(0.95f, 0.42f, 0.05f), 0.1f));
            pg.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            System.Random rng = new System.Random(5);
            for (int k = 0; k < MaxSupplyCrates; k++)
            {
                Vector2 p = d + side * (2.4f + (k % 3) * 2.0f) + e * (-1.2f + ((k / 3) % 2) * 1.15f);
                GameObject g = MilitaryAssets.Spawn(post, "Supply crate", "old_military_crate", null, P3(w, p, (k / 6) * 0.3f),
                                                    bearing + (float)rng.NextDouble() * 10f - 5f, crate);
                if (g == null) continue;
                g.SetActive(false);
                w.SupplyCrates.Add(g);
            }

            // ---- carriers walking between the drop zone, the mortar and the command spot
            if (walkFrames != null && walkFrames[0] != null)
            {
                AddWalker(post, w, new[] { d + side * 1.5f, m - e * 2.8f - side * 0.5f }, 1.3f, 0.2f, skin, gun);
                AddWalker(post, w, new[] { d + side * 2.2f + e * 1.0f, o - e * 6f, c - e * 1.5f }, 1.25f, 0.6f, skin, gun);
            }
        }

        static Vector3 P3(World w, Vector2 p, float dy)
        {
            return new Vector3(p.x, w.Ground(p.x, p.y) + dy, p.y);
        }
    }
}
