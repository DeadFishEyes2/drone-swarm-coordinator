# Design decisions

## 2026-11-12 — Start menu: map, forces, radio and rules chosen before the mission

**Decision.** The viewer shows a start menu before building anything (`ReplayViewer.Menu.cs`). The user chooses
the map (3 presets) and the enemy garrison (3), the number of each drone type, the number of channels, jamming,
strategy, strike plan, enemy doctrine, relay placement, identification threshold, recon zoom, approval step,
timings and the seed. Six presets and warnings about hopeless setups. Esc returns to the menu (scene reload).
- **Maps** are data in the core (`Maps.cs`): hills, relief and noise variant; the viewer's terrain and the core's
  line of sight use the same hills. The target position stays fixed, so terrain presets change the radio and fire
  geometry, not the mission layout. Garrisons change the enemy's vehicles, radar and AA guns.
- Defaults reproduce the earlier scenario exactly (CoreRunner self-check unchanged).
- Not offered: Bomber and Interceptor drones (no mission uses them yet), moving the target, custom hill editing.

## 2026-11-12 — The fight around the schedule: enemy fire, radio coverage, roles for every drone

**Context.** The user asked for an enemy that detects drones and fights back, strike strategies aimed at
threats to drones or at the most expensive target, friendly soldiers supplied by drones, a job for every
drone type (relays on strategic positions, decoys that help), and terrain with grass and vegetation.

**Decision.** A battle layer in the engine-independent core (`Core/Battle.cs`, `Battlefield.cs`, `Terrain.cs`),
stepped inside `Simulation.Run` together with the channel schedule.
- **One layout for core and viewer.** `Battlefield.Enemy()` lists every enemy asset (value, threat, sensor,
  weapon); `TerrainModel` lists the hills. The viewer builds its world from the same lists.
- **Radio coverage.** A drone can use a channel only while it reaches the ground station (450 m, line of sight)
  or a relay on station (650 m). `RelayPlanner` picks relay stations for coverage of the Recon orbits, the
  Kamikaze approach and the outpost's drop zone (hidden behind Hill 45), discounted by enemy fire risk.
- **Enemy fire.** Radar and crews detect drones; the AA gun truck, MG nests, pillbox, tank machine guns and
  riflemen fire bursts. Doctrine picks the target: most dangerous, most expensive, nearest, or hold fire.
- **Strike plans.** Balanced, threats-first (a leading wave 25 s ahead against what shoots at drones) or
  most-expensive-first. A Kamikaze that survives and gets its requests through hits its assigned asset.
- **Decoys** look like Recon drones (two fly with them) or Kamikazes (two lead the strike) and draw fire.
- **Logistics** fly crates to the friendly outpost. Each needs a drop clearance over a channel; every crate
  is one mortar fire mission that suppresses the enemy infantry weapons.
- **Fifth channel strategy, `MissionValue`:** critical requests first, the most valuable first.
- **Exactness kept.** Every weapon and drone has its own random stream, strike drones stay on the ground until
  the target is confirmed, so the two-stage run still reproduces the recon phase (CoreRunner self-check).

**Results (20 seeds, statistical detector, `Tools/CoreRunner`).**
- Planned relays: target confirmed at 46 s. Relays around the ground station: 61 s. No relays: mission fails.
- Strike plan against a threat-first enemy: balanced destroys 53 % of the enemy's value and loses 26 k$;
  threats-first 24 % and 24 k$; most-expensive-first 55 % and 32 k$.
- With 2 channels only fixed priority (90 %) and mission value (80 %) still succeed; EDF drops to 0 %.

**Viewer.** Tracers, shoot-downs, impacts per asset, mortar bursts and supply crates follow the core's event
log (`ReplayViewer.Battle.cs`). SETUP has the strike plan, enemy doctrine and relay placement. Vegetation:
terrain grass with wind, instanced bushes and reeds, leaf-card tree crowns, a wire obstacle
(`WorldBuilder.Vegetation.cs`); the outpost is in `WorldBuilder.Outpost.cs`.

**Not done.** The YOLO detector was not retrained after these changes (new gun truck, bushes, hills). The
headless runs above used the statistical detector.

## 2026-11-12 — Enemy strongpoint with realistic military assets

**Context.** The target used to be four procedural trucks in earth berms. The user asked for soldiers, tanks,
bunkers, machine-gun nests, hills and trenches that look close to photo-real.

**Decision.**
- **Asset sources, all CC0:**
  - **Soldier:** Grab3D "Soldier", rigged, AI-assisted per its publisher (Meshy, then Blender cleanup).
    `Tools/Blender/make_soldier.py` reduces it to about 12k triangles and gives it a modelled AK-pattern rifle.
    The source rig's bone tails are unusable, so the poses come from its own two-bone solver: standing aim,
    low ready, kneeling, prone aim, MG gunner, idle with the rifle slung, and 12 walk frames.
  - **Tank, MG nest, sandbag walls, log dugout, concrete pillbox:** modelled in code by
    `Tools/Blender/make_military.py`. The tank is a T-72-class MBT with individual track links, reactive armour
    and side skirts. Paint, dust, mud, edge wear and burlap/bark/concrete photo textures are baked into one
    2K atlas per asset (base colour, normal, and a mask: R metallic, G AO, A smoothness).
  - **Props:** Poly Haven crate, ammo box and jerrycan, converted by `Tools/Blender/convert_props.py`.
  - **Why this mix:** no realistic tank was available CC0 without an account. Generating the rest in code
    keeps the dimensions real and the whole set reproducible.
- **Terrain:** six hills in the landscape, and a 24 m hill under the strongpoint.
  - The main terrain samples every 4 m, too coarse for 1.5 m trenches. The 256 m around the target is a second
    terrain at 0.5 m, with a matching hole in the main terrain.
  - Its border heights follow the main terrain exactly. Its ground layers are the main splat resampled, plus
    trench soil and mud.
  - On it: the fire trench, two communication trenches, tank and vehicle revetments with exit ramps and earth
    berms, pits, entrance ramps, the earth banked against the pillbox, shell craters, footpaths and tank tracks.
- **Layout:** the position faces the friendly side (south).
  - A zigzag fire trench with plank revetments and duckboards, sandbag parapets at the firing bays.
  - Two MG nests forward of the line, a pillbox at the salient, three dugouts behind, and a supply dump under a
    camouflage net.
  - **Strike targets:** three dug-in tanks plus the launcher, radar and truck, all within the 45 m identification
    zone.
  - About 30 soldiers: riflemen on the fire step, MG crews, observers, men at the dugouts and vehicles, and five
    patrols walking on the replay clock (`World.Animate`).
- **Runtime:** `MilitaryAssets` loads the FBX meshes and builds the URP Lit materials. Without the files, the
  world still builds with the old procedural vehicles.

## 2026-11-12 — Interface split into separate screens, with a 2D map

**Context.** The single-layout interface (below) put roster, log, feed, tabs and timeline on one screen.
It was too dense to follow. The user asked for clearer separation, a full page per drone, and a 2D overhead
view of drones and targets.

**Decision.** Eight full screens, picked from the top bar or with **F1–F8**. The top bar (mission phases,
clock, status) and the bottom playback bar (play, speeds, mission strip with scrubbing, strategy) stay on
every screen.
- **F1 3D VIEW.** The 3D scene with drone labels, a narration ticker and a card for the selected drone.
- **F2 MAP.** Top-down map: an orthographic render of the real terrain from 700 m with overlays drawn on top.
  It shows drone arrows by type and heading, radio links to the GCS, Kamikaze routes, Recon orbits, the target
  area (amber when suspected, red when confirmed), enemy and civilian vehicles, a scale bar and north arrow.
  You can drag to pan, use the wheel to zoom about the cursor and click to select a drone. A side panel holds
  the legend, counts and the selected drone. Code: `ReplayViewer.UIMap.cs`.
- **F3 DRONES.** Drone list on the left. The full page for the selected drone shows:
  - its live camera (960×540);
  - state chips for its state machine;
  - telemetry, its radio situation and what its role is;
  - every channel request it made, with deadline, waiting time, channel and outcome.
- **F4 CHANNELS.** The strategy explained, channel rows, the waiting queue in the strategy's order, and a large Gantt.
- **F5 IDENTIFICATION.** The pipeline in one line, a confidence-over-time graph, and the analysed image sets with boxes.
- **F6 FEEDS.** 2×2 wall of live cameras: pinned drones, or a default set.
- **F7 SETUP.** Strategy, scenario (seed, channels, jamming), detector reconnect and display toggles.
- **F8 HELP.**

When a screen other than 3D VIEW is open, the main camera renders nothing, so those screens cost only
their own feed renders. Page code: `ReplayViewer.UIPages.cs`; framework and shared helpers: `ReplayViewer.UI.cs`.
`PatrBatch.Screenshots` renders one shot per screen (`20_ui_3d_view` … `27_ui_setup`).

## 2026-11-12 — Mission interface (uGUI) replaces the debug text (superseded by the screens above)

**Decision.** The replay viewer's interface is a uGUI canvas built from code
(`Assets/Scripts/Viewer/ReplayViewer.UI.cs`, `UI/UiKit.cs`, `UI/DroneFeed.cs`). It is a screen-overlay canvas,
so post-processing doesn't touch it. Scripted screenshots move it onto the main camera for the render.
- **Top bar:** mission phases (Recon, Identify, Strike en route, Lock-on, Impact, Assessment), clock, countdown, result.
- **Left:** drone roster (state and channel; click to select, PIN for the monitor wall) and a plain-language
  event log generated from the simulator's events. It says whether a preemption came from jamming or a
  higher-ranked request.
- **Right:** live footage of the selected drone (FPV for Kamikaze, zoomed gimbal for Recon, navigation camera
  otherwise) with on-screen flight data and target or LOCK boxes. Below it, tabs: Drone (state machine, each
  request's fate), Channels (occupancy and the waiting queue in the strategy's real order: exact for Fixed,
  EDF and Dynamic, approximated from service history for round-robin), Identification, Help.
- **Bottom:** playback, camera and mission controls (strategy, jamming, seed, channel count), plus a Gantt
  timeline with event markers, click or drag to scrub, and hover tooltips.
- **Monitor wall:** 2×2 live feeds (pinned drones or a default set), two feeds re-rendered per frame.

Drone feeds render only the world (layer mask), so the enlarged overlay models of other drones never appear
in footage. Instanced trees are submitted per camera for these manual renders.

## 2026-11-11 — Recon target identification with computer vision, gating the strike

**Context.** The project document says Recon drones make several passes, each uploaded image set occupies a
channel, confidence grows with every pass, and the Kamikaze drones receive the target only once it is
confirmed. The scenario previously used a fixed arrival time (120 s) with no identification step.

**Decision.**
- **Real detector:** YOLO11n (COCO-pretrained) fine-tuned on about 1,200 images rendered and auto-labelled
  by the simulator (classes `military_vehicle`, `civilian_vehicle`). It runs in a Python server
  (`Tools/CV/cv_server.py`) that analyses each uploaded image set. The pipeline is in `Tools/CV/README.md`.
- **Score per image set:** the best `military_vehicle` confidence inside the cued target area (45 m around
  the suspected position). Military detections elsewhere count as false alarms.
- **Fusion:** independent looks, `c = 1 − Π(1 − q_i)`; confirmed at `c ≥ 0.95`. Only uploads that actually
  got through a channel count, so the scheduling strategy influences identification time.
- **Strike gated by confirmation:** the Kamikaze drones wait ("Așteptare") until confirmation `T_c`, receive
  the target right after, and all arrive at `T_c + 60 s`. The approval and final-update requests keep their
  timing relative to the arrival.
- **Two-stage run** (`Patr.Core.Missions`): first the recon phase alone, which gives `T_c`, then the full
  mission. It is exact, because before `T_c` both stages contain identical requests (per-drone random
  streams, stable request ids). `Tools/CoreRunner` checks this on every run.
- **Headless batch runs** use `StatisticalDetector` (logistic in slant range, low-elevation penalty,
  out-of-frame penalty, noise), fitted to the real detector's scores with `Tools/CV/calibrate.py`.
  The Unity viewer uses the real detector when the server runs, and the statistical one otherwise.
- **Recon geometry lives in the core** (`ReconOrbit`): transit from the GCS, then an orbit of 300–420 m
  radius at 260–340 m height. The viewer draws the drones from it and renders the frames from it.
  Camera: 14° field of view, 640 px frames, 1.5° pointing error.

**Effect on results.** Scenario name `ToT-ReconGated`; new metrics: identification rate, time to
identification, image sets needed. With `ReconGated = false` the original fixed-timeline scenario is unchanged.

## 2026-11-11 — Realistic graphics in the Unity replay viewer

**Context.** The project is an educational demo; the 3D replay should look realistic, while the
scheduling core (`Assets/Scripts/Core`) stays engine-independent and fast to run headless.

**Decision.**
- Stay on **URP** (already set to the High Fidelity quality level). HDRP would mean migrating the whole
  project and runs heavier on the target GPU (Radeon RX 580, 4 GB).
- The world is **generated in code** on Play (`Assets/Scripts/Viewer/Realism`), from fixed seeds:
  4 km terrain (rolling steppe, a wooded ravine), a field patchwork with windbreak tree lines, dirt roads,
  a village, the ground control station (the "server") with a 30 m guyed mast, and the enemy position at the target.
- **CC0 photo textures and an HDRI sky from Poly Haven** (`Assets/Resources/PatrRealism`, about 38 MB,
  public domain, see `CREDITS.txt`). Every material falls back to a plain colour if a file is missing.
- **Real-scale drone models** for all seven types in the project document. Far-away drones are
  enlarged on screen so they stay visible (key V switches to true size). The Blender low-poly models
  (`Tools/Blender/make_models.py`) remain available with key M.
- **Effects follow the replay clock** (impacts, crashes, burning vehicles), so pausing and scrubbing stay consistent.
- Drone motion is still **presentation only**: smooth paths with attitude derived from the path (bank in
  turns, nose-down when diving). The channel traffic computed by `Patr.Core` is unchanged.

**Project settings changed.** `URP-HighFidelity.asset`: shadow distance 150 → 1500 m, 4-cascade splits
2 % / 5 % / 20 %, HDR colour grading, depth texture on.

**Gotcha.** Terrain colour textures must be imported *without* an alpha channel (BC1). URP's terrain shader
uses a diffuse texture's alpha as smoothness, so BC7 (which has alpha) turned every field into a mirror.
`Assets/Scripts/Editor/PatrTextureImporter.cs` enforces this.

**Checking the look headless.** `PatrBatch.Screenshots` renders 10 fixed views to PNG (see the comment in
`Assets/Scripts/Editor/PatrBatch.cs`). The project must not be open in another editor at the same time.

**Limits.** Runs in the editor's Play mode. A standalone build would need the shaders found at runtime
(`Shader.Find`: URP Lit, Terrain Lit, Particles, Skybox/Panoramic) to be included in the build.
