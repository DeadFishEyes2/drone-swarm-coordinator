# Battle layer reference

Files: `Core/Battle.cs`, `Core/Battlefield.cs`, `Core/Terrain.cs` (plus the wiring in `Simulation.cs`,
`Scenarios.cs`, `Metrics.cs`). It adds a fight around the channel schedule: drones have flight plans, radio
needs coverage, the enemy shoots, Kamikaze drones hit assigned targets, Logistics drones supply an outpost.
Switch it off with `SyncStrikeParams.Battle = false` to get the pure scheduling scenario.

## Maps and garrisons: `Maps.cs`

`Maps.All` holds the map presets (`MapPreset`: hills, relief, noise variant): Rolling steppe (default), Hill
country (12 hills, relief 1.5) and Open plain (only Hill 45, relief 0.4). `Garrison` is Light (2 tanks, no
radar, no AA gun), Company (the default layout below) or Reinforced (5 tanks, 2 AA guns).
`Maps.Apply(map, garrison)` sets the current map in `TerrainModel` and `Battlefield` (global state, so set it
before building a scenario; the relay-planner cache is keyed by map). The defaults reproduce all earlier results.

## Coordinates and terrain: `Terrain.cs`

World metres, x east, z north, the ground station (GCS) at the origin, the enemy position at `(0, 700)`.
`TerrainModel.Ground(x, z)` is the height above the plain: seven hills, "Hill 45" between the GCS and the
friendly outpost (centre (-250, 240), radius 230 m, 45 m high), and the strongpoint's own hill
(`FortHill`, 32 m, falling off between 45 m and 380 m). `LineOfSight` samples this height every 25 m
along a link or a line of fire. The viewer's terrain adds these same hills, so what blocks a link in the
core is a hill on screen.

## The enemy layout: `Battlefield.cs`

`EnemyAsset` is one element of the strongpoint: it can be a **strike target** (`Value` in thousand $,
`Threat` 0..1, `KillProb` = chance one hit destroys it: 0.5 tank, 0.9 launcher, radar and AA gun, 0.95 supply truck, 0.8 MG nest, 0.35 pillbox), a **sensor** (`RadarRange`, `VisualRange`) and a **weapon**
(`Range`, `BurstPeriod`, `HitProb`, `ArcHalfDeg`, `Suppressible`).

| Asset | Value k$ | Threat | Notes |
|---|---|---|---|
| Tank x3 | 2000 | 0.3 | commander's machine gun: 600 m, burst 2.5 s |
| Rocket launcher | 1200 | 0 | |
| Radar | 900 | 0.8 | radar range 2500 m: gives tracks to the AA gun |
| AA gun truck | 300 | 1.0 | 900 m, burst 2.0 s, hit 0.08 |
| Supply truck, supply dump | 80, 200 | 0 | |
| MG nests x2 | 15 | 0.5 | 500 m, burst 1.5 s, hit 0.05, suppressible |
| Pillbox | 40 | 0.4 | 500 m, 65 degree arc to the south |
| Dugouts x3 | 30, 30, 150 | 0 | one hit destroys with 0.3 |
| Rifle squads x4 | not targetable | 0.2 | 260 m, suppressible |

Friendly constants: GCS mast 30 m, outpost trench (-430, 440), drop zone (-452, 412), mortar (-446, 432),
logistics loading point on the GCS pad. The viewer's `WorldBuilder.Fort.cs` places objects from this list.

## Flight plans: `DronePlan` (Battle.cs)

A drone's flight is fixed before the run; the schedule and the enemy only decide what becomes of it.
`Position(t, out x, out z, out agl)` returns where it is and whether it is flying:

- Recon and Screen decoys: a `ReconOrbit`.
- Kamikaze and Assault decoys (`Strike`): launch site, straight run to the aim point, climb, cruise at
  38 to 55 m above ground, terminal dive `Smooth(0.86, 1)^1.25`.
- Relay and Logistics: straight legs through `Waypoint`s, then hold the last point.

`Launch` is when it leaves the ground (strikers wait until the target is confirmed), `Arrival` the strike
time. Size and signature (how easy to hit and to detect) depend on type; a decoy is small but has a radar
reflector.

## What `Battle.Step` does each simulation step

1. Positions of all drones; `H` is the height above the plain.
2. Supply crates whose delivery time has come are added to the outpost's ammunition.
3. **Mortar**: if the mortar window is open, it is not already firing and has ammunition, it fires one
   mission that suppresses `Suppressible` weapons (hit chance times `SuppressionFactor` 0.35) for `MortarPerCrate` 12 s.
4. **Arrivals**: a Kamikaze that is still alive hits its asset (destroyed with probability `KillProb`);
   decoys that arrive are expended.
5. **Enemy fire** (unless doctrine is `HoldFire`): each armed asset that is alive and ready looks for a
   target among flying drones. A drone is a candidate when it is in range and arc, line of sight is clear,
   and it is seen: within `VisualRange x signature` (x1.4 if a radar tracks it), or radar-tracked for the AA
   gun. The chance of a hit is `HitProb x size x (1 - range/Range)^2` (x1.5 for a tracked drone and the AA gun,
   x0.35 when suppressed). The **doctrine** picks the target: `ThreatFirst` (what a drone *looks like*
   decides: Kamikaze 100, Bomber 80, Interceptor 60, Recon 30, Relay 15, Logistics 10, other 5, weighted
   by proximity), `ValueFirst` (type value x chance of hit), `Nearest`. Decoys are valued as what they imitate.
6. **Radio** every 0.25 s (`UpdateLinks`): a drone is linked if it reaches the GCS mast (450 m, line of
   sight) or a relay that is on station and itself reaches the GCS (1300 m backhaul) within 650 m.

`Simulation` asks `Linked(drone)` before giving a channel; a drone that is not linked simply waits.
`OnComplete` turns a completed DropClearance into a delivery 3 s later; `OnMiss` aborts a drone whose
drone-losing deadline was missed (link lost).

## Planners

- `StrikePlanner.Assign(enemy, strikers, plan)` shares the strikers over the targetable assets:
  `Balanced` (the assets with threat >= 0.8, AA gun and radar, in the leading wave, then the rest by value),
  `ThreatFirst` (all threats first, threat >= 0.5 in the leading wave), `ValueFirst` (by value, one wave).
  One hit is planned for assets with `KillProb >= 0.8`, two otherwise; left-over drones double up on
  the most valuable assets.
- `RelayPlanner.Stations(mode, count, ranges)` picks stations. `Planned`: greedy coverage maximisation over a
  50 m grid at 110 and 170 m height, with demand points on the Recon orbits, the Kamikaze approach and the
  drop zone (weighted heavily, it is behind Hill 45); each station must reach the GCS, stay 420 m from
  the target, and is discounted by the risk from line of sight to the enemy. `NearGcs`: a ring around the GCS.
  Results are cached because they do not depend on the seed.

## Results: `BattleResult`

Events (`Burst`, `ShotDown`, `LinkLost`, `Impact`, `AssetDestroyed`, `DecoyExpended`, `Delivery`,
`MortarFire`), time of every shoot-down, link loss, impact and asset destruction, and the totals:
enemy value total and destroyed, threats total and destroyed, own value lost (drones shot down or lost with
their link), bursts, shot down, decoys shot down, strikers shot down, deliveries, mortar missions.

## Determinism

Each drone's random stream is seeded from `(seed, drone id)` and each weapon's from `(seed, asset id)`;
they are drawn from only when a weapon fires or a Kamikaze hits. Before the strike nothing of the strike
exists, so the recon phase is identical in both stages of `Missions`. `CoreRunner` verifies this (`check`).

## Typical results (20 seeds, EDF, M = 4, statistical detector)

Planned relays confirm the target at 46 s, relays parked at the GCS at 61 s, no relays never. Against a
threat-first enemy: balanced strike destroys 53 % of the enemy's value and loses 26 k$; threats-first
24 % and 24 k$; most-expensive-first 55 % and 32 k$. With 2 channels only FixedPrio (90 %) and MissionValue
(80 %) still succeed. Reproduce with `dotnet run --project Tools/CoreRunner -- 20 "base plans relays decoys"`.
