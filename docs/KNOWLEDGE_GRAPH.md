# PATR Drones Project — Knowledge Graph & System Ontology

This document provides a comprehensive **Knowledge Graph** representing every component, data structure, algorithm, physical model, communication flow, and theoretical concept in the PATR Drones project, along with cross-references to the documentation and source code.

---

## 1. High-Level Architectural Knowledge Graph

```mermaid
graph TD
    %% Core Nodes
    subgraph Core ["Simulation Core (Patr.Core)"]
        Scenarios["Scenarios.cs<br/>Traffic Generator"] -->|"Produces"| ScenarioObj["Scenario<br/>(M Channels, Requests, Orbits)"]
        Missions["Missions.cs<br/>Two-Stage Orchestrator"] -->|"Manages"| Scenarios
        Simulation["Simulation.cs<br/>Discrete Engine (dt=0.05s)"] -->|"Executes"| ScenarioObj
        Strategies["Strategies.cs<br/>IChannelStrategy"] -->|"Arbitrates Channels"| Simulation
        Simulation -->|"Emits"| SimEvents["SimEvent Trace<br/>(Release, Start, Preempt, Complete, Miss)"]
        SimEvents -->|"Aggregated into"| Metrics["Metrics.cs<br/>Success, Wait, Utilization, Losses"]
        ReconMod["Recon.cs<br/>Orbits & Cameras"] -->|"Generates"| ReconShots["ReconShot<br/>(Slant, Elev, PxOnTarget)"]
        ReconShots -->|"Evaluated by"| StatDet["StatisticalDetector<br/>(Johnson Criteria Stand-In)"]
        StatDet -->|"Accumulates"| BayesFusion["Identification<br/>Bayesian Fusion: c = 1 - Π(1-q)"]
        BayesFusion -->|"Gates Strike Launch"| Missions
    end

    %% External CV Server
    subgraph CVServer ["Computer Vision Microservice (Tools/CV)"]
        YoloServer["cv_server.py<br/>HTTP REST API (:8765)"] -->|"Inference"| YoloWeights["patr_yolo.pt<br/>(Fine-tuned YOLO11n)"]
        DatasetGen["DatasetGenerator.cs<br/>Synthetic Set (1200 imgs)"] -->|"Trains"| YoloWeights
        Calib["calibrate.py<br/>Non-linear Fit"] -->|"Calibrates"| StatDet
    end

    %% Viewer Nodes
    subgraph Viewer ["Tactical Viewer (Patr.Viewer)"]
        ViewerMain["ReplayViewer.cs<br/>Replay Director & Clock"]
        SimEvents -.->|"Drives Visuals"| ViewerMain
        ViewerMain -->|"Evaluates"| Dynamics["Flight Dynamics<br/>Position(t) & Attitude(t)"]
        Dynamics -->|"Controls"| DroneRigs["DroneModels.cs<br/>7 Procedural Drone Rigs"]
        ViewerMain -->|"Spawns"| Beams["LineRenderer RF Beams<br/>(Mast to Active Drones)"]
        ViewerMain -->|"Animates"| FxSys["Fx.cs<br/>Explosions, Smoke, Wrecks"]
        World["WorldBuilder.cs<br/>4km Steppe Landscape"] -->|"Integrates"| FortTile["WorldBuilder.Fort.cs<br/>0.5m High-Res Trench Tile"]
        FortTile -->|"Hosts"| Assets["MilitaryAssets.cs<br/>T-72 Tanks, Pillboxes, Soldiers"]
        ReconImager["ReconImager.cs<br/>Virtual Camera Offscreen"] -->|"JPEG over HTTP"| YoloServer
        YoloServer -->|"Detections JSON"| CvDet["CvDetector.cs"]
        CvDet -->|"Overrides"| StatDet
    end

    %% User Interface
    subgraph Interface ["Tactical UI System (F1 - F8)"]
        UIFramework["ReplayViewer.UI.cs<br/>uGUI Code-based Overlay"]
        UIFramework --> F1["F1: 3D View & Ticker"]
        UIFramework --> F2["F2: 2D Tactical Map<br/>(ReplayViewer.UIMap.cs)"]
        UIFramework --> F3["F3: Drones Roster<br/>(ReplayViewer.UIPages.cs)"]
        UIFramework --> F4["F4: Channels & Gantt"]
        UIFramework --> F5["F5: CV Identification Dashboard"]
        UIFramework --> F6["F6: 2x2 Feeds Monitor Wall"]
        UIFramework --> F7["F7: Mission Setup Configurator"]
        UIFramework --> F8["F8: Operator Help Manual"]
    end

    ViewerMain --> UIFramework
```

---

## 2. Scheduling Strategy Hierarchy & Decision Graph

```mermaid
flowchart TD
    Start(["Channel Assignment Step (t)"]) --> CheckActive{"Are there ready requests<br/>in active queue?"}
    CheckActive -->|No| Idle["Channels Remain Idle"]
    CheckActive -->|Yes| Strategy{"Active Strategy?"}

    %% Strategy 1: Fixed Priority
    Strategy -->|Fixed Priority| FP["Compare DroneType Static Rank:<br/>Interceptor > Kamikaze > Recon > Bomber > Relay > Logistics > Decoy"]
    FP --> FP_Tie["Tie-breaker: ReleaseTime, then Id"]

    %% Strategy 2: EDF
    Strategy -->|EDF| EDF["Compare Absolute Deadline:<br/>Min(Deadline)"]
    EDF --> EDF_Tie["Tie-breaker: Id"]

    %% Strategy 3: Round-Robin
    Strategy -->|Round-Robin / TDMA| RR["Compare LastServed Timestamp:<br/>Min(LastServed)"]
    RR --> RR_Slice{"SliceUsed >= 1.0s?"}
    RR_Slice -->|Yes| RR_Relegate["Reset SliceUsed, set LastServed = t + dt<br/>(Relegated to Back of Queue)"]
    RR_Slice -->|No| RR_Continue["Continue Current Slice"]
    RR_Relegate --> RR_Tie["Tie-breaker: Id"]
    RR_Continue --> RR_Tie

    %% Strategy 4: Dynamic Priority
    Strategy -->|Dynamic Priority| DP{"Is request in Mission-Critical phase?<br/>(now >= CriticalFrom)"}
    DP -->|One is Critical| DP_Crit["Critical Request takes absolute priority"]
    DP -->|Both Critical| DP_CritEDF["Sort by Earliest Deadline (EDF) among criticals"]
    DP -->|Neither Critical| DP_NormEDF["Sort by Earliest Deadline (EDF) among normal requests"]
    DP_CritEDF --> DP_Tie["Tie-breaker: Id"]
    DP_NormEDF --> DP_Tie

    %% Channel Slotting
    FP_Tie --> Slot["Assign top min(Avail, active.Count) requests to channels"]
    EDF_Tie --> Slot
    RR_Tie --> Slot
    DP_Tie --> Slot

    Slot --> Handover{"Did request just (re)start?"}
    Handover -->|Yes| ApplyH["Add HandoverTime (+0.2s) to Remaining"]
    Handover -->|No (Continued)| RunCh["Decrement Remaining by dt"]
    ApplyH --> RunCh
```

---

## 3. Mission Timeline & Causality Graph

```mermaid
stateDiagram-v2
    [*] --> Standby: Simulation Initialized

    state "Stage 1: Reconnaissance Phase" as Stage1 {
        ReconLaunch: Recon Drones In Transit
        OnStation: Orbits Established (R=300-420m, H=260-340m)
        ImageCapture: Capture Frames every 15s (Hfov=14°, Px=640)
        ChannelUpload: Image Upload Request Released (C=3.5-5.0s, D=t+25s)
        YoloInference: YOLO Detection (Military Vehicles in 45m Cued Area)
        BayesUpdate: Bayesian Update: c = 1 - (1-c)(1-q)

        ReconLaunch --> OnStation: t = OnStation (30-50s)
        OnStation --> ImageCapture
        ImageCapture --> ChannelUpload
        ChannelUpload --> YoloInference: Upload Completed
        YoloInference --> BayesUpdate
        BayesUpdate --> ImageCapture: c < 0.95
    }

    state "Stage 2: Coordinated Strike" as Stage2 {
        StrikeAuthorized: Target Confirmed at Tc (c >= 0.95)
        StagingWait: Kamikazes in Holding Orbit (Așteptare)
        StrikeLaunch: Strike Force Departs (Tlaunch = Tc)
        Step1_Cues: Step 1 Target Update (C=2.0s, Firm)
        TransitCruise: Cruise Flight at 38-55m AGL
        Step2_Approval: Step 2 Human Approval (C=3.0s, Firm, Tarr-25s)
        Step3_Lock: Step 3 Final Lock-on Update (C=2.5s, Hard, CriticalFrom)
        TerminalDive: Terminal Descent (dive^1.25) onto Vehicle Aim Points
        SimultaneousImpact: Synchronized Impact at Tarr = Tc + 60s
        BattleDamage: Explosions, Cook-offs & Wreck Fires

        StrikeAuthorized --> StagingWait
        StagingWait --> StrikeLaunch
        StrikeLaunch --> Step1_Cues
        Step1_Cues --> TransitCruise: Completed on time
        TransitCruise --> Step2_Approval
        Step2_Approval --> Step3_Lock: Approved on time
        Step3_Lock --> TerminalDive: Locked on time
        TerminalDive --> SimultaneousImpact
        SimultaneousImpact --> BattleDamage
    }

    Standby --> Stage1
    BayesUpdate --> StrikeAuthorized: c >= 0.95
    BattleDamage --> [*]: Mission Evaluation (Metrics.Compute)
```

---

## 4. Drone Fleet Ontology & Entity Relations

```mermaid
classDiagram
    class DroneType {
        <<enumeration>>
        Recon
        Kamikaze
        Bomber
        Interceptor
        Logistics
        Relay
        Decoy
    }

    class DroneRig {
        +GameObject Root
        +Transform Model
        +List~Transform~ Blades
        +List~Renderer~ Discs
        +float Span
        +Vector3 FpvMount
        +float FpvTilt
        +bool FixedWing
    }

    class DroneView {
        +int Id
        +DroneType Type
        +DroneRig Rig
        +Vector2 Start
        +Vector2 End
        +Vector3 Aim
        +float Alt
        +double LostAt
        +double CrashAt
        +Vector3 Pos
        +Quaternion TargetRot
    }

    class ChannelRequest {
        +int Id
        +int DroneId
        +DroneType DroneType
        +RequestKind Kind
        +double ReleaseTime
        +double Duration
        +double Deadline
        +DeadlineClass DeadlineClass
        +bool LosesDroneOnMiss
        +double CriticalFrom
        +double Remaining
        +RequestState State
        +int Channel
    }

    class ReconOrbit {
        +int DroneId
        +double Radius
        +double Height
        +double SpeedMps
        +double Phase
        +double CenterOffsetZ
        +Position(t, out x, out y, out z)
    }

    DroneView "1" *-- "1" DroneRig : Visual Rig
    DroneView "1" o-- "1" DroneType : Categorized by
    ChannelRequest "many" --> "1" DroneView : Belongs to
    ReconOrbit "1" --> "1" DroneView : Dictates Position (Recon)
```

---

## 5. Document-to-Code Traceability Matrix

| Documentation File | Primary Source Code Files | Key Functions / Symbols |
|---|---|---|
| `docs/architecture/dual_execution_model.md` | `Core/Types.cs`, `Core/Simulation.cs`, `Viewer/ReplayViewer.cs` | `Simulation.Run`, `SimEvent`, `ReplayViewer.Rebuild` |
| `docs/architecture/communication_channels.md` | `Core/Types.cs`, `Core/Simulation.cs` | `JamWindow`, `AvailableChannels`, `HandoverTime` |
| `docs/architecture/headless_batch_execution.md` | `Tools/CoreRunner/Program.cs`, `Editor/PatrBatch.cs` | `Program.Main`, `SelfCheck`, `PatrBatch.Dataset` |
| `docs/drones/model_specifications.md` | `Viewer/Realism/DroneModels.cs`, `Tools/Blender/make_models.py` | `DroneModels.Create`, `BuildFpv`, `BuildFixedWing` |
| `docs/drones/flight_dynamics.md` | `Viewer/ReplayViewer.cs`, `Core/Recon.cs` | `FlightPosition`, `FlightRotation`, `FallPosition`, `ReconOrbit` |
| `docs/drones/visual_and_blender_rigs.md` | `Viewer/Realism/MeshBuilder.cs`, `Viewer/Realism/Mats.cs` | `MeshBuilder.Box`, `MeshBuilder.Cylinder`, `Mats.Solid` |
| `docs/drones/avionics_and_sensors.md` | `Core/Recon.cs`, `Viewer/Realism/ReconImager.cs` | `ReconCamera`, `PointingSigmaDeg`, `SINR`, `GSD` |
| `docs/scenarios/scenario_generation.md` | `Core/Scenarios.cs`, `Core/Types.cs` | `Scenarios.TimeOnTarget`, `SyncStrikeParams`, `Mix` |
| `docs/scenarios/mission_timeline_tot.md` | `Core/Missions.cs`, `Tools/CoreRunner/Program.cs` | `Missions.TimeOnTarget`, `SelfCheck` |
| `docs/scenarios/jamming_and_interference.md` | `Core/Simulation.cs`, `Core/Types.cs` | `JamWindow`, `SimEventType.Preempt` |
| `docs/strategies/scheduling_analysis.md` | `Core/Strategies.cs` | `FixedPriorityStrategy`, `EdfStrategy`, `DynamicPriorityStrategy` |
| `docs/strategies/comparative_metrics.md` | `Core/Metrics.cs`, `Core/Experiment.cs` | `Metrics.Compute`, `Experiment.CompareMissions` |
| `docs/strategies/overload_and_starvation.md` | `Core/Strategies.cs`, `Core/Simulation.cs` | `Dhall's Effect`, `Domino Effect`, `CriticalFrom` |
| `docs/strategies/formal_realtime_proofs.md` | `Core/Strategies.cs`, `Core/Simulation.cs` | Processor Demand Analysis $H(t_1, t_2)$, Utilization Bounds |
| `docs/reconnaissance_cv/cv_pipeline.md` | `Tools/CV/*.py`, `Viewer/Realism/CvDetector.cs` | `cv_server.py`, `train.py`, `CvDetector.Analyse` |
| `docs/reconnaissance_cv/multi_look_fusion.md` | `Core/Recon.cs` | `Identification.FromRun`, `ConfirmThreshold` |
| `docs/reconnaissance_cv/statistical_detector.md`| `Core/Recon.cs`, `Tools/CV/calibrate.py` | `StatisticalDetector`, `PixelsOnTarget`, `calibrate.py` |
| `docs/reconnaissance_cv/dataset_and_training.md` | `Tools/CV/train.py`, `Viewer/Realism/DatasetGenerator.cs` | `train.py`, `DatasetGenerator.Generate`, `mAP@50` |
| `docs/environment_and_ui/terrain_and_strongpoint.md` | `Viewer/Realism/WorldBuilder*.cs`, `MilitaryAssets.cs` | `BuildTerrain`, `BuildFortTile`, `MakeFortLayout` |
| `docs/environment_and_ui/ui_system_f1_f8.md` | `Viewer/ReplayViewer.UI*.cs` | `UiBuild`, `BuildMapScreen`, `BuildDronesScreen` |
| `docs/environment_and_ui/effects_and_replay.md` | `Viewer/Realism/Fx.cs`, `Viewer/ReplayViewer.cs` | `Fx.Explosion`, `FxEvent.Sync`, `World.SetDestroyed` |
| `docs/environment_and_ui/graphics_and_shaders.md` | `Viewer/Realism/Atmosphere.cs`, `Editor/PatrTextureImporter.cs`| `Atmosphere.Setup`, `PatrTextureImporter`, `Skybox` |
