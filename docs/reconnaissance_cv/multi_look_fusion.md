# Multi-Look Bayesian Confidence Fusion

## 1. Mathematical Formulation

A single aerial reconnaissance frame can produce false negatives due to camouflage, sun glare, partial cloud cover, or transient gimbal pointing jitter. Conversely, clutter might cause a momentary false positive. Operational doctrine therefore requires **multi-look Bayesian evidence accumulation** across successive reconnaissance passes.

### Fusion Equation (Independent Looks)
Let $q_i \in [0, 1)$ denote the detector confidence score obtained from the $i$-th successfully uploaded and analysed image set. Assuming look errors are statistically independent given the target state, the cumulative fused confidence $c_k$ after $k$ looks is:

$$c_k = 1 - \prod_{i=1}^k (1 - q_i)$$

### Recursive Update Form:
In `Patr.Core.Identification`:
$$c_k = c_{k-1} + q_k (1 - c_{k-1}) = 1 - (1 - c_{k-1})(1 - q_k)$$

```csharp
double c = 0;
for (int i = 0; i < run.Events.Count; i++)
{
    SimEvent e = run.Events[i];
    if (e.Type != SimEventType.Complete) continue;
    ChannelRequest r = byId[e.RequestId];
    if (r.Kind != RequestKind.ImageUpload) continue;

    ReconShot shot = sc.ShotFor(r, seed);
    double q = detector.Score(shot);
    c = 1.0 - (1.0 - c) * (1.0 - q);
    
    // Check confirmation threshold
    if (c >= threshold) { id.ConfirmedAt = e.Time; break; }
}
```

---

## 2. Confidence Accumulation Dynamics

```
Fused Confidence c(t)
 1.0 |                                      [ CONFIRMED (c >= 0.95) ] -> STRIKE LAUNCH!
     |                                     . - - - - - - - - - - - - - - - - - - - - -
 0.8 |                             . - '
     |                     . - '   Look 2: q2 = 0.91 (c2 = 0.99)
 0.6 |             . - '
     |     . - '   Look 1: q1 = 0.88 (c1 = 0.88)
 0.4 |
 0.2 |
 0.0 +---------------------------------------------------------------------------------
     0s            15s           30s           45s           60s           75s
```

### Example Convergence Walkthrough:
* **Look 1 ($t = 34.5\,\text{s}$)**: First Recon drone completes image upload. Detector scores $q_1 = 0.88$.
  $$c_1 = 1 - (1 - 0.88) = 0.88 < 0.95 \implies \text{Unconfirmed}$$
* **Look 2 ($t = 44.3\,\text{s}$)**: Second Recon drone completes image upload from a different orbit azimuth. Detector scores $q_2 = 0.91$.
  $$c_2 = 1 - (1 - 0.88)(1 - 0.91) = 1 - (0.12)(0.09) = 1 - 0.0108 = 0.9892 \ge 0.95$$
  $$\mathbf{T_c = 44.3\,\text{s}} \implies \text{Target Confirmed! Strike force authorized for launch.}$$

---

## 3. Coupling: How Scheduling Strategies Govern $T_c$

A critical insight of the PATR project is that **target confirmation time $T_c$ is directly dictated by communication channel scheduling**:

1. **Only Uploaded Images Count**:
   An image set captured by a Recon drone provides zero intelligence to the GCS while it sits waiting in the drone's transmission buffer.
2. **Strategy Impact Under Channel Competition**:
   - Under **Fixed Priority**, Recon image uploads hold higher priority than telemetry ($Rank = 2$ vs $5$). The first two uploads acquire channels immediately upon release, confirming the target at **$T_c \approx 45.8\,\text{s}$**.
   - Under **EDF**, when multiple background drones request $0.4\,\text{s}$ telemetry with short $4\,\text{s}$ deadlines, EDF serves the telemetry bursts first. The $4.5\,\text{s}$ Recon image uploads are postponed, delaying confirmation to **$T_c \approx 58.4\,\text{s}$**.
   - Under **Round-Robin**, time-slicing cuts the $4.5\,\text{s}$ image uploads into $1\,\text{s}$ fragments interspersed with telemetry. With handover penalties accumulated on every slice, confirmation stretches to **$T_c \approx 74.2\,\text{s}$ to $93.0\,\text{s}$**.
