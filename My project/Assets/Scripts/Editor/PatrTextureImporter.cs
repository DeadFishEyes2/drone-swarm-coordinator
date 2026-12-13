using UnityEditor;
using UnityEngine;

/// <summary>
/// Import settings for the CC0 photo textures and the HDRI sky in Assets/Resources/PatrRealism:
/// *_nor_gl_* files are imported as normal maps, colour textures get mipmaps + anisotropic filtering,
/// the .hdr sky keeps 4K resolution and has no mipmaps (avoids a seam where the panorama wraps).
/// </summary>
public class PatrTextureImporter : AssetPostprocessor
{
    // bump when the settings below change, so Unity reimports the textures
    public override uint GetVersion() { return 3; }

    /// <summary>Military assets (Resources/PatrRealism/Military, from Tools/Blender): the viewer builds the
    /// materials itself, so no materials or animations are imported.</summary>
    void OnPreprocessModel()
    {
        if (!assetPath.Contains("/PatrRealism/Military/")) return;
        ModelImporter mi = (ModelImporter)assetImporter;
        mi.materialImportMode = ModelImporterMaterialImportMode.None;
        mi.importAnimation = false;
        mi.animationType = ModelImporterAnimationType.None;
        mi.importCameras = false;
        mi.importLights = false;
        mi.isReadable = false;
        mi.meshCompression = ModelImporterMeshCompression.Off;
        mi.importNormals = ModelImporterNormals.Import;
        mi.importTangents = ModelImporterTangents.CalculateMikk;
    }

    void OnPreprocessTexture()
    {
        if (!assetPath.Contains("/PatrRealism/")) return;
        TextureImporter ti = (TextureImporter)assetImporter;
        string file = System.IO.Path.GetFileNameWithoutExtension(assetPath).ToLowerInvariant();
        string ext = System.IO.Path.GetExtension(assetPath).ToLowerInvariant();

        if (ext == ".hdr" || ext == ".exr")
        {
            ti.textureType = TextureImporterType.Default;
            ti.textureShape = TextureImporterShape.Texture2D;
            ti.mipmapEnabled = false;
            ti.maxTextureSize = 4096;
            ti.wrapModeU = TextureWrapMode.Repeat;
            ti.wrapModeV = TextureWrapMode.Clamp;
            ti.filterMode = FilterMode.Bilinear;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            return;
        }

        bool normal = file.Contains("_nor_gl");
        if (file.EndsWith("_ms"))
        {
            // baked mask: R metallic, G occlusion, A smoothness -> linear, keep alpha
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = false;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = false;
            ti.mipmapEnabled = true;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.filterMode = FilterMode.Trilinear;
            ti.anisoLevel = 4;
            ti.maxTextureSize = 2048;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;   // BC7
            return;
        }
        ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        ti.mipmapEnabled = true;
        ti.anisoLevel = 8;
        ti.wrapMode = TextureWrapMode.Repeat;
        ti.filterMode = FilterMode.Trilinear;
        ti.maxTextureSize = 2048;
        if (normal)
        {
            ti.textureCompression = TextureImporterCompression.CompressedHQ;   // BC5
        }
        else
        {
            // No alpha channel (BC1). URP's terrain shader treats a diffuse texture *with* alpha as a
            // smoothness map, and the JPEGs' alpha of 1.0 would make every field a mirror.
            ti.sRGBTexture = true;
            ti.alphaSource = TextureImporterAlphaSource.None;
            ti.textureCompression = TextureImporterCompression.Compressed;
        }
    }
}
