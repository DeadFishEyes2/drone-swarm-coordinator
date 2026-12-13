# Terrain Generation & Fortified Strongpoint Architecture

## 1. Procedural 4 km Steppe Landscape (`WorldBuilder.cs`)

The 3D environment models a realistic Eastern European rural theater: rolling open steppe, wooded ravines, dirt supply roads, an agricultural village, and strategic hilltops:

```mermaid
graph TD
    A["WorldBuilder.Build"] --> B["4 km Terrain (1025x1025, 4m spacing)"]
    A --> C["Fortress High-Res Tile (513x513, 0.5m spacing)"]
    A --> D["PBR Splat Maps (7 Layers: Grass, Soil, Mud, Rock)"]
    A --> E["GCS Ground Station (Origin, 30m Guyed Mast)"]
    A --> F["Enemy Fortified Company Strongpoint (Target: 0, 700)"]
    C -.->|"Cut Hole & Seamlessly Blend"| B
```

### Landscape Metrics:
- **Total Area**: $4096 \times 4096\,\text{m}$ ($16.8\,\text{km}^2$), centered on $(0, 350\,\text{m})$.
- **Heightmap Resolution**: $1025 \times 1025$ grid ($4.0\,\text{m}$ grid sampling distance, $300\,\text{m}$ elevation range).
- **Surface Splat Texture Layers**:
  - Layer 0: Green Prairie Grass
  - Layer 1: Dry Steppe Grass
  - Layer 2: Plowed Loam Field
  - Layer 3: Crop Stubble
  - Layer 4: Compacted Dirt Road
  - Layer 5: Forest Undergrowth
  - Layer 6: Weathered Cliff Rock

---

## 2. Dual-Resolution Terrain Stitching Architecture

### The Problem:
A $4.0\,\text{m}$ heightmap sampling grid is adequate for rolling hills, but completely incapable of resolving narrow military fortifications:
- A standard frontline fire trench is $1.4$–$1.8\,\text{m}$ wide and $1.5$–$1.8\,\text{m}$ deep.
- Sampling a $1.5\,\text{m}$ trench on a $4.0\,\text{m}$ grid results in severe raster aliasing, collapsing trenches into shallow depressions.
- However, generating the entire $4\,\text{km}$ world at $0.5\,\text{m}$ resolution would require a massive $8193 \times 8193$ heightmap, exceeding the 4 GB VRAM budget of target hardware.

### The Solution: Embedded Dual Terrain Tile (`WorldBuilder.Fort.cs`):
The position around the enemy strongpoint ($(0, 700\,\text{m})$) is cut out of the main terrain, and a dedicated high-resolution terrain tile is embedded:

| Characteristic | Main Landscape Terrain | Strongpoint Detail Tile |
|---|---|---|
| **Coverage Dimension** | $4096 \times 4096\,\text{m}$ | $256 \times 256\,\text{m}$ |
| **Grid Sampling Res** | $1025 \times 1025$ ($4.0\,\text{m}$ per texel) | $513 \times 513$ (**$0.5\,\text{m}$ per texel**) |
| **Splat Map Res** | $1024 \times 1024$ | $512 \times 512$ |
| **Hole Cutting** | `TerrainData.SetHoles` cuts $256 \times 256\,\text{m}$ | Fits exactly into main terrain void |
| **Border Alignment** | Base elevation reference | Height at borders copied from main terrain |
| **Seam Visibility** | - | **Completely invisible**; shared splat layers |

---

## 3. The Fortified Enemy Strongpoint

The target area ($(0, 700\,\text{m})$) is a company-level defensive strongpoint situated on a forward hillcrest ($+24\,\text{m}$ elevation above the steppe plain), facing south toward friendly lines.

### Fortification Elements:
1. **Zigzag Fire Trench (Parapet & Fire Step)**:
   - $140\,\text{m}$ frontline trench with traverse doglegs preventing enfilade fire.
   - Wooden plank revetments along the trench walls and duckboard flooring.
   - Sandbag parapet battlements with embrasures for riflemen and machine gunners.
2. **Communication Trenches**:
   - Two communication trenches connecting the forward fire step to rear command dugouts and supply stores.
3. **Machine Gun Emplacements & Concrete Pillbox**:
   - Two forward machine-gun pillboxes constructed of reinforced concrete and sandbags covering flanking fire arcs.
   - Salient pillbox guarding the central road approach.
4. **Log-and-Earth Dugouts & Command Bunkers**:
   - Three buried personnel dugouts with heavy timber roof beams covered by $1.5\,\text{m}$ of packed earth and soil.
5. **Vehicle Revetments & Earth Berms**:
   - Excavated U-shaped earthen revetments with exit ramps for armored fighting vehicles.
   - Hardened weapon targets: **three dug-in T-72 Main Battle Tanks**, one radar vehicle, one rocket launcher truck, and one covered cargo truck.
6. **Animated Infantry Forces**:
   - Approximately 30 soldiers positioned across the strongpoint: riflemen on the fire step, machine gunners, dugout sentries, and 5 roving infantry patrols walking animated perimeter routes (`World.Animate`).
