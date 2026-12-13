# Time-on-Target (ToT) & Two-Stage Gated Execution

## 1. Tactical Concept: Time-on-Target (ToT)

**Time-on-Target** is a military doctrine wherein multiple assets originating from dispersed launch sites, traveling over varying path lengths and speeds, converge on an enemy position **at the exact same second** ($T_{\text{arr}}$).

### Tactical Objectives:
1. **Saturation of Point Defenses**: Air defense systems (anti-aircraft artillery, short-range SAMs, electronic jamming) have finite tracking channels and engagement cycle times. Simultaneous arrival overwhelms enemy intercept capability.
2. **Elimination of Early Warning Reactions**: Staggered arrivals give enemy personnel time to disperse, seek bunker cover, or deploy smoke countermeasures after the first impact.

### Communication Bottleneck:
While ToT maximizes kinetic impact, it creates an intense **real-time communication spike** at the GCS:
- All $k$ strikers demand high-bandwidth target updates and approvals simultaneously during the final 30 seconds before impact.
- Total channel demand in the pre-lock-on window $[T_{\text{arr}} - 18\,\text{s}, \, T_{\text{arr}} - 6\,\text{s}]$:
  $$D_{\text{demand}} = k \cdot (C_{\text{approval}} + C_{\text{final}}) = 8 \cdot (3.0 + 2.5) = 44.0 \text{ channel-seconds}$$
- Total channel capacity across $M = 4$ channels in that $12\,\text{s}$ window:
  $$C_{\text{capacity}} = M \cdot \Delta t_{\text{window}} = 4 \times 12.0 = 48.0 \text{ channel-seconds}$$
The system operates at **$91.6\%$ theoretical utilization** inside this critical window, leaving almost zero margin for recon uploads or background telemetry!

---

## 2. Reconnaissance-Gated Two-Stage Architecture

In earlier scenario designs, $T_{\text{arr}}$ was arbitrarily fixed at $t = 120.0\,\text{s}$. In the realistic operational model, the strike cannot launch until the target is formally confirmed by the Reconnaissance Computer Vision detector.

This creates a causality dilemma:
* The Kamikaze strike arrival time $T_{\text{arr}} = T_c + 60.0\,\text{s}$ depends on the target confirmation time $T_c$.
* But $T_c$ depends on which Reconnaissance image uploads successfully get through the channels.
* Does this require an iterative or non-deterministic simulation loop?

**Solution**: `Patr.Core.Missions.TimeOnTarget` implements an exact **Two-Stage Simulation**:

```mermaid
sequenceDiagram
    autonumber
    participant Engine as Missions Runner
    participant S1 as Stage 1: Recon Alone
    participant CV as YOLO / Statistical Detector
    participant S2 as Stage 2: Full ToT Strike

    Engine->>S1: Generate Scenario with arrival = NaN
    Note over S1: Only Recon + Telemetry traffic simulated
    S1->>CV: Feed successfully uploaded frames
    CV-->>Engine: Target Confirmed at Tc = 44.3 s
    Engine->>Engine: Set StrikeLaunch = Tc (44.3 s), Arrival = Tc + 60 s (104.3 s)
    Engine->>S2: Generate Full Scenario (Tc, Tarr)
    Note over S2: Kamikaze requests start after Tc!
    S2-->>Engine: Full Event Trace & Final Metrics
```

### Stage 1: Reconnaissance Alone
1. The scenario is built with `arrival = double.NaN`. No Kamikaze requests are instantiated.
2. The simulation runs to determine which Recon image uploads get through the $M$ channels under the active strategy.
3. As images complete, `Identification.FromRun` calculates fused confidence $c(t)$.
4. The exact timestamp where $c(t) \ge \text{ConfirmThreshold} = 0.95$ is recorded as $T_c$. If never reached within `ReconHorizon` ($240\,\text{s}$), the mission is aborted.

### Stage 2: The Full Mission
1. The scenario is re-instantiated with:
   $$T_{\text{launch}} = T_c, \quad T_{\text{arr}} = T_c + 60.0\,\text{s}$$
2. The full simulation runs from $t = 0$ to $T_{\text{arr}} + 30.0\,\text{s}$.

---

## 3. Mathematical Proof of Exact Determinism (`SelfCheck`)

Why is this two-stage approach exact rather than an approximation?

### Formal Invariance Proof:
1. **Time Domain Separation**:
   In Stage 2, Kamikaze drones only release their first request after launch ($r_1 \ge T_{\text{launch}} = T_c$).
   Therefore, for all $t < T_c$:
   $$\text{Requests}_{\text{Stage2}}(t) \equiv \text{Requests}_{\text{Stage1}}(t)$$
2. **Pseudo-Random Stream Independence**:
   Because Recon drones and background drones derive their parameters from isolated hash streams (`Mix(seed, droneId)`), their releases, durations, and deadlines before $T_c$ are mathematically identical in both stages.
3. **Deterministic Scheduling**:
   All scheduling strategies in PATR are deterministic pure functions breaking ties by `RequestId`. Since the request set prior to $T_c$ is identical, the channel assignment history over $[0, T_c]$ is identical.
4. **Conclusion**:
   The uploaded images, their completion times, and the resulting fused confidence curve $c(t)$ in Stage 2 reproduce the exact same $T_c$ determined in Stage 1.

The automated verification in `Tools/CoreRunner/Program.cs` validates this invariant on every run:
```csharp
MissionRun mr = Missions.TimeOnTarget(p, seed, st, detector, 0.05, true);
Identification again = Identification.FromRun(mr.Scenario, mr.Result, seed, detector, p.ConfirmThreshold);
bool valid = Math.Abs(again.ConfirmedAt - mr.Identification.ConfirmedAt) < 1e-9;
```
Across all seeds and strategies, this check passes with $0.0\,\text{ns}$ timing discrepancy.
