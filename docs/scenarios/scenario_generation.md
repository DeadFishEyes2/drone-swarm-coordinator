# Scenario Generation & Traffic Modeling

## 1. Mathematical Formulation & Parameters

In the PATR framework, scenario generation models the **communication workload** demanded by a heterogenous drone fleet. The generation logic is encapsulated in `Patr.Core.Scenarios` and parameterized by `SyncStrikeParams`:

```csharp
public sealed class SyncStrikeParams
{
    public int Channels = 4;            // M: Total RF channel capacity
    public int Strikers = 8;            // k: Number of synchronized Kamikaze drones
    public int Recons = 6;              // Number of active reconnaissance drones
    public int Background = 10;         // Number of background telemetry nodes (Relay / Logistics)
    public bool RequireApproval = true; // Human-in-the-loop strike authorization step
    public double JamStart = -1;        // EW jamming window start (s); < 0 means no jamming
    public double JamEnd = -1;          // EW jamming window end (s)
    public int JamChannelsLost = 0;     // Number of channels rendered inoperative by EW

    // Reconnaissance gating parameters
    public bool ReconGated = true;       // True: strike timing depends on CV confirmation
    public double ConfirmThreshold = 0.95;// Fused Bayesian confidence threshold
    public double StrikeTransit = 60;   // Flight transit time from confirmation to arrival (s)
    public double ReconHorizon = 240;   // Maximum recon observation window (s)
    public double ReconPeriod = 15;     // Image capture period per Recon drone (s)
    public double ArrivalTime = 120;    // Fixed arrival time when ReconGated = false
}
```

---

## 2. Pseudo-Random Stream Isolation & Hash Mixing

A key requirement in real-time experiment benchmarking is that **modifying strike parameters or changing the scheduler must not perturb background or reconnaissance traffic**.

To guarantee exact reproducibility and independence across drones, the scenario generator uses an independent pseudorandom number generator for each drone seeded via a non-linear integer hash:

```csharp
static int Mix(int seed, int drone)
{
    unchecked { return seed * 7919 + drone * 104729 + 17; }
}
```

### Properties of Stream Isolation:
1. **Per-Drone Random State**: Drone $j$ draws random samples exclusively from `Random(Mix(seed, droneId))`.
2. **Stable Request Identifiers**:
   - Recon requests: `Id = 100000 + drone * 1000 + k`
   - Background telemetry: `Id = 200000 + drone * 1000 + k`
   - Kamikaze strike requests: `Id = 300000 + drone * 10 + step`
3. **Invariance Across Stages**: In the two-stage recon-gated mission, the exact same requests are generated in Stage 1 (recon only) and Stage 2 (full mission), ensuring identical transmission and confirmation times.

---

## 3. Communication Request Categories

```mermaid
graph TD
    subgraph Periodic Traffic ["Continuous Swarm Load"]
        R1["Recon Drones (6 drones)"] -->|"Image Upload (C=3.5-5.0s, T=15s)"| Ch["M Channels"]
        B1["Relay & Logistics (10 drones)"] -->|"Telemetry (C=0.4s, T=5s)"| Ch
    end
    subgraph Mission-Critical Traffic ["Strike Synchronization (k Drones)"]
        K1["Initial Target Update (C=2.0s, D=r1+12s)"] --> Ch
        K2["Human Strike Approval (C=3.0s, D=Tarr-12s)"] --> Ch
        K3["Final Terminal Lock-on (C=2.5s, D=Tarr-6s)"] --> Ch
    end
```

### 3.1 Reconnaissance Image Uploads
* **Payload**: High-resolution compressed sensor frames captured over the suspected enemy position.
* **Release Timing**: Periodic release starting once the drone arrives on station:
  $$r_k = t_{\text{on\_station}} + \mathcal{U}(0, 4) + k \cdot T_{\text{recon}}, \quad T_{\text{recon}} = 15.0\,\text{s}$$
* **Transmission Duration ($C$)**: Long heavy transfers:
  $$C \sim \mathcal{U}(3.5, 5.0)\,\text{s}$$
* **Deadline ($D$)**: Soft deadline with large tolerance:
  $$D = r_k + 25.0\,\text{s}, \quad \text{DeadlineClass} = \text{Soft}, \quad \text{LosesDrone} = \text{false}$$
  *Rationale*: If an image upload arrives late due to channel contention, it still carries valuable intelligence. The detector will still process it; hence, late images are never discarded.

### 3.2 Swarm Background Telemetry
* **Payload**: Status packets (battery, coordinates, link budget, motor health) from 10 Relay and Logistics drones (IDs 50–59).
* **Release Timing**: High-frequency periodic bursts:
  $$r_k = \mathcal{U}(0, T_{\text{telem}}) + k \cdot T_{\text{telem}}, \quad T_{\text{telem}} = 5.0\,\text{s}$$
* **Transmission Duration ($C$)**: Short telemetry bursts:
  $$C = 0.40\,\text{s}$$
* **Deadline ($D$)**: Soft deadline:
  $$D = r_k + 4.0\,\text{s}, \quad \text{DeadlineClass} = \text{Soft}, \quad \text{LosesDrone} = \text{false}$$

---

### 3.3 Kamikaze Strike Lifecycle (3-Step Request Sequence)
Each of the $k$ Kamikaze drones (IDs 100 to $100 + k - 1$) undergoes a strict three-phase communication transaction sequence tied to the synchronized Time-on-Target arrival $T_{\text{arr}}$:

```
[Target Confirmed Tc] ------------------------> [En Route] -------------> [Terminal Dive] ----> [Impact Tarr]
        |                                           |                            |
  Step 1: Target Cues                         Step 2: Approval             Step 3: Final Lock
  Release: Tc + U(0.3, 2.5)s                  Release: Tarr - U(22, 28)s   Release: Tarr - U(14, 18)s
  Duration: 2.0s                              Duration: 3.0s               Duration: 2.5s
  Deadline: r1 + 12s                          Deadline: Tarr - 12s         Deadline: Tarr - 6s
  [Firm - Abort on Miss]                      [Firm - Abort on Miss]       [Hard - Crash on Miss]
                                                                           [CriticalFrom = r3]
```

#### Step 1: Initial Target Coordinates
- **Release**: Emitted immediately upon reconnaissance target confirmation:
  $$r_1 = T_{\text{launch}} + \mathcal{U}(0.3, 2.5)\,\text{s}$$
- **Duration**: $C_1 = 2.0\,\text{s}$
- **Deadline**: $D_1 = r_1 + 12.0\,\text{s}$
- **Classification**: `DeadlineClass.Firm`, `LosesDroneOnMiss = true`.
- *Operational Meaning*: The drone cannot leave holding orbit without target coordinates. If the link fails within $12\,\text{s}$, the strike run is aborted.

#### Step 2: Human-in-the-Loop Strike Approval
- **Release**: Emitted as drones approach the outer defense perimeter:
  $$r_2 = T_{\text{arr}} - \mathcal{U}(22, 28)\,\text{s}$$
- **Duration**: $C_2 = 3.0\,\text{s}$ (models human operator verification and authorization transmission)
- **Deadline**: $D_2 = T_{\text{arr}} - 12.0\,\text{s}$
- **Classification**: `DeadlineClass.Firm`, `LosesDroneOnMiss = true`.
- *Operational Meaning*: Legal and rules-of-engagement requirement. Unapproved drones must abort.

#### Step 3: Final Pre-Lock-On Target Update (Mission-Critical)
- **Release**: Released just before the drone switches to autonomous optical terminal homing:
  $$r_3 = T_{\text{arr}} - \mathcal{U}(14, 18)\,\text{s}$$
- **Duration**: $C_3 = 2.5\,\text{s}$
- **Deadline**: $D_3 = T_{\text{arr}} - 6.0\,\text{s}$
- **Classification**: `DeadlineClass.Hard`, `LosesDroneOnMiss = true`, `CriticalFrom = r_3`.
- *Operational Meaning*: Final terminal correction compensating for target movement or wind drift. Beyond $T_{\text{arr}} - 6\,\text{s}$, the seeker locks on; if this transmission fails, the drone misses the target and crashes.

---

## 4. Mission Success Evaluation Criteria

A mission run is formally evaluated in `Metrics.cs`:

$$\text{DroneSucceeded}(d) \iff \forall r \in \text{Requests}(d), \quad r.\text{CompletedOnTime} = \text{true}$$

The **Synchronized Arrival Mission** objective succeeds if and only if:
$$\sum_{i=0}^{k-1} \mathbb{I}(\text{DroneSucceeded}(100 + i)) \ge \left\lceil \frac{k + 1}{2} \right\rceil$$

For a standard strike of $k = 8$ Kamikaze drones:
$$\text{MinDronesSucceeding} = \left\lfloor \frac{8 + 1}{2} \right\rfloor = 4 \text{ drones}$$
If 5 out of 8 drones complete all three communication steps on time, the mission succeeds ($100\%$). If only 3 complete all steps, the mission fails ($0\%$).
