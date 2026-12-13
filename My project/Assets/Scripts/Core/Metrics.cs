using System;
using System.Collections.Generic;

namespace Patr.Core
{
    /// <summary>Computes the five project metrics from the finished requests of one run.</summary>
    public static class Metrics
    {
        /// <summary>Wait times (release to first service), response times, missed deadlines by class, drones lost (missed a drone-losing deadline, link lost, or shot down; decoys do not count), channel utilisation and mission success. With a battle a striker counts as successful only if it also reached its target.</summary>
        public static RunResult Compute(Scenario sc, string strategyName, List<ChannelRequest> all, double busy, double available,
                                        BattleResult battle = null)
        {
            RunResult r = new RunResult();
            r.ScenarioName = sc.Name;
            r.StrategyName = strategyName;
            r.Requests = all.Count;

            List<double> waits = new List<double>();
            double respSum = 0;
            HashSet<int> lost = new HashSet<int>();

            for (int i = 0; i < all.Count; i++)
            {
                ChannelRequest q = all[i];
                if (q.State == RequestState.Cancelled) { r.Cancelled++; continue; }
                if (q.State == RequestState.Completed)
                {
                    r.Completed++;
                    double resp = q.FinishTime - q.ReleaseTime;
                    respSum += resp;
                    if (resp > r.MaxResponse) r.MaxResponse = resp;
                }
                if (q.FirstStart >= 0) waits.Add(q.FirstStart - q.ReleaseTime);

                if (q.DeadlineMissed)
                {
                    r.MissedDeadlines++;
                    if (q.DeadlineClass == DeadlineClass.Hard) r.MissedHard++;
                    else if (q.DeadlineClass == DeadlineClass.Firm) r.MissedFirm++;
                    else r.MissedSoft++;
                    if (q.LosesDroneOnMiss) lost.Add(q.DroneId);
                }
            }

            if (battle != null)
            {
                r.Battle = battle;
                r.ShotDown = battle.ShotDown;
                foreach (int id in battle.LinkLostAt.Keys) lost.Add(id);
                foreach (int id in battle.ShotDownAt.Keys)
                {
                    DronePlan plan = sc.Battle.PlanOf(id);
                    if (plan == null || plan.Decoy == DecoyRole.None) lost.Add(id);
                }
            }
            r.DronesLost = lost.Count;
            r.MeanResponse = r.Completed == 0 ? 0 : respSum / r.Completed;

            if (waits.Count > 0)
            {
                waits.Sort();
                double sum = 0;
                for (int i = 0; i < waits.Count; i++) sum += waits[i];
                r.MeanWait = sum / waits.Count;
                r.MaxWait = waits[waits.Count - 1];
                int idx = (int)Math.Ceiling(0.95 * waits.Count) - 1;
                r.P95Wait = waits[Math.Max(0, Math.Min(waits.Count - 1, idx))];
            }

            r.ChannelUtilisation = available <= 0 ? 0 : busy / available;

            // missions
            r.MissionsTotal = sc.Missions.Count;
            for (int m = 0; m < sc.Missions.Count; m++)
            {
                Mission mission = sc.Missions[m];
                int succeeded = 0;
                for (int d = 0; d < mission.DroneIds.Count; d++)
                {
                    int drone = mission.DroneIds[d];
                    bool ok = true;
                    bool any = false;
                    for (int i = 0; i < all.Count; i++)
                    {
                        ChannelRequest q = all[i];
                        if (q.DroneId != drone || q.MissionId != mission.Id) continue;
                        any = true;
                        if (!q.CompletedOnTime) { ok = false; break; }
                    }
                    // with a battle, a striker succeeds only if it actually reached its target
                    if (battle != null && !battle.ImpactAt.ContainsKey(drone)) ok = false;
                    if (any && ok) succeeded++;
                }
                if (succeeded >= mission.MinDronesSucceeding) r.MissionsSucceeded++;
            }
            return r;
        }
    }
}
