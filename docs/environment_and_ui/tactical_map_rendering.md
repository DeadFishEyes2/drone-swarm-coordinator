# 2D Tactical Map Architecture & Overhead Rendering

## 1. Tactical Map Overview (`ReplayViewer.UIMap.cs`)

Screen **F2 (MAP)** provides an interactive, top-down 2D tactical map displaying the complete battle space. Unlike artificial schematic maps, the background is an **exact top-down orthographic render of the 3D procedural terrain**:

```mermaid
graph TD
    subgraph OfflineCapture ["One-Time Orthographic Capture"]
        Cam["Orthographic Camera (700m Altitude, North Up)"]
        Cam -->|"Renders 1800m Span"| RT["RenderTexture (2048x2048, sRGB)"]
        RT --> RawImg["RawImage Background (mapImage)"]
    end

    subgraph PerFrameUpdate ["Per-Frame UI Overlay (ReplayViewer.UpdateMap)"]
        Sim["Simulation Time & DroneView Poses"] --> Proj["World-to-Canvas Projection (mapK = 0.5 px/m)"]
        Proj --> Icons["Drone Icons (Arrow colored by type & rotated by heading)"]
        Proj --> RadioLinks["Dynamic RF Links (GCS Mast to Active Transmitters)"]
        Proj --> Orbits["Recon Orbit Circles & Strike Flight Paths"]
        Proj --> Targets["Target Status Ring (Amber Suspected / Red Confirmed)"]
        Proj --> Vehicles["Enemy Armored Targets (Red) & Civilians (White)"]
    end

    RawImg --> ScreenF2["F2: MAP Display"]
    PerFrameUpdate --> ScreenF2
```

---

## 2. Satellite Orthographic Render Pipeline (`RenderSatellite`)

To eliminate runtime overhead, the terrain background is rendered once during scene initialization:
1. An orthographic camera (`Map camera`) is created and positioned at $(0, y_{\text{ground}} + 700\,\text{m}, 430\,\text{m})$ looking straight down:
   $$\text{Rotation} = \text{Euler}(90^\circ, 0^\circ, 0^\circ)$$
2. **Field of View Coverage**:
   - `orthographicSize = MapSizeM * 0.5f` ($1800\,\text{m} \times 0.5 = 900\,\text{m}$).
   - Total square coverage: $1800 \times 1800\,\text{m}$ centered on the battle corridor between the GCS and the strongpoint.
3. **Culling Mask**:
   Excludes `OverlayLayer` (layer 30) and `UiLayer` so other drones, beams, and UI widgets are not baked into the texture.
4. **Fog Deactivation**:
   Atmospheric distance fog is temporarily disabled during capture so the terrain is crystal clear from $700\,\text{m}$ straight above without haze desaturation.
5. **Output**: Baked into a $2048 \times 2048$ anti-aliased texture (`mapTex`) assigned to a UI `RawImage`.

---

## 3. World-to-Canvas Spatial Transform ($mapK$)

The map translates real-world coordinates $\mathbf{P}_{\text{world}} = (x, z)$ into canvas pixel coordinates $\mathbf{P}_{\text{canvas}}$ via scaling factor $mapK$:

$$\mathbf{P}_{\text{canvas}} = \mathbf{P}_{\text{pan}} + mapK \cdot (\mathbf{P}_{\text{world}} - \mathbf{P}_{\text{center}})$$

* $\mathbf{P}_{\text{center}} = (0, 430\,\text{m})$: Real-world geographic center of the battle area.
* $mapK \approx 0.50\,\text{px/m}$: Dynamic scale (zoom) factor.
* $\mathbf{P}_{\text{pan}}$: User pan offset vector.

### Cursor-Centric Zoom Algorithm:
When the user scrolls the mouse wheel at screen position $\mathbf{P}_{\text{mouse}}$:
1. The world coordinate under the cursor before zoom is computed:
   $$\mathbf{w}_{\text{cursor}} = \frac{\mathbf{P}_{\text{mouse}} - \mathbf{P}_{\text{pan}}}{mapK_{\text{old}}} + \mathbf{P}_{\text{center}}$$
2. $mapK$ is multiplied by scale factor $(1 + 0.15 \cdot \text{scroll})$.
3. $\mathbf{P}_{\text{pan}}$ is updated to ensure the world coordinate under the cursor remains stationary:
   $$\mathbf{P}_{\text{pan}} = \mathbf{P}_{\text{mouse}} - mapK_{\text{new}} \cdot (\mathbf{w}_{\text{cursor}} - \mathbf{P}_{\text{center}})$$

---

## 4. Screen-Space Dynamic Overlays

Every frame, the overlay layer draws tactical military symbology:

| Symbology Item | Graphic Primitive | Color Coding | Behavioral Mechanics |
|---|---|---|---|
| **Recon Drone** | Directional Arrow | Cyan (`#33CCFF`) | Arrow points along instantaneous flight heading; scale tracks altitude |
| **Kamikaze Drone** | Directional Arrow | Orange (`#FF8C1A`) | Turns into high-speed track during terminal strike run |
| **Relay Drone** | Directional Arrow | Purple (`#B380FF`) | Highlights station-keeping loiter pattern |
| **Logistics Drone** | Directional Arrow | Lime (`#B3E64D`) | Indicates resupply route shuttling |
| **Active Radio Link** | Line Segment ($4\,\text{px}$) | Channel Colors (Ch 0–7) | Drawn directly between GCS mast $(0, 0)$ and the drone holding the channel |
| **Recon Orbit** | Smooth Ring | Translucent Cyan ($0.8$) | Displays nominal orbit radius ($300\text{--}420\,\text{m}$) around target |
| **Kamikaze Corridor** | Line Segment ($3\,\text{px}$) | Translucent Orange ($0.7$) | Drawn from launch point to assigned target vehicle aim point |
| **Target Area Ring** | Expanding Circle | Amber $\rightarrow$ Red | **Amber** while target is only suspected ($c < 0.95$); shifts to **Red** upon confirmation |
| **Target Vehicles** | Solid Square ($10\,\text{px}$) | Crimson (`#D9261F`) | Changes to dark grey cross upon destruction |
| **Civilian Distractors**| Solid Dot ($8\,\text{px}$) | Light Grey (`#BFBFBF`) | Static positions along roads and farmyards |
| **Scale Bar & North** | Calibrated Line + Text | White | Dynamically adjusts bar length ($100\,\text{m}$, $200\,\text{m}$, $500\,\text{m}$) based on zoom level |
