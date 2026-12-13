using System;

namespace Patr.Core
{
    public sealed class MissionRun
    {
        public Scenario Scenario;               // the scenario that was finally run
        public RunResult Result;
        public Identification Identification;   // null when the scenario is not recon-gated
    }

    /// <summary>
    /// Runs the recon-gated Time-on-Target mission in two stages:
    ///  1. recon phase: Recon image uploads and telemetry compete for the channels; each upload that gets
    ///     through is scored by the detector, and the target is confirmed when the fused confidence reaches
    ///     the threshold (time T_c);
    ///  2. the full mission: the same traffic plus the Kamikaze strike, launched at T_c.
    /// Before T_c both stages contain exactly the same requests (the strike traffic only starts after T_c),
    /// so the schedule, and therefore T_c, is the same in both. This is exact, not an approximation.
    /// </summary>
    public static class Missions
    {
        public static MissionRun TimeOnTarget(SyncStrikeParams p, int seed, IChannelStrategy strategy,
            IReconDetector detector, double dt = 0.05, bool recordEvents = false)
        {
            MissionRun mr = new MissionRun();
            if (!p.ReconGated)
            {
                mr.Scenario = Scenarios.SynchronizedArrival(p, seed);
                mr.Result = Simulation.Run(mr.Scenario, strategy, dt, recordEvents);
                return mr;
            }

            Scenario recon = Scenarios.TimeOnTarget(p, seed, double.NaN);
            RunResult reconRun = Simulation.Run(recon, strategy, dt, true);
            Identification id = Identification.FromRun(recon, reconRun, seed, detector, p.ConfirmThreshold);
            mr.Identification = id;

            if (id.Confirmed)
            {
                mr.Scenario = Scenarios.TimeOnTarget(p, seed, id.ConfirmedAt + p.StrikeTransit);
                mr.Result = Simulation.Run(mr.Scenario, strategy, dt, recordEvents);
            }
            else
            {
                // never confirmed within the recon horizon: no strike, the mission fails
                mr.Scenario = recon;
                mr.Result = reconRun;
                if (!recordEvents) mr.Result.Events = null;
            }
            mr.Result.Seed = seed;
            mr.Result.IdentifiedAt = id.ConfirmedAt;
            mr.Result.ReconLooks = id.LooksUsed;
            return mr;
        }
    }
}
