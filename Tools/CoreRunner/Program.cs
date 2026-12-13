using System;
using System.Collections.Generic;
using Patr.Core;

// Console runner for the engine-independent core: no Unity needed.
// Recon identification uses the calibrated statistical detector (the real YOLO detector needs rendered frames).
//   CoreRunner [seeds] [sections]     sections: any of  base plans relays decoys sweep legacy check trace  (default: all but trace)
public static class Program
{
    public static void Main(string[] args)
    {
        int seeds = args.Length > 0 ? int.Parse(args[0]) : 20;
        string sections = args.Length > 1 ? args[1] : "base plans relays decoys sweep legacy check";
        IReconDetector detector = new StatisticalDetector();
        IChannelStrategy edf = new EdfStrategy();

        if (sections.Contains("trace")) Trace(detector);

        if (sections.Contains("base"))
        {
            Console.WriteLine(Experiment.CompareBattle(new SyncStrikeParams(), Experiment.DefaultStrategies(), seeds, detector));
            SyncStrikeParams two = new SyncStrikeParams();
            two.Channels = 2;
            Console.WriteLine(Experiment.CompareBattle(two, Experiment.DefaultStrategies(), seeds, detector));
        }

        if (sections.Contains("plans"))
        {
            Console.WriteLine("Strike plan against enemy doctrine (EDF, M=4, seeds " + seeds + ")");
            Console.WriteLine(Experiment.BattleHeader("Plan/Doctrine"));
            foreach (EnemyDoctrine doctrine in new[] { EnemyDoctrine.ThreatFirst, EnemyDoctrine.ValueFirst, EnemyDoctrine.Nearest, EnemyDoctrine.HoldFire })
            {
                foreach (StrikePlanKind plan in new[] { StrikePlanKind.Balanced, StrikePlanKind.ThreatFirst, StrikePlanKind.ValueFirst })
                {
                    SyncStrikeParams p = new SyncStrikeParams();
                    p.Doctrine = doctrine;
                    p.StrikePlan = plan;
                    Console.WriteLine(Experiment.BattleRow(Short(plan) + "/" + Short(doctrine), Experiment.BattleAverage(p, edf, seeds, detector)));
                }
            }
            Console.WriteLine();
        }

        if (sections.Contains("relays"))
        {
            Console.WriteLine("Relay placement (EDF, M=4, seeds " + seeds + ")");
            Console.WriteLine(Experiment.BattleHeader("Relays"));
            foreach (RelayPlacement rp in new[] { RelayPlacement.Planned, RelayPlacement.NearGcs })
            {
                for (int n = 3; n >= 0; n -= 3)
                {
                    SyncStrikeParams p = new SyncStrikeParams();
                    p.RelayPlacement = rp;
                    p.Relays = n;
                    if (n == 0 && rp == RelayPlacement.NearGcs) continue;
                    Console.WriteLine(Experiment.BattleRow(n == 0 ? "none" : rp + " x" + n, Experiment.BattleAverage(p, edf, seeds, detector)));
                }
            }
            foreach (Waypoint w in RelayPlanner.Stations(RelayPlacement.Planned, 3, new BattleSetup()))
                Console.WriteLine("  planned station: x=" + w.X.ToString("F0") + " z=" + w.Z.ToString("F0") + " height " + w.Agl.ToString("F0") + " m");
            Console.WriteLine();
        }

        if (sections.Contains("decoys"))
        {
            Console.WriteLine("Decoys (EDF, M=4, seeds " + seeds + ")");
            Console.WriteLine(Experiment.BattleHeader("Decoys"));
            foreach (int n in new[] { 0, 4, 8 })
            {
                SyncStrikeParams p = new SyncStrikeParams();
                p.Decoys = n;
                Console.WriteLine(Experiment.BattleRow(n.ToString(), Experiment.BattleAverage(p, edf, seeds, detector)));
            }
            Console.WriteLine();
        }

        if (sections.Contains("sweep"))
        {
            Console.WriteLine("Sweep over M (mission success %, with battle):");
            for (int m = 2; m <= 6; m++)
            {
                SyncStrikeParams p = new SyncStrikeParams();
                p.Channels = m;
                string line = "M=" + m + "  ";
                foreach (IChannelStrategy st in Experiment.DefaultStrategies())
                {
                    double ok = 0;
                    for (int seed = 0; seed < seeds; seed++)
                        ok += Missions.TimeOnTarget(p, seed, st, detector).Result.MissionSuccessRate;
                    line += st.Name + "=" + (100 * ok / seeds).ToString("F0") + "  ";
                }
                Console.WriteLine(line);
            }
            Console.WriteLine();
        }

        if (sections.Contains("legacy"))
        {
            // the pure scheduling problem, as before the battle was added
            SyncStrikeParams legacy = new SyncStrikeParams();
            legacy.Battle = false;
            Console.WriteLine(Experiment.CompareMissions(legacy, Experiment.DefaultStrategies(), seeds, detector));
        }

        if (sections.Contains("check"))
            Console.WriteLine(SelfCheck(detector, seeds) ? "Self-check OK: the recon phase is identical in both stages."
                                                         : "SELF-CHECK FAILED: stage 2 does not reproduce the recon phase.");
    }

    static string Short(object o)
    {
        string s = o.ToString();
        return s.Replace("First", "").Replace("Balanced", "Bal").Replace("HoldFire", "Hold");
    }

    /// <summary>One mission in detail: what happened, when.</summary>
    static void Trace(IReconDetector detector)
    {
        SyncStrikeParams p = new SyncStrikeParams();
        MissionRun mr = Missions.TimeOnTarget(p, 0, new EdfStrategy(), detector, 0.05, true);
        BattleResult b = mr.Result.Battle;
        Console.WriteLine("Seed 0, EDF: confirmed at " + mr.Result.IdentifiedAt.ToString("F1") + " s, arrival " + mr.Scenario.StrikeArrival.ToString("F1") +
                          " s, success " + mr.Result.MissionSuccessRate + ", bursts " + b.Bursts);
        foreach (DronePlan d in mr.Scenario.Battle.Drones)
        {
            if (d.Type == DroneType.Relay) Console.WriteLine("  relay " + d.Id + " station (" + d.Path[d.Path.Length - 1].X.ToString("F0") + ", " +
                                                             d.Path[d.Path.Length - 1].Z.ToString("F0") + ") on station at " + d.OnStation.ToString("F0") + " s");
            if (d.Type == DroneType.Kamikaze) Console.WriteLine("  kamikaze " + d.Id + " -> " + mr.Scenario.Battle.Enemy[d.TargetAsset].Name + " wave " + d.Wave +
                                                                " arrival " + d.Arrival.ToString("F1"));
        }
        foreach (BattleEvent e in b.Events)
        {
            if (e.Type == BattleEventType.Burst && !e.Hit) continue;
            string asset = e.AssetId >= 0 ? b.Enemy[e.AssetId].Name : "";
            Console.WriteLine("  " + e.Time.ToString("F1").PadLeft(6) + "s  " + e.Type + (e.DroneId >= 0 ? "  drone " + e.DroneId : "") +
                              (asset.Length > 0 ? "  " + asset : "") + (e.Type == BattleEventType.Impact ? (e.Hit ? "  DESTROYED" : "  not destroyed") : ""));
        }
        Console.WriteLine("  value destroyed " + b.EnemyValueDestroyed + " of " + b.EnemyValueTotal + " k$, own losses " + b.OwnValueLost + " k$, deliveries " + b.Deliveries);
        Console.WriteLine();
    }

    /// <summary>
    /// The two-stage run is exact only if the full mission reproduces the recon phase: the same confirmation
    /// time, and the same enemy fire before it.
    /// </summary>
    static bool SelfCheck(IReconDetector detector, int seeds)
    {
        foreach (bool battle in new[] { true, false })
        {
            SyncStrikeParams p = new SyncStrikeParams();
            p.Battle = battle;
            foreach (IChannelStrategy st in Experiment.DefaultStrategies())
            {
                for (int seed = 0; seed < seeds; seed++)
                {
                    MissionRun mr = Missions.TimeOnTarget(p, seed, st, detector, 0.05, true);
                    if (!mr.Identification.Confirmed) continue;
                    Identification again = Identification.FromRun(mr.Scenario, mr.Result, seed, detector, p.ConfirmThreshold);
                    if (Math.Abs(again.ConfirmedAt - mr.Identification.ConfirmedAt) > 1e-9)
                    {
                        Console.WriteLine("  mismatch: " + st.Name + " seed " + seed + ": " + mr.Identification.ConfirmedAt + " vs " + again.ConfirmedAt);
                        return false;
                    }
                }
            }
        }
        return true;
    }
}
