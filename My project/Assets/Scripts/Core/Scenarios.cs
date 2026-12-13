using System;
using System.Collections.Generic;

namespace Patr.Core
{
    public sealed class SyncStrikeParams
    {
        public int Channels = 4;            // M
        public int Strikers = 8;            // k drones that must arrive in the same window
        public int Recons = 6;              // recon drones uploading image sets
        public int Background = 10;         // only when Battle is false: relay/logistics drones sending telemetry
        public bool RequireApproval = true; // optional human approval step before the final phase
        public double JamStart = -1;        // < 0 means no jamming
        public double JamEnd = -1;
        public int JamChannelsLost = 0;

        // Recon-gated strike (project document): the Recon drones upload image sets, the server's detector
        // scores each one, and only when the fused confidence reaches ConfirmThreshold are the Kamikaze
        // drones given the target. They then all arrive StrikeTransit seconds later.
        public bool ReconGated = true;
        public double ConfirmThreshold = 0.95;
        public double StrikeTransit = 60;   // s, from confirmation to the common arrival
        public double ReconHorizon = 240;   // s, target not confirmed by then = strike aborted
        public double ReconPeriod = 15;     // s between image sets of one Recon drone
        public ReconCamera Camera = new ReconCamera();

        // Fixed timeline, used only when ReconGated is false (the original scenario).
        public double ArrivalTime = 120;

        // The fight around the schedule (see Battle): flight plans for every drone, radio coverage through
        // relays, an enemy that shoots back, decoys, supply runs to the friendly outpost.
        public bool Battle = true;
        public int Relays = 3;
        public int Logistics = 4;
        public int Decoys = 4;              // half fly with the Recon drones, half lead the Kamikaze wave
        public EnemyDoctrine Doctrine = EnemyDoctrine.ThreatFirst;
        public StrikePlanKind StrikePlan = StrikePlanKind.Balanced;
        public RelayPlacement RelayPlacement = RelayPlacement.Planned;
        public double SeadLead = 25;        // s, the leading (threat suppression) wave arrives this much earlier
        public double AssessTime = 45;      // s the mission goes on after the strike (damage assessment, supply runs)
    }

    /// <summary>
    /// Scenario generators: the channel traffic (who needs a channel, for how long, by when), which is what
    /// the scheduling strategies compete on, and the flight plan of every drone.
    /// Every drone has its own random stream and its requests have stable ids, so the recon/background
    /// traffic before the strike is identical whether or not the strike is included (needed by Missions).
    /// </summary>
    public static class Scenarios
    {
        const int ReconIdBase = 100000, BackgroundIdBase = 200000, StrikeIdBase = 300000;
        public const int FirstDecoyId = 70;
        const double RelaySpeed = 15, RelayHeadStart = 45;

        /// <summary>Original Time-on-Target scenario with a fixed arrival time (no recon gating).</summary>
        public static Scenario SynchronizedArrival(SyncStrikeParams p, int seed)
        {
            return TimeOnTarget(p, seed, p.ArrivalTime, false);
        }

        /// <summary>Time on Target with the timeline of p (recon-gated when p.ReconGated).</summary>
        public static Scenario TimeOnTarget(SyncStrikeParams p, int seed, double arrival)
        {
            return TimeOnTarget(p, seed, arrival, p.ReconGated);
        }

        /// <summary>
        /// Time on Target: k drones start from different places but share one arrival time.
        /// arrival = NaN builds only the recon phase (Recon + background traffic, no strike).
        /// The Kamikaze drones wait on the ground until they receive the confirmed target (first request), then
        /// fly; their requests pile up right after confirmation and before lock-on, while recon uploads and
        /// telemetry keep loading the channels. Mission succeeds when at least half of the k drones get
        /// every request through on time and (with the battle) reach their target.
        /// </summary>
        public static Scenario TimeOnTarget(SyncStrikeParams p, int seed, double arrival, bool gated)
        {
            bool strike = !double.IsNaN(arrival) && !double.IsInfinity(arrival);
            Scenario sc = new Scenario();
            sc.Name = (gated ? "ToT-ReconGated" : "TimeOnTarget") + (p.JamChannelsLost > 0 ? "+Jamming" : "");
            sc.Channels = p.Channels;
            sc.Camera = p.Camera;
            double horizon = strike ? arrival + 10 : p.ReconHorizon;
            sc.Duration = strike ? arrival + (p.Battle ? p.AssessTime : 30) : p.ReconHorizon;

            BattleSetup b = null;
            if (p.Battle)
            {
                b = new BattleSetup();
                b.Seed = seed;
                b.Enemy = Battlefield.Enemy();
                b.Doctrine = p.Doctrine;
                b.StrikePlan = p.StrikePlan;
                b.RelayPlacement = p.RelayPlacement;
                sc.Battle = b;
            }

            Mission m = new Mission();
            m.Id = 0;
            m.Name = "Synchronized arrival";
            m.MinDronesSucceeding = (p.Strikers + 1) / 2;
            sc.Missions.Add(m);
            for (int i = 0; i < p.Strikers; i++) m.DroneIds.Add(100 + i);

            // ---- Recon drones: fly to their orbit, then upload an image set every ReconPeriod.
            // Late images still have some value (soft deadline).
            for (int j = 0; j < p.Recons; j++)
            {
                int drone = 10 + j;
                Random rng = new Random(Mix(seed, drone));
                ReconOrbit o = new ReconOrbit();
                o.DroneId = drone;
                o.Radius = 300 + 60 * (j % 3);
                o.Height = 260 + 40 * (j % 3);
                o.SpeedMps = 18;
                o.CenterOffsetZ = -60;
                o.Phase = rng.NextDouble() * Math.PI * 2;
                o.StartX = Uniform(rng, -40, 40);
                o.StartZ = -700 + Uniform(rng, -40, 40);               // launched next to the GCS
                o.OnStation = 30 + 7 * j + Uniform(rng, 0, 6);
                sc.ReconOrbits.Add(o);

                int k = 0;
                for (double t = o.OnStation + Uniform(rng, 0, 4); t < horizon; t += p.ReconPeriod)
                {
                    ChannelRequest up = Make(ReconIdBase + drone * 1000 + k++, drone, DroneType.Recon, RequestKind.ImageUpload,
                        t, Uniform(rng, 3.5, 5.0), t + 25, DeadlineClass.Soft, false, -1);
                    up.Weight = 300;
                    sc.Requests.Add(up);
                }
                if (b != null) Plan(b, drone, DroneType.Recon).Orbit = o;
            }

            if (b == null)
            {
                // ---- relay / logistics telemetry: short, frequent, delay tolerant
                for (int bg = 0; bg < p.Background; bg++)
                    Telemetry(sc, seed, 50 + bg, bg % 2 == 0 ? DroneType.Relay : DroneType.Logistics, horizon);
            }
            else
            {
                BuildSupport(sc, p, seed, horizon);
            }

            // ---- the k drones of the synchronized arrival
            if (strike)
            {
                sc.StrikeArrival = arrival;
                sc.StrikeLaunch = gated ? arrival - p.StrikeTransit : 0;
                List<StrikeOrder> orders = b != null ? StrikePlanner.Assign(b.Enemy, p.Strikers, p.StrikePlan) : null;
                double firstArrival = arrival;
                for (int i = 0; i < p.Strikers; i++)
                {
                    int drone = 100 + i;
                    Random rng = new Random(Mix(seed, drone));
                    int id = StrikeIdBase + drone * 10;
                    // drones of the leading wave (threat suppression) arrive SeadLead seconds before the rest
                    double arr = orders != null && orders[i].Wave == 0 ? arrival - p.SeadLead : arrival;
                    if (arr < firstArrival) firstArrival = arr;
                    EnemyAsset asset = orders != null ? b.Enemy[orders[i].AssetId] : null;
                    double weight = asset != null ? asset.Value * asset.KillProb + 600 * asset.Threat : 100;

                    // 1. receive the confirmed target position from the server
                    double r1 = gated ? sc.StrikeLaunch + Uniform(rng, 0.3, 2.5) : arr - Uniform(rng, 35, 55);
                    sc.Requests.Add(Weighted(Make(id++, drone, DroneType.Kamikaze, RequestKind.TargetUpdate,
                        r1, 2.0, r1 + 12, DeadlineClass.Firm, true, 0), weight));

                    // 2. optional human approval before the final phase
                    if (p.RequireApproval)
                    {
                        double r2 = arr - Uniform(rng, 22, 28);
                        sc.Requests.Add(Weighted(Make(id++, drone, DroneType.Kamikaze, RequestKind.Approval,
                            r2, 3.0, arr - 12, DeadlineClass.Firm, true, 0), weight));
                    }

                    // 3. last target update before lock-on (mission critical); afterwards fire-and-forget
                    double r3 = arr - Uniform(rng, 14, 18);
                    ChannelRequest last = Make(id++, drone, DroneType.Kamikaze, RequestKind.TargetUpdate,
                        r3, 2.5, arr - 6, DeadlineClass.Hard, true, 0);
                    last.CriticalFrom = r3;
                    sc.Requests.Add(Weighted(last, weight));

                    if (b != null)
                    {
                        Random geo = new Random(Mix(seed, drone) ^ 0x2545F491);
                        DronePlan k = Plan(b, drone, DroneType.Kamikaze);
                        LaunchSite(geo, k);
                        k.Launch = sc.StrikeLaunch;
                        k.Arrival = arr;
                        k.Wave = orders[i].Wave;
                        k.TargetAsset = asset.Id;
                        k.AimX = asset.X + Uniform(geo, -1.2, 1.2);
                        k.AimZ = asset.Z + Uniform(geo, -1.2, 1.2);
                        k.CruiseAgl = Uniform(geo, 38, 55);
                    }
                }

                if (b != null)
                {
                    // decoys that lead the wave: same launch, a few seconds ahead, to draw the first fire
                    int screen = p.Decoys / 2;
                    for (int j = 0; j < p.Decoys - screen; j++)
                    {
                        int drone = FirstDecoyId + screen + j;
                        Random geo = new Random(Mix(seed, drone) ^ 0x2545F491);
                        DronePlan d = Plan(b, drone, DroneType.Decoy);
                        d.Decoy = DecoyRole.Assault;
                        d.LooksLike = DroneType.Kamikaze;
                        LaunchSite(geo, d);
                        d.Launch = sc.StrikeLaunch;
                        d.Arrival = firstArrival - 6;
                        d.AimX = TerrainModel.TargetX + Uniform(geo, -30, 30);
                        d.AimZ = TerrainModel.TargetZ + Uniform(geo, -30, 30);
                        d.AimAgl = 12;
                        d.CruiseAgl = Uniform(geo, 55, 70);
                    }
                    // the outpost's mortar supports the strike while it has ammunition
                    b.MortarStart = firstArrival - 22;
                    b.MortarEnd = arrival + 6;
                }
            }

            if (p.JamChannelsLost > 0 && p.JamEnd > p.JamStart)
            {
                JamWindow jam = new JamWindow();
                jam.Start = p.JamStart;
                jam.End = p.JamEnd;
                jam.ChannelsLost = p.JamChannelsLost;
                sc.Jams.Add(jam);
            }
            return sc;
        }

        /// <summary>Relays on their stations, Logistics drones on supply runs, decoys flying with the Recon drones.</summary>
        static void BuildSupport(Scenario sc, SyncStrikeParams p, int seed, double horizon)
        {
            BattleSetup b = sc.Battle;

            // ---- relays: fly out to their station and hold it; telemetry over the channels
            Waypoint[] stations = RelayPlanner.Stations(p.RelayPlacement, p.Relays, b);
            for (int j = 0; j < p.Relays; j++)
            {
                int drone = 50 + 2 * j;
                Telemetry(sc, seed, drone, DroneType.Relay, horizon);
                DronePlan r = Plan(b, drone, DroneType.Relay);
                double px = -8 + 5 * j, pz = 9;
                Waypoint st = stations[j];
                double dist = Math.Sqrt((st.X - px) * (st.X - px) + (st.Z - pz) * (st.Z - pz));
                // Relays are the first to take off: when the mission clock starts they are already on their way
                // (up to RelayHeadStart seconds of flight), so the far stations are manned before the Recon
                // drones need them.
                double total = dist / RelaySpeed;
                if (total < 12)
                {
                    r.OnStation = 8;
                    r.Path = new[] { new Waypoint(0, px, pz, 0.6), new Waypoint(4, px, pz, 30), new Waypoint(8, st.X, st.Z, st.Agl) };
                }
                else
                {
                    double remaining = Math.Max(12, total - RelayHeadStart);
                    double f = 1 - remaining / total;
                    r.OnStation = remaining;
                    r.Path = new[]
                    {
                        new Waypoint(0, px + (st.X - px) * f, pz + (st.Z - pz) * f, 30 + (st.Agl - 30) * Math.Min(1, f * 3)),
                        new Waypoint(remaining, st.X, st.Z, st.Agl)
                    };
                }
            }

            // ---- logistics: supply runs from the GCS pad to the outpost's drop zone. Over the drop zone the
            // drone needs a short "drop clearance" over a channel; without it in time it flies back loaded.
            for (int j = 0; j < p.Logistics; j++)
            {
                int drone = 51 + 2 * j;
                Telemetry(sc, seed, drone, DroneType.Logistics, horizon);
                DronePlan l = Plan(b, drone, DroneType.Logistics);
                l.Sorties = new List<Sortie>();
                double px = Battlefield.PadX + 3.5 * j, pz = Battlefield.PadZ;
                double dx = Battlefield.DropX + 5 * (j - (p.Logistics - 1) * 0.5), dz = Battlefield.DropZ + ((j & 1) == 0 ? -3 : 3);
                double fly = Math.Sqrt((dx - px) * (dx - px) + (dz - pz) * (dz - pz)) / 16.0;
                List<Waypoint> path = new List<Waypoint>();
                path.Add(new Waypoint(0, px, pz, 0));
                double depart = 6 + 13 * j;
                for (int k = 0; depart + fly + 20 < horizon; k++)
                {
                    Sortie so = new Sortie();
                    so.Index = k;
                    so.Depart = depart;
                    so.Arrive = depart + 5 + fly + 4;
                    so.Leave = so.Arrive + 14;
                    so.Back = so.Leave + 4 + fly + 5;
                    so.ClearanceRequestId = BackgroundIdBase + drone * 1000 + 500 + k;
                    l.Sorties.Add(so);
                    path.Add(new Waypoint(depart, px, pz, 0));
                    path.Add(new Waypoint(depart + 5, px, pz, 35));
                    path.Add(new Waypoint(so.Arrive - 4, dx, dz, 35));
                    path.Add(new Waypoint(so.Arrive, dx, dz, 12));
                    path.Add(new Waypoint(so.Leave, dx, dz, 12));
                    path.Add(new Waypoint(so.Leave + 4, dx, dz, 35));
                    path.Add(new Waypoint(so.Back - 5, px, pz, 35));
                    path.Add(new Waypoint(so.Back, px, pz, 0));
                    ChannelRequest c = Make(so.ClearanceRequestId, drone, DroneType.Logistics, RequestKind.DropClearance,
                        so.Arrive - 2, 1.5, so.Leave - 4, DeadlineClass.Firm, false, -1);
                    c.Weight = 60;
                    sc.Requests.Add(c);
                    depart = so.Back + 16;
                }
                l.Path = path.ToArray();
            }

            // ---- decoys that fly with the Recon drones: lower and closer in, they look like the better target
            int screen = p.Decoys / 2;
            for (int j = 0; j < screen; j++)
            {
                int drone = FirstDecoyId + j;
                Random geo = new Random(Mix(seed, drone) ^ 0x2545F491);
                ReconOrbit o = new ReconOrbit();
                o.DroneId = drone;
                o.Radius = 250 + 40 * j;
                o.Height = 200 + 25 * j;
                o.SpeedMps = 20;
                o.CenterOffsetZ = -60;
                o.Phase = geo.NextDouble() * Math.PI * 2;
                o.StartX = Uniform(geo, -40, 40);
                o.StartZ = -700 + Uniform(geo, -40, 40);
                o.OnStation = 26 + 6 * j + Uniform(geo, 0, 4);
                DronePlan d = Plan(b, drone, DroneType.Decoy);
                d.Decoy = DecoyRole.Screen;
                d.LooksLike = DroneType.Recon;
                d.Orbit = o;
            }
        }

        static void Telemetry(Scenario sc, int seed, int drone, DroneType type, double horizon)
        {
            Random rng = new Random(Mix(seed, drone));
            const double period = 5;
            int k = 0;
            for (double t = Uniform(rng, 0, period); t < horizon; t += period)
            {
                sc.Requests.Add(Make(BackgroundIdBase + drone * 1000 + k++, drone, type, RequestKind.Telemetry,
                    t, 0.4, t + 4, DeadlineClass.Soft, false, -1));
            }
        }

        /// <summary>Launch sites of the strike drones: spread around the ground station, within its direct radio range.</summary>
        static void LaunchSite(Random geo, DronePlan d)
        {
            d.StartX = Uniform(geo, -330, 330);
            d.StartZ = Uniform(geo, -100, 200);
            if (Math.Abs(d.StartX) < 45 && Math.Abs(d.StartZ) < 45) d.StartX += d.StartX < 0 ? -70 : 70;   // not on the GCS pad
        }

        static DronePlan Plan(BattleSetup b, int drone, DroneType type)
        {
            DronePlan d = new DronePlan();
            d.Id = drone;
            d.Type = type;
            d.LooksLike = type;
            d.Value = BattleSetup.TypeValue(type);
            switch (type)
            {
                case DroneType.Recon: d.Size = 0.7; d.Signature = 0.8; break;
                case DroneType.Kamikaze: d.Size = 0.6; d.Signature = 1.0; break;
                case DroneType.Logistics: d.Size = 1.3; d.Signature = 1.3; break;
                case DroneType.Decoy: d.Size = 0.5; d.Signature = 1.6; break;   // small airframe, big radar reflector
                default: d.Size = 1.0; d.Signature = 1.0; break;
            }
            b.Drones.Add(d);
            return d;
        }

        static ChannelRequest Weighted(ChannelRequest r, double weight)
        {
            r.Weight = weight;
            return r;
        }

        static int Mix(int seed, int drone)
        {
            unchecked { return seed * 7919 + drone * 104729 + 17; }
        }

        static double Uniform(Random rng, double lo, double hi) { return lo + rng.NextDouble() * (hi - lo); }

        static ChannelRequest Make(int id, int drone, DroneType type, RequestKind kind,
            double release, double duration, double deadline, DeadlineClass cls, bool losesDrone, int missionId)
        {
            ChannelRequest r = new ChannelRequest();
            r.Id = id;
            r.DroneId = drone;
            r.DroneType = type;
            r.Kind = kind;
            r.ReleaseTime = release;
            r.Duration = duration;
            r.Deadline = deadline;
            r.DeadlineClass = cls;
            r.LosesDroneOnMiss = losesDrone;
            r.MissionId = missionId;
            return r;
        }
    }
}
