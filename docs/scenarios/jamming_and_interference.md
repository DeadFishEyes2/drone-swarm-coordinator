# Electronic Warfare (EW), Jamming & Interference

## 1. Tactical EW Threat Model

On the modern electronic battlefield, communication links operating between the ground station and airborne swarms are vulnerable to enemy directional jammers, barrage noise generators, and tactical spoofers.

In the PATR simulation, electronic warfare is modeled as time-bounded channel capacity degradation:

```
Normal Operation:         [ Channel 0 ] [ Channel 1 ] [ Channel 2 ] [ Channel 3 ]  (M = 4)
                                |             |             |             |
Jamming Window (85-115s): [ Channel 0 ] [ Channel 1 ] [ Channel 2 ] [ JAMMED ]      (Avail = 3)
                                |             |             |
Cease Jamming (t > 115s): [ Channel 0 ] [ Channel 1 ] [ Channel 2 ] [ Channel 3 ]  (M = 4)
```

---

## 2. Jamming Window Parameters & Mechanics

The default contested scenario introduces a jamming window directly overlapping the final approach and approval phase of the synchronized strike:

```csharp
SyncStrikeParams jammed = new SyncStrikeParams();
jammed.JamStart = 85.0;          // Seconds from simulation start
jammed.JamEnd = 115.0;          // Jamming cease time (30s duration)
jammed.JamChannelsLost = 1;     // 1 out of 4 channels completely denied
```

### Preemption Sequence:
When $t$ crosses `JamStart`:
1. `sc.AvailableChannels(t)` drops from $4$ to $3$.
2. Any transmission currently operating on physical channel $ch \ge 3$ is forcefully interrupted:
   ```csharp
   int avail = Math.Min(sc.AvailableChannels(t), slots.Length);
   for (int ch = avail; ch < slots.Length; ch++)
   {
       if (slots[ch] != null)
       {
           ChannelRequest r = slots[ch];
           r.State = RequestState.Pending;
           r.Channel = -1;
           slots[ch] = null;
           Log(events, t, SimEventType.Preempt, r, ch);
       }
   }
   ```
3. The remaining active requests must compete for the surviving 3 channels.
4. If a preempted request was carrying a hard or firm deadline (such as a Kamikaze final target update), the lost transmission time increases its probability of missing its deadline and aborting.

---

## 3. Impact on Scheduling Strategies Under Contested RF

Under benign conditions ($M = 4$), total bandwidth is sufficient for most strategies to achieve acceptable mission success. Under electronic jamming, the performance characteristics diverge dramatically:

| Metric Under Jamming ($M=4, \text{Lost}=1$) | Round-Robin | Fixed Priority | Earliest Deadline First (EDF) | Dynamic Priority |
|---|---|---|---|---|
| **Mission Success Rate** | ~35% | ~85% | ~60% | **~95%** |
| **Drones Lost (Abort/Crash)** | High (~3.2) | Low (~0.8) | Moderate (~1.9) | **Minimal (~0.3)** |
| **Mean Preemptions per Job** | Very High | Low | Moderate | Controlled |
| **Critical Window Survivability** | Catastrophic | Good | Degraded (Domino Misses)| **Superior** |

*Analysis*:
- **Fixed Priority** survives jamming well because Kamikaze and Recon requests always hold higher rank than telemetry; telemetry drones absorb the loss.
- **EDF** suffers because a background telemetry request with a near-term deadline can preempt a mission-critical strike request, causing the striker to miss its firm approval deadline.
- **Dynamic Priority** achieves the highest survivability by isolating requests in their `CriticalFrom` window, insulating the strike from jamming-induced starvation.
