using System;
using System.Collections.Generic;

namespace Patr.Core
{
    public enum DecoyRole { None, Screen, Assault }

    /// <summary>How the Kamikaze drones are shared out over the enemy assets.</summary>
    public enum StrikePlanKind
    {
        Balanced,       // the two main threats to drones (AA gun, radar) first, then the most expensive assets
        ThreatFirst,    // everything that shoots at drones first, in a leading wave; the rest follows
        ValueFirst      // the most expensive assets, all in one wave
    }

    /// <summary>How an enemy weapon picks its target among the drones it can engage.</summary>
    public enum EnemyDoctrine
    {
        ThreatFirst,    // the drone that is the biggest danger to the position (attack drones, the closer the worse)
        ValueFirst,     // the most expensive drone it has a real chance to hit
        Nearest,
        HoldFire        // the enemy does not shoot (the pure scheduling problem)
    }

    public enum RelayPlacement
    {
        Planned,        // stations chosen for coverage of the mission area at an acceptable risk
        NearGcs         // relays hover around the ground station
    }

    public struct Waypoint
    {
        public double T, X, Z, Agl;

        public Waypoint(double t, double x, double z, double agl)
        {
            T = t; X = x; Z = z; Agl = agl;
        }
    }

    /// <summary>One supply run of a Logistics drone: pad, drop zone (hover Arrive..Leave), pad.</summary>
    public sealed class Sortie
    {
        public int Index, ClearanceRequestId;
        public double Depart, Arrive, Leave, Back;
    }

    /// <summary>
    /// The flight of one drone, fixed before the run: where it is at any time while it is alive.
    /// The channel schedule and the enemy decide what becomes of it; they never bend the path.
    /// </summary>
    public sealed class DronePlan
    {
        public int Id;
        public DroneType Type;
        public DecoyRole Decoy;
        public DroneType LooksLike;          // what the enemy takes it for (decoys imitate another type)
        public double Value;                 // thousand $
        public double Size = 1;              // how easy it is to hit
        public double Signature = 1;         // how easy it is to detect
        public double Launch;                // s, on the ground (and invisible to the enemy) before
        public double End = double.PositiveInfinity;

        public ReconOrbit Orbit;             // Recon drones and the decoys that imitate them
        public Waypoint[] Path;              // Relay and Logistics: straight legs, then hold the last point

        // Kamikaze drones and the decoys that imitate them: launch site, aim point, common timing
        public double StartX, StartZ, AimX, AimZ, AimAgl = 2, CruiseAgl = 45;
        public int TargetAsset = -1;
        public int Wave = 1;
        public double Arrival = double.NaN;

        public double OnStation = double.PositiveInfinity;   // Relay: relaying from this time on
        public List<Sortie> Sorties;                         // Logistics

        public bool Strike { get { return !double.IsNaN(Arrival); } }

        /// <summary>Position at time t; agl is the height above the ground. False while it is not flying.</summary>
        public bool Position(double t, out double x, out double z, out double agl)
        {
            if (Orbit != null)
            {
                double ox, oy, oz;
                Orbit.Position(t, out ox, out oy, out oz);
                x = TerrainModel.TargetX + ox;
                z = TerrainModel.TargetZ + oz;
                agl = Math.Max(1, TerrainModel.Ground(TerrainModel.TargetX, TerrainModel.TargetZ) + oy - TerrainModel.Ground(x, z));
                return t >= Launch && t < End;
            }
            if (Strike)
            {
                double f = (t - Launch) / (Arrival - Launch);
                if (f < 0) f = 0; else if (f > 1) f = 1;
                x = StartX + (AimX - StartX) * f;
                z = StartZ + (AimZ - StartZ) * f;
                // climb out, cruise at constant height above the ground, terminal dive onto the aim point
                double cruise = CruiseAgl * TerrainModel.Smooth(0, 0.07, f);
                double dive = Math.Pow(TerrainModel.Smooth(0.86, 1, f), 1.25);
                agl = cruise + (AimAgl - cruise) * dive;
                return t >= Launch && t < Arrival && t < End;
            }
            if (Path == null || Path.Length == 0)
            {
                x = 0; z = 0; agl = 0;
                return false;
            }
            int i = 0;
            while (i + 1 < Path.Length && Path[i + 1].T <= t) i++;
            Waypoint a = Path[i];
            if (i + 1 >= Path.Length || t <= a.T)
            {
                x = a.X; z = a.Z; agl = a.Agl;
            }
            else
            {
                Waypoint b = Path[i + 1];
                double f = (t - a.T) / Math.Max(1e-6, b.T - a.T);
                x = a.X + (b.X - a.X) * f;
                z = a.Z + (b.Z - a.Z) * f;
                agl = a.Agl + (b.Agl - a.Agl) * f;
            }
            return t >= Launch && t < End && agl > 0.5;
        }
    }

    /// <summary>Everything the battle needs that is fixed before the run. Part of the scenario.</summary>
    public sealed class BattleSetup
    {
        public int Seed;
        public List<DronePlan> Drones = new List<DronePlan>();
        public List<EnemyAsset> Enemy = new List<EnemyAsset>();
        public EnemyDoctrine Doctrine = EnemyDoctrine.ThreatFirst;
        public StrikePlanKind StrikePlan = StrikePlanKind.Balanced;
        public RelayPlacement RelayPlacement = RelayPlacement.Planned;

        // radio: every link needs line of sight
        public double DirectRange = 450;     // m, drone to the ground station's mast
        public double RelayRange = 650;      // m, drone to a relay
        public double BackhaulRange = 1300;  // m, relay to the ground station (directional antenna)

        // the friendly outpost's mortar: fires in this window while it has ammunition; every supply crate
        // delivered by a Logistics drone is one fire mission that suppresses the enemy infantry weapons
        public double MortarStart = double.NaN, MortarEnd = double.NaN;
        public int MortarAmmo = 1;
        public double MortarPerCrate = 12;
        public double SuppressionFactor = 0.35;

        Dictionary<int, DronePlan> byId;

        public DronePlan PlanOf(int droneId)
        {
            if (byId == null || byId.Count != Drones.Count)
            {
                byId = new Dictionary<int, DronePlan>();
                for (int i = 0; i < Drones.Count; i++) byId[Drones[i].Id] = Drones[i];
            }
            DronePlan p;
            return byId.TryGetValue(droneId, out p) ? p : null;
        }

        public static double TypeValue(DroneType t)
        {
            switch (t)
            {
                case DroneType.Relay: return 40;
                case DroneType.Recon: return 35;
                case DroneType.Bomber: return 25;
                case DroneType.Logistics: return 15;
                case DroneType.Interceptor: return 10;
                case DroneType.Kamikaze: return 2;
                default: return 1;
            }
        }

        public static double ThreatWeight(DroneType t)
        {
            switch (t)
            {
                case DroneType.Kamikaze: return 100;
                case DroneType.Bomber: return 80;
                case DroneType.Interceptor: return 60;
                case DroneType.Recon: return 30;
                case DroneType.Relay: return 15;
                case DroneType.Logistics: return 10;
                default: return 5;
            }
        }
    }

    public enum BattleEventType { Burst, ShotDown, LinkLost, Impact, AssetDestroyed, DecoyExpended, Delivery, MortarFire }

    public struct BattleEvent
    {
        public double Time;
        public BattleEventType Type;
        public int AssetId;      // enemy asset involved (-1 = none)
        public int DroneId;      // drone involved (-1 = none)
        public bool Hit;         // Burst: the drone was hit; Impact: the asset was destroyed
    }

    public sealed class BattleResult
    {
        public readonly List<BattleEvent> Events = new List<BattleEvent>();
        public readonly Dictionary<int, double> ShotDownAt = new Dictionary<int, double>();
        public readonly Dictionary<int, int> ShotDownBy = new Dictionary<int, int>();
        public readonly Dictionary<int, double> LinkLostAt = new Dictionary<int, double>();
        public readonly Dictionary<int, double> ImpactAt = new Dictionary<int, double>();
        public readonly Dictionary<int, double> DestroyedAt = new Dictionary<int, double>();   // enemy asset id -> time
        public readonly List<double> MortarMissions = new List<double>();                      // start times
        public readonly List<double> DeliveryTimes = new List<double>();
        public List<EnemyAsset> Enemy;

        public double EnemyValueTotal, EnemyValueDestroyed;   // thousand $
        public double OwnValueLost;                           // thousand $: drones shot down or lost with their link
        public int ThreatsTotal, ThreatsDestroyed;
        public int Bursts, ShotDown, DecoysShotDown, Impacts, Deliveries;
        public int StrikersShotDown;                          // Kamikaze drones shot down before impact
        public double MortarPerCrate;

        public bool SuppressedAt(double t)
        {
            for (int i = 0; i < MortarMissions.Count; i++)
                if (t >= MortarMissions[i] && t < MortarMissions[i] + MortarPerCrate) return true;
            return false;
        }
    }

    /// <summary>
    /// The fight around the channel schedule, stepped together with it by Simulation.Run:
    ///  - radio coverage: a drone can use a channel only while it reaches the ground station, directly or
    ///    through a relay (range and line of sight over the hills);
    ///  - the enemy detects drones (radar, eyes and ears) and its weapons fire bursts at them, picking targets
    ///    by doctrine; decoys are taken for what they imitate;
    ///  - Kamikaze drones that are still alive and were not aborted hit their assigned asset at their arrival time;
    ///  - Logistics drones deliver a crate when their drop clearance gets through a channel in time, and
    ///    every crate is one mortar fire mission that suppresses the enemy infantry weapons.
    /// Every weapon and every drone has its own random stream and draws from it only when it fires or hits,
    /// so the recon phase plays out identically with and without the strike (needed by Missions).
    /// </summary>
    public sealed class Battle
    {
        sealed class DroneState
        {
            public DronePlan P;
            public bool Alive = true, Flying, Linked, Done;
            public double X, Z, Agl, H;     // H = height above the plain
            public Random Rng;
        }

        readonly BattleSetup s;
        readonly List<EnemyAsset> enemy = new List<EnemyAsset>();
        readonly List<DroneState> drones = new List<DroneState>();
        readonly Dictionary<int, DroneState> byId = new Dictionary<int, DroneState>();
        readonly Dictionary<int, Sortie> sortieByRequest = new Dictionary<int, Sortie>();
        readonly Dictionary<int, int> sortieDrone = new Dictionary<int, int>();
        readonly List<KeyValuePair<double, int>> deliveriesDue = new List<KeyValuePair<double, int>>();
        readonly double[] nextBurst;
        readonly Random[] weaponRng;
        double nextComms, suppressUntil = double.NegativeInfinity;
        int ammo;
        readonly double gcsH;

        public readonly BattleResult Result = new BattleResult();

        public Battle(BattleSetup setup)
        {
            s = setup;
            for (int i = 0; i < s.Enemy.Count; i++) enemy.Add(s.Enemy[i].Clone());
            List<DronePlan> plans = new List<DronePlan>(s.Drones);
            plans.Sort(delegate (DronePlan a, DronePlan b) { return a.Id.CompareTo(b.Id); });
            for (int i = 0; i < plans.Count; i++)
            {
                DroneState d = new DroneState();
                d.P = plans[i];
                d.Rng = new Random(StatisticalDetector.Hash(s.Seed, plans[i].Id, 9001));
                drones.Add(d);
                byId[d.P.Id] = d;
                if (d.P.Sorties != null)
                    for (int k = 0; k < d.P.Sorties.Count; k++)
                    {
                        sortieByRequest[d.P.Sorties[k].ClearanceRequestId] = d.P.Sorties[k];
                        sortieDrone[d.P.Sorties[k].ClearanceRequestId] = d.P.Id;
                    }
            }
            nextBurst = new double[enemy.Count];
            weaponRng = new Random[enemy.Count];
            for (int i = 0; i < enemy.Count; i++) weaponRng[i] = new Random(StatisticalDetector.Hash(s.Seed, enemy[i].Id, 5003));
            ammo = s.MortarAmmo;
            gcsH = TerrainModel.Ground(0, 0) + Battlefield.GcsMastHeight;
            Result.Enemy = enemy;
            Result.MortarPerCrate = s.MortarPerCrate;
        }

        public bool Alive(int droneId)
        {
            DroneState d;
            return !byId.TryGetValue(droneId, out d) || d.Alive;
        }

        public bool Linked(int droneId)
        {
            DroneState d;
            return !byId.TryGetValue(droneId, out d) || d.Linked;
        }

        // ------------------------------------------------------------------ one simulation step

        public void Step(double t, double dt)
        {
            for (int i = 0; i < drones.Count; i++)
            {
                DroneState d = drones[i];
                bool flying = d.P.Position(t, out d.X, out d.Z, out d.Agl);
                d.Flying = d.Alive && flying;
                d.H = TerrainModel.Ground(d.X, d.Z) + Math.Max(d.Agl, 2);
            }

            // supply crates reaching the outpost
            for (int i = deliveriesDue.Count - 1; i >= 0; i--)
            {
                if (deliveriesDue[i].Key > t + 1e-9) continue;
                DroneState d = byId[deliveriesDue[i].Value];
                if (d.Alive)
                {
                    ammo++;
                    Result.Deliveries++;
                    Result.DeliveryTimes.Add(deliveriesDue[i].Key);
                    Log(deliveriesDue[i].Key, BattleEventType.Delivery, -1, d.P.Id, true);
                }
                deliveriesDue.RemoveAt(i);
            }

            // mortar fire missions
            if (!double.IsNaN(s.MortarStart) && t >= s.MortarStart && t <= s.MortarEnd && t >= suppressUntil && ammo > 0)
            {
                ammo--;
                suppressUntil = t + s.MortarPerCrate;
                Result.MortarMissions.Add(t);
                Log(t, BattleEventType.MortarFire, -1, -1, true);
            }

            // arrivals: Kamikaze impacts, decoys that have done their job
            for (int i = 0; i < drones.Count; i++)
            {
                DroneState d = drones[i];
                if (d.Done || !d.Alive || !d.P.Strike || t + 1e-9 < d.P.Arrival) continue;
                d.Done = true;
                d.Alive = false;
                if (d.P.Type != DroneType.Kamikaze)
                {
                    Log(d.P.Arrival, BattleEventType.DecoyExpended, -1, d.P.Id, false);
                    continue;
                }
                Result.Impacts++;
                Result.ImpactAt[d.P.Id] = d.P.Arrival;
                EnemyAsset a = d.P.TargetAsset >= 0 && d.P.TargetAsset < enemy.Count ? enemy[d.P.TargetAsset] : null;
                bool destroyed = false;
                if (a != null && a.AliveAt(d.P.Arrival) && d.Rng.NextDouble() < a.KillProb)
                {
                    a.DestroyedAt = d.P.Arrival;
                    Result.DestroyedAt[a.Id] = d.P.Arrival;
                    destroyed = true;
                }
                Log(d.P.Arrival, BattleEventType.Impact, a != null ? a.Id : -1, d.P.Id, destroyed);
                if (destroyed) Log(d.P.Arrival, BattleEventType.AssetDestroyed, a.Id, d.P.Id, true);
            }

            if (s.Doctrine != EnemyDoctrine.HoldFire) EnemyFire(t);

            if (t >= nextComms - 1e-9)
            {
                nextComms = t + 0.25;
                UpdateLinks(t);
            }
        }

        // ------------------------------------------------------------------ the enemy shoots back

        void EnemyFire(double t)
        {
            bool suppressed = t < suppressUntil;
            for (int w = 0; w < enemy.Count; w++)
            {
                EnemyAsset gun = enemy[w];
                if (!gun.Armed || !gun.AliveAt(t) || t + 1e-9 < nextBurst[w]) continue;
                double gh = TerrainModel.Ground(gun.X, gun.Z) + 2.5;

                DroneState best = null;
                double bestScore = double.NegativeInfinity, bestP = 0;
                for (int i = 0; i < drones.Count; i++)
                {
                    DroneState d = drones[i];
                    if (!d.Flying) continue;
                    double dx = d.X - gun.X, dz = d.Z - gun.Z, dh = d.H - gh;
                    double range = Math.Sqrt(dx * dx + dz * dz + dh * dh);
                    if (range > gun.Range) continue;
                    if (gun.ArcHalfDeg < 180)
                    {
                        double bearing = Math.Atan2(dx, dz) * 180.0 / Math.PI;
                        double off = Math.Abs(((bearing - gun.YawDeg) % 360 + 540) % 360 - 180);
                        if (off > gun.ArcHalfDeg) continue;
                    }
                    bool track = RadarTrack(d, t);
                    bool seen = range <= gun.VisualRange * d.P.Signature * (track ? 1.4 : 1.0);
                    if (!(seen || (track && gun.Kind == AssetKind.AaGun))) continue;
                    if (!TerrainModel.LineOfSight(gun.X, gun.Z, gh, d.X, d.Z, d.H)) continue;

                    double k = 1 - range / gun.Range;
                    double p = gun.HitProb * d.P.Size * k * k;
                    if (track && gun.Kind == AssetKind.AaGun) p *= 1.5;
                    if (suppressed && gun.Suppressible) p *= s.SuppressionFactor;

                    DroneType looks = d.P.Decoy != DecoyRole.None ? d.P.LooksLike : d.P.Type;
                    double score;
                    if (s.Doctrine == EnemyDoctrine.Nearest) score = -range;
                    else if (s.Doctrine == EnemyDoctrine.ValueFirst) score = BattleSetup.TypeValue(looks) * p;
                    else score = BattleSetup.ThreatWeight(looks) * (1 + 300.0 / (range + 50));
                    if (score > bestScore)
                    {
                        bestScore = score; best = d; bestP = p;
                    }
                }

                if (best == null)
                {
                    nextBurst[w] = t + 0.25;
                    continue;
                }
                bool hit = weaponRng[w].NextDouble() < bestP;
                Result.Bursts++;
                Log(t, BattleEventType.Burst, gun.Id, best.P.Id, hit);
                if (hit)
                {
                    best.Alive = false;
                    best.Flying = false;
                    Result.ShotDownAt[best.P.Id] = t;
                    Result.ShotDownBy[best.P.Id] = gun.Id;
                    Log(t, BattleEventType.ShotDown, gun.Id, best.P.Id, true);
                }
                nextBurst[w] = t + gun.BurstPeriod;
            }
        }

        bool RadarTrack(DroneState d, double t)
        {
            for (int i = 0; i < enemy.Count; i++)
            {
                EnemyAsset r = enemy[i];
                if (r.RadarRange <= 0 || !r.AliveAt(t)) continue;
                double rh = TerrainModel.Ground(r.X, r.Z) + 5;
                double dx = d.X - r.X, dz = d.Z - r.Z, dh = d.H - rh;
                if (Math.Sqrt(dx * dx + dz * dz + dh * dh) > r.RadarRange * d.P.Signature) continue;
                if (TerrainModel.LineOfSight(r.X, r.Z, rh, d.X, d.Z, d.H)) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ radio coverage

        void UpdateLinks(double t)
        {
            for (int i = 0; i < drones.Count; i++)
            {
                DroneState d = drones[i];
                d.Linked = d.Alive && Reaches(d.X, d.Z, d.H, 0, 0, gcsH, s.DirectRange);
            }
            for (int r = 0; r < drones.Count; r++)
            {
                DroneState relay = drones[r];
                if (relay.P.Type != DroneType.Relay || !relay.Alive || t < relay.P.OnStation) continue;
                if (!Reaches(relay.X, relay.Z, relay.H, 0, 0, gcsH, s.BackhaulRange)) continue;
                relay.Linked = true;
                for (int i = 0; i < drones.Count; i++)
                {
                    DroneState d = drones[i];
                    if (d.Linked || !d.Alive || d == relay) continue;
                    if (Reaches(d.X, d.Z, d.H, relay.X, relay.Z, relay.H, s.RelayRange)) d.Linked = true;
                }
            }
        }

        static bool Reaches(double x0, double z0, double h0, double x1, double z1, double h1, double range)
        {
            double dx = x1 - x0, dz = z1 - z0, dh = h1 - h0;
            if (dx * dx + dz * dz + dh * dh > range * range) return false;
            return TerrainModel.LineOfSight(x0, z0, h0, x1, z1, h1);
        }

        // ------------------------------------------------------------------ what the channel schedule tells us

        public void OnComplete(ChannelRequest r, double t)
        {
            Sortie so;
            if (r.Kind == RequestKind.DropClearance && !r.DeadlineMissed && sortieByRequest.TryGetValue(r.Id, out so))
                deliveriesDue.Add(new KeyValuePair<double, int>(Math.Max(t, so.Arrive) + 3.0, sortieDrone[r.Id]));
        }

        public void OnMiss(ChannelRequest r, double t)
        {
            DroneState d;
            if (!r.LosesDroneOnMiss || !byId.TryGetValue(r.DroneId, out d) || !d.Alive) return;
            // the drone did not get what it needed in time: it aborts (link lost) and is out of the mission
            d.Alive = false;
            d.Flying = false;
            Result.LinkLostAt[d.P.Id] = t;
            Log(t, BattleEventType.LinkLost, -1, d.P.Id, false);
        }

        public BattleResult Finish()
        {
            for (int i = 0; i < enemy.Count; i++)
            {
                EnemyAsset a = enemy[i];
                bool dead = !double.IsInfinity(a.DestroyedAt);
                Result.EnemyValueTotal += a.Value;
                if (dead) Result.EnemyValueDestroyed += a.Value;
                if (a.Threat > 0 && a.Targetable)
                {
                    Result.ThreatsTotal++;
                    if (dead) Result.ThreatsDestroyed++;
                }
            }
            for (int i = 0; i < drones.Count; i++)
            {
                DronePlan p = drones[i].P;
                bool shot = Result.ShotDownAt.ContainsKey(p.Id);
                if (shot)
                {
                    if (p.Decoy != DecoyRole.None) Result.DecoysShotDown++; else Result.ShotDown++;
                    if (p.Type == DroneType.Kamikaze) Result.StrikersShotDown++;
                }
                if (shot || Result.LinkLostAt.ContainsKey(p.Id)) Result.OwnValueLost += p.Value;
            }
            return Result;
        }

        void Log(double t, BattleEventType type, int asset, int drone, bool hit)
        {
            BattleEvent e = new BattleEvent();
            e.Time = t; e.Type = type; e.AssetId = asset; e.DroneId = drone; e.Hit = hit;
            Result.Events.Add(e);
        }
    }

    // =========================================================================================================

    public struct StrikeOrder
    {
        public int AssetId, Wave;
    }

    /// <summary>Shares the Kamikaze drones out over the enemy assets according to the strike plan.</summary>
    public static class StrikePlanner
    {
        /// <summary>Hits planned on an asset: one where a hit is almost surely enough, two on hard targets.</summary>
        public static int HitsPlanned(EnemyAsset a) { return a.KillProb >= 0.8 ? 1 : 2; }

        public static List<StrikeOrder> Assign(List<EnemyAsset> enemy, int strikers, StrikePlanKind kind)
        {
            List<EnemyAsset> byValue = new List<EnemyAsset>(), byThreat = new List<EnemyAsset>();
            for (int i = 0; i < enemy.Count; i++)
            {
                EnemyAsset a = enemy[i];
                if (!a.Targetable || a.KillProb <= 0) continue;
                byValue.Add(a);
                if (a.Threat > 0) byThreat.Add(a);
            }
            byValue.Sort(delegate (EnemyAsset a, EnemyAsset b)
            {
                int c = b.Value.CompareTo(a.Value);
                return c != 0 ? c : a.Id.CompareTo(b.Id);
            });
            byThreat.Sort(delegate (EnemyAsset a, EnemyAsset b)
            {
                int c = b.Threat.CompareTo(a.Threat);
                if (c == 0) c = b.Value.CompareTo(a.Value);
                return c != 0 ? c : a.Id.CompareTo(b.Id);
            });

            List<StrikeOrder> orders = new List<StrikeOrder>();
            HashSet<int> used = new HashSet<int>();
            if (kind == StrikePlanKind.ThreatFirst)
            {
                // the leading wave takes out what is most dangerous to drones; lesser threats follow with the rest
                for (int i = 0; i < byThreat.Count; i++) Add(orders, used, byThreat[i], byThreat[i].Threat >= 0.5 ? 0 : 1, strikers);
            }
            else if (kind == StrikePlanKind.Balanced)
            {
                for (int i = 0; i < byThreat.Count; i++)
                    if (byThreat[i].Threat >= 0.8) Add(orders, used, byThreat[i], 0, strikers);
            }
            for (int i = 0; i < byValue.Count; i++)
                if (!used.Contains(byValue[i].Id)) Add(orders, used, byValue[i], 1, strikers);
            // drones left over: one more on each asset, most valuable first
            for (int i = 0; orders.Count < strikers && byValue.Count > 0; i++)
            {
                StrikeOrder o = new StrikeOrder();
                o.AssetId = byValue[i % byValue.Count].Id;
                o.Wave = 1;
                orders.Add(o);
            }
            return orders;
        }

        static void Add(List<StrikeOrder> orders, HashSet<int> used, EnemyAsset a, int wave, int strikers)
        {
            used.Add(a.Id);
            for (int h = 0; h < HitsPlanned(a) && orders.Count < strikers; h++)
            {
                StrikeOrder o = new StrikeOrder();
                o.AssetId = a.Id;
                o.Wave = wave;
                orders.Add(o);
            }
        }
    }

    /// <summary>
    /// Where the relays hover. "Planned" picks the stations one by one: each new relay goes where it adds the
    /// most coverage of the places the mission needs a link (Recon orbits, the Kamikaze approach, the outpost's
    /// drop zone behind its hill), discounted by the risk from the suspected enemy air defence, and it must
    /// itself reach the ground station. The demand does not depend on the seed, so the result is cached.
    /// </summary>
    public static class RelayPlanner
    {
        struct Demand
        {
            public double X, Z, H, W;
        }

        static readonly Dictionary<string, Waypoint[]> cache = new Dictionary<string, Waypoint[]>();

        /// <summary>Stations as (x, z, height above ground); T is unused.</summary>
        public static Waypoint[] Stations(RelayPlacement mode, int count, BattleSetup ranges)
        {
            string key = TerrainModel.MapKey + ":" + mode + ":" + count + ":" + ranges.DirectRange + ":" + ranges.RelayRange + ":" + ranges.BackhaulRange;
            Waypoint[] st;
            lock (cache)
            {
                if (cache.TryGetValue(key, out st)) return st;
            }
            st = mode == RelayPlacement.NearGcs ? Ring(count) : Plan(count, ranges);
            lock (cache) cache[key] = st;
            return st;
        }

        static Waypoint[] Ring(int count)
        {
            Waypoint[] st = new Waypoint[count];
            for (int i = 0; i < count; i++)
            {
                double a = (90 + i * 360.0 / Math.Max(1, count)) * Math.PI / 180.0;
                st[i] = new Waypoint(0, Math.Cos(a) * 120, Math.Sin(a) * 120, 100);
            }
            return st;
        }

        static List<Demand> MissionDemand()
        {
            List<Demand> l = new List<Demand>();
            double tx = TerrainModel.TargetX, tz = TerrainModel.TargetZ, tg = TerrainModel.Ground(tx, tz);
            // Recon orbits around the target
            for (int ring = 0; ring < 3; ring++)
            {
                double radius = 300 + 60 * ring, height = 260 + 40 * ring;
                for (int k = 0; k < 16; k++)
                {
                    double a = k * Math.PI / 8;
                    AddPoint(l, tx + Math.Cos(a) * radius, tz - 60 + Math.Sin(a) * radius, tg + height, 1.0, true);
                }
            }
            // Kamikaze approach: the last updates before lock-on are sent 150 to 260 m short of the target
            for (int k = 0; k < 9; k++)
            {
                double b = (135 + k * 11.25) * Math.PI / 180.0;
                foreach (double r in new[] { 150.0, 260.0 })
                    AddPoint(l, tx + Math.Sin(b) * r, tz + Math.Cos(b) * r, 45, 2.0, false);
            }
            // the outpost: Logistics drones hover low over the drop zone, and fly in over Hill 45
            AddPoint(l, Battlefield.DropX, Battlefield.DropZ, 12, 12.0, false);
            AddPoint(l, Battlefield.DropX + 60, Battlefield.DropZ - 60, 30, 3.0, false);
            return l;
        }

        static void AddPoint(List<Demand> l, double x, double z, double h, double w, bool absolute)
        {
            Demand d = new Demand();
            d.X = x; d.Z = z; d.W = w;
            d.H = absolute ? h : TerrainModel.Ground(x, z) + h;
            l.Add(d);
        }

        static Waypoint[] Plan(int count, BattleSetup ranges)
        {
            List<Demand> demand = MissionDemand();
            double gcsH = TerrainModel.Ground(0, 0) + Battlefield.GcsMastHeight;
            double tx = TerrainModel.TargetX, tz = TerrainModel.TargetZ, th = TerrainModel.Ground(tx, tz) + 3;
            bool[] covered = new bool[demand.Count];
            for (int i = 0; i < demand.Count; i++)
                covered[i] = InRange(demand[i].X, demand[i].Z, demand[i].H, 0, 0, gcsH, ranges.DirectRange);

            // candidate stations: a grid over the mission area at two heights
            List<Waypoint> cand = new List<Waypoint>();
            List<double> risk = new List<double>();
            List<List<int>> covers = new List<List<int>>();
            foreach (double agl in new[] { 110.0, 170.0 })
            {
                for (double z = -100; z <= 950; z += 50)
                {
                    for (double x = -700; x <= 700; x += 50)
                    {
                        double h = TerrainModel.Ground(x, z) + agl;
                        if (!InRange(x, z, h, 0, 0, gcsH, ranges.BackhaulRange)) continue;
                        double dx = x - tx, dz = z - tz, dh = h - th;
                        double r = Math.Sqrt(dx * dx + dz * dz + dh * dh);
                        if (r < 420) continue;      // never inside the enemy's close defences
                        double pk = 0;
                        if (r < 900 && TerrainModel.LineOfSight(tx, tz, th, x, z, h)) pk = 0.08 * (1 - r / 900) * (1 - r / 900);
                        List<int> c = new List<int>();
                        for (int i = 0; i < demand.Count; i++)
                            if (InRange(demand[i].X, demand[i].Z, demand[i].H, x, z, h, ranges.RelayRange)) c.Add(i);
                        if (c.Count == 0) continue;
                        cand.Add(new Waypoint(0, x, z, agl));
                        risk.Add(pk);
                        covers.Add(c);
                    }
                }
            }

            Waypoint[] st = new Waypoint[count];
            for (int n = 0; n < count; n++)
            {
                int best = -1;
                double bestGain = -1;
                for (int c = 0; c < cand.Count; c++)
                {
                    double gain = 0;
                    List<int> cv = covers[c];
                    for (int i = 0; i < cv.Count; i++) gain += demand[cv[i]].W * (covered[cv[i]] ? 0.12 : 1.0);
                    gain *= 1 - Math.Min(0.9, 30 * risk[c]);
                    if (gain > bestGain + 1e-9)
                    {
                        bestGain = gain; best = c;
                    }
                }
                if (best < 0)
                {
                    st[n] = new Waypoint(0, 0, 120, 100);
                    continue;
                }
                st[n] = cand[best];
                for (int i = 0; i < covers[best].Count; i++) covered[covers[best][i]] = true;
                // a second relay on the same spot adds nothing
                covers[best] = new List<int>();
            }
            return st;
        }

        static bool InRange(double x0, double z0, double h0, double x1, double z1, double h1, double range)
        {
            double dx = x1 - x0, dz = z1 - z0, dh = h1 - h0;
            if (dx * dx + dz * dz + dh * dh > range * range) return false;
            return TerrainModel.LineOfSight(x0, z0, h0, x1, z1, h1);
        }
    }
}
