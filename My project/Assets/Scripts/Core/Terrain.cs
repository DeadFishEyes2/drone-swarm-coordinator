using System;

namespace Patr.Core
{
    public struct Hill
    {
        public double X, Z, Radius, Height;

        public Hill(double x, double z, double radius, double height)
        {
            X = x; Z = z; Radius = radius; Height = height;
        }
    }

    /// <summary>
    /// The part of the landscape that matters for radio links and enemy fire: the hills. World coordinates in
    /// metres, x east, z north, the ground control station at the origin and the target at (TargetX, TargetZ).
    /// Heights are above the plain the hills stand on. The 3D viewer builds its terrain from the same list
    /// (plus small-scale relief that is ignored here), so what blocks a link in the core is a hill on screen.
    /// </summary>
    public static class TerrainModel
    {
        public const double TargetX = 0, TargetZ = 700;

        /// <summary>The hills of the default map ("Rolling steppe").</summary>
        public static readonly Hill[] DefaultHills =
        {
            new Hill(-1150, 300, 760, 85), new Hill(1250, 1500, 850, 110), new Hill(950, -850, 600, 70),
            new Hill(-950, 1750, 700, 90), new Hill(1500, 450, 600, 75), new Hill(-1650, -900, 650, 80),
            new Hill(250, 1700, 700, 95),
            // "Hill 45": between the ground station and the friendly outpost, so the outpost's drop zone is
            // in radio shadow and needs a relay
            new Hill(-250, 240, 230, 45),
        };

        // the current map (set by Maps.Apply)
        public static Hill[] Hills = DefaultHills;
        public static double Relief = 1.0;       // scale of the rolling ground in the viewer
        public static int Variant = 0;           // noise shift in the viewer
        public static string MapKey = "Rolling steppe";

        // the hill the enemy strongpoint sits on: a plateau that falls away smoothly
        public const double FortHillHeight = 32, FortHillInner = 45, FortHillOuter = 380, FortHillOffsetZ = -15;

        /// <summary>Height of one hill at (x, z). radiusScale lets the viewer make the outline irregular.</summary>
        public static double HillHeight(Hill h, double x, double z, double radiusScale = 1.0)
        {
            double dx = x - h.X, dz = z - h.Z;
            double r = h.Radius * radiusScale;
            double d2 = dx * dx + dz * dz;
            if (d2 >= r * r) return 0;
            double t = 1 - Math.Sqrt(d2) / r;
            return h.Height * t * t * (3 - 2 * t);
        }

        public static double FortHill(double x, double z)
        {
            double dx = x - TargetX, dz = z - (TargetZ + FortHillOffsetZ);
            double d = Math.Sqrt(dx * dx + dz * dz);
            return FortHillHeight * (1 - Smooth(FortHillInner, FortHillOuter, d));
        }

        public static double Ground(double x, double z)
        {
            double h = FortHill(x, z);
            for (int i = 0; i < Hills.Length; i++) h += HillHeight(Hills[i], x, z);
            return h;
        }

        /// <summary>True when the straight line between two points clears the hills (heights above the plain).</summary>
        public static bool LineOfSight(double x0, double z0, double h0, double x1, double z1, double h1)
        {
            double dx = x1 - x0, dz = z1 - z0;
            double dist = Math.Sqrt(dx * dx + dz * dz);
            int n = Math.Max(2, (int)Math.Ceiling(dist / 25.0));
            for (int i = 1; i < n; i++)
            {
                double f = (double)i / n;
                if (Ground(x0 + dx * f, z0 + dz * f) > h0 + (h1 - h0) * f - 0.5) return false;
            }
            return true;
        }

        public static double Smooth(double e0, double e1, double x)
        {
            double t = (x - e0) / (e1 - e0);
            if (t < 0) t = 0; else if (t > 1) t = 1;
            return t * t * (3 - 2 * t);
        }
    }
}
