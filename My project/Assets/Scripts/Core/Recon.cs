using System;
using System.Collections.Generic;

namespace Patr.Core
{
    /// <summary>EO camera on the Recon gimbal: the frames the server's detector analyses.</summary>
    public sealed class ReconCamera
    {
        public double HfovDeg = 14;            // zoomed field of view (square frame)
        public int ImagePx = 640;              // frame size sent to the server
        public double PointingSigmaDeg = 1.5;  // gimbal pointing error, 1 sigma per axis
    }

    /// <summary>
    /// Flight of one Recon drone: transit from the launch point to its orbit, then a constant-altitude
    /// circular loiter around the target. Positions are relative to the target's ground point (m, y up).
    /// Shared by the core (shot geometry) and the 3D viewer (drawing the drone), so both agree.
    /// </summary>
    public sealed class ReconOrbit
    {
        public int DroneId;
        public double Radius, Height, SpeedMps, Phase, CenterOffsetZ;
        public double StartX, StartZ;          // launch point relative to the target
        public double OnStation;               // s, time the orbit is reached; images are taken from then on

        public void Position(double t, out double x, out double y, out double z)
        {
            if (t >= OnStation)
            {
                double a = Phase + SpeedMps / Radius * (t - OnStation);
                x = Math.Cos(a) * Radius;
                y = Height;
                z = CenterOffsetZ + Math.Sin(a) * Radius;
                return;
            }
            // transit: straight line to the orbit entry point, climbing to orbit height
            double f = Math.Max(0, t) / OnStation;
            double ex = Math.Cos(Phase) * Radius, ez = CenterOffsetZ + Math.Sin(Phase) * Radius;
            x = StartX + (ex - StartX) * f;
            z = StartZ + (ez - StartZ) * f;
            y = 30 + (Height - 30) * Math.Min(1, f * 1.5);
        }
    }

    /// <summary>One image set taken by a Recon drone, uploaded over a channel and analysed by the server.</summary>
    public struct ReconShot
    {
        public int RequestId, DroneId, Seed;
        public double CaptureTime;            // s, image taken when the upload request is released
        public double X, Y, Z;                // camera position relative to the target ground point (m)
        public double PanErrDeg, TiltErrDeg;  // gimbal pointing error for this frame
        public double HfovDeg;
        public int ImagePx;

        public double SlantRange { get { return Math.Sqrt(X * X + Y * Y + Z * Z); } }

        /// <summary>Pixels across a target of the given size (m) in this frame.</summary>
        public double PixelsOnTarget(double targetSizeM)
        {
            double px = ImagePx > 0 ? ImagePx : 640;
            return targetSizeM * px / (2.0 * SlantRange * Math.Tan(HfovDeg * 0.5 * Math.PI / 180.0));
        }
        public double ElevationDeg { get { return Math.Atan2(Y, Math.Sqrt(X * X + Z * Z)) * 180.0 / Math.PI; } }
        public string Key { get { return Seed + ":" + DroneId + "@" + CaptureTime.ToString("F2", System.Globalization.CultureInfo.InvariantCulture); } }
    }

    /// <summary>Server-side detector: confidence (0..1) that the target is in this image set.</summary>
    public interface IReconDetector
    {
        string Name { get; }
        double Score(ReconShot shot);
    }

    /// <summary>
    /// Stand-in for the real computer-vision detector, for headless batch runs (no rendering).
    /// Detection quality depends on the pixels across the target (the idea behind the Johnson criteria):
    /// a logistic curve in pixels-on-target, so it follows range and zoom alike. It drops at low look-down
    /// angles (berms and clutter hide the vehicles) and when the pointing error pushes the target out of
    /// the frame. The parameters are fitted to the YOLO detector's scores on rendered Recon frames
    /// (Tools/CV/calibrate.py), so batch results follow the real CV.
    /// </summary>
    public sealed class StatisticalDetector : IReconDetector
    {
        public double TargetSizeM = 8;    // m, length of a target vehicle
        public double QMax = 0.870;        // best-case confidence
        public double P50 = 9.0;           // pixels on target where confidence halves
        public double PScale = 1.0;         // pixels, logistic width
        public double LowElevationDeg = 20, LowElevationFactor = 0.71;
        public double Noise = 0.060;       // +- uniform look-to-look variation

        public string Name { get { return "statistical (calibrated)"; } }

        public double Score(ReconShot s)
        {
            double q = QMax / (1.0 + Math.Exp((P50 - s.PixelsOnTarget(TargetSizeM)) / PScale));
            if (s.ElevationDeg < LowElevationDeg) q *= LowElevationFactor;
            double err = Math.Sqrt(s.PanErrDeg * s.PanErrDeg + s.TiltErrDeg * s.TiltErrDeg);
            double half = s.HfovDeg * 0.5;
            if (err > half) q *= 0.05;                                   // target outside the frame
            else if (err > half * 0.6) q *= 1.0 - (err - half * 0.6) / (half * 0.4) * 0.7; // only partly in frame
            Random rng = new Random(Hash(s.Seed, s.DroneId, (int)(s.CaptureTime * 100)));
            q += (rng.NextDouble() * 2 - 1) * Noise;
            return Math.Max(0, Math.Min(0.99, q));
        }

        internal static int Hash(int a, int b, int c)
        {
            unchecked
            {
                uint h = (uint)a * 374761393u + (uint)b * 668265263u + (uint)c * 2246822519u;
                h = (h ^ (h >> 13)) * 1274126177u;
                return (int)(h ^ (h >> 16));
            }
        }
    }

    public sealed class IdentificationStep
    {
        public int RequestId, DroneId;
        public double CaptureTime, UploadedAt;
        public double Score;        // detector confidence for this image set
        public double Confidence;   // fused confidence after this image set
        public ReconShot Shot;
    }

    /// <summary>
    /// Fusion of the detector scores over successive image sets: c = 1 - prod(1 - q_i)
    /// (independent looks). The target is confirmed when c reaches the threshold.
    /// </summary>
    public sealed class Identification
    {
        public string DetectorName;
        public double Threshold;
        public double ConfirmedAt = double.PositiveInfinity;
        public readonly List<IdentificationStep> Steps = new List<IdentificationStep>();

        public bool Confirmed { get { return !double.IsInfinity(ConfirmedAt); } }
        public int LooksUsed { get { return Steps.Count; } }

        public double ConfidenceAt(double t)
        {
            double c = 0;
            for (int i = 0; i < Steps.Count; i++) if (Steps[i].UploadedAt <= t) c = Steps[i].Confidence;
            return c;
        }

        /// <summary>
        /// Walks the image uploads of a run in completion order, scores each with the detector and fuses.
        /// Only uploads that actually got through a channel count, so the scheduling strategy matters.
        /// </summary>
        public static Identification FromRun(Scenario sc, RunResult run, int seed, IReconDetector detector, double threshold)
        {
            Identification id = new Identification();
            id.DetectorName = detector.Name;
            id.Threshold = threshold;
            Dictionary<int, ChannelRequest> byId = new Dictionary<int, ChannelRequest>();
            for (int i = 0; i < sc.Requests.Count; i++) byId[sc.Requests[i].Id] = sc.Requests[i];

            double c = 0;
            for (int i = 0; i < run.Events.Count; i++)
            {
                SimEvent e = run.Events[i];
                if (e.Type != SimEventType.Complete) continue;
                ChannelRequest r = byId[e.RequestId];
                if (r.Kind != RequestKind.ImageUpload) continue;
                ReconShot shot = sc.ShotFor(r, seed);
                double q = detector.Score(shot);
                c = 1.0 - (1.0 - c) * (1.0 - q);
                IdentificationStep st = new IdentificationStep();
                st.RequestId = r.Id; st.DroneId = r.DroneId;
                st.CaptureTime = r.ReleaseTime; st.UploadedAt = e.Time;
                st.Score = q; st.Confidence = c; st.Shot = shot;
                id.Steps.Add(st);
                if (c >= threshold) { id.ConfirmedAt = e.Time; break; }
            }
            return id;
        }
    }
}
