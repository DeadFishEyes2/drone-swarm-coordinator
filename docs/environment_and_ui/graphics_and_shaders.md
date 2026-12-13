# Graphics, Lighting, Shaders & Camera Rendering Pipeline

## 1. Universal Render Pipeline (URP) Configuration

The visual layer of the PATR viewer operates on Unity's **Universal Render Pipeline (URP)** using the *High Fidelity* quality profile:

| Setting | Value | Rationale |
|---|---|---|
| **Shadow Distance** | $1500\,\text{m}$ (increased from $150\,\text{m}$) | High-altitude drone cameras require shadows over the entire $1.8\,\text{km}$ battle space |
| **Shadow Cascades** | 4 Cascades ($2\% / 5\% / 20\% / 100\%$) | High-resolution shadow detail near the drone camera while maintaining terrain shadows |
| **Tonemapping** | ACES (Academy Color Encoding System) | Realistic daylight dynamic range, filmic highlight rolloff without channel clipping |
| **Antialiasing** | SMAA (Subpixel Morphological Anti-Aliasing) | Crisp edge delineation on thin wires, antenna masts, and drone carbon arm edges |
| **Color Grading** | HDR Color Adjustments | Neutral white balance matched to open steppe midday daylight ($5600\,\text{K}$) |
| **Depth Texture** | Enabled | Required for atmospheric distance fog and ground-contact soft particle blending |

---

## 2. Atmospheric Lighting & Skybox Alignment (`Atmosphere.cs`)

Achieving photorealistic aerial lighting requires strict alignment between the skybox image and the physical directional light source:

```mermaid
graph TD
    HDRI["Poly Haven HDRI: kloofendal_48d_partly_cloudy_puresky_4k"] --> SunPixel["Measure Sun Direction in Panorama: (0.553, 0.743, -0.377)"]
    SunPixel --> Bearing["Rotate Skybox to SunBearing = 56° (Compass NE)"]
    Bearing --> DirLight["Sun Light: Intensity 2.1, Color (1.0, 0.955, 0.89), Soft Shadows"]
    DirLight --> Ambient["Trilight Ambient: Sky (0.50, 0.58, 0.72), Equator (0.55, 0.58, 0.60), Ground (0.23, 0.22, 0.17)"]
    DirLight --> Fog["Aerial Perspective: Exp2 Fog (density 0.00028, Color 0.68, 0.72, 0.79)"]
    DirLight --> Probe["Realtime Reflection Probe: 20km x 4km x 20km (256 HDR)"]
```

### Key Atmospheric Parameters:
- **HDRI Sky**: Poly Haven CC0 `kloofendal_48d_partly_cloudy_puresky_4k`.
- **Sun Alignment**: The brightest pixel in the HDRI panorama is measured at coordinate direction $(0.5530, 0.7430, -0.3769)$ in panoramic UV space. The skybox shader is rotated so the visible sun matches the directional light's compass bearing of **$56.0^\circ$** (North-East).
- **Directional Light**:
  - Intensity: $2.10$
  - Color: Warm daylight (`#FFF4E3`, RGB `1.0, 0.955, 0.89`)
  - Shadows: Soft shadows with $0.90$ shadow strength.
- **Aerial Perspective (Atmospheric Haze)**:
  - Mode: `FogMode.ExponentialSquared`
  - Density: $0.00028\,\text{m}^{-1}$
  - Color: Horizon-matched atmospheric blue-grey (`#ADB8C9`, RGB `0.68, 0.72, 0.79`). Distant hills at $3\text{--}4\,\text{km}$ gradually blend into the skybox horizon seamlessly.
- **Global Reflection Probe**:
  - A $20 \times 4 \times 20\,\text{km}$ reflection probe centered at altitude $200\,\text{m}$ captures the skybox and distant terrain, baking environment reflections into metallic vehicle armor and glass canopies.

---

## 3. Onboard Drone Camera Rendering (`DroneFeed.cs` & `ReconImager.cs`)

Rendering onboard footage presents two distinct challenges:
1. **Overlay Artifacts**: In third-person overview cameras, other drones are enlarged up to $40\times$ for visibility, and glowing radio beams link them to the mast. These must **never appear in onboard camera feeds**.
2. **Performance Constraints**: Rendering full scenes from multiple simultaneous viewpoints can overwhelm the GPU.

### Culling Masks & Layer Isolation:
```csharp
// ReconImager.cs and DroneFeed.cs
cam.cullingMask = ~((1 << ReconImager.OverlayLayer) | (1 << UiKit.UiLayer));
```
- **Layer 30 (`OverlayLayer`)**: Holds all visual aids, enlarged model representations, channel beams, target highlight rings, and world-space UI tags.
- **Culling Invariant**: Onboard cameras cull Layer 30 completely. They render only the pristine physical world (terrain, foliage, buildings, vehicles, and real-scale un-scaled airframes).
- **Per-Camera Instanced Foliage**: Because tree rendering uses GPU instancing, each offscreen camera explicitly invokes `InstancedTrees.Submit(camPos, cam)` prior to `cam.Render()`.

---

## 4. Texture Compression Gotchas & Importer Enforcement (`PatrTextureImporter.cs`)

When building terrain shaders in URP, a critical gotcha arises with texture compression formats:

```
URP Terrain Lit Shader Convention:
  • Albedo Texture (RGB): Surface diffuse color
  • Albedo Texture (Alpha): Surface Smoothness / Glossiness!
```

### The Mirror Field Bug:
- Standard BC7 texture compression generates an automatic alpha channel even for opaque images.
- When terrain textures were imported as BC7, the URP Terrain Lit shader interpreted the compression alpha as $1.0$ (maximum smoothness).
- As a consequence, every plowed soil and dry grass field became a 100% reflective mirror, reflecting the blue sky.

### Editor Enforcement (`PatrTextureImporter.cs`):
```csharp
// Enforces BC1 (no alpha) for terrain textures
TextureImporter ti = (TextureImporter)assetImporter;
if (assetPath.Contains("PatrRealism/Terrain"))
{
    ti.alphaSource = TextureImporterAlphaSource.None; // Strips alpha channel
    TextureImporterPlatformSettings s = ti.GetDefaultPlatformTextureSettings();
    s.format = TextureImporterFormat.DXT1;           // BC1 compression
    ti.SetPlatformTextureSettings(s);
}
```
Stripping the alpha channel ensures that terrain diffuse textures retain their intended matte ground roughness ($0.08\text{--}0.25$).
