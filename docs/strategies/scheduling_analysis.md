# Real-Time Scheduling Strategies Analysis

The central theoretical contribution of the PATR project is the comparative analysis of four communication channel allocation strategies operating over $M$ identical shared channels under overload and electronic warfare conditions.

```mermaid
graph TD
    subgraph Strategies ["Four Scheduling Disciplines"]
        S1["Fixed Priority (FP)<br/>Static type hierarchy"]
        S2["Earliest Deadline First (EDF)<br/>Dynamic absolute deadline"]
        S3["Round-Robin (RR/TDMA)<br/>Time-sliced round-robin"]
        S4["Dynamic Priority (DP)<br/>Mission-phase critical elevation"]
    end
```

---

## 1. Strategy Interface & Execution Paradigm

All strategies implement the pure, state-insulated `IChannelStrategy` interface (`Assets/Scripts/Core/Strategies.cs`):

```csharp
public interface IChannelStrategy
{
    string Name { get; }
    bool Preemptive { get; }
    int Compare(double now, ChannelRequest a, ChannelRequest b);
    void OnStep(double now, double dt, IList<ChannelRequest> served);
    void Reset();
}
```

### Deterministic Tie-Breaking:
In real-time multi-agent simulations, non-deterministic tie-breaking leads to erratic simulation artifacts. In PATR, when two jobs share identical priority metrics, ties are broken strictly by unique integer identifier:
```csharp
protected static int Tie(ChannelRequest a, ChannelRequest b)
{
    return a.Id.CompareTo(b.Id);
}
```

---

## 2. In-Depth Analysis of the Four Strategies

### 2.1 Strategy 1: Fixed Priority by Drone Type (`FixedPriorityStrategy`)

* **Philosophy**: Static priority assignment based on military operational criticality.
* **Preemption**: Fully preemptive (`Preemptive = true`).
* **Priority Hierarchy**:
  $$\text{Interceptor (0)} \succ \text{Kamikaze (1)} \succ \text{Recon (2)} \succ \text{Bomber (3)} \succ \text{Relay (4)} \succ \text{Logistics (5)} \succ \text{Decoy (6)}$$

#### Mathematical Comparator:
```csharp
public override int Compare(double now, ChannelRequest a, ChannelRequest b)
{
    int c = Rank(a.DroneType).CompareTo(Rank(b.DroneType));
    if (c != 0) return c;
    c = a.ReleaseTime.CompareTo(b.ReleaseTime); // FIFO within identical priority
    return c != 0 ? c : Tie(a, b);
}
```

#### Theoretical Strengths & Weaknesses:
* **Strengths**:
  - Uncompromised strike defense: Kamikaze drones instantly preempt Recon uploads and background telemetry.
  - Predictable response times for top-tier tasks.
* **Weaknesses (Starvation & Priority Inversion)**:
  - **Severe Starvation**: During intense strike phases, low-priority tasks (Logistics, Relay telemetry) are starved completely.
  - **Recon Delays under Pressure**: If numerous Kamikaze requests flood the system, Recon uploads are preempted repeatedly, delaying reconnaissance target confirmation.

---

### 2.2 Strategy 2: Earliest Deadline First (`EdfStrategy`)

* **Philosophy**: Classical optimal dynamic scheduling discipline assigning highest priority to the job with the nearest absolute deadline $D_i$.
* **Preemption**: Fully preemptive (`Preemptive = true`).

#### Mathematical Comparator:
$$P(J_i) = D_i, \quad a \succ b \iff D_a < D_b$$
```csharp
public override int Compare(double now, ChannelRequest a, ChannelRequest b)
{
    int c = a.Deadline.CompareTo(b.Deadline);
    return c != 0 ? c : Tie(a, b);
}
```

#### Real-Time Systems Phenomenon in Multiprocessor Environments:
While EDF is mathematically optimal for single-processor preemptive systems ($\sum U \le 1$), its behavior on multiprocessor/multi-channel platforms ($M > 1$) exhibits well-documented pathologies:

1. **Dhall's Effect**:
   On $M$ processors, an EDF task set can miss deadlines even at utilization barely exceeding $1.0$, far below the theoretical capacity $M$. A stream of small tasks with short deadlines can occupy all $M$ channels, blocking a large task with a slightly longer deadline until it becomes unfeasible.
2. **The Domino Effect Under Transient Overload**:
   When channel demand exceeds available bandwidth ($U(t) > M$), EDF performs catastrophically. A job that is already doomed to miss its deadline continues to hold the highest priority, starving other jobs that could have succeeded. As a result, one missed deadline triggers a cascading "domino" failure where almost all concurrent jobs miss their deadlines.

---

### 2.3 Strategy 3: Round-Robin / TDMA (`RoundRobinStrategy`)

* **Philosophy**: Equal, fair temporal sharing of communication resources using fixed time-slices ($\delta = 1.0\,\text{s}$).
* **Preemption**: Preemptive at time-slice boundaries.

#### Queue Mechanics & State Tracking:
```csharp
public override int Compare(double now, ChannelRequest a, ChannelRequest b)
{
    int c = a.LastServed.CompareTo(b.LastServed);
    return c != 0 ? c : Tie(a, b);
}

public override void OnStep(double now, double dt, IList<ChannelRequest> served)
{
    for (int i = 0; i < served.Count; i++)
    {
        ChannelRequest r = served[i];
        r.SliceUsed += dt;
        if (r.SliceUsed >= slice - 1e-9)
        {
            r.SliceUsed = 0;
            r.LastServed = now + dt; // Relegated to the back of the queue
        }
    }
}
```

#### Handover Overhead Amplification:
In TDMA/Round-Robin, long requests (such as a $4.5\,\text{s}$ Recon image upload) require multiple slices:
$$\text{Slices Required} = \left\lceil \frac{4.5}{\delta} \right\rceil = 5 \text{ slices}$$
Each time the request is swapped out and restarted on a channel, it pays the handover overhead penalty $H = 0.20\,\text{s}$:
$$C_{\text{actual}} = 4.5 + 5 \times 0.20 = 5.50\,\text{s} \quad (+22.2\% \text{ overhead penalty!})$$
Furthermore, slicing stretches response times uniformly across all tasks, causing urgent, short-deadline approval requests to miss their windows.

---

### 2.4 Strategy 4: Dynamic Priority by Mission Phase (`DynamicPriorityStrategy`)

* **Philosophy**: Mission-aware hybrid scheduling combining the efficiency of EDF with phase-dependent mission isolation.
* **Preemption**: Fully preemptive.

#### Phase-Critical Elevation Rule:
A request defines a threshold timestamp `CriticalFrom`. Prior to this timestamp, it competes as a normal job. Once $t \ge CriticalFrom$, the request enters the **Mission-Critical Tier**:

```mermaid
flowchart TD
    Req["Request a vs b"] --> CheckCrit{"Is either request in its<br/>Mission-Critical window?<br/>(now >= CriticalFrom)"}
    CheckCrit -->|Yes, one is critical| PrioCrit["Critical Request wins priority immediately"]
    CheckCrit -->|Both Critical| SortCrit["Sort by Earliest Deadline (EDF) among critical jobs"]
    CheckCrit -->|Neither Critical| SortNormal["Sort by Earliest Deadline (EDF) among normal jobs"]
```

#### Mathematical Comparator:
```csharp
public override int Compare(double now, ChannelRequest a, ChannelRequest b)
{
    bool ca = a.IsCritical(now), cb = b.IsCritical(now);
    if (ca != cb) return ca ? -1 : 1; // Critical tasks strictly precede non-critical
    int c = a.Deadline.CompareTo(b.Deadline); // EDF within tier
    return c != 0 ? c : Tie(a, b);
}
```

#### Why Dynamic Priority Dominates:
1. **Recon Phase ($t < T_{\text{launch}}$)**: Since no strike requests exist, all Recon uploads and telemetry are scheduled via EDF, achieving near-optimal completion times and early target identification.
2. **Strike Critical Phase ($t \ge T_{\text{arr}} - 18\,\text{s}$)**: The terminal lock-on updates for Kamikaze drones enter the critical tier ($CriticalFrom = r_3$). They preempt long Recon uploads and telemetry, guaranteeing that final flight adjustments are received.
3. **Overload Insulation**: Telemetry deadlines are soft and absorb the delay without failing the mission or causing domino drops on the strike force.
