# PATR Drones Project: Comprehensive Technical Documentation & Architecture Report

Welcome to the comprehensive technical documentation for the **PATR Drones Project** (*Programarea Aplicațiilor în Timp Real* / Real-Time Applications Programming).

This project simulates, analyzes, and visualizes a mission-critical multi-drone combat swarm executing a synchronized **Time-on-Target (ToT)** kinetic strike against a fortified enemy company strongpoint, gated by real-time computer vision reconnaissance under electronic warfare (jamming) conditions.

---

## 1. Documentation Map & Folder Structure

The documentation in `docs/` is configured as a standalone **Obsidian Vault** with custom color groups, interactive graph layout, and a 2D spatial canvas:

```
docs/
├── README.md                                 # Master overview, system summary, and navigation guide
├── KNOWLEDGE_GRAPH.md                        # Complete ontological knowledge graph & data flow diagrams
├── PATR_Architecture.canvas                  # Obsidian 2D visual canvas whiteboard of system architecture
├── decisions.md                              # Chronological design decisions and engineering logs
│
├── architecture/                             # Core system design & resource allocation
│   ├── dual_execution_model.md               # Headless Monte Carlo core vs Unity 3D tactical viewer
│   ├── communication_channels.md             # Shared RF channels, transmission slots, and handover penalties
│   └── headless_batch_execution.md           # Standalone console sweeps, command-line automation & verification
│
├── drones/                                   # Drone engineering, physical simulation & visual models
│   ├── model_specifications.md               # Comprehensive specifications for all 7 drone types
│   ├── flight_dynamics.md                    # Trajectories, attitude kinematics, banking, and crash physics
│   ├── visual_and_blender_rigs.md            # Procedural MeshBuilder, PBR materials, and Blender FBX models
│   └── avionics_and_sensors.md               # Transceivers, link budgets, antenna radiation patterns & optics
│
├── scenarios/                                # Workload generation & mission profiles
│   ├── scenario_generation.md                # Mathematical request generation, parameters, and random seeds
│   ├── mission_timeline_tot.md               # Time-on-Target strike, two-stage mission gating, and determinism
│   └── jamming_and_interference.md           # Electronic warfare, jamming windows, and channel loss
│
├── strategies/                               # Real-Time scheduling theory & performance evaluation
│   ├── scheduling_analysis.md                # In-depth analysis of Fixed Priority, EDF, Round-Robin, Dynamic Priority
│   ├── comparative_metrics.md                # Experimental results, benchmarks, and scalability sweeps (M=2..8)
│   ├── overload_and_starvation.md            # Dhall's effect, domino cascading failures, and starvation mitigation
│   └── formal_realtime_proofs.md             # Multiprocessor processor demand analysis & schedulability proofs
│
├── reconnaissance_cv/                        # Intelligence, sensor optics & deep learning
│   ├── cv_pipeline.md                        # Synthetic dataset generation, YOLO11n fine-tuning, and HTTP server
│   ├── multi_look_fusion.md                  # Multi-look Bayesian confidence accumulation and gating logic
│   ├── statistical_detector.md               # Calibrated Johnson criteria logistic model for headless runs
│   └── dataset_and_training.md               # ML metrics: mAP curves, loss progression & vertex raycast labels
│
└── environment_and_ui/                       # World generation, 3D/2D graphics & interface
    ├── terrain_and_strongpoint.md            # 4km procedural steppe, 0.5m high-res trench tile, and fortifications
    ├── ui_system_f1_f8.md                    # 8 dedicated tactical screens (3D View, 2D Map, Drones, Channels, etc.)
    ├── effects_and_replay.md                 # Deterministic scrubbing, particle synchronization, and cook-off fires
    └── graphics_and_shaders.md               # HDRI skybox alignment, URP lighting, BC1 compression & camera culling
```

---

### Code reference (new, 2026-11-12)

[`code_reference/`](code_reference/README.md) is the file-by-file guide to the code: the
[core](code_reference/core.md), the [battle layer](code_reference/battle.md) (enemy fire, radio coverage, relays,
decoys, supply runs, strike plans), the [viewer](code_reference/viewer.md) and the [tools](code_reference/tools.md).
The documents above describe the design as of the scheduling-only scenario (10 background drones, four
strategies); the current code adds the battle layer, a fifth strategy (`MissionValue`) and more. Setting
`SyncStrikeParams.Battle = false` reproduces the older scenario their figures refer to.

---

## 2. Opening in Obsidian

To experience the full interactive documentation and knowledge graph:

1. Launch **Obsidian**.
2. Select **"Open folder as vault"**.
3. Choose the `docs` folder of this repository.
4. **Interactive Graph View**:
   - Press **`Ctrl + G`** (or click the **Graph view** icon in the left ribbon).
   - The nodes are pre-configured with color groups matching their domain:
     - 🔵 **Blue**: Architecture (`path:architecture`)
     - 🟠 **Orange**: Drones & Dynamics (`path:drones`)
     - 🟡 **Amber**: Scenarios & Workload (`path:scenarios`)
     - 🟣 **Purple**: Real-Time Strategies (`path:strategies`)
     - 🟢 **Green**: Reconnaissance & CV (`path:reconnaissance_cv`)
     - 🌸 **Pink**: Environment & UI (`path:environment_and_ui`)
5. **Interactive 2D Canvas**:
   - Double-click **`PATR_Architecture.canvas`** in the file explorer to view the 2D visual board connecting components with directional dataflow arrows.

---

## 3. Executive Summary of Core Findings

### 3.1 The Real-Time Scheduling Challenge
At its theoretical core, the project evaluates how $N$ competing tasks (drones) share $M$ scarce communication channels ($M < N$).
- Under nominal conditions ($M = 4$ channels, $k = 8$ strikers, 6 recon drones, 10 background drones), the system experiences an intense burst of demand in the 18 seconds preceding target arrival ($U \approx 91.6\%$).
- When enemy electronic warfare jams 1 channel, standard real-time schedulers collapse:
  - **Round-Robin (TDMA)** suffers massive handover penalties ($H = 0.2\,\text{s}$ per slice), stretching response times and resulting in an **$85\%$ mission failure rate**.
  - **Earliest Deadline First (EDF)** suffers from multiprocessor Dhall's effect and domino-effect drops during transient overload, yielding only a **$50\%$ success rate**.
  - **Fixed Priority** preserves strike delivery but completely starves lower-priority logistics and telemetry nodes.
  - **Dynamic Priority by Mission Phase** elevates only requests in their mission-critical terminal window (`CriticalFrom`), achieving **$90\%$–$95\%$ mission success** under jamming while maintaining fair service across the fleet.

### 3.2 Drone Specifications & Physical Realism
The project simulates 7 drone airframes across two aerodynamic paradigms:
- **Multirotors**:
  - **Kamikaze**: 10" carbon quadcopter, $0.68\,\text{m}$ frame, 4× 3-blade 5" props ($r=0.127\,\text{m}$), $+25^\circ$ up-tilted nose camera, carrying an underslung PG-7V shaped-charge RPG warhead. Aggressive forward tilt ($32^\circ$ nose-down) and power-law terminal dive ($f^{1.25}$).
  - **Relay**: Heavy hexacopter, $1.66\,\text{m}$ span, $0.4\,\text{m}$ omni antenna mast, 4 patch antennas.
  - **Logistics**: Heavy industrial quadcopter, $2.30\,\text{m}$ span, underslung cargo container.
  - **Bomber**: Heavy hexacopter, $2.16\,\text{m}$ span, 4 finned free-fall fragmentation bombs.
  - **Interceptor**: Aerodynamic streamlined quadcopter, $0.60\,\text{m}$ span, $+15^\circ$ seeker camera.
- **Fixed-Wing**:
  - **Recon**: Twin-boom pusher monoplane, $2.70\,\text{m}$ wingspan, rear pusher propeller ($r=0.24\,\text{m}$), ventral 2-axis gyro-stabilized gimbal sphere ($-10^\circ$ tilt, $14^\circ$ HFOV), flying circular orbits at $18\,\text{m/s}$ speed.
  - **Decoy**: EPP foam delta wing, $1.50\,\text{m}$ span, rear pusher motor, corner radar reflector.
- **Flight Physics & Crash Ballistics**:
  Attitude quaternions are derived analytically via central difference velocity vectors; multirotors bank to cancel lateral centrifugal forces ($\phi = \arctan(v_h \dot{\psi} / g)$) and tilt forward proportional to ground speed. Missed hard deadlines trigger drag-decelerated freefall ballistic projectile crashes with tumbling rotations and explosive ground impacts.

### 3.3 Closed-Loop Computer Vision & Two-Stage Mission Gating
- A fine-tuned **YOLO11n model** (trained on 1,200 auto-labelled synthetic frames from the Unity world, achieving **$0.987$ mAP@50**) runs as a live local HTTP microservice.
- Recon frames captured in orbit are uploaded across scheduled channels, sent to the YOLO server, and evaluated inside a $45\,\text{m}$ radius cued target area.
- Multi-look confidence accumulates via Bayesian fusion: $c_k = 1 - \prod_{i=1}^k (1 - q_i)$. When $c_k \ge 0.95$, target confirmation is declared at $T_c$.
- **Two-Stage Execution**: The simulator executes the recon phase alone to obtain $T_c$, then dynamically schedules the full synchronized Kamikaze strike arriving at $T_c + 60.0\,\text{s}$. Stream-isolated hashing guarantees exact mathematical determinism across both stages.

---

## 4. Quick Links to Core Reports

- **[Knowledge Graph & Ontology](KNOWLEDGE_GRAPH.md)**
- **[Model Specifications](drones/model_specifications.md)**
- **[Flight Dynamics & Physics](drones/flight_dynamics.md)**
- **[Scenario Generation Algorithm](scenarios/scenario_generation.md)**
- **[Two-Stage Time-on-Target Strike](scenarios/mission_timeline_tot.md)**
- **[Scheduling Strategies Analysis](strategies/scheduling_analysis.md)**
- **[Formal Schedulability Proofs](strategies/formal_realtime_proofs.md)**
- **[Computer Vision Pipeline](reconnaissance_cv/cv_pipeline.md)**
- **[Operator UI Guide (F1–F8)](environment_and_ui/ui_system_f1_f8.md)**
