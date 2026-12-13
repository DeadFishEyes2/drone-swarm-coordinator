# Headless Batch Execution & Monte Carlo Automation

## 1. Why Headless Execution is Necessary

In real-time systems evaluation, establishing statistical significance requires executing hundreds or thousands of randomized seeds across a wide parameter matrix:
- **Channels**: $M \in \{2, 3, 4, 6, 8\}$
- **Strike Swarm Size**: $k \in \{4, 8, 12, 16\}$
- **Contested Electronic Warfare**: Benign vs. Jamming windows
- **Scheduling Disciplines**: Fixed Priority, EDF, Round-Robin, Dynamic Priority
- **Reconnaissance Gating**: Fixed timeline vs. Bayesian target confirmation

Running these parameter sweeps inside the graphical Unity editor would take days due to frame rendering overhead. The **Headless Architecture** in PATR decouples the simulation logic completely, allowing 20 seeds of a 150-second combat mission to execute in **less than 1.5 seconds**.

---

## 2. Standalone C# Console Runner (`Tools/CoreRunner`)

The `Tools/CoreRunner` project is a standalone .NET application referencing only the engine-independent `Patr.Core` library (`Assets/Scripts/Core/*.cs`):

```mermaid
graph LR
    Harness["Tools/CoreRunner/Program.cs"] --> Scenarios["Patr.Core.Scenarios"]
    Harness --> Engine["Patr.Core.Simulation"]
    Harness --> Missions["Patr.Core.Missions"]
    Harness --> StatDet["Patr.Core.StatisticalDetector"]
    Engine --> Metrics["Patr.Core.Metrics"]
    Metrics --> CSV["Console Table Output"]
```

### Key Execution Routines:
1. **Multi-Seed Comparison (`Experiment.CompareMissions`)**:
   Runs all 4 default strategies across $N$ seeds using the calibrated `StatisticalDetector`.
2. **Contested Contention Sweep**:
   Injects an electronic warfare window $[85\,\text{s}, 115\,\text{s}]$ with `JamChannelsLost = 1`.
3. **Capacity Sweep ($M = 2 \dots 8$)**:
   Iterates through channel capacities to measure the minimum bandwidth required for acceptable mission survivability.
4. **Automated Self-Check Verification (`Program.SelfCheck`)**:
   Tests the mathematical invariance between Stage 1 (reconnaissance alone) and Stage 2 (full mission) across all strategies and seeds.

---

## 3. Unity Batch-Mode Command-Line Automation (`PatrBatch.cs`)

When physical rendering, camera frames, or graphical captures are required without an interactive editor window, Unity can be invoked headlessly via the command line:

### 3.1 Generating the Synthetic Recon Dataset:
```bash
Unity.exe -batchmode -quit -projectPath "My project" \
  -executeMethod PatrBatch.Dataset \
  -patrDataset "Tools/CV/dataset" \
  -patrCount 1200
```
- Spawns the procedural landscape, vehicles, and fortifications.
- Renders 1,200 labeled $640\times 640$ EO frames with mesh-exact bounding box labels into YOLO format.
- Exits cleanly upon completion.

### 3.2 Scoring Random Recon Views for Detector Calibration:
```bash
Unity.exe -batchmode -quit -projectPath "My project" \
  -executeMethod PatrBatch.Calibrate \
  -patrCalibrate "Tools/CV/calibration.csv" \
  -patrCount 300
```
- Spawns random Recon camera positions.
- Connects to the local YOLO HTTP server (`cv_server.py`) to score frames.
- Writes range, elevation angle, pixel count, pan/tilt errors, and confidence scores to CSV for non-linear regression fitting.

### 3.3 Automated Showcase Screenshot Capture:
```bash
Unity.exe -batchmode -quit -projectPath "My project" \
  -executeMethod PatrBatch.Screenshots \
  -patrShots "Screenshots/batch"
```
- Renders high-resolution captures of the 3D scene, tactical map, drone feeds, and UI screens.
