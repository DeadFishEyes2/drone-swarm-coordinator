using System;
using System.Collections.Generic;

namespace Patr.Core
{
    /// <summary>
    /// A channel-allocation strategy. Every simulation step the engine asks it to compare two ready
    /// requests; the best M (available channels) run. Strategies never touch the simulator state.
    /// </summary>
    public interface IChannelStrategy
    {
        string Name { get; }

        /// <summary>
        /// If false, a request that already holds a channel keeps it until it finishes.
        /// If true, a better-ranked request can take the channel away (paying the handover time).
        /// </summary>
        bool Preemptive { get; }

        /// <summary>Negative if a should be served before b. Must be deterministic: break ties by Id.</summary>
        int Compare(double now, ChannelRequest a, ChannelRequest b);

        /// <summary>Called after each step with the requests that were served during it.</summary>
        void OnStep(double now, double dt, IList<ChannelRequest> served);

        void Reset();
    }

    public abstract class StrategyBase : IChannelStrategy
    {
        public abstract string Name { get; }
        public bool Preemptive { get; protected set; }
        public abstract int Compare(double now, ChannelRequest a, ChannelRequest b);
        public virtual void OnStep(double now, double dt, IList<ChannelRequest> served) { }
        public virtual void Reset() { }

        protected static int Tie(ChannelRequest a, ChannelRequest b)
        {
            return a.Id.CompareTo(b.Id);
        }
    }

    /// <summary>Strategy 1: fixed priority by drone type (Interceptor > Kamikaze > Recon > the rest).</summary>
    public sealed class FixedPriorityStrategy : StrategyBase
    {
        public FixedPriorityStrategy(bool preemptive = true) { Preemptive = preemptive; }
        public override string Name { get { return "FixedPrio"; } }

        public static int Rank(DroneType t)
        {
            switch (t)
            {
                case DroneType.Interceptor: return 0;
                case DroneType.Kamikaze: return 1;
                case DroneType.Recon: return 2;
                case DroneType.Bomber: return 3;
                case DroneType.Relay: return 4;
                case DroneType.Logistics: return 5;
                default: return 6; // Decoy
            }
        }

        public override int Compare(double now, ChannelRequest a, ChannelRequest b)
        {
            int c = Rank(a.DroneType).CompareTo(Rank(b.DroneType));
            if (c != 0) return c;
            c = a.ReleaseTime.CompareTo(b.ReleaseTime);
            return c != 0 ? c : Tie(a, b);
        }
    }

    /// <summary>Strategy 2: Earliest Deadline First.</summary>
    public sealed class EdfStrategy : StrategyBase
    {
        public EdfStrategy(bool preemptive = true) { Preemptive = preemptive; }
        public override string Name { get { return "EDF"; } }

        public override int Compare(double now, ChannelRequest a, ChannelRequest b)
        {
            int c = a.Deadline.CompareTo(b.Deadline);
            return c != 0 ? c : Tie(a, b);
        }
    }

    /// <summary>
    /// Strategy 3: round-robin / TDMA. Each request gets the channel for at most one slice, then goes
    /// to the back of the queue. The reference baseline for the comparison.
    /// </summary>
    public sealed class RoundRobinStrategy : StrategyBase
    {
        readonly double slice;

        public RoundRobinStrategy(double sliceSeconds = 1.0)
        {
            slice = sliceSeconds;
            Preemptive = true;
        }

        public override string Name { get { return "RoundRobin"; } }

        public override int Compare(double now, ChannelRequest a, ChannelRequest b)
        {
            int c = a.LastServed.CompareTo(b.LastServed);
            return c != 0 ? c : Tie(a, b);
        }

        public override void OnStep(double now, double dt, IList<ChannelRequest> served)
        {
            for (int i = 0; i < served.Count; i++)
            {
                ChannelRequest r = served[i];
                r.SliceUsed += dt;
                if (r.SliceUsed >= slice - 1e-9)
                {
                    r.SliceUsed = 0;
                    r.LastServed = now + dt; // back of the queue
                }
            }
        }
    }

    /// <summary>
    /// Strategy 4: dynamic priority by mission phase. A request in its mission-critical phase goes
    /// first (earliest deadline among those); everything else is ordered by earliest deadline.
    /// </summary>
    public sealed class DynamicPriorityStrategy : StrategyBase
    {
        public DynamicPriorityStrategy(bool preemptive = true) { Preemptive = preemptive; }
        public override string Name { get { return "DynamicPrio"; } }

        public override int Compare(double now, ChannelRequest a, ChannelRequest b)
        {
            bool ca = a.IsCritical(now), cb = b.IsCritical(now);
            if (ca != cb) return ca ? -1 : 1;
            int c = a.Deadline.CompareTo(b.Deadline);
            return c != 0 ? c : Tie(a, b);
        }
    }

    /// <summary>
    /// Strategy 5: value-based. Requests in their mission-critical phase go first, the most valuable first
    /// (a Kamikaze's request is worth what its target is worth: threats to drones and expensive assets rank
    /// high). Everything else is ordered by value per second of channel time it needs, then by deadline.
    /// When there are too few channels, this decides which targets still get hit.
    /// </summary>
    public sealed class MissionValueStrategy : StrategyBase
    {
        public MissionValueStrategy(bool preemptive = true) { Preemptive = preemptive; }
        public override string Name { get { return "MissionValue"; } }

        public override int Compare(double now, ChannelRequest a, ChannelRequest b)
        {
            bool ca = a.IsCritical(now), cb = b.IsCritical(now);
            if (ca != cb) return ca ? -1 : 1;
            // per second of the request's whole duration, not of what remains: the ranking must not change while
            // a request runs, or two equal requests would take the channel from each other at every step
            double va = ca ? a.Weight : a.Weight / Math.Max(0.2, a.Duration);
            double vb = cb ? b.Weight : b.Weight / Math.Max(0.2, b.Duration);
            int c = vb.CompareTo(va);
            if (c != 0) return c;
            c = a.Deadline.CompareTo(b.Deadline);
            return c != 0 ? c : Tie(a, b);
        }
    }
}
