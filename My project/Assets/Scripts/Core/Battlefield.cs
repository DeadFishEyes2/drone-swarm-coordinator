using System;
using System.Collections.Generic;

namespace Patr.Core
{
    public enum AssetKind { Tank, Launcher, Radar, Truck, AaGun, MgNest, Pillbox, Dugout, SupplyDump, Squad }

    /// <summary>
    /// One element of the enemy strongpoint. It can be a strike target (Value, KillProb), a sensor
    /// (RadarRange, VisualRange) and a weapon against drones (Range, BurstPeriod, HitProb), in any combination.
    /// </summary>
    public sealed class EnemyAsset
    {
        public int Id;
        public AssetKind Kind;
        public string Name;
        public double X, Z;                  // world position (m)
        public double YawDeg;                // facing, degrees clockwise from north

        // ---- as a strike target
        public bool Targetable = true;
        public double Value;                 // thousand $, what destroying it is worth
        public double Threat;                // 0..1, how dangerous it is to drones (ranking for threat-first strikes)
        public double KillProb;              // chance that one Kamikaze hit destroys it

        // ---- as a sensor
        public double RadarRange;            // m, 0 = no radar
        public double VisualRange;           // m, the crew sees or hears a drone of signature 1 this far

        // ---- as a weapon against drones
        public double Range;                 // m, 0 = unarmed
        public double BurstPeriod;           // s between bursts
        public double HitProb;               // chance that a burst kills a size-1 drone at point-blank range
        public double ArcHalfDeg = 180;      // firing arc around YawDeg (180 = all round)
        public bool Suppressible;            // infantry weapon: mortar fire keeps its crew's heads down

        public double DestroyedAt = double.PositiveInfinity;

        public bool Armed { get { return Range > 0; } }
        public bool AliveAt(double t) { return t < DestroyedAt; }

        public EnemyAsset Clone()
        {
            EnemyAsset a = (EnemyAsset)MemberwiseClone();
            a.DestroyedAt = double.PositiveInfinity;
            return a;
        }
    }

    /// <summary>
    /// Where everything on the ground is. One list for the simulation core and the 3D viewer, so the tank the
    /// viewer draws is the tank the core's Kamikaze was sent against.
    /// The enemy holds the hill at the target, facing south towards the ground station. The friendly outpost
    /// is 500 m south-west of it, behind Hill 45 as seen from the ground station.
    /// </summary>
    public static class Battlefield
    {
        // ---- friendly side (world coordinates)
        public const double GcsMastHeight = 30;
        public const double OutpostX = -430, OutpostZ = 440;     // observation trench
        public const double DropX = -452, DropZ = 412;           // supply drop zone
        public const double MortarX = -446, MortarZ = 432;       // mortar pit
        public const double PadX = 9, PadZ = -6;                 // logistics loading point on the GCS pad

        /// <summary>How strongly the position is held (set by Maps.Apply). Company is the default layout.</summary>
        public static Garrison Garrison = Garrison.Company;

        public static List<EnemyAsset> Enemy()
        {
            bool light = Garrison == Garrison.Light, heavy = Garrison == Garrison.Reinforced;
            List<EnemyAsset> l = new List<EnemyAsset>();
            // vehicles in revetments on the crest (offsets from the target point, yaw)
            Tank(l, "Tank 1", -24, -18, 188);
            Tank(l, "Tank 2", 22, -14, 174);
            if (!light) Tank(l, "Tank 3", -2, -36, 181);
            if (heavy) { Tank(l, "Tank 4", -34, -36, 185); Tank(l, "Tank 5", 30, -34, 178); }
            Add(l, AssetKind.Launcher, "Rocket launcher", -31, 15, 200, 1200, 0, 0.9);
            if (!light)
            {
                EnemyAsset radar = Add(l, AssetKind.Radar, "Radar", 17, 19, 160, 900, 0.8, 0.9);
                radar.RadarRange = 2500;
            }
            Add(l, AssetKind.Truck, "Supply truck", 34, 13, 182, 80, 0, 0.95);
            if (!light)
            {
                EnemyAsset aa = Add(l, AssetKind.AaGun, "AA gun", -9, 2, 185, 300, 1.0, 0.9);
                aa.Range = 900; aa.BurstPeriod = 2.0; aa.HitProb = 0.08; aa.VisualRange = 700;
            }
            if (heavy)
            {
                EnemyAsset aa2 = Add(l, AssetKind.AaGun, "AA gun 2", 8, -2, 175, 300, 1.0, 0.9);
                aa2.Range = 900; aa2.BurstPeriod = 2.0; aa2.HitProb = 0.08; aa2.VisualRange = 700;
            }

            // infantry positions
            MgNest(l, "MG nest east", 132);
            MgNest(l, "MG nest west", 230);
            EnemyAsset pb = Add(l, AssetKind.Pillbox, "Pillbox", 0, -93, 180, 40, 0.4, 0.35);
            pb.Range = 500; pb.BurstPeriod = 1.5; pb.HitProb = 0.05; pb.VisualRange = 450; pb.ArcHalfDeg = 65;
            Add(l, AssetKind.Dugout, "Dugout east", 44, -4, 180, 30, 0, 0.3);
            Add(l, AssetKind.Dugout, "Dugout west", -46, -2, 180, 30, 0, 0.3);
            Add(l, AssetKind.Dugout, "Command dugout", -12, 42, 180, 150, 0, 0.3);
            Add(l, AssetKind.SupplyDump, "Supply dump", 25, 36, 15, 200, 0, 0.85);
            // riflemen along the fire trench: they shoot at low drones but are not worth a Kamikaze
            foreach (double bearing in new[] { 118.0, 160.0, 200.0, 242.0 })
            {
                double a = bearing * Math.PI / 180.0;
                EnemyAsset s = Add(l, AssetKind.Squad, "Rifle squad", Math.Sin(a) * 84, Math.Cos(a) * 84, bearing, 0, 0.2, 0);
                s.Targetable = false;
                s.Range = 260; s.BurstPeriod = 2.0; s.HitProb = 0.04; s.VisualRange = 350; s.Suppressible = true;
            }
            return l;
        }

        static void Tank(List<EnemyAsset> l, string name, double dx, double dz, double yaw)
        {
            EnemyAsset t = Add(l, AssetKind.Tank, name, dx, dz, yaw, 2000, 0.3, 0.5);
            // the commander's anti-aircraft machine gun
            t.Range = 600; t.BurstPeriod = 2.5; t.HitProb = 0.03; t.VisualRange = 400;
        }

        static void MgNest(List<EnemyAsset> l, string name, double bearingDeg)
        {
            double a = bearingDeg * Math.PI / 180.0;
            EnemyAsset m = Add(l, AssetKind.MgNest, name, Math.Sin(a) * 90.5, Math.Cos(a) * 90.5, bearingDeg, 15, 0.5, 0.8);
            m.Range = 500; m.BurstPeriod = 1.5; m.HitProb = 0.05; m.VisualRange = 450; m.Suppressible = true;
        }

        static EnemyAsset Add(List<EnemyAsset> l, AssetKind kind, string name, double dx, double dz, double yaw,
                              double value, double threat, double killProb)
        {
            EnemyAsset a = new EnemyAsset();
            a.Id = l.Count;
            a.Kind = kind;
            a.Name = name;
            a.X = TerrainModel.TargetX + dx;
            a.Z = TerrainModel.TargetZ + dz;
            a.YawDeg = yaw;
            a.Value = value;
            a.Threat = threat;
            a.KillProb = killProb;
            l.Add(a);
            return a;
        }
    }
}
