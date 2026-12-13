# 3D Drone Rigs, Materials, and Asset Generation

## 1. Asset Pipeline Overview

The PATR project features an asset architecture combining procedural programmatic mesh generation with offline Blender assets:

```mermaid
graph LR
    subgraph Blender Pipeline ["Offline Python / Blender Tools"]
        P1["make_models.py"] -->|"Headless FBX Export"| FBX["Models/drone_*.fbx"]
        P2["make_military.py"] -->|"Baked PBR Atlases"| PBR["Military/*.fbx + Textures"]
        P3["convert_props.py"] -->|"Poly Haven CC0"| PROPS["Props/*.fbx"]
    end
    subgraph Runtime Viewer ["Unity URP Runtime Engine"]
        FBX -.->|"Optional Blender Models (Key M)"| D1[DroneRig]
        CODE["Procedural MeshBuilder.cs"] -->|"Default Real-Scale Meshes"| D1
        PBR --> D2[World Fortress]
        PROPS --> D2
    end
```

---

## 2. Procedural Mesh Synthesis (`MeshBuilder.cs`)

`MeshBuilder` is a zero-dependency procedural geometry generator located in `Assets/Scripts/Viewer/Realism/MeshBuilder.cs`. It generates clean triangle meshes with normals, UV coordinates, and multi-material submeshes on the fly.

### Primitive Generators:
1. **`Box(submesh, center, size, rotation)`**: Creates oriented 6-sided boxes with outward-facing normals and per-face UV tiling. Used for carbon arms, avionics stacks, battery straps, and cargo containers.
2. **`Cylinder(submesh, p0, p1, r0, r1, segments, cap0, cap1)`**: Produces tapered or straight cylinders and frustums between arbitrary 3D endpoints. Used for motor bells, fuselage pods, tail booms, pitot tubes, antenna masts, and RPG rocket bodies.
3. **`Sphere(submesh, center, radii, segments, rings)`**: Generates ellipsoids with non-uniform axis scaling. Used for aerodynamic nose cones, camera gimbals, GPS pucks, and canopy domes.
4. **`Tri` / `Quad`**: Generates planar and curved aerofoil surfaces used in delta wings, elevons, and fin stabilizers.

---

## 3. Physical Materials & Shader Mappings (`Mats.cs`)

All materials conform to the **Universal Render Pipeline (URP) Lit** PBR standard:

| Material ID | Shader Slot | Base Color / Texture | Metallic | Smoothness | Description |
|---|---|---|---|---|---|
| `mCarbon` | Slot 1 | `(0.06, 0.06, 0.065)` | 0.00 | 0.55 | Matte $3\,\text{K}$ twill carbon composite |
| `mMetal` | Slot 2 | `(0.55, 0.56, 0.58)` | 0.85 | 0.65 | CNC anodized aluminum / motor casing |
| `mGlass` | Slot 4 | `(0.02, 0.025, 0.03)` | 0.00 | 0.92 | High-index optical glass lens elements |
| `mRubber` | Slot 5 | `(0.04, 0.04, 0.04)` | 0.00 | 0.25 | Silicone wiring, tie-down straps, grommets |
| `mDisc` | Rotor Blur | `(0.05, 0.05, 0.05, 0.22)` | 0.00 | 0.40 | Alpha-blended high-speed rotor disc |
| `mRed` | Strobe | `(1.0, 0.08, 0.05)` | 0.00 | 0.50 | HDR Emissive (6.0 intensity) port nav light |
| `mGreen` | Strobe | `(0.1, 1.0, 0.2)` | 0.00 | 0.50 | HDR Emissive (6.0 intensity) stbd nav light |
| `mWhite` | Beacon | `(1.0, 1.0, 1.0)` | 0.00 | 0.50 | HDR Emissive (10.0 intensity) tail beacon |

### Type-Specific Camouflage Palettes:
- **Kamikaze**: Tactical charcoal body (`#17171A`) with Poly Haven photo-textured rusted olive armor warhead (`green_metal_rust`).
- **Recon**: High-altitude sky-grey fuselage (`#999EAA`) with low-visibility charcoal wing stripes.
- **Relay**: Dark forest green chassis (`#3D4530`) with black antenna shrouds.
- **Logistics**: Earth-drab chassis (`#454A36`) with desert tan cargo pod (`#736647`).
- **Bomber**: Low-visibility midnight green (`#1C1E1C`) with olive bomb casings.
- **Interceptor**: High-visibility aerodynamic slate (`#6B737A`) with emergency warning orange winglets (`#BF5214`).
- **Decoy**: Lightweight white EPP foam core (`#C7C7BC`) with dark radar-absorbent leading edges.

---

## 4. Headless Blender Mesh Pipeline (`Tools/Blender/`)

For offline asset generation without running the Unity Editor, Python scripts operate directly with Blender's Python API (`bpy`):

### 4.1 Script Reference
* **`make_models.py`**:
  Generates 7 low-poly drone models and the GCS ground station, exporting to standard `.fbx`:
  ```bash
  blender --background --python make_models.py -- ../models preview_shots
  ```
  Exports with axes: Forward = `-Z`, Up = `Y`, unit scale = 1.0 meter.
* **`make_military.py`**:
  Procedurally generates military combat vehicles, fortifications, and equipment:
  - **T-72 Main Battle Tank**: Hull, road wheels, sprockets, individual track links, contoured turret with reactive armor (ERA) blocks, side skirts, and $125\,\text{mm}$ 2A46 smoothbore cannon.
  - **Machine Gun Nest & Concrete Pillbox**: Slotted embrasures, blast roofs, earth embankments.
  - **Log-and-Earth Dugouts & Sandbag Parapets**.
  - **Texture Atlas Baking**: Automatically bakes procedural Cycles node trees into 2K PBR atlases (`_albedo.png`, `_nor_gl.png`, `_ms.png` with Metallic in R, AO in G, Smoothness in A).
* **`make_soldier.py`**:
  Rigged soldier mesh (~12,000 triangles) carrying an AK-pattern assault rifle with an integrated two-bone inverse kinematics (IK) solver outputting standing, kneeling, prone, and animated walk cycle poses.
