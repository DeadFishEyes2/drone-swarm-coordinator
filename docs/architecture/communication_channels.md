# Communication Channels & Shared RF Resource Architecture

## 1. Real-Time Resource Mapping

In standard Real-Time Systems theory (POSIX RT, multiprocessor scheduling), jobs compete for CPU cores or bus bandwidth. In the **PATR** framework, the shared resource is a bank of $M$ identical, half-duplex RF communication channels linking the Ground Control Station (GCS) and the drone swarm.

| Classical Real-Time Concept | Drone Network Realization in PATR |
|---|---|
| **Processors / Cores ($M$)** | Physical radio frequency channels ($M \in [2, 8]$, default $M = 4$). |
| **Tasks / Job Streams** | Drones ($N > M$) demanding link access for various payloads. |
| **Job Instance ($J_i$)** | Individual `ChannelRequest` with release $r_i$, transmission time $C_i$, and deadline $D_i$. |
| **Context Switch Overhead** | Handover overhead ($H = 0.2\,\text{s}$) lost whenever a channel switches tasks. |
| **Processor Failure / Unavailability** | Electronic Warfare (EW) Jamming windows (`JamWindow`) stripping channels. |
| **Critical Section** | Exclusive single-transmitter possession of a given radio frequency. |

---

## 2. Channel Transmission Mechanics

Every simulation step of duration $\Delta t = 0.05\,\text{s}$ in `Simulation.cs` executes the following resource progression:

### Step Execution Cycle

```
[1. Releases]       --> New requests entering at t <= ReleaseTime are moved to `active`.
[2. Deadlines]      --> Active requests where t > Deadline are marked Missed.
                         If DeadlineClass != Soft, request is evicted from channel.
[3. Jamming Check]  --> Available channels calculated: Avail(t) = max(0, M - Lost(t)).
                         Slots on jammed channels [Avail(t) .. M-1] are preempted.
[4. Strategy Sort]  --> `active` queue sorted according to strategy comparator.
[5. Slot Assignment]--> Best min(Avail, active.Count) requests assigned to available slots.
                         New occupants incur HandoverTime (+0.2s added to Remaining).
[6. Progress Step]  --> All active slots decrement Remaining by dt; busy time accumulated.
                         Requests reaching Remaining <= 1e-9 marked Completed.
```

### Handover Overhead ($H$)
Whenever a request is assigned a channel (either initially or following preemption), it incurs a radio link synchronization and frequency tuning overhead:
$$C_{\text{eff}} = C_i + H, \quad H = 0.20\,\text{s}$$
In `Simulation.cs`:
```csharp
slots[free] = r;
r.Channel = free;
r.State = RequestState.Running;
r.Remaining += sc.HandoverTime; // Penalty paid on (re)start
if (r.FirstStart < 0) r.FirstStart = t;
```
This penalty realistically punishes frequent preemption and fine-grained time-slicing.

---

## 3. Electronic Warfare & Jamming Model

The simulator incorporates directional and barrage electronic jamming:

```csharp
public sealed class JamWindow
{
    public double Start;           // Simulation time when jamming begins (e.g., 85.0 s)
    public double End;             // Simulation time when jamming ceases (e.g., 115.0 s)
    public int ChannelsLost;       // Number of channels rendered inoperable
}
```

### Channel Availability Equation
At any instant $t$, the effective channel capacity $M_{\text{avail}}(t)$ is:
$$M_{\text{avail}}(t) = \max\left(0, M - \sum_{j \in \text{Jams}, \, t \in [Start_j, End_j)} ChannelsLost_j\right)$$

When $M_{\text{avail}}(t)$ drops below current occupancy:
1. Any running request on channel index $ch \ge M_{\text{avail}}(t)$ is immediately stripped of its channel:
   ```csharp
   r.State = RequestState.Pending;
   r.Channel = -1;
   slots[ch] = null;
   Log(events, t, SimEventType.Preempt, r, ch);
   ```
2. The preempted request re-enters the ready queue with its accumulated `Remaining` execution time preserved.
3. When jamming ends, $M_{\text{avail}}(t)$ expands back to $M$, and the scheduler re-populates the freed channels.

---

## 4. Visualizing Radio Channels in 3D

In the 3D Viewer (`ReplayViewer.cs`), channels are rendered as glowing, dynamic RF energy beams connecting the 30-metre guyed GCS mast to active drones:

```mermaid
graph LR
    GCS["GCS Mast Top (0, 30m, 0)"] ---|"Beam 0 (Cyan)"| D1["Drone 10 (Recon)"]
    GCS ---|"Beam 1 (Yellow)"| D2["Drone 100 (Kamikaze)"]
    GCS ---|"Beam 2 (Green)"| D3["Drone 101 (Kamikaze)"]
    GCS -.-x|"Beam 3 (Jammed / Inactive)"| Jammed["No Transmission"]
```

- **Beam Geometry**: 12-point `LineRenderer` creating a catenary curve or parabolic arc vibrating with frequency noise.
- **Channel Color Coding**:
  - Channel 0: Cyan (`#40D9FF`)
  - Channel 1: Yellow (`#FFD933`)
  - Channel 2: Green (`#80FF66`)
  - Channel 3: Pink (`#FF73CC`)
  - Channel 4: Purple (`#B399FF`)
  - Channel 5: Orange (`#FF9940`)
  - Channel 6: Aquamarine (`#66FFE6`)
  - Channel 7: Off-White (`#E6E6E6`)
- **Gantt Representation**: Every channel's occupancy across time $[0, T_{\text{duration}}]$ is mirrored on the F4 **CHANNELS** screen, displaying task preemption, handover gaps, and jamming windows.
