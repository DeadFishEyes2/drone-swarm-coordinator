# Core (`Patr.Core`) reference

Directory `My project/Assets/Scripts/Core`. No Unity types. Namespace `Patr.Core`.

## Data model: `Types.cs`

| Type | Purpose |
|---|---|
| `DroneType` | Recon, Kamikaze, Bomber, Interceptor, Logistics, Relay, Decoy. Bomber and Interceptor exist in the model but no scenario uses them yet. |
| `RequestKind` | ImageUpload, TargetUpdate, Approval, Telemetry, DropClearance. |
| `DeadlineClass` | **Hard**: late is worthless, request dropped at the deadline. **Firm**: same, but not mission-critical. **Soft**: late still counts as a miss but keeps running. |
| `RequestState` | Pending, Running, Completed, Missed, **Cancelled** (its drone was lost before it finished). |
| `ChannelRequest` | One job needing a channel for `Duration` seconds: release time, deadline, class, `LosesDroneOnMiss`, `CriticalFrom` (start of the mission-critical phase), `Weight` (value of serving it, used by `MissionValueStrategy`). Runtime fields (`Remaining`, `State`, `Channel`, `FirstStart`, `FinishTime`, `LastServed`...) are reset before each run. |
| `Mission` | Succeeds when at least `MinDronesSucceeding` of its drones had all their requests completed on time (and, with a battle, hit their target). |
| `JamWindow` | Between `Start` and `End`, `ChannelsLost` of the M channels are unavailable. |
| `Scenario` | M channels, duration, handover time (0.2 s lost every time a request starts on a channel), the request list, missions, jams, Recon orbits and camera, `StrikeLaunch`/`StrikeArrival` (NaN = no strike) and `Battle` (null = scheduling only). `ShotFor(request, seed)` gives the geometry of the image set an upload carries. |
| `SimEvent` | Release, Start, Preempt, Complete, Miss, Cancel with time, request, drone, channel. This trace is what the viewer replays. |

## Strategies: `Strategies.cs`

`IChannelStrategy` has `Compare(now, a, b)` (negative = serve `a` first; must be deterministic, ties
broken by request id), `Preemptive`, `OnStep` (called with the requests served in the step) and `Reset`.
Strategies never touch simulator state.

| Name (`Name`) | Rule |
|---|---|
| `FixedPrio` | By drone type: Interceptor > Kamikaze > Recon > Bomber > Relay > Logistics > Decoy; then release time. Preemptive. |
| `EDF` | Earliest absolute deadline. Preemptive. |
| `RoundRobin` | Least recently served first, 1 s slice, then to the back (`LastServed`). The baseline. |
| `DynamicPrio` | Requests in their critical phase first, the rest by deadline. |
| `MissionValue` | Critical requests first, most valuable (`Weight`) first; the rest by `Weight / Duration`, then deadline. The ranking uses the whole duration, not the remaining time, so two equal requests do not take the channel from each other every step. |

`Experiment.DefaultStrategies()` returns them in the order RR, Fixed, EDF, Dynamic, Value (the viewer's keys 1 to 5).

## Simulation loop: `Simulation.cs`

`Simulation.Run(scenario, strategy, dt = 0.05, recordEvents)` steps a simulated clock, one step per `dt`:

0. **Battle** (if the scenario has one): `battle.Step` moves drones along their plans, updates radio
   coverage, lets the enemy fire, resolves impacts. Requests of drones that are no longer alive are
   cancelled.
1. **Releases**: requests whose release time has come become active (cancelled at once if their drone is dead).
2. **Deadlines**: past its deadline a request is a miss. Hard and Firm requests are dropped (and
   `battle.OnMiss` aborts the drone if `LosesDroneOnMiss`); Soft ones keep running.
3. **Jamming**: channels beyond `AvailableChannels(t)` are taken away; their requests are preempted.
4. **Ranking**: active requests are sorted by the strategy (non-preemptive strategies keep running
   requests first).
5. **Allocation**: the best requests **whose drone has radio coverage** take the free channels, up to the
   number available. Starting a request on a channel adds the handover time to its remaining work.
6. **Progress**: each served request loses `dt`; finished requests complete (late completion also counts a miss).

At the end anything unfinished counts as missed. `Metrics.Compute` builds the `RunResult`.

## Metrics: `Metrics.cs`

Wait (release to first service: mean, p95, max), response (release to completion), missed deadlines by
class, drones lost (a missed drone-losing deadline, a lost link or a shoot-down; decoys do not count),
channel utilisation (busy over available channel-seconds), mission success. With a battle, a striker counts
as successful only if it reached its target.

## Scenarios: `Scenarios.cs`

`SyncStrikeParams` holds all knobs: channels (4), strikers (8), recons (6), approval step, jamming window,
recon gating (`ReconGated`, threshold 0.95, transit 60 s, horizon 240 s, period 15 s), and the battle
settings (`Battle`, `Relays` 3, `Logistics` 4, `Decoys` 4, `Doctrine`, `StrikePlan`, `RelayPlacement`,
`SeadLead` 25 s, `AssessTime` 45 s).

`Scenarios.TimeOnTarget(p, seed, arrival, gated)` builds one scenario:

- **Recon drones** (ids 10..): an orbit (`ReconOrbit`: radius 300 to 420 m, height 260 to 340 m, 18 m/s) and
  an ImageUpload every `ReconPeriod` s (3.5 to 5 s of channel time, soft deadline +25 s).
- **Support** (with battle): relays (ids 50, 52, 54), Logistics (51, 53, ...), each with 5 s telemetry;
  Logistics sorties with a DropClearance request over the drop zone; decoys (ids 70..).
  Without battle: `Background` relay/logistics drones sending only telemetry (the original scenario).
- **Strikers** (ids 100..): per drone a TargetUpdate (firm), an Approval (firm) and a final TargetUpdate
  (hard, critical, loses the drone if missed). With a battle each is assigned an enemy asset by
  `StrikePlanner`, and drones in the leading wave arrive `SeadLead` s earlier.
- `arrival = NaN` builds only the recon phase (used by the first stage of `Missions`).

Request ids: recon 100000+, background 200000+, strike 300000+; each drone has its own `Random` seeded from
`(seed, drone id)`, which is what makes the two stages agree.

## Recon and identification: `Recon.cs`, `Missions.cs`

- `ReconCamera`: 14 degree field of view, 640 px frames, 1.5 degree pointing error.
- `ReconOrbit.Position(t)`: transit from the launch point to the orbit entry (climbing), then a circular
  loiter. The viewer draws the drone from the same function.
- `ReconShot`: geometry of one image set (range, elevation, pixels on target).
- `IReconDetector.Score(shot)`: confidence that the target is in the image set. `StatisticalDetector` is
  the stand-in for headless runs: a logistic curve in pixels-on-target (about 9 px for 50 %, plateau 0.87),
  a penalty at low look-down angles and when the pointing error pushes the target out of the frame,
  Gaussian noise. Its parameters were fitted to the real YOLO detector (`Tools/CV/calibrate.py`).
- `Identification.FromRun` walks the completed ImageUploads in order, scores each and fuses
  `c = 1 - prod(1 - q_i)`; the target is confirmed at `c >= threshold`. Only uploads that got through a
  channel count, so the scheduling strategy affects identification time.
- `Missions.TimeOnTarget` is the **two-stage run**: stage 1 simulates the recon phase alone, which gives
  the confirmation time `T_c`; stage 2 simulates the full mission with the strike arriving at
  `T_c + transit`. It is exact because before `T_c` both stages contain identical requests, drone
  states and random draws (strikers wait on the ground until `T_c`). If the target is never confirmed
  there is no strike and the mission fails.

## Experiments: `Experiment.cs`

`CompareTable` (scheduling only), `CompareMissions` (recon-gated, identification metrics),
`CompareBattle` and `BattleAverage` (battle metrics averaged over seeds: success, identification time,
missed deadlines, links lost, shot down, decoys shot down, impacts, enemy value destroyed, threats
destroyed, own losses, deliveries, mortar missions).
