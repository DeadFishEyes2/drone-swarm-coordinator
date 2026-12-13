using System.Collections.Generic;
using UnityEngine;

namespace Patr.Viewer
{
    /// <summary>
    /// Loads the baked military assets from Resources/PatrRealism/Military (made by Tools/Blender/make_military.py,
    /// make_soldier.py and convert_props.py): one FBX per asset plus &lt;name&gt;_albedo, &lt;name&gt;_nor_gl and
    /// &lt;name&gt;_ms (R metallic, G occlusion, A smoothness) textures. Missing files return null, so the world
    /// still builds (without those objects) on a checkout that lacks them.
    /// </summary>
    public static class MilitaryAssets
    {
        const string Folder = "PatrRealism/Military/";
        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
        static readonly Dictionary<string, GameObject> models = new Dictionary<string, GameObject>();

        public static bool Available { get { return Model("tank") != null; } }

        static GameObject Model(string fbx)
        {
            GameObject g;
            if (!models.TryGetValue(fbx, out g))
            {
                g = Resources.Load<GameObject>(Folder + fbx);
                models[fbx] = g;
            }
            return g;
        }

        /// <summary>Mesh of the child object `child` of model `fbx` (or of the model itself when child is null).</summary>
        public static Mesh Mesh(string fbx, string child = null)
        {
            string key = fbx + "/" + child;
            Mesh m;
            if (meshes.TryGetValue(key, out m)) return m;
            GameObject g = Model(fbx);
            if (g != null)
            {
                foreach (MeshFilter f in g.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (child == null || f.gameObject.name == child) { m = f.sharedMesh; break; }
                }
            }
            meshes[key] = m;
            return m;
        }

        /// <summary>URP Lit material from the baked texture set &lt;name&gt;_albedo / _nor_gl / _ms.</summary>
        public static Material Pbr(string name, Color tint)
        {
            string key = name + tint.GetHashCode();
            Material m;
            if (mats.TryGetValue(key, out m)) return m;
            m = Mats.Solid(tint, 1f, 1f);
            Texture2D a = Resources.Load<Texture2D>(Folder + name + "_albedo");
            Texture2D n = Resources.Load<Texture2D>(Folder + name + "_nor_gl");
            Texture2D ms = Resources.Load<Texture2D>(Folder + name + "_ms");
            if (a != null) { m.mainTexture = a; m.SetTexture("_BaseMap", a); }
            if (n != null)
            {
                m.SetTexture("_BumpMap", n);
                m.SetFloat("_BumpScale", 1f);
                m.EnableKeyword("_NORMALMAP");
            }
            if (ms != null)
            {
                m.SetTexture("_MetallicGlossMap", ms);
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetFloat("_SmoothnessTextureChannel", 0f);    // smoothness in the metallic map's alpha
                m.SetFloat("_Smoothness", 1f);
                m.SetFloat("_GlossMapScale", 1f);
                m.SetTexture("_OcclusionMap", ms);              // URP reads occlusion from the green channel
                m.SetFloat("_OcclusionStrength", 1f);
                m.EnableKeyword("_OCCLUSIONMAP");
            }
            else
            {
                m.SetFloat("_Smoothness", 0.25f);
                m.SetFloat("_Metallic", 0f);
            }
            mats[key] = m;
            return m;
        }

        public static Material Pbr(string name) { return Pbr(name, Color.white); }

        /// <summary>Creates a renderer for one asset mesh. Returns null if the asset is missing.</summary>
        public static GameObject Spawn(Transform parent, string name, string fbx, string child, Vector3 pos, float yaw,
                                       params Material[] materials)
        {
            Mesh mesh = Mesh(fbx, child);
            if (mesh == null) return null;
            GameObject g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.transform.position = pos;
            g.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer r = g.AddComponent<MeshRenderer>();
            Material[] used = new Material[Mathf.Max(1, mesh.subMeshCount)];
            for (int i = 0; i < used.Length; i++) used[i] = materials[Mathf.Min(i, materials.Length - 1)];
            r.sharedMaterials = used;
            return g;
        }
    }
}
