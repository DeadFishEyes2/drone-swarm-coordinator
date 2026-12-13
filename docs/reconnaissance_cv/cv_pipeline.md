# Computer Vision Reconnaissance Pipeline

## 1. Tactical Reconnaissance Architecture

Modern autonomous strike missions require real-time target confirmation before releasing lethal kinetic assets. The PATR project connects a **real deep learning object detector (YOLO)** directly to the simulated reconnaissance sensors:

```mermaid
sequenceDiagram
    participant Unity as Unity Recon EO Gimbal
    participant Server as cv_server.py (YOLO11n)
    participant Core as Patr.Core.Identification

    Unity->>Unity: Render 640x640 JPEG Frame (Slant range, FOV, Pointing Jitter)
    Unity->>Server: HTTP POST /detect (Binary JPEG payload)
    Server->>Server: Run YOLO11n Model Inference (models/patr_yolo.pt)
    Server-->>Unity: JSON Response: Detections [cls, conf, x1, y1, x2, y2], ms
    Unity->>Core: Filter detections inside 45m Cued Area
    Note over Core: Best score q = max(conf in zone)<br/>Fused c = 1 - (1 - c)(1 - q)
    Core-->>Unity: Target Confirmed when c >= 0.95 -> Launch Strike!
```

---

## 2. Synthetic Dataset Generation (`DatasetGenerator.cs`)

Training a military vehicle detector from aerial viewpoints requires thousands of annotated aerial images under varying conditions. The simulator generates its own ground-truth dataset directly from the 3D world:

### Dataset Composition (1,200 Frames):
1. **$30\%$ Strongpoint Views**: Orbiting the actual enemy fortified company position from realistic Recon viewpoints (ranges $300$–$1800\,\text{m}$, elevations $15^\circ$–$75^\circ$).
2. **$60\%$ Random Vehicle Convoys**: Procedural clusters of military and civilian vehicles placed along roads, fields, and ravines.
3. **$10\%$ Hard Negatives**: Empty fields, wooded areas, farm structures, shell craters, and roads without vehicles.

### Classes:
- Class 0: `military_vehicle` (T-72 tanks, rocket launcher trucks, radar vehicles, canvas-covered cargo trucks).
- Class 1: `civilian_vehicle` (sedan cars, pickup trucks, agricultural tractors). *Civilian vehicles act as hard distractors*.

### Ground-Truth Bounding Box Raycasting:
Instead of rough approximations, `ReconImager.Boxes` calculates ground-truth 2D bounding boxes by projecting all 8 corners of each vehicle's 3D mesh bounds into viewport coordinates:
```csharp
Vector3 min = r.bounds.min, max = r.bounds.max;
// Project 8 corner vertices to camera viewport coordinates
Vector2 pMin = new Vector2(float.MaxValue, float.MaxValue);
Vector2 pMax = new Vector2(float.MinValue, float.MinValue);
// Raycast to verify visual occlusion against terrain and obstacles
```
Occluded or clipped vehicles below $30\%$ visibility are automatically filtered out.

---

## 3. YOLO11n Training & Performance (`Tools/CV/train.py`)

* **Base Model**: Ultralytics YOLO11n (nano architecture, pretrained on COCO).
* **Fine-Tuning**: 12 epochs on 1,028 training images with multi-scale data augmentation (mosaic, affine transforms, HSV shifts, horizontal flips).
* **Training Time**: ~70 minutes on CPU; < 3 minutes on GPU.

### Evaluation Metrics on Held-out Validation Set (172 images):
- **mAP@50**: **$0.987$** ($98.7\%$)
  - `military_vehicle` AP@50: **$0.994$**
  - `civilian_vehicle` AP@50: **$0.980$**
- **mAP@50-95**: **$0.800$**

*Comparison with Off-the-Shelf Models*: Standard off-the-shelf COCO models frequently misclassify overhead military trucks as "buses" or "airplanes" ($48\%$ confidence). The fine-tuned PATR model reliably separates camouflaged T-72 tanks in revetments from civilian pickups.

---

## 4. Live Inference Server (`Tools/CV/cv_server.py`)

The detector runs as a standalone Python HTTP microservice:
- **Binding**: `http://127.0.0.1:8765`
- **Endpoints**:
  - `GET /health`: Heartbeat check; responds with `{"status": "ok", "model": "patr_yolo.pt"}`.
  - `POST /detect`: Accepts raw JPEG bytes in request body; returns JSON array of bounding boxes with confidence scores and inference latency (`ms`).
- **Startup**: Run `Tools/CV/start_cv_server.bat` or `python cv_server.py`.

---

## 5. Cued Target Area Filtering & False Alarms

The GCS does not have access to ground-truth coordinates; it only possesses an initial intelligence estimate of the enemy position: the **Cued Target Area** (a $45.0\,\text{m}$ radius circle around the suspected coordinates).

### Evaluation Rules (`CvDetector.cs`):
1. **Target Area Projection**: The $45\,\text{m}$ circular ground zone is projected into the camera frame as a 24-point polygon `rec.Zone`.
2. **Valid Target Look Score ($q$)**:
   The score $q$ for an image set is the **maximum confidence** among all `military_vehicle` detections whose bounding box center falls inside `rec.Zone`:
   $$q = \max \left\{ d.\text{conf} \;\middle|\; d.\text{cls} = 0 \land \text{InPolygon}(d_{\text{center}}, \, \text{rec.Zone}) \right\}$$
3. **False Alarms**:
   Any `military_vehicle` detection with $\text{conf} \ge 0.25$ located **outside** the cued target area is classified as a false alarm and excluded from the strike authorization fusion.
