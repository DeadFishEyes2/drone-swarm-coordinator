using System;
using System.Collections.Generic;
using System.Text;

namespace Patr.Core
{
    /// <summary>Runs every strategy on a scenario over several seeds (same seeds for all strategies).</summary>
    public static class Experiment
    {
        public static List<IChannelStrategy> DefaultStrategies()
        {
            List<IChannelStrategy> l = new List<IChannelStrategy>();
            l.Add(new RoundRobinStrategy(1.0));
            l.Add(new FixedPriorityStrategy());
            l.Add(new EdfStrategy());
            l.Add(new DynamicPriorityStrategy());
            l.Add(new MissionValueStrategy());
            return l;
        }

        /// <summary>Returns a text table with the mean of each metric over the seeds.</summary>
        public static string CompareTable(Func<int, Scenario> scenarioForSeed, IList<IChannelStrategy> strategies, int seeds)
        {
            StringBuilder sb = new StringBuilder();
            string scenarioName = scenarioForSeed(0).Name;
            sb.AppendLine("Scenario: " + scenarioName + "   seeds: " + seeds);
            sb.AppendLine(Row("Strategy", "Success%", "Missed", "Lost", "MeanWait", "P95Wait", "MaxWait", "Util%"));

            for (int s = 0; s < strategies.Count; s++)
            {
                double success = 0, missed = 0, lost = 0, mean = 0, p95 = 0, max = 0, util = 0;
                for (int seed = 0; seed < seeds; seed++)
                {
                    Scenario sc = scenarioForSeed(seed);
                    RunResult r = Simulation.Run(sc, strategies[s]);
                    success += r.MissionSuccessRate;
                    missed += r.MissedDeadlines;
                    lost += r.DronesLost;
                    mean += r.MeanWait;
                    p95 += r.P95Wait;
                    max += r.MaxWait;
                    util += r.ChannelUtilisation;
                }
                double n = seeds;
                sb.AppendLine(Row(strategies[s].Name,
                    (100 * success / n).ToString("F0"),
                    (missed / n).ToString("F1"),
                    (lost / n).ToString("F1"),
                    (mean / n).ToString("F2") + "s",
                    (p95 / n).ToString("F2") + "s",
                    (max / n).ToString("F2") + "s",
                    (100 * util / n).ToString("F0")));
            }
            return sb.ToString();
        }

        /// <summary>
        /// Recon-gated Time-on-Target: every strategy over the same seeds. Adds identification metrics:
        /// how often the target was confirmed, mean time to confirmation, image sets needed.
        /// </summary>
        public static string CompareMissions(SyncStrikeParams p, IList<IChannelStrategy> strategies, int seeds, IReconDetector detector)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Scenario: " + Scenarios.TimeOnTarget(p, 0, double.NaN).Name + "   seeds: " + seeds +
                          "   detector: " + detector.Name + "   threshold: " + p.ConfirmThreshold.ToString("F2"));
            sb.AppendLine(Row("Strategy", "Success%", "Ident%", "IdentT", "Looks", "Missed", "Lost", "MeanWait", "P95Wait", "Util%"));
            for (int s = 0; s < strategies.Count; s++)
            {
                double success = 0, ident = 0, identT = 0, looks = 0, missed = 0, lost = 0, mean = 0, p95 = 0, util = 0;
                for (int seed = 0; seed < seeds; seed++)
                {
                    RunResult r = Missions.TimeOnTarget(p, seed, strategies[s], detector).Result;
                    success += r.MissionSuccessRate;
                    if (!double.IsInfinity(r.IdentifiedAt) && !double.IsNaN(r.IdentifiedAt)) { ident++; identT += r.IdentifiedAt; looks += r.ReconLooks; }
                    missed += r.MissedDeadlines;
                    lost += r.DronesLost;
                    mean += r.MeanWait;
                    p95 += r.P95Wait;
                    util += r.ChannelUtilisation;
                }
                double n = seeds;
                sb.AppendLine(Row(strategies[s].Name,
                    (100 * success / n).ToString("F0"),
                    (100 * ident / n).ToString("F0"),
                    ident > 0 ? (identT / ident).ToString("F1") + "s" : "-",
                    ident > 0 ? (looks / ident).ToString("F1") : "-",
                    (missed / n).ToString("F1"),
                    (lost / n).ToString("F1"),
                    (mean / n).ToString("F2") + "s",
                    (p95 / n).ToString("F2") + "s",
                    (100 * util / n).ToString("F0")));
            }
            return sb.ToString();
        }

        /// <summary>One line of battle metrics, averaged over the seeds, for one parameter set and strategy.</summary>
        public sealed class BattleStats
        {
            public double Success, Ident, IdentT, Missed, LinkLost, ShotDown, KamiShot, Decoys, Impacts, ValuePct, Threats, OwnLoss, Deliveries, Mortar;
        }

        public static BattleStats BattleAverage(SyncStrikeParams p, IChannelStrategy strategy, int seeds, IReconDetector detector)
        {
            BattleStats a = new BattleStats();
            for (int seed = 0; seed < seeds; seed++)
            {
                RunResult r = Missions.TimeOnTarget(p, seed, strategy, detector).Result;
                a.Success += r.MissionSuccessRate;
                if (!double.IsInfinity(r.IdentifiedAt) && !double.IsNaN(r.IdentifiedAt)) { a.Ident++; a.IdentT += r.IdentifiedAt; }
                a.Missed += r.MissedDeadlines;
                if (r.Battle == null) continue;
                a.LinkLost += r.Battle.LinkLostAt.Count;
                a.ShotDown += r.Battle.ShotDown;
                a.KamiShot += r.Battle.StrikersShotDown;
                a.Decoys += r.Battle.DecoysShotDown;
                a.Impacts += r.Battle.Impacts;
                a.ValuePct += r.Battle.EnemyValueTotal > 0 ? 100 * r.Battle.EnemyValueDestroyed / r.Battle.EnemyValueTotal : 0;
                a.Threats += r.Battle.ThreatsDestroyed;
                a.OwnLoss += r.Battle.OwnValueLost;
                a.Deliveries += r.Battle.Deliveries;
                a.Mortar += r.Battle.MortarMissions.Count;
            }
            double n = seeds;
            if (a.Ident > 0) a.IdentT /= a.Ident;
            a.Ident = 100 * a.Ident / n;
            a.Success = 100 * a.Success / n;
            a.Missed /= n; a.LinkLost /= n; a.ShotDown /= n; a.KamiShot /= n; a.Decoys /= n; a.Impacts /= n; a.ValuePct /= n;
            a.Threats /= n; a.OwnLoss /= n; a.Deliveries /= n; a.Mortar /= n;
            return a;
        }

        public static string BattleHeader(string first)
        {
            return Row(first, "Success%", "Ident%", "IdentT", "Missed", "LinkLost", "ShotDown", "KamiShot", "Decoys", "Impacts", "Value%", "Threats", "OwnLoss", "Deliv", "Mortar");
        }

        public static string BattleRow(string first, BattleStats a)
        {
            return Row(first, a.Success.ToString("F0"), a.Ident.ToString("F0"), a.IdentT > 0 ? a.IdentT.ToString("F1") + "s" : "-",
                a.Missed.ToString("F1"), a.LinkLost.ToString("F1"), a.ShotDown.ToString("F1"), a.KamiShot.ToString("F1"), a.Decoys.ToString("F1"), a.Impacts.ToString("F1"),
                a.ValuePct.ToString("F0"), a.Threats.ToString("F1"), a.OwnLoss.ToString("F0") + "k", a.Deliveries.ToString("F1"), a.Mortar.ToString("F1"));
        }

        /// <summary>Every strategy on the full mission (channels + battle), same seeds for all.</summary>
        public static string CompareBattle(SyncStrikeParams p, IList<IChannelStrategy> strategies, int seeds, IReconDetector detector)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Mission with battle   seeds: " + seeds + "   M=" + p.Channels + "   strike plan: " + p.StrikePlan +
                          "   enemy doctrine: " + p.Doctrine + "   relays: " + p.RelayPlacement + "   decoys: " + p.Decoys);
            sb.AppendLine(BattleHeader("Strategy"));
            for (int s = 0; s < strategies.Count; s++)
                sb.AppendLine(BattleRow(strategies[s].Name, BattleAverage(p, strategies[s], seeds, detector)));
            return sb.ToString();
        }

        static string Row(params string[] cols)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < cols.Length; i++) sb.Append(cols[i].PadRight(i == 0 ? 14 : 9));
            return sb.ToString();
        }
    }
}
