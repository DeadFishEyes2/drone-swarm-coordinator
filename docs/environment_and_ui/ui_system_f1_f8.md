# Mission Interface & Tactical Display (Screens F1–F8)

## 1. Interface Architecture (Code-Based uGUI)

The user interface of the PATR replay viewer is built purely from code using Unity's `UnityEngine.UI` and `UiKit.cs` (`ReplayViewer.UI.cs`, `ReplayViewer.UIMap.cs`, `ReplayViewer.UIPages.cs`):

```
+-----------------------------------------------------------------------------------+
| TOP BAR: Navigation Buttons (F1-F8) | Mission Phases | Clock | Simulation Status  |
+-----------------------------------------------------------------------------------+
|                                                                                   |
|                               ACTIVE SCREEN CONTENT                               |
|        (3D View / Tactical Map / Drone Roster / Channels / Feeds / Setup)         |
|                                                                                   |
+-----------------------------------------------------------------------------------+
| PLAYBACK BAR: Play/Pause | Speed (0.5x-16x) | Mission Strip / Scrubbing | Strategy |
+-----------------------------------------------------------------------------------+
```

- **Render Layer**: Screen Space - Overlay (`UiKit.UiLayer`), completely isolated from post-processing and camera blur.
- **Resource Efficiency**: When viewing screens other than the 3D scene (e.g. Map, Channels, Setup), the main 3D camera rendering is automatically disabled, minimizing GPU overhead.

---

## 2. The Eight Dedicated Tactical Screens

### F1: 3D VIEW (`UiScreen.View3D`)
* **3D Viewport**: Full perspective camera view with smooth pan (WASD), orbital rotation (Right Mouse Drag), and zoom (Mouse Wheel).
* **World Space Labels**: Screen-projected text tags indicating each drone's ID, type, and current flight state.
* **Live Narration Ticker**: Real-time ticker logging key mission milestones (recon launch, target confirmation, preemption events, lock-on, impact).
* **Selected Drone HUD Card**: Displays the active drone's camera preview, altitude, velocity, and distance-to-target.

### F2: MAP (`UiScreen.Map`)
* **2D Tactical Map**: High-resolution top-down orthographic render of the entire $1.8\,\text{km}$ battle space.
* **Vector Overlays**:
  - Drone location icons colored by type with heading directional arrows.
  - Active radio links (cyan/yellow/green lines) connecting drones to the GCS mast.
  - Reconnaissance loiter orbits and Kamikaze strike flight corridors.
  - Target area boundary (amber when suspected, red when confirmed).
* **Interactivity**: Smooth click-and-drag pan, mouse-wheel cursor-centric zoom, click-to-select drone, and follow-drone mode.

### F3: DRONES (`UiScreen.Drones`)
* **Full-Page Drone Telemetry**:
  - **Live Camera Feed ($960 \times 540\,\text{px}$)**: FPV nose camera for Kamikaze, 2-axis gyro-stabilized gimbal for Recon, or navigation camera for multirotors.
  - **State Machine Chips**: Highlights current state: `Așteptare`, `În tranzit`, `Căutare / Recunoaștere`, `Cursă de atac`, `Lock-on`, `Lovitură / Impact`, `Pierdut / Abortat`.
  - **Avionics Telemetry**: Altitude AGL, heading, ground speed, distance to GCS, distance to target, and RF link margin.
  - **Request History Table**: Comprehensive table of every channel request issued by this drone, displaying release time, duration, deadline, wait time, assigned channel, and completion status.

### F4: CHANNELS (`UiScreen.Channels`)
* **Real-Time Scheduler Monitor**:
  - Explanatory panel describing the mathematical mechanics of the active strategy.
  - Channel status rows displaying current channel occupancy and remaining time.
  - **Waiting Ready Queue**: Real-time display of pending requests sorted in the exact priority order computed by the strategy comparator.
  - **Interactive Gantt Timeline**: Full mission channel allocation chart displaying task execution blocks, preemption splits, handover gaps, and jamming blackout windows.

### F5: IDENTIFICATION (`UiScreen.Identification`)
* **Computer Vision Dashboard**:
  - Multi-look confidence accumulation curve $c(t)$ plotted against the $0.95$ confirmation threshold.
  - Table of all uploaded image sets showing timestamp, capturing drone ID, slant range, elevation angle, detector score $q_i$, and fused confidence $c_i$.
  - High-resolution preview of analyzed frames displaying YOLO bounding boxes, class labels (`military_vehicle`), confidence percentages, and cued zone boundaries.

### F6: FEEDS (`UiScreen.Feeds`)
* **$2 \times 2$ Tactical Video Wall**: Four simultaneous live video streams rendering views from selected or pinned drones.
* **Dynamic Frame Rate Management**: Streams update in interleaved fashion to ensure fluid framerates on entry-level GPUs.

### F7: SETUP (`UiScreen.Setup`)
* **Interactive Mission Configurator**:
  - Strategy selector (Fixed Priority, EDF, Round-Robin, Dynamic Priority).
  - Swarm parameters (Strikers $k$, Recon drones, background nodes, random seed).
  - Channel capacity ($M = 2$ to $8$).
  - Contested RF toggles (Enable/disable electronic jamming, start/end time, channels lost).
  - YOLO server connection status and reconnect trigger (**`K`**).

### F8: HELP (`UiScreen.Help`)
* **Operator Quick Reference**: Complete table of hotkeys, camera modes, and operational guidelines.
