using System;
using System.Collections.Generic;

// Engine-independent core of the PATR project: channel scheduling for N drones over M channels.
// No UnityEngine references here, so it also compiles and runs as a plain console program.
namespace Patr.Core
{
    public enum DroneType { Recon, Kamikaze, Bomber, Interceptor, Logistics, Relay, Decoy }

    public enum RequestKind { ImageUpload, TargetUpdate, Approval, Telemetry, DropClearance }

    /// <summary>
    /// Hard/Firm: a late result is worthless, so the request is dropped at its deadline.
    /// Soft: a late result still has some value, so the request keeps running but counts as a miss.
    /// </summary>
    public enum DeadlineClass { Hard, Firm, Soft }

    /// <summary>Cancelled: the drone was lost before the request finished, so it no longer matters.</summary>
    public enum RequestState { Pending, Running, Completed, Missed, Cancelled }

    /// <summary>One job that needs a communication channel for a certain amount of time.</summary>
    public sealed class ChannelRequest
    {
        // ---- static description (set by the scenario) ----
        public int Id;
        public int DroneId;
        public DroneType DroneType;
        public RequestKind Kind;
        public int MissionId = -1;               // -1 = not part of any mission objective
        public double ReleaseTime;               // s, when the drone starts needing a channel
        public double Duration;                  // s of channel time needed
        public double Deadline;                  // s, absolute time
        public DeadlineClass DeadlineClass;
        public bool LosesDroneOnMiss;            // missing this deadline loses the drone (link lost / abort)
        public double CriticalFrom = double.PositiveInfinity; // from this time the request is in the mission-critical phase
        public double Weight = 1;                // what serving it is worth to the mission (used by MissionValueStrategy)

        // ---- runtime state (reset before every run) ----
        public double Remaining;
        public RequestState State;
        public double FirstStart = -1;
        public double FinishTime = -1;
        public int Channel = -1;
        public double LastServed;                // used by round-robin
        public double SliceUsed;                 // used by round-robin
        public bool DeadlineMissed;

        public bool CompletedOnTime
        {
            get { return State == RequestState.Completed && !DeadlineMissed; }
        }

        public bool IsCritical(double now)
        {
            return now >= CriticalFrom;
        }

        public void Reset()
        {
            Remaining = Duration;
            State = RequestState.Pending;
            FirstStart = -1;
            FinishTime = -1;
            Channel = -1;
            LastServed = ReleaseTime;
            SliceUsed = 0;
            DeadlineMissed = false;
        }
    }

    /// <summary>
    /// A mission objective: it succeeds when at least MinDronesSucceeding of the listed drones
    /// had every one of their requests (belonging to this mission) completed on time.
    /// </summary>
    public sealed class Mission
    {
        public int Id;
        public string Name;
        public List<int> DroneIds = new List<int>();
        public int MinDronesSucceeding;
    }

    /// <summary>Between Start and End, ChannelsLost of the M channels are unavailable (jamming).</summary>
    public sealed class JamWindow
    {
        public double Start;
        public double End;
        public int ChannelsLost;
    }

    /// <summary>Everything one run needs: M channels, the request list, missions, jamming windows, Recon geometry, the strike timeline and (optionally) the battle setup.</summary>
    public sealed class Scenario
    {
        public string Name;
        public int Channels;                     // M
        public double Duration;                  // s, simulation end
        public double HandoverTime = 0.2;        // s of channel time lost every time a request (re)starts on a channel
        public List<ChannelRequest> Requests = new List<ChannelRequest>();
        public List<Mission> Missions = new List<Mission>();
        public List<JamWindow> Jams = new List<JamWindow>();

        // ---- the fight around the schedule: flight plans, enemy, radio coverage (null = channel traffic only)
        public BattleSetup Battle;

        // ---- Recon geometry (used to know what each uploaded image shows) ----
        public List<ReconOrbit> ReconOrbits = new List<ReconOrbit>();
        public ReconCamera Camera = new ReconCamera();

        // ---- strike timeline (NaN = no strike in this scenario) ----
        public double StrikeLaunch = double.NaN;    // Kamikaze leave their waiting positions
        public double StrikeArrival = double.NaN;   // common arrival time on the target

        public ReconOrbit OrbitOf(int droneId)
        {
            for (int i = 0; i < ReconOrbits.Count; i++) if (ReconOrbits[i].DroneId == droneId) return ReconOrbits[i];
            return null;
        }

        /// <summary>Geometry of the image set carried by an ImageUpload request (taken at its release time).</summary>
        public ReconShot ShotFor(ChannelRequest r, int seed)
        {
            ReconShot s = new ReconShot();
            s.RequestId = r.Id;
            s.DroneId = r.DroneId;
            s.Seed = seed;
            s.CaptureTime = r.ReleaseTime;
            s.HfovDeg = Camera.HfovDeg;
            s.ImagePx = Camera.ImagePx;
            ReconOrbit o = OrbitOf(r.DroneId);
            if (o != null) o.Position(r.ReleaseTime, out s.X, out s.Y, out s.Z);
            Random rng = new Random(StatisticalDetector.Hash(seed, r.Id, 77));
            s.PanErrDeg = Gauss(rng) * Camera.PointingSigmaDeg;
            s.TiltErrDeg = Gauss(rng) * Camera.PointingSigmaDeg;
            return s;
        }

        static double Gauss(Random rng)
        {
            double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        }

        /// <summary>Channels usable at time t (M minus the channels lost to active jamming windows).</summary>
        public int AvailableChannels(double t)
        {
            int lost = 0;
            for (int i = 0; i < Jams.Count; i++)
            {
                JamWindow j = Jams[i];
                if (t >= j.Start && t < j.End) lost += j.ChannelsLost;
            }
            return Math.Max(0, Channels - lost);
        }

        public int DroneCount
        {
            get
            {
                HashSet<int> ids = new HashSet<int>();
                for (int i = 0; i < Requests.Count; i++) ids.Add(Requests[i].DroneId);
                if (Battle != null) for (int i = 0; i < Battle.Drones.Count; i++) ids.Add(Battle.Drones[i].Id);
                return ids.Count;
            }
        }
    }

    public enum SimEventType { Release, Start, Preempt, Complete, Miss, Cancel }

    public struct SimEvent
    {
        public double Time;
        public SimEventType Type;
        public int RequestId;
        public int DroneId;
        public int Channel;

        public override string ToString()
        {
            return Time.ToString("F2") + "s " + Type + " req=" + RequestId + " drone=" + DroneId +
                   (Channel >= 0 ? " ch=" + Channel : "");
        }
    }
}
