# Viewer reference (`Patr.Viewer`, `ReplayViewer`)

Directory `My project/Assets/Scripts/Viewer`. The viewer **presents** a finished run from `Patr.Core`; it
never changes a result. It builds itself on Play (`[RuntimeInitializeOnLoadMethod]`), in any scene.

## `ReplayViewer` (partial class, `ReplayViewer*.cs`)

| File | Concern |
|---|---|
| `ReplayViewer.cs` | Startup, `Rebuild` (runs the mission), drone views, flight paths and attitudes, effect planning, per-frame update, camera, input, scripted screenshots, calibration and dataset modes |
| `ReplayViewer.UI.cs` | uGUI framework: top bar, playback bar, mission strip, event log, selection, shared helpers (feeds, tooltips) |
| `ReplayViewer.UIMap.cs` | F2 satellite map |
| `ReplayViewer.UIPages.cs` | The other screens |
| `ReplayViewer.Menu.cs` | The start menu shown before anything is built: choices (`MenuChoices`, kept between sessions), `ApplyChoices`, `StartMission`, Esc back to the menu (scene reload) |
| `ReplayViewer.Battle.cs` | Tracers, shoot-downs, impacts per asset, outpost crates, battle log, map icons, the fight settings on SETUP |

### Run and replay (`ReplayViewer.cs`)

- `Start` builds the environment once (`BuildEnvironment`: atmosphere, `WorldBuilder.Build`, target ring), the
  CV detector, then calls `Rebuild`.
- `Rebuild(keepTime)` runs `Missions.TimeOnTarget(prm, seed, strategy, detector)` and prepares everything
  the replay needs: drone views (from the core's flight plans, or one per drone with requests in the
  scheduling-only scenario), service intervals from the event log, lost drones, effects, one radio beam per channel.
  Changing the strategy, seed, jamming or number of channels calls `Rebuild`.
- `Update` advances the replay clock and positions every drone: `FlightPosition(d, t)` (the core's plan on the
  viewer's terrain; for lost drones `FallPosition`, a drag-decelerated ballistic fall), attitude from the
  path (`FlightRotation`: heading along velocity, bank from turn rate, multirotors tilt with speed). Distant
  drones are enlarged on screen (V toggles true size). Rotors spin as discs while flying.
- Effects (`Fx`) and tracers are functions of the replay time. `PlanEffects` creates explosions for crashes and
  impacts once per run; `fx[i].Sync(time, ...)` plays or clears them when the clock moves.
- `UpdateBeams`: a line from the mast to every drone holding a channel, coloured per channel, width growing
  with the distance from the camera so it looks equally thin on screen.
- `HandleInput`: keys (listed in the file header); the mouse belongs to the interface while over a panel.
- **Scripted screenshots**: `-patrShots <dir>` runs `ShotSequence`: 37 shots (3D scenes, the strongpoint
  from several sides, the outpost, grass, enemy fire, the eight screens). `Shot(...)` sets time, camera mode
  and position, optionally shows the UI (the overlay canvas is switched to the main camera for the render)
  and writes the PNG. `-patrDataset <dir> -patrCount n` renders the YOLO dataset; `-patrCalibrate <csv>`
  scores random Recon views for the detector calibration.
- `LostToHotReload` stops Play cleanly if scripts are recompiled during Play (generated objects are lost).

### Start menu (`ReplayViewer.Menu.cs`)

On Play the viewer shows a menu instead of building at once: **map** (Rolling steppe, Hill country, Open plain),
**enemy garrison** (Light, Company, Reinforced), enemy on/off and its fire doctrine, the number of Recon (1-8),
Kamikaze (2-16), Relay (0-5), Logistics (0-5) and Decoy (0-8) drones, relay placement, channels (1-8), jamming
(channels, start, length), strategy, strike plan, identification threshold, approval step, image period,
strike flight time, recon zoom and seed; six presets; warnings (for example "no relays"). Start builds the
chosen map (`Maps.Apply` then `BuildEnvironment`/`Rebuild`). Esc reloads the scene and returns to the menu;
the choices are kept in a static. Batch commands skip the menu and use the defaults.
`-patrMenuShot <dir>` (`PatrBatch.MenuShots`) screenshots the menu and a Hill-country mission.

### Interface (`ReplayViewer.UI*.cs`)

Eight screens (`UiScreen`), chosen with the top bar or F1 to F8; the top bar (mission phase chips, status,
clock) and the playback bar (play, speed, mission strip with scrubbing, strategy buttons) are always there.

| Key | Screen | Built by |
|---|---|---|
| F1 | 3D VIEW: labels, narration ticker, camera buttons, selected-drone card | `Build3DOverlay` |
| F2 | MAP: top-down render of the terrain with drones, links, routes, orbits, vehicles, enemy positions, outpost, tracers; pan and zoom | `BuildMapScreen`, `RenderSatellite` |
| F3 | DRONES: list and a full page per drone (live camera, state chips, telemetry, radio, role, request timeline) | `BuildDronesScreen` |
| F4 | CHANNELS: strategy, channel rows, waiting queue, Gantt | `BuildChannelsScreen` |
| F5 | IDENTIFICATION: confidence graph and the analysed image sets with boxes | `BuildIdentificationScreen` |
| F6 | FEEDS: 2x2 wall of live feeds | `BuildFeedsScreen` |
| F7 | SETUP: strategy, jamming, seed, channels, detector, display, **strike plan, enemy fire, relay placement** | `BuildSetupScreen`, `BuildBattleSetup` |
| F8 | HELP | `BuildHelpScreen` |

Pattern for every screen: `Build...` creates the objects once; `...OnRebuild` fills run-dependent data;
`Update...` is cheap per-frame work; `Refresh...` is the slower text refresh (about 5 per second).
`UiKit` (in `UI/`) creates panels, labels, buttons, procedural sprites (dot, ring, arrow, cross, diamond,
square) and lines. `DroneFeed` renders a camera into a `RenderTexture` for the feeds. The canvas is a
screen-space overlay, so post-processing does not touch it; on non-3D screens the main camera renders
nothing, so only the feed renders cost GPU time.

The event log (`BuildLog`, `BattleLog`) turns simulator events into sentences with an importance level; the
ticker, the mission strip markers and the narration use it.

## Realism (`Viewer/Realism`)

| File | Purpose |
|---|---|
| `WorldBuilder.cs` | `World` (what the viewer needs to know) and the generator: 4 km heightmap (rolling steppe, ravine, **hills from `TerrainModel`**, the strongpoint's hill), ground layers painted from fields, roads, forest, village, craters, slope; far ground; ground station with a 30 m guyed mast; village; instanced trees (`InstancedTrees`: GPU instancing in spatial cells, per-kind draw and shadow distance) |
| `WorldBuilder.Fort.cs` | The enemy strongpoint: a 0.5 m detail terrain over the 256 m around the target (the main terrain has a hole there and the tile follows its border heights exactly), fire trench, communication trenches, revetments, firing bays, vehicle pits with ramps and berms, craters, footpaths and tracks, MG nests, pillbox, dugouts, supply dump, camouflage nets, soldiers (poses and walking patrols); every enemy asset of the core's layout gets an `AssetView` (aim point, muzzle, objects, crew) |
| `WorldBuilder.Outpost.cs` | The friendly outpost: observation post, mortar and pit, command spot, drop zone with crates that appear as deliveries arrive, soldiers in a sand uniform |
| `WorldBuilder.Vegetation.cs` | Terrain grass with wind (detail layers from the ground layers), instanced bushes and reeds, leaf-card tree crowns, concertina wire in front of the trench |
| `MilitaryAssets.cs` | Loads the baked FBX meshes and builds URP Lit materials from `<name>_albedo`, `_nor_gl`, `_ms` (R metallic, G occlusion, A smoothness); missing files fall back to the old procedural vehicles |
| `Vehicles.cs` | Procedural trucks: launcher, radar, cargo truck, AA gun truck; civilian cars, pickups, tractors |
| `DroneModels.cs` | Procedural real-scale models of the seven drone types (or the Blender low-poly FBX with key M) |
| `MeshBuilder.cs`, `Mats.cs` | Procedural mesh builder (UVs in metres, one submesh per material), material factory, procedural textures (`ProcTex`: puffs, foliage, grass, reeds, scrub, wire), value noise (`Noise`) |
| `Atmosphere.cs` | HDRI sky with the sun aligned to it, haze, reflection probe, ACES tonemapping, bloom, SMAA, motion blur per camera |
| `Fx.cs` | `FxEvent`: explosions, smoke, fires driven by replay time; `SmokeTrail` for falling drones |
| `ReconImager.cs` | The Recon gimbal camera: renders the frame of an image set, computes exact vehicle boxes from meshes |
| `CvDetector.cs` | Client for the YOLO server; scores an image set as the best military-vehicle confidence inside the cued 45 m zone; falls back to the statistical detector |
| `DatasetGenerator.cs` | Labelled training images: the real position, random groups of military vehicles (trucks, tanks), civilian vehicles and unlabelled soldiers |

`World.Ground(x, z)` returns the height from the detail terrain inside its rectangle and from the main terrain
elsewhere; use it for anything placed on the ground.

## Editor (`Scripts/Editor`)

`PatrBatch` has the headless entry points `Screenshots`, `Dataset`, `Calibrate` (they open the scene and enter
Play mode; `ReplayViewer` does the work and exits). `PatrTextureImporter` sets import rules for
`Resources/PatrRealism`: colour textures without alpha (BC1, because URP's terrain shader reads a diffuse
alpha as smoothness and every field becomes a mirror), normal maps (BC5), the HDRI without mip maps,
`*_ms` mask maps linear with alpha, military FBX without materials or animation.

## Gotchas found while building it

- `Graphics.RenderMeshInstanced` trees must be submitted before a manual `Camera.Render` and async shader
  compilation must be off in batch renders, otherwise trees show only as shadows.
- `ParticleSystem.Simulate` is scaled by `simulationSpeed`, which is 0 while paused; effects set it to 1 first.
- The Windows path limit breaks Unity packages in deep folders: map the copy to a drive letter with `subst`.
