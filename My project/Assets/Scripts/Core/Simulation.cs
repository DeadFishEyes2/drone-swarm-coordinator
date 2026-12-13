using System;
using System.Collections.Generic;

namespace Patr.Core
{
    /// <summary>Outcome of one simulated run: the five project metrics, mission result, identification time and (with a battle) the battle result.</summary>
    public sealed class RunResult
    {
        public string ScenarioName;
        public string StrategyName;
        public int Seed;

        public int Requests;
        public int Completed;
        public int MissedDeadlines;
        public int MissedHard, MissedFirm, MissedSoft;
        public int DronesLost;                          // lost with their link, or shot down (decoys not counted)
        public int ShotDown;                            // of those, shot down by the enemy
        public int Cancelled;                           // requests of drones that were lost before they finished
        public BattleResult Battle;                     // null when the scenario has no battle
        public int MissionsTotal;
        public int MissionsSucceeded;
        public double MeanWait, P95Wait, MaxWait;       // release -> first service
        public double MeanResponse, MaxResponse;        // release -> completion
        public double ChannelUtilisation;               // busy / available channel-seconds
        public double IdentifiedAt = double.NaN;        // s, target confirmed (+inf: never; NaN: not recon-gated)
        public int ReconLooks;                          // image sets analysed until confirmation
        public List<SimEvent> Events;

        public double MissionSuccessRate
        {
            get { return MissionsTotal == 0 ? 0 : (double)MissionsSucceeded / MissionsTotal; }
        }
    }

    /// <summary>
    /// Time-stepped channel simulation on a simulated clock (no wall-clock access, fully deterministic).
    /// </summary>
    public static class Simulation
    {
        /// <summary>Steps the scenario on a simulated clock (no wall-clock access, fully deterministic). Each step: 0 battle (positions, radio coverage, enemy fire, impacts), 1 releases, 2 deadlines, 3 jamming, 4 ranking by the strategy, 5 the best requests that have radio coverage take the M channels, 6 progress and completion. Returns the metrics; with recordEvents the SimEvent trace the viewer replays.</summary>
        public static RunResult Run(Scenario sc, IChannelStrategy strategy, double dt = 0.05, bool recordEvents = false)
        {
            strategy.Reset();
            List<ChannelRequest> all = new List<ChannelRequest>(sc.Requests);
            all.Sort(delegate (ChannelRequest a, ChannelRequest b)
            {
                int c = a.ReleaseTime.CompareTo(b.ReleaseTime);
                return c != 0 ? c : a.Id.CompareTo(b.Id);
            });
            for (int i = 0; i < all.Count; i++) all[i].Reset();

            List<SimEvent> events = recordEvents ? new List<SimEvent>() : null;
            List<ChannelRequest> active = new List<ChannelRequest>(); // released, not finished
            ChannelRequest[] slots = new ChannelRequest[Math.Max(1, sc.Channels)];
            List<ChannelRequest> served = new List<ChannelRequest>();
            List<ChannelRequest> remove = new List<ChannelRequest>();

            Battle battle = sc.Battle != null ? new Battle(sc.Battle) : null;
            List<ChannelRequest> winnersList = new List<ChannelRequest>();

            int next = 0;
            double busy = 0, available = 0;
            long steps = (long)Math.Ceiling(sc.Duration / dt);

            for (long s = 0; s < steps; s++)
            {
                double t = s * dt;

                // 0. the fight: drone positions, radio coverage, enemy fire, impacts, deliveries
                if (battle != null)
                {
                    battle.Step(t, dt);
                    // requests of drones lost since the last step no longer matter
                    remove.Clear();
                    for (int i = 0; i < active.Count; i++)
                    {
                        ChannelRequest r = active[i];
                        if (battle.Alive(r.DroneId)) continue;
                        if (r.Channel >= 0) slots[r.Channel] = null;
                        Log(events, t, SimEventType.Cancel, r, r.Channel);
                        r.Channel = -1;
                        r.State = RequestState.Cancelled;
                        remove.Add(r);
                    }
                    for (int i = 0; i < remove.Count; i++) active.Remove(remove[i]);
                }

                // 1. releases
                while (next < all.Count && all[next].ReleaseTime <= t + 1e-9)
                {
                    if (battle != null && !battle.Alive(all[next].DroneId))
                    {
                        all[next].State = RequestState.Cancelled;
                        next++;
                        continue;
                    }
                    active.Add(all[next]);
                    Log(events, t, SimEventType.Release, all[next], -1);
                    next++;
                }

                // 2. deadlines
                remove.Clear();
                for (int i = 0; i < active.Count; i++)
                {
                    ChannelRequest r = active[i];
                    if (t > r.Deadline + 1e-9 && !r.DeadlineMissed)
                    {
                        r.DeadlineMissed = true;
                        Log(events, t, SimEventType.Miss, r, r.Channel);
                        if (battle != null) battle.OnMiss(r, t);
                        if (r.DeadlineClass != DeadlineClass.Soft)
                        {
                            r.State = RequestState.Missed;
                            if (r.Channel >= 0) slots[r.Channel] = null;
                            r.Channel = -1;
                            remove.Add(r);
                        }
                    }
                }
                for (int i = 0; i < remove.Count; i++) active.Remove(remove[i]);

                // 3. channel availability (jamming): requests on jammed channels are preempted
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

                // 4. ranking: non-preemptive strategies keep running requests ahead of everything else
                bool preemptive = strategy.Preemptive;
                double now = t;
                active.Sort(delegate (ChannelRequest a, ChannelRequest b)
                {
                    if (!preemptive)
                    {
                        bool ra = a.State == RequestState.Running, rb = b.State == RequestState.Running;
                        if (ra != rb) return ra ? -1 : 1;
                    }
                    return strategy.Compare(now, a, b);
                });

                // 5. the best `avail` requests run. A drone without radio coverage (out of range or behind a hill,
                //    no relay in reach) cannot use a channel, however high its request ranks.
                winnersList.Clear();
                for (int i = 0; i < active.Count; i++)
                {
                    ChannelRequest r = active[i];
                    if (winnersList.Count < avail && (battle == null || battle.Linked(r.DroneId)))
                    {
                        winnersList.Add(r);
                    }
                    else if (r.Channel >= 0)
                    {
                        slots[r.Channel] = null;
                        r.Channel = -1;
                        r.State = RequestState.Pending;
                        Log(events, t, SimEventType.Preempt, r, -1);
                    }
                }
                int winners = winnersList.Count;
                for (int i = 0; i < winners; i++)
                {
                    ChannelRequest r = winnersList[i];
                    if (r.Channel >= 0) continue; // already running, keeps its channel
                    int free = -1;
                    for (int ch = 0; ch < avail; ch++)
                    {
                        if (slots[ch] == null) { free = ch; break; }
                    }
                    if (free < 0) break; // cannot happen: winners <= avail and losers were released above
                    slots[free] = r;
                    r.Channel = free;
                    r.State = RequestState.Running;
                    r.Remaining += sc.HandoverTime;
                    if (r.FirstStart < 0) r.FirstStart = t;
                    Log(events, t, SimEventType.Start, r, free);
                }

                // 6. progress
                served.Clear();
                for (int ch = 0; ch < avail; ch++)
                {
                    ChannelRequest r = slots[ch];
                    if (r == null) continue;
                    served.Add(r);
                    r.Remaining -= dt;
                    busy += dt;
                }
                available += avail * dt;

                for (int i = 0; i < served.Count; i++)
                {
                    ChannelRequest r = served[i];
                    if (r.Remaining <= 1e-9)
                    {
                        r.State = RequestState.Completed;
                        r.FinishTime = t + dt;
                        if (r.FinishTime > r.Deadline + 1e-9 && !r.DeadlineMissed)
                        {
                            r.DeadlineMissed = true;
                            Log(events, t + dt, SimEventType.Miss, r, r.Channel);
                        }
                        Log(events, t + dt, SimEventType.Complete, r, r.Channel);
                        if (battle != null) battle.OnComplete(r, t + dt);
                        slots[r.Channel] = null;
                        r.Channel = -1;
                        active.Remove(r);
                    }
                }

                strategy.OnStep(t, dt, served);
            }

            // anything still unfinished at the end counts as a miss
            for (int i = 0; i < all.Count; i++)
            {
                ChannelRequest r = all[i];
                if (r.State != RequestState.Completed && r.State != RequestState.Missed && r.State != RequestState.Cancelled)
                {
                    r.DeadlineMissed = true;
                    r.State = RequestState.Missed;
                }
            }

            RunResult res = Metrics.Compute(sc, strategy.Name, all, busy, available, battle != null ? battle.Finish() : null);
            res.Events = events;
            return res;
        }

        /// <summary>Appends one event to the trace (no-op when no trace is recorded).</summary>
        static void Log(List<SimEvent> events, double t, SimEventType type, ChannelRequest r, int channel)
        {
            if (events == null) return;
            SimEvent e = new SimEvent();
            e.Time = t;
            e.Type = type;
            e.RequestId = r.Id;
            e.DroneId = r.DroneId;
            e.Channel = channel;
            events.Add(e);
        }
    }
}
