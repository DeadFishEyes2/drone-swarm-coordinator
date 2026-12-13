# Procedural 3D Modeling & Asset Synthesis (Blender & Milkit)

## 1. Zero-Asset Headless Generation Philosophy

Rather than relying on proprietary 3D models with restrictive licensing or heavy multi-gigabyte FBX archives, the military fortifications, armored vehicles, and infantry forces in PATR are generated **procedurally via code** using Blender's Python API (`bpy`) and a custom procedural modeling library (`Tools/Blender/milkit.py`).

```mermaid
graph TD
    Script1["make_military.py<br/>T-72 Tank, Pillbox, Dugout, MG"] --> Milkit["milkit.py<br/>Mesh Builder, Convex Hull, Lathe, UV"]
    Script2["make_soldier.py<br/>CC0 Rigged Soldier Decimation & IK"] --> Milkit
    Script3["convert_props.py<br/>Poly Haven Ammo Box, Crate, Jerrycan"] --> Milkit
    Milkit --> CyclesBake["Cycles Texture Atlas Baking<br/>Albedo, Normal (OpenGL), MS Mask (Met, AO, Smooth)"]
    CyclesBake --> FBXExport["Export FBX + 2K PBR Atlases<br/>Resources/PatrRealism/Military/"]
```

---

## 2. Procedural Main Battle Tank Geometry (T-72 Class)

The tank model in `Tools/Blender/make_military.py` is an accurate procedural representation of a T-72 Main Battle Tank ($6.9\,\text{m}$ hull length, $3.5\,\text{m}$ width, $2.2\,\text{m}$ height to turret roof):

### 2.1 Track & Suspension Path Generation:
The continuous tank track is generated via an analytical **2D Convex Hull wrapping algorithm**:
1. Circular cross-sections are defined for the 6 road wheels ($R = 0.375\,\text{m}$), rear drive sprocket ($R = 0.30\,\text{m}$), front idler ($R = 0.27\,\text{m}$), and 3 return rollers:
   $$\text{Circles} = \{(y_i, z_i, r_i)\}$$
2. The perimeter points of all wheels are sampled at $5^\circ$ increments and passed to `K.convex_hull_2d(pts)` to form a continuous closed perimeter loop in the $(Y, Z)$ plane.
3. **Track Sag**: To model the weight of heavy steel track links, an analytical catenary sag function is applied to the upper track run between the return rollers:
   $$\text{sag}(y) = 0.035 \sin\left(\pi \frac{y - y_{\text{roller1}}}{y_{\text{roller2}} - y_{\text{roller1}}}\right)$$
4. The 2D closed polygon is extruded along the $X$-axis with track cleats, center guide horns, and track link pins.

### 2.2 Cast Low-Profile Turret:
The hemisphere-like cast Soviet turret uses an elliptical radius profile modulated across azimuth $\theta$ and height $h$:
$$r(\theta, h) = r_0(\theta) \cdot \left[1 - k(\theta) \left(\frac{h}{H_{\text{turret}}}\right)^{2.6}\right]$$
$$r_0(\theta) = 1.12 + 0.22 \max(0, \cos\theta)^{1.5} - 0.14 \max(0, -\cos\theta)$$
- **Gun Mantlet & 2A46 Smoothbore Barrel**: A $125\,\text{mm}$ cannon barrel extending $4.2\,\text{m}$ with a thermal sleeve and bore evacuator cylinder.
- **Explosive Reactive Armor (ERA)**: Kontakt-1 style ERA brick clusters placed along the glacis plate and turret cheeks.

---

## 3. Rigged Infantry Posing & Inverse Kinematics (`make_soldier.py`)

Generating realistic static soldiers for the battlefield without heavy runtime animator controllers is achieved by baking specific tactical poses into decimated meshes (~12,000 triangles):

### Analytical Two-Bone IK Solver:
The source Grab3D rig contains 24 bones without valid tail vectors, making Blender's native IK solver unstable. `make_soldier.py` implements an exact **analytical two-bone trigonometry solver** in armature space:

```
Hip/Shoulder (A)
      \
       \ L1 (Upper Arm / Thigh)
        \
       Elbow/Knee (B)
        /
       / L2 (Forearm / Shin)
      /
Hand/Foot Target (C)
```

Given bone lengths $L_1, L_2$ and target distance $D = \|\mathbf{c} - \mathbf{a}\|$:
1. **Interior Joint Angle ($\beta$)**:
   $$\cos\beta = \frac{L_1^2 + L_2^2 - D^2}{2 L_1 L_2}$$
2. **Shoulder/Hip Pitch Angle ($\alpha$)**:
   $$\alpha = \arctan2(c_y - a_y, \, c_x - a_x) \pm \arccos\left(\frac{L_1^2 + D^2 - L_2^2}{2 L_1 D}\right)$$

### Baked Tactical Poses:
1. **`stand_aim`**: Standing firing stance, cheek welded to stock, eye aligned with AK iron sights.
2. **`stand_ready`**: Low-ready patrol carry, muzzle depressed at $30^\circ$.
3. **`kneel_aim`**: One knee grounded on the trench fire step.
4. **`prone_aim`**: Full prone firing position with elbows braced on sandbag parapet.
5. **`prone_mg`**: Heavy machine gun gunner behind bipod.
6. **`walk_00` to `walk_11`**: 12 discrete walk cycle frames used by roving sentry patrols (`World.Animate(t)`).

---

## 4. PBR Texture Atlas Baking Pipeline

To maximize GPU performance in Unity and eliminate multi-material draw calls, all procedural wear, camouflage paint, mud splatters, and normal maps are baked into a **single 2K PBR texture atlas per asset**:

| Channel | Map Output | Encoding | Purpose |
|---|---|---|---|
| **RGB** | `<name>_albedo.png` | sRGB $2048 \times 2048$ | Base color, paint chipping, edge wear, dirt |
| **RGB** | `<name>_nor_gl.png` | Linear Tangent Space (OpenGL) | Micro-surface bevels, cast steel pitting, canvas weave |
| **R** | `<name>_ms.png` (Red) | Linear Grayscale | Metallic mask (1.0 bare steel, 0.0 paint/rubber/soil) |
| **G** | `<name>_ms.png` (Green) | Linear Grayscale | Ambient Occlusion (contact shadowing in crevasses) |
| **A** | `<name>_ms.png` (Alpha) | Linear Grayscale | Smoothness (0.85 polished metal, 0.15 rough soil) |
