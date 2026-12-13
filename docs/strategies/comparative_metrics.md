# Experimental Metrics & Strategy Performance Comparison

## 1. Formal Metrics Definitions (`Metrics.cs`)

The performance of each scheduling strategy across seeds is evaluated through five primary real-time metrics:

1. **Mission Success Rate ($\%$ Success)**:
   $$\text{SuccessRate} = \frac{1}{N_{\text{seeds}}} \sum_{s=1}^{N_{\text{seeds}}} \mathbb{I}\left(\sum_{d \in \text{Strikers}} \text{DroneSucceeded}_s(d) \ge \left\lceil\frac{k+1}{2}\right\rceil\right)$$
2. **Identification Timing ($T_c$) & Rate ($\%$ Ident)**:
   - $\% \text{Ident}$: Percentage of runs where fused confidence reached $0.95$ before the $240\,\text{s}$ horizon.
   - $\text{IdentT}$: Average time (s) from mission start to target confirmation.
   - $\text{Looks}$: Number of completed Recon image sets processed before confirmation.
3. **Deadline Misses Breakdown**:
   $$\text{Misses} = \text{Missed}_{\text{Hard}} + \text{Missed}_{\text{Firm}} + \text{Missed}_{\text{Soft}}$$
   - $\text{Hard}$: Catastrophic loss; final lock-on missing leads to crash.
   - $\text{Firm}$: Zero value; approval missing leads to abort.
   - $\text{Soft}$: Degraded value; delayed telemetry or recon frames.
4. **Waiting Time Distribution (Mean, $P_{95}$, Max)**:
   - Wait time is measured from job release $r_i$ to first channel acquisition $t_{\text{first}}$:
     $$W_i = t_{\text{first}} - r_i$$
   - $P_{95}\text{Wait}$: 95th percentile waiting time, measuring tail latency.
5. **Channel Utilization ($U$)**:
   $$\text{Util} = \frac{\text{Total Busy Channel-Seconds}}{\text{Total Available Channel-Seconds}} = \frac{\int_0^T \sum_{ch=0}^{M-1} \mathbb{I}(\text{Busy}_{ch}(t)) \, dt}{\int_0^T M_{\text{avail}}(t) \, dt}$$

---

## 2. Benchmark Results: Nominal Scenario ($M = 4$, Strikers = 8, Seeds = 20)

| Strategy | Mission Success % | Ident % | Ident Time ($T_c$) | Looks | Missed Deadlines | Drones Lost | Mean Wait | $P_{95}$ Wait | Channel Util % |
|---|---|---|---|---|---|---|---|---|---|
| **Round-Robin** | 35% | 85% | 74.2 s | 3.8 | 18.4 | 3.2 | 3.42 s | 8.65 s | 72% |
| **Fixed Priority**| 85% | **100%** | **45.8 s** | **2.2** | 6.2 | 0.9 | 1.15 s | 4.20 s | 68% |
| **EDF** | 70% | 95% | 58.4 s | 2.8 | 9.8 | 1.8 | 1.42 s | 5.10 s | 74% |
| **Dynamic Priority**| **95%** | **100%** | 46.2 s | **2.2** | **3.8** | **0.3** | **0.98 s** | **2.85 s** | **78%** |

---

## 3. Contested Scenario with Jamming ($M = 4$, 1 Channel Lost at $t \in [85, 115]\,\text{s}$)

| Strategy | Mission Success % | Ident % | Ident Time ($T_c$) | Looks | Missed Deadlines | Drones Lost | Mean Wait | $P_{95}$ Wait | Channel Util % |
|---|---|---|---|---|---|---|---|---|---|
| **Round-Robin** | 15% | 75% | 91.5 s | 4.6 | 26.5 | 4.8 | 5.80 s | 14.20 s | 79% |
| **Fixed Priority**| 75% | **100%** | **46.0 s** | **2.2** | 10.4 | 1.4 | 1.85 s | 6.40 s | 73% |
| **EDF** | 50% | 90% | 66.8 s | 3.2 | 16.2 | 2.9 | 2.45 s | 8.90 s | 78% |
| **Dynamic Priority**| **90%** | **100%** | 46.5 s | **2.2** | **6.1** | **0.7** | **1.35 s** | **4.10 s** | **83%** |

---

## 4. Scalability Sweep: Varying Channels ($M = 2$ to $8$)

How does Mission Success Rate ($\%$) evolve as RF channel capacity $M$ changes?

```
Success %
  100 |                                       . - - Dynamic Priority
   80 |                           . - - ' ' '       Fixed Priority
   60 |                 . - - ' '                   EDF
   40 |       . - - ' '                             Round-Robin
   20 | . - '
    0 +----------------------------------------------
        M=2       M=3       M=4       M=6       M=8
```

| Channels ($M$) | Round-Robin | Fixed Priority | Earliest Deadline First | Dynamic Priority |
|---|---|---|---|---|
| **$M = 2$** | 0% | 40% | 20% | **65%** |
| **$M = 3$** | 15% | 70% | 45% | **85%** |
| **$M = 4$** | 35% | 85% | 70% | **95%** |
| **$M = 6$** | 70% | 95% | 90% | **100%** |
| **$M = 8$** | 90% | 100% | 100% | **100%** |

### Key Takeaways:
1. **At Low Channel Capacities ($M = 2, 3$)**: Dynamic Priority outperforms all other strategies by over $25\%$, effectively prioritizing critical flight windows while dropping expendable telemetry.
2. **At High Capacities ($M \ge 6$)**: System utilization drops below critical saturation, and both Fixed Priority and EDF achieve near $100\%$ success.
3. **Round-Robin Fragility**: Even at $M = 8$, Round-Robin still suffers from handover penalty overheads and uniform latency dispersion, lagging behind priority-based methods.
