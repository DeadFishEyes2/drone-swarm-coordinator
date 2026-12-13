# Recon target identification with computer vision

The Recon drones identify the target with a real object detector (YOLO). This follows the project document:
each Recon pass uploads an image set to the server (it occupies a channel), the server analyses it, the
identification confidence builds up over the passes, and the Kamikaze strike starts only after the target
is confirmed.

```
Unity (Recon EO camera)  --JPEG over localhost-->  cv_server.py (YOLO)  --boxes + confidences-->  Unity
       |                                                                                      |
  frame of each uploaded image set                     score q = best "military_vehicle" box inside the
  (same viewpoint, zoom, pointing error)               cued target area; fused c = 1 - prod(1 - q)
                                                       confirmed when c >= threshold -> strike launched
```

## Everyday use

1. Start the server: double-click `start_cv_server.bat` (or `python cv_server.py`).
2. Press Play in Unity. The Recon camera panel (top right, key **I**) shows each analysed frame with its
   boxes and the confidence curve. If Unity was already running, press **K** to connect.
3. Without the server the viewer uses the calibrated statistical detector and says so on screen.

Headless batch runs (Tools/CoreRunner, SchedulerDemo) always use the statistical detector
(`Patr.Core.StatisticalDetector`), fitted to the real detector's scores, so they stay fast.

## Rebuilding the detector

All steps are scripted; the project must not be open in another Unity editor while the batch commands run.

| Step | Command | Time |
|---|---|---|
| 1. Render the labelled dataset | `Unity.exe -batchmode -projectPath "My project" -executeMethod PatrBatch.Dataset -patrDataset Tools/CV/dataset -patrCount 1200` | ~2 min |
| 2. Check it | `python check_dataset.py` (writes `dataset_preview.jpg`) | seconds |
| 3. Train | `python train.py --epochs 12` (writes `models/patr_yolo.pt`, report in `runs/patr/`) | ~70 min on CPU |
| 4. Calibrate the batch-run model | start the server, then `Unity.exe ... -executeMethod PatrBatch.Calibrate -patrCalibrate Tools/CV/calibration.csv -patrCount 300`, then `python calibrate.py --write` | ~3 min |

The dataset is rendered by the simulator and labelled automatically from the vehicle meshes
(`DatasetGenerator.cs`): 30 % the real enemy position seen from Recon-like viewpoints, 60 % random groups of
military and civilian vehicles across the map, 10 % negatives. Range, look-down angle, zoom, pointing, sun and
haze are randomised. Classes: `military_vehicle`, `civilian_vehicle` (cars, pickups and tractors are distractors).

## Results (2026-11-11)

- **Detector**: YOLO11n fine-tuned for 12 epochs on 1,028 training images (CPU, about 70 min).
  On 172 held-out images: **mAP50 0.987** (military AP50 0.994, civilian AP50 0.980), mAP50-95 0.800.
  Training curves: `runs/patr/results.png`. For comparison, the off-the-shelf COCO model labelled the
  military trucks seen from above as "airplane" (0.48).
- **Confidence vs pixels on target** (`calibration.png`, 400 rendered Recon views of the real target, zoom
  8–30°, range up to about 1.9 km): near 0 below 7 px across the vehicle, 50 % at about 9 px, plateau about
  0.87 from 15 px. Fitted into `StatisticalDetector`: QMax 0.87, P50 9 px, PScale 1 px, noise ±0.06.
- **Default mission** (14° zoom, orbit at 380–530 m slant range, about 40 px on target): each look scores
  about 0.9, so two looks confirm (fused 0.99). Seed 0 with EDF: confirmed at 44.3 s, strike arrival 104.3 s,
  mission success. The analysed frames are in `My project/Screenshots/showcase/11_recon_look_*.png`.
- **Scheduling matters when channels are scarce during the recon phase**: with 2 channels, or 3 of 4
  jammed from 30 to 75 s, fixed priority (Recon above telemetry) still confirms at about 46 s, while EDF
  and dynamic priority serve the 4-s telemetry deadlines first and confirm at 61–78 s; round-robin at
  up to 93 s.

## Files

| File | What it does |
|---|---|
| `cv_server.py` | HTTP server on 127.0.0.1:8765: `POST /detect` (JPEG) -> boxes; `--save-dir` keeps annotated frames |
| `train.py` | Fine-tunes COCO-pretrained YOLO11n on the synthetic set |
| `check_dataset.py` | Label statistics and preview grid |
| `calibrate.py` | Fits `StatisticalDetector` to the real detector's scores |
| `models/patr_yolo.pt` | Trained detector used by the server |
