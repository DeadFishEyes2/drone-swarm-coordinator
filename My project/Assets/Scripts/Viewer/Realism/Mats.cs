using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Patr.Viewer
{
    /// <summary>
    /// Material factory for URP. Photo textures (CC0, Poly Haven) are loaded from
    /// Resources/PatrRealism/Textures; when a file is missing the material falls back to a plain colour,
    /// so the viewer still runs without them.
    /// </summary>
    public static class Mats
    {
        public const string TexFolder = "PatrRealism/Textures/";
        public const string SkyFolder = "PatrRealism/Sky/";

        static Shader lit, particlesUnlit, particlesLit, terrainLit, sprites;
        static readonly Dictionary<string, Texture2D> texCache = new Dictionary<string, Texture2D>();

        public static Shader Lit { get { return lit != null ? lit : (lit = Find("Universal Render Pipeline/Lit", "Standard")); } }
        public static Shader ParticlesUnlit { get { return particlesUnlit != null ? particlesUnlit : (particlesUnlit = Find("Universal Render Pipeline/Particles/Unlit", "Particles/Standard Unlit")); } }
        public static Shader ParticlesLit { get { return particlesLit != null ? particlesLit : (particlesLit = Find("Universal Render Pipeline/Particles/Simple Lit", "Particles/Standard Surface")); } }
        public static Shader TerrainLit { get { return terrainLit != null ? terrainLit : (terrainLit = Find("Universal Render Pipeline/Terrain/Lit", "Nature/Terrain/Standard")); } }
        public static Shader Sprites { get { return sprites != null ? sprites : (sprites = Find("Sprites/Default", "Unlit/Color")); } }

        static Shader Find(string name, string fallback)
        {
            Shader s = Shader.Find(name);
            if (s == null) s = Shader.Find(fallback);
            return s;
        }

        /// <summary>Loads a texture from Resources/PatrRealism/Textures (null if missing).</summary>
        public static Texture2D Tex(string file)
        {
            Texture2D t;
            if (texCache.TryGetValue(file, out t)) return t;
            t = Resources.Load<Texture2D>(TexFolder + file);
            texCache[file] = t;
            return t;
        }

        public static Material Solid(Color c, float smoothness = 0.3f, float metallic = 0f)
        {
            Material m = new Material(Lit);
            m.color = c;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Glossiness", smoothness);
            m.SetFloat("_Metallic", metallic);
            m.enableInstancing = true;
            return m;
        }

        /// <summary>
        /// Lit material using a Poly Haven texture set "&lt;name&gt;_diff_1k" + "&lt;name&gt;_nor_gl_1k".
        /// tileMetres = how many metres one repetition of the texture covers (mesh UVs are in metres).
        /// </summary>
        public static Material Photo(string name, Color tint, float tileMetres, float smoothness = 0.15f, float bump = 1f, float metallic = 0f)
        {
            Material m = Solid(tint, smoothness, metallic);
            Texture2D diff = Tex(name + "_diff_1k");
            Texture2D nrm = Tex(name + "_nor_gl_1k");
            if (diff != null)
            {
                m.mainTexture = diff;
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", diff);
            }
            if (nrm != null && m.HasProperty("_BumpMap"))
            {
                m.SetTexture("_BumpMap", nrm);
                m.SetFloat("_BumpScale", bump);
                m.EnableKeyword("_NORMALMAP");
            }
            Vector2 scale = new Vector2(1f / tileMetres, 1f / tileMetres);
            m.mainTextureScale = scale;
            if (m.HasProperty("_BaseMap")) m.SetTextureScale("_BaseMap", scale);
            return m;
        }

        public static Material Emissive(Color c, float intensity)
        {
            Material m = Solid(c * 0.3f, 0.6f);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c * intensity);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            return m;
        }

        public static Material Transparent(Color c, float smoothness = 0.5f)
        {
            Material m = Solid(c, smoothness);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.SetShaderPassEnabled("DepthOnly", false);
            return m;
        }

        /// <summary>Alpha-tested cutout material (URP Lit) for foliage, grass tufts, razor wire and nets.</summary>
        public static Material Cutout(Texture2D tex, Color tint, float cutoff = 0.45f, float smoothness = 0.1f, float metallic = 0f)
        {
            Material m = Solid(tint, smoothness, metallic);
            if (tex != null)
            {
                m.mainTexture = tex;
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            }
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", cutoff);
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cull", 0f); // double-sided rendering for foliage quads
            m.renderQueue = (int)RenderQueue.AlphaTest;
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.enableInstancing = true;
            return m;
        }

        /// <summary>Photo texture cutout material (diffuse + normal) with alpha test.</summary>
        public static Material CutoutPhoto(string name, Color tint, float tileMetres, float cutoff = 0.45f, float smoothness = 0.1f, float bump = 1f)
        {
            Material m = Cutout(Tex(name + "_diff_1k"), tint, cutoff, smoothness);
            Texture2D nrm = Tex(name + "_nor_gl_1k");
            if (nrm != null && m.HasProperty("_BumpMap"))
            {
                m.SetTexture("_BumpMap", nrm);
                m.SetFloat("_BumpScale", bump);
                m.EnableKeyword("_NORMALMAP");
            }
            Vector2 scale = new Vector2(1f / tileMetres, 1f / tileMetres);
            m.mainTextureScale = scale;
            if (m.HasProperty("_BaseMap")) m.SetTextureScale("_BaseMap", scale);
            return m;
        }

        /// <summary>Particle material. additive = fire/flash, otherwise alpha-blended lit smoke.</summary>
        public static Material Particle(Texture2D tex, bool additive)
        {
            Material m = new Material(additive ? ParticlesUnlit : ParticlesLit);
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            m.mainTexture = tex;
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            return m;
        }

        /// <summary>Unlit line material for radio links (HDR colour so it glows through bloom).</summary>
        public static Material Line(Color c, float hdr)
        {
            Material m = new Material(Sprites);
            m.color = new Color(c.r * hdr, c.g * hdr, c.b * hdr, c.a);
            return m;
        }

        public static void SetColor(Material m, Color c)
        {
            m.color = c;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        }
    }

    /// <summary>Procedurally generated textures: smoke/fire puffs, foliage, rings.</summary>
    public static class ProcTex
    {
        static Texture2D puff, foliage, needles, fields;
        static Texture2D grassTuft, steppeReed, brambleScrub, razorWire;

        /// <summary>Crisp alpha-cutout grass blades: multi-blade cluster with realistic droop, spine vein and tone.</summary>
        public static Texture2D GrassTuft
        {
            get
            {
                if (grassTuft != null) return grassTuft;
                const int W = 256, H = 256;
                Texture2D t = new Texture2D(W, H, TextureFormat.RGBA32, true);
                t.wrapMode = TextureWrapMode.Clamp;
                Color[] px = new Color[W * H];

                float[] u0 =    { 0.50f,  0.42f, 0.58f,  0.34f, 0.66f,  0.24f, 0.76f,  0.47f, 0.53f };
                float[] bh =    { 0.96f,  0.88f, 0.92f,  0.78f, 0.82f,  0.65f, 0.68f,  0.74f, 0.72f };
                float[] curve = { 0.08f, -0.15f, 0.18f, -0.28f, 0.26f, -0.38f, 0.36f, -0.06f, 0.07f };
                float[] bw =    { 0.045f, 0.042f, 0.040f, 0.038f, 0.038f, 0.035f, 0.035f, 0.032f, 0.032f };

                for (int y = 0; y < H; y++)
                {
                    float v = (y + 0.5f) / H;
                    for (int x = 0; x < W; x++)
                    {
                        float u = (x + 0.5f) / W;
                        float maxA = 0f;
                        Color col = Color.clear;

                        for (int b = 0; b < u0.Length; b++)
                        {
                            if (v > bh[b]) continue;
                            float relV = v / bh[b];
                            float centerU = u0[b] + curve[b] * (relV * relV);
                            float curW = bw[b] * Mathf.Pow(1f - relV, 0.6f);
                            float dist = Mathf.Abs(u - centerU);
                            if (dist < curW)
                            {
                                float edgeFactor = 1f - dist / curW;
                                float a = Mathf.Clamp01(edgeFactor * 3.5f);
                                if (a > maxA)
                                {
                                    maxA = a;
                                    Color cBase = new Color(0.24f, 0.30f, 0.12f);
                                    Color cMid  = new Color(0.38f, 0.52f, 0.16f);
                                    Color cTip  = new Color(0.56f, 0.66f, 0.22f);
                                    Color bladeCol = relV < 0.4f ? Color.Lerp(cBase, cMid, relV / 0.4f) : Color.Lerp(cMid, cTip, (relV - 0.4f) / 0.6f);
                                    float spine = 0.85f + 0.15f * Mathf.Clamp01(dist / (curW * 0.4f));
                                    bladeCol *= spine;
                                    bladeCol.a = a;
                                    col = bladeCol;
                                }
                            }
                        }
                        px[y * W + x] = col;
                    }
                }
                t.SetPixels(px);
                t.Apply(true);
                t.anisoLevel = 4;
                grassTuft = t;
                return grassTuft;
            }
        }

        /// <summary>Tall wild steppe reeds / wheat stalks with fuzzy seed heads.</summary>
        public static Texture2D SteppeReed
        {
            get
            {
                if (steppeReed != null) return steppeReed;
                const int W = 256, H = 256;
                Texture2D t = new Texture2D(W, H, TextureFormat.RGBA32, true);
                t.wrapMode = TextureWrapMode.Clamp;
                Color[] px = new Color[W * H];

                float[] u0 =    { 0.50f,  0.38f, 0.62f,  0.28f, 0.72f };
                float[] sh =    { 0.98f,  0.92f, 0.94f,  0.84f, 0.86f };
                float[] curve = { 0.06f, -0.12f, 0.14f, -0.22f, 0.20f };

                for (int y = 0; y < H; y++)
                {
                    float v = (y + 0.5f) / H;
                    for (int x = 0; x < W; x++)
                    {
                        float u = (x + 0.5f) / W;
                        float maxA = 0f;
                        Color col = Color.clear;

                        for (int s = 0; s < u0.Length; s++)
                        {
                            if (v > sh[s]) continue;
                            float relV = v / sh[s];
                            float centerU = u0[s] + curve[s] * (relV * relV);
                            bool isPlume = relV > 0.65f;
                            float plumeT = isPlume ? (relV - 0.65f) / 0.35f : 0f;
                            float plumeWidth = isPlume ? Mathf.Sin(plumeT * Mathf.PI) * 0.045f : 0f;
                            float noise = isPlume ? (Noise.Fbm(u * 25f + s * 11f, v * 25f, 2) - 0.5f) * 0.02f : 0f;
                            float stemWidth = 0.016f * (1f - relV * 0.4f);
                            float curW = stemWidth + plumeWidth + noise;
                            float dist = Mathf.Abs(u - centerU);

                            bool isLeaf = false;
                            if (relV > 0.2f && relV < 0.65f)
                            {
                                float leafV = (relV - 0.2f) / 0.45f;
                                float leafU = centerU + (s % 2 == 0 ? 1f : -1f) * Mathf.Sin(leafV * Mathf.PI) * 0.15f;
                                if (Mathf.Abs(u - leafU) < 0.012f * (1f - leafV)) isLeaf = true;
                            }

                            if (dist < curW || isLeaf)
                            {
                                float a = 1f;
                                if (a > maxA)
                                {
                                    maxA = a;
                                    Color cStalk = new Color(0.68f, 0.60f, 0.42f);
                                    Color cPlume = new Color(0.86f, 0.80f, 0.62f);
                                    Color cBase  = new Color(0.48f, 0.42f, 0.30f);
                                    Color stalkCol = isPlume ? Color.Lerp(cStalk, cPlume, plumeT) : Color.Lerp(cBase, cStalk, relV / 0.65f);
                                    if (isLeaf) stalkCol = new Color(0.55f, 0.58f, 0.35f);
                                    stalkCol.a = a;
                                    col = stalkCol;
                                }
                            }
                        }
                        px[y * W + x] = col;
                    }
                }
                t.SetPixels(px);
                t.Apply(true);
                t.anisoLevel = 4;
                steppeReed = t;
                return steppeReed;
            }
        }

        /// <summary>Rough bramble / scrub foliage texture with organic gaps and woody stems.</summary>
        public static Texture2D BrambleScrub
        {
            get
            {
                if (brambleScrub != null) return brambleScrub;
                const int W = 256, H = 256;
                Texture2D t = new Texture2D(W, H, TextureFormat.RGBA32, true);
                t.wrapMode = TextureWrapMode.Clamp;
                Color[] px = new Color[W * H];

                for (int y = 0; y < H; y++)
                {
                    float v = (y + 0.5f) / H;
                    for (int x = 0; x < W; x++)
                    {
                        float u = (x + 0.5f) / W;
                        float du = (u - 0.5f) * 2f;
                        float dv = v;
                        float r = Mathf.Sqrt(du * du + dv * dv);
                        if (r > 1.05f || v < 0.05f)
                        {
                            px[y * W + x] = Color.clear;
                            continue;
                        }
                        float fbm1 = Noise.Fbm(u * 8f + 13f, v * 8f + 7f, 4);
                        float fbm2 = Noise.Fbm(u * 18f + 41f, v * 18f + 19f, 2);
                        float density = (1f - r * 0.7f) * 0.8f + fbm1 * 0.5f + (fbm2 - 0.5f) * 0.3f;
                        if (density > 0.52f)
                        {
                            Color darkOlive = new Color(0.22f, 0.28f, 0.12f);
                            Color lightOlive = new Color(0.38f, 0.44f, 0.18f);
                            Color twigBrown = new Color(0.34f, 0.28f, 0.18f);
                            Color col = Color.Lerp(darkOlive, lightOlive, fbm2);
                            if (v < 0.35f && Mathf.Abs(du) < 0.25f && fbm1 < 0.45f)
                                col = twigBrown;
                            col.a = 1f;
                            px[y * W + x] = col;
                        }
                        else
                        {
                            px[y * W + x] = Color.clear;
                        }
                    }
                }
                t.SetPixels(px);
                t.Apply(true);
                t.anisoLevel = 4;
                brambleScrub = t;
                return brambleScrub;
            }
        }

        /// <summary>Concertina barbed razor wire ribbon texture.</summary>
        public static Texture2D RazorWire
        {
            get
            {
                if (razorWire != null) return razorWire;
                const int W = 256, H = 128;
                Texture2D t = new Texture2D(W, H, TextureFormat.RGBA32, true);
                t.wrapMode = TextureWrapMode.Repeat;
                Color[] px = new Color[W * H];

                for (int y = 0; y < H; y++)
                {
                    float v = (y + 0.5f) / H;
                    for (int x = 0; x < W; x++)
                    {
                        float u = (x + 0.5f) / W;
                        float wave1 = Mathf.Sin(u * Mathf.PI * 4f) * 0.38f + 0.5f;
                        float wave2 = Mathf.Sin(u * Mathf.PI * 4f + Mathf.PI) * 0.38f + 0.5f;
                        float d1 = Mathf.Abs(v - wave1);
                        float d2 = Mathf.Abs(v - wave2);
                        float wireDist = Mathf.Min(d1, d2);

                        float barbU = Mathf.Repeat(u * 12f, 1f) - 0.5f;
                        bool isBarb = wireDist < 0.12f && Mathf.Abs(barbU) < 0.08f;

                        if (wireDist < 0.045f || isBarb)
                        {
                            Color steel = new Color(0.68f, 0.70f, 0.72f);
                            float highlight = wireDist < 0.02f ? 1.25f : 0.85f;
                            steel *= highlight;
                            steel.a = 1f;
                            px[y * W + x] = steel;
                        }
                        else
                        {
                            px[y * W + x] = Color.clear;
                        }
                    }
                }
                t.SetPixels(px);
                t.Apply(true);
                t.anisoLevel = 4;
                razorWire = t;
                return razorWire;
            }
        }

        /// <summary>Tileable patchwork of field colours for the distant ground beyond the terrain.</summary>
        public static Texture2D FieldsMacro
        {
            get
            {
                if (fields != null) return fields;
                const int N = 512;
                Color[] palette =
                {
                    new Color(0.30f, 0.33f, 0.18f), new Color(0.36f, 0.30f, 0.22f), new Color(0.42f, 0.40f, 0.25f),
                    new Color(0.27f, 0.31f, 0.17f), new Color(0.33f, 0.27f, 0.20f), new Color(0.40f, 0.38f, 0.28f)
                };
                fields = new Texture2D(N, N, TextureFormat.RGBA32, true);
                fields.wrapMode = TextureWrapMode.Repeat;
                Color[] px = new Color[N * N];
                for (int y = 0; y < N; y++)
                {
                    for (int x = 0; x < N; x++)
                    {
                        int col = x / 32;
                        int yy = (y + (MeshBuilder.Hash01(4, col, 0) > 0.5f ? 32 : 0)) % N;
                        int row = yy / 64;
                        Color c = palette[(int)(MeshBuilder.Hash01(8, col, row) * palette.Length) % palette.Length];
                        float n = Noise.TileFbm((float)x / N * 8f, (float)y / N * 8f, 8f, 3);
                        bool edge = x % 32 < 1 || yy % 64 < 1;
                        px[y * N + x] = Color.Lerp(c * (0.85f + 0.3f * n), new Color(0.3f, 0.33f, 0.2f), edge ? 0.6f : 0f);
                    }
                }
                fields.SetPixels(px);
                fields.Apply(true);
                fields.anisoLevel = 8;
                return fields;
            }
        }

        /// <summary>Soft cloudy puff for smoke and fire particles (white, alpha carries the shape).</summary>
        public static Texture2D Puff
        {
            get
            {
                if (puff != null) return puff;
                const int N = 128;
                puff = new Texture2D(N, N, TextureFormat.RGBA32, true);
                puff.wrapMode = TextureWrapMode.Clamp;
                Color32[] px = new Color32[N * N];
                for (int y = 0; y < N; y++)
                {
                    for (int x = 0; x < N; x++)
                    {
                        float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f;
                        float r = Mathf.Sqrt(u * u + v * v);
                        float n = Noise.Fbm(u * 2.2f + 7.1f, v * 2.2f + 3.3f, 4);
                        float a = Mathf.Clamp01(1f - r * (1.15f - 0.55f * n));
                        a = a * a * (3f - 2f * a);
                        float shade = 0.82f + 0.18f * n;
                        byte s = (byte)(255 * shade);
                        px[y * N + x] = new Color32(s, s, s, (byte)(255 * a));
                    }
                }
                puff.SetPixels32(px);
                puff.Apply(true);
                return puff;
            }
        }

        /// <summary>Broad-leaf canopy albedo: green with lighter/darker leaf clumps.</summary>
        public static Texture2D Foliage
        {
            get
            {
                if (foliage == null) foliage = FoliageTex(new Color(0.20f, 0.30f, 0.10f), new Color(0.36f, 0.46f, 0.17f), 3.1f);
                return foliage;
            }
        }

        /// <summary>Conifer needles albedo: dark blue-green.</summary>
        public static Texture2D Needles
        {
            get
            {
                if (needles == null) needles = FoliageTex(new Color(0.07f, 0.13f, 0.08f), new Color(0.17f, 0.26f, 0.14f), 5.3f);
                return needles;
            }
        }

        static Texture2D FoliageTex(Color dark, Color light, float freq)
        {
            const int N = 256;
            Texture2D t = new Texture2D(N, N, TextureFormat.RGBA32, true);
            t.wrapMode = TextureWrapMode.Repeat;
            Color[] px = new Color[N * N];
            for (int y = 0; y < N; y++)
            {
                for (int x = 0; x < N; x++)
                {
                    float u = (float)x / N, v = (float)y / N;
                    float n = Noise.TileFbm(u * freq, v * freq, freq, 5);
                    float speck = Noise.TileFbm(u * freq * 6f + 3f, v * freq * 6f, freq * 6f, 2);
                    float k = Mathf.Clamp01(n * 1.3f - 0.15f + (speck - 0.5f) * 0.5f);
                    px[y * N + x] = Color.Lerp(dark, light, k);
                }
            }
            t.SetPixels(px);
            t.Apply(true);
            t.anisoLevel = 4;
            return t;
        }
    }

    /// <summary>Value-noise helpers (deterministic, independent of Unity's PerlinNoise seed).</summary>
    public static class Noise
    {
        public static float Fbm(float x, float y, int octaves)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += amp * Mathf.PerlinNoise(x, y);
                norm += amp;
                x = x * 2.03f + 17.17f;
                y = y * 2.03f + 9.31f;
                amp *= 0.5f;
            }
            return sum / norm;
        }

        /// <summary>Tileable fBm on [0,period) using a 4-corner blend of plain Perlin noise.</summary>
        public static float TileFbm(float x, float y, float period, int octaves)
        {
            float fx = x / period, fy = y / period;
            fx -= Mathf.Floor(fx); fy -= Mathf.Floor(fy);
            float px = fx * period, py = fy * period;
            float a = Fbm(px, py, octaves);
            float b = Fbm(px - period, py, octaves);
            float c = Fbm(px, py - period, octaves);
            float d = Fbm(px - period, py - period, octaves);
            float ab = Mathf.Lerp(a, b, fx);
            float cd = Mathf.Lerp(c, d, fx);
            return Mathf.Lerp(ab, cd, fy);
        }

        public static float Smooth(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }
    }
}
