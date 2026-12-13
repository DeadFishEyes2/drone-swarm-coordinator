# Starvation, Priority Inversion & Multiprocessor Anomalies

## 1. Classical Real-Time Anomalies in Drone Swarms

Real-time scheduling across multiple shared RF channels encounters classic theoretical phenomena from multiprocessor scheduling theory.

---

## 2. Dhall's Effect on Multiprocessor EDF

In 1978, Dhall and Liu showed that the utilization bound of global EDF on $M$ processors can be arbitrarily close to $1.0$, regardless of how large $M$ is:
$$\lim_{M \to \infty} U_{\text{bound}} = 1.0 + \epsilon$$

### Manifestation in Drone Channels:
Consider a scenario with $M = 4$ channels where $4$ background telemetry tasks ($J_1 \dots J_4$) have execution duration $C = 0.4\,\text{s}$ and short deadlines $D = 1.0\,\text{s}$. Concurrently, a long reconnaissance upload $J_{\text{recon}}$ has execution duration $C = 4.5\,\text{s}$ and deadline $D = 4.6\,\text{s}$.
- Total processor demand over $[0, 4.6\,\text{s}]$:
  $$U = 4 \times \frac{0.4}{1.0} + \frac{4.5}{4.6} = 1.6 + 0.98 = 2.58 \ll M = 4$$
- Under global EDF, since $D_1 \dots D_4 < D_{\text{recon}}$, the $4$ telemetry tasks occupy all $4$ channels for the first $0.4\,\text{s}$.
- The recon job $J_{\text{recon}}$ cannot begin until $t = 0.4\,\text{s}$. But its remaining slack is only $4.6 - 0.4 = 4.2\,\text{s} < C = 4.5\,\text{s}$.
- $J_{\text{recon}}$ misses its deadline despite more than half the system's capacity remaining idle after $t = 0.4\,\text{s}$!

This explains why **pure global EDF exhibits a higher recon failure rate** in PATR than Fixed Priority.

---

## 3. The Domino Effect Under Overload

Under transient overload (e.g. during a coordinated strike under electronic jamming), EDF experiences a catastrophic cascading failure known as the **domino effect**:

```
Channel 0: [ Task A (Misses) ] ---> [ Task B (Misses) ] ---> [ Task C (Misses) ]
Channel 1: [ Task D (Misses) ] ---> [ Task E (Misses) ] ---> [ Task F (Misses) ]
```

When a task $A$ is guaranteed to miss its deadline, EDF continues prioritizing it over task $B$ because $D_A < D_B$. Task $A$ consumes valuable channel time before finally missing its deadline, causing task $B$ to miss its deadline as well, and so on.

### Mitigation in PATR:
`Patr.Core.DynamicPriorityStrategy` prevents the domino effect by:
1. Distinguishing `DeadlineClass.Soft` (telemetry/recon) from `Hard`/`Firm` (strikers).
2. Segregating jobs into distinct priority tiers based on `CriticalFrom`.
3. Allowing soft telemetry jobs to absorb delays without preempting terminal strike commands.

---

## 4. Starvation in Fixed Priority

While `FixedPriorityStrategy` guarantees timely service to top-tier drones (Interceptors and Kamikazes), it exhibits **indefinite starvation** for lower-priority assets:

```mermaid
graph TD
    subgraph High Tier ["Interceptor & Kamikaze (Rank 0-1)"]
        H1["Consumes all channel capacity during strike"]
    end
    subgraph Low Tier ["Logistics & Decoy (Rank 5-6)"]
        L1["Starved for channel access (Wait > 20s)"]
    end
    H1 -->|Preempts & Starves| L1
```

During the 30 seconds preceding target impact, all 4 channels are saturated by Kamikaze target updates and approvals. Consequently:
- Logistics drones suffer $100\%$ telemetry loss during this period.
- $P_{95}$ wait time for Logistics jumps to over $14.0\,\text{s}$.

In military operations where logistics drones are carrying time-sensitive supplies or relaying vital tactical health data, this starvation represents an operational liability. **Dynamic Priority** solves this by returning the system to fair EDF scheduling outside the critical strike moments.
