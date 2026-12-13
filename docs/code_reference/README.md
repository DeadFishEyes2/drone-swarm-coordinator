# PATR code reference

File-by-file reference for the code, as of 2026-11-12. The other folders in `docs/` explain the ideas
(scheduling theory, drone models, computer vision); this one explains **where things are and how they fit**.

| Document | Covers |
|---|---|
| [core.md](core.md) | `Patr.Core`: the engine-independent simulation: requests, strategies, simulation loop, metrics, scenarios, recon and identification |
| [battle.md](battle.md) | The battle layer in the core: terrain, enemy layout, radio coverage, enemy fire, strike plans, relay planner, decoys, supply runs |
| [viewer.md](viewer.md) | `Patr.Viewer` and `ReplayViewer`: world generation, assets, drones, effects, the eight screens, scripted screenshots |
| [tools.md](tools.md) | Console runner, headless Unity commands, Blender asset scripts, computer-vision tools, how to rebuild everything |

## 1. The system in one picture

```
                 Scenarios.cs  --builds-->  Scenario  (requests, plans, jamming, enemy)
                                               |
 IChannelStrategy (5 of them) --ranks-->  Simulation.Run  <--steps--  Battle (positions, radio, fire, impacts)
                                               |
                                    RunResult + SimEvent trace + BattleResult
                                               |
        Missions.TimeOnTarget (two stages) <---+--- Identification (detector scores, fusion c = 1 - prod(1-q))
                                               |
                  ReplayViewer (Unity) plays the trace; CoreRunner prints tables from it
```

- **`Assets/Scripts/Core`** has no `UnityEngine` reference. It compiles and runs as a plain console program
  (`Tools/CoreRunner`) and inside Unity. All experiments and all results come from here.
- **`Assets/Scripts/Viewer`** only *presents* a finished run. Nothing in the viewer changes a result.
- **`Tools/`** are build-time and analysis tools: Blender scripts that make the 3D assets, Python for the
  YOLO detector, and the console runner.

## 2. Repository layout

```
Drones/
├── My project/                      Unity 2022.3.43f1 project (URP 14)
│   └── Assets/
│       ├── Scripts/
│       │   ├── Core/                the simulation (see core.md, battle.md)
│       │   ├── Viewer/              the replay viewer (see viewer.md)
│       │   │   ├── Realism/         world, assets, effects, CV client
│       │   │   └── UI/              UiKit (uGUI helpers), DroneFeed (camera to RenderTexture)
│       │   ├── Editor/              batch entry points, texture import rules
│       │   └── Demo/                SchedulerDemo (prints the strategy table in the Unity console)
│       ├── Resources/PatrRealism/   CC0 textures, HDRI sky, baked military assets (CREDITS.txt)
│       ├── Resources/Models/        low-poly drone FBX from Tools/Blender/make_models.py (key M)
│       └── Scenes/SampleScene       any scene works; ReplayViewer starts itself on Play
├── Tools/
│   ├── CoreRunner/                  console runner for the core (dotnet run)
│   ├── Blender/                     make_military.py, make_soldier.py, convert_props.py, make_models.py, milkit.py
│   └── CV/                          dataset check, training, server, calibration, models, README
└── docs/                            this documentation (an Obsidian vault) and decisions.md
```

## 3. Key ideas to keep in mind

1. **Determinism.** Every drone and every weapon has its own random stream seeded from `(seed, id)`, and
   request ids are stable. The same seed gives the same run, and the recon phase is identical with and
   without the strike. `Missions` relies on this (see core.md, "two-stage run"); `CoreRunner` checks it.
2. **One layout for core and viewer.** Enemy assets (`Battlefield.Enemy()`) and hills
   (`TerrainModel.Hills`) are defined once in the core. The viewer builds the world from the same data,
   so the tank on screen is the tank the core shot from and sent a Kamikaze against.
3. **Replay clock.** The viewer never simulates. Every position, effect, tracer and label is a function of
   the replay time, so pausing, scrubbing and scripted screenshots at any time are consistent.
4. **Headless verification.** Unity cannot render while the editor has the project open, so visuals are
   checked by copying the project and running `-batchmode` screenshot commands (tools.md, section 2).

## 4. Where to start reading

- *How is a channel given to a drone?* `Simulation.Run` in `Core/Simulation.cs`, then `Core/Strategies.cs`.
- *What traffic does a mission produce?* `Scenarios.TimeOnTarget` in `Core/Scenarios.cs`.
- *How does the enemy shoot back?* `Battle.EnemyFire` in `Core/Battle.cs`.
- *Why is the strike delayed until the target is identified?* `Core/Missions.cs` and `Core/Recon.cs`.
- *Where does a screen come from?* `ReplayViewer.UI.cs` (`ShowScreen`) then the matching `Build...Screen`
  in `ReplayViewer.UIPages.cs` or `ReplayViewer.UIMap.cs`.
- *How is the terrain made?* `Viewer/Realism/WorldBuilder.cs`, `WorldBuilder.Fort.cs`.

## 5. Notes on the older documents

The older documents in this vault were written before the battle layer existed. Where they say
"10 background drones", "four strategies" or describe only the scheduling problem, the current code has
more (3 relays, 4 logistics, 4 decoys, a fifth strategy, an enemy). `SyncStrikeParams.Battle = false`
reproduces the older, scheduling-only scenario exactly; the figures in those documents refer to it.
The chronological reasons behind each change are in [../decisions.md](../decisions.md).
