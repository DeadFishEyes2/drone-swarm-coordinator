using System.Collections.Generic;
using UnityEngine;

namespace Patr.Viewer
{
    /// <summary>
    /// Effects driven by replay time, so they stay correct when the user pauses, scrubs or restarts:
    /// an effect plays when the replay clock passes its trigger time and is cleared when the clock goes back.
    /// </summary>
    public sealed class FxEvent
    {
        public double T;
        public Vector3 Pos;
        public float FlashRange, FlashIntensity;
        public readonly List<ParticleSystem> Systems = new List<ParticleSystem>();
        public Light Flash;
        public GameObject Root;
        public bool Lingering;      // keeps burning (looping fire + smoke)
        bool fired;

        /// <summary>Brings the particles to the state they have dt seconds after the trigger.</summary>
        void SimulateTo(double dt, bool paused)
        {
            if (!Lingering && dt > 16.0)
            {
                // everything of a one-shot explosion has died out by now
                for (int i = 0; i < Systems.Count; i++) Systems[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                return;
            }
            // a burning wreck reaches a steady state after ~14 s, so there is no need to simulate further back
            float t = (float)System.Math.Min(dt, 14.0);
            for (int i = 0; i < Systems.Count; i++)
            {
                // Simulate() is scaled by simulationSpeed, which is 0 while the replay is paused
                ParticleSystem.MainModule main = Systems[i].main;
                main.simulationSpeed = 1f;
                Systems[i].Simulate(t, true, true, true);
                if (!paused) Systems[i].Play(true);
            }
        }

        /// <param name="jump">the replay clock jumped (scrub, restart, scripted shot): re-simulate to the new time</param>
        public void Sync(double now, bool paused, float playbackSpeed, bool jump)
        {
            double dt = now - T;
            if (fired && jump && dt >= 0) SimulateTo(dt, paused);
            if (dt < 0)
            {
                if (fired)
                {
                    for (int i = 0; i < Systems.Count; i++) Systems[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    fired = false;
                }
                if (Flash != null) Flash.enabled = false;
                return;
            }
            if (!fired)
            {
                fired = true;
                if (dt > 0.25) SimulateTo(dt, paused);
                else for (int i = 0; i < Systems.Count; i++) Systems[i].Play(true);
            }
            for (int i = 0; i < Systems.Count; i++)
            {
                ParticleSystem.MainModule main = Systems[i].main;
                main.simulationSpeed = paused ? 0f : Mathf.Clamp(playbackSpeed, 0.25f, 2f);
            }
            if (Flash != null)
            {
                float k = Mathf.Exp(-(float)dt * 7f);
                Flash.enabled = k > 0.01f;
                Flash.intensity = FlashIntensity * k;
            }
        }
    }

    public static class Fx
    {
        static Material smokeMat, fireMat, dustMat, debrisMat;

        static void Init()
        {
            if (smokeMat != null) return;
            smokeMat = Mats.Particle(ProcTex.Puff, false);
            fireMat = Mats.Particle(ProcTex.Puff, true);
            fireMat.SetColor("_BaseColor", new Color(4f, 4f, 4f, 1f));   // particle colours are LDR; HDR comes from here (bloom)
            dustMat = Mats.Particle(ProcTex.Puff, false);
            debrisMat = Mats.Solid(new Color(0.05f, 0.045f, 0.04f), 0.2f);
        }

        static ParticleSystem MakeSystem(Transform parent, string name, Material mat)
        {
            GameObject g = new GameObject(name);
            g.transform.SetParent(parent, false);
            ParticleSystem ps = g.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            ParticleSystemRenderer r = g.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sortMode = ParticleSystemSortMode.Distance;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        static AnimationCurve Curve(params float[] kv)
        {
            AnimationCurve c = new AnimationCurve();
            for (int i = 0; i + 1 < kv.Length; i += 2) c.AddKey(kv[i], kv[i + 1]);
            for (int i = 0; i < c.length; i++) c.SmoothTangents(i, 0f);
            return c;
        }

        static Gradient Grad(Color c0, Color c1, Color c2, float a0, float a1, float a2)
        {
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(c0, 0f), new GradientColorKey(c1, 0.35f), new GradientColorKey(c2, 1f) },
                new[] { new GradientAlphaKey(a0, 0f), new GradientAlphaKey(a1, 0.3f), new GradientAlphaKey(a2, 1f) });
            return g;
        }

        /// <summary>
        /// Explosion at a point: flash, fireball, debris, dust and a rising smoke column.
        /// scale 1 = warhead of an FPV drone (~2 kg), larger values for secondary detonations.
        /// lingering = burning wreck that keeps smoking (looping fire + smoke).
        /// </summary>
        public static FxEvent Explosion(Transform parent, Vector3 pos, double t, float scale, bool lingering, int seed)
        {
            Init();
            FxEvent e = new FxEvent();
            e.T = t;
            e.Pos = pos;
            e.Lingering = lingering;
            e.Root = new GameObject("FX explosion @" + t.ToString("F1"));
            e.Root.transform.SetParent(parent, false);
            e.Root.transform.position = pos;

            // fireball
            ParticleSystem fire = MakeSystem(e.Root.transform, "Fireball", fireMat);
            ParticleSystem.MainModule fm = fire.main;
            fm.duration = 0.5f; fm.loop = false;
            fm.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.8f);
            fm.startSpeed = new ParticleSystem.MinMaxCurve(4f * scale, 12f * scale);
            fm.startSize = new ParticleSystem.MinMaxCurve(2.5f * scale, 5f * scale);
            fm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            fm.startColor = new Color(1f, 0.62f, 0.25f, 1f);
            fm.gravityModifier = -0.15f;
            fm.maxParticles = 200;
            ParticleSystem.EmissionModule fe = fire.emission;
            fe.rateOverTime = 0f;
            fe.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)(26 * Mathf.Sqrt(scale))) });
            ParticleSystem.ShapeModule fs = fire.shape;
            fs.shapeType = ParticleSystemShapeType.Hemisphere;
            fs.radius = 0.8f * scale;
            ParticleSystem.SizeOverLifetimeModule fsl = fire.sizeOverLifetime;
            fsl.enabled = true;
            fsl.size = new ParticleSystem.MinMaxCurve(1f, Curve(0f, 0.4f, 0.3f, 1f, 1f, 1.3f));
            ParticleSystem.ColorOverLifetimeModule fcl = fire.colorOverLifetime;
            fcl.enabled = true;
            fcl.color = Grad(new Color(1f, 0.85f, 0.6f), new Color(1f, 0.42f, 0.1f), new Color(0.12f, 0.04f, 0.02f), 1f, 0.9f, 0f);
            ParticleSystem.LimitVelocityOverLifetimeModule flv = fire.limitVelocityOverLifetime;
            flv.enabled = true; flv.dampen = 0.25f; flv.limit = 1f;
            e.Systems.Add(fire);

            // debris
            ParticleSystem deb = MakeSystem(e.Root.transform, "Debris", debrisMat);
            ParticleSystemRenderer dr = deb.GetComponent<ParticleSystemRenderer>();
            dr.renderMode = ParticleSystemRenderMode.Mesh;
            dr.mesh = DebrisMesh();
            dr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            ParticleSystem.MainModule dm = deb.main;
            dm.duration = 0.2f; dm.loop = false;
            dm.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 3f);
            dm.startSpeed = new ParticleSystem.MinMaxCurve(12f * Mathf.Sqrt(scale), 30f * Mathf.Sqrt(scale));
            dm.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.18f * scale);
            dm.startRotation3D = true;
            dm.startRotationX = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            dm.startRotationY = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            dm.startRotationZ = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            dm.gravityModifier = 1f;
            ParticleSystem.EmissionModule de = deb.emission;
            de.rateOverTime = 0f;
            de.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)(14 * scale)) });
            ParticleSystem.ShapeModule ds = deb.shape;
            ds.shapeType = ParticleSystemShapeType.Cone;
            ds.angle = 55f;
            ds.radius = 0.3f;
            ds.rotation = new Vector3(-90f, 0f, 0f);
            ParticleSystem.RotationOverLifetimeModule drl = deb.rotationOverLifetime;
            drl.enabled = true; drl.separateAxes = true;
            drl.x = new ParticleSystem.MinMaxCurve(-8f, 8f); drl.y = new ParticleSystem.MinMaxCurve(-8f, 8f); drl.z = new ParticleSystem.MinMaxCurve(-8f, 8f);
            ParticleSystem.CollisionModule dc = deb.collision;
            dc.enabled = true; dc.type = ParticleSystemCollisionType.Planes;
            dc.SetPlane(0, MakeGroundPlane(e.Root.transform, pos));
            dc.bounce = 0.2f; dc.dampen = 0.6f; dc.lifetimeLoss = 0f;
            e.Systems.Add(deb);

            // dust skirt along the ground
            ParticleSystem dust = MakeSystem(e.Root.transform, "Dust", dustMat);
            ParticleSystem.MainModule um = dust.main;
            um.duration = 0.3f; um.loop = false;
            um.startLifetime = new ParticleSystem.MinMaxCurve(3f, 6f);
            um.startSpeed = new ParticleSystem.MinMaxCurve(6f * scale, 14f * scale);
            um.startSize = new ParticleSystem.MinMaxCurve(3f * scale, 6f * scale);
            um.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            um.startColor = new Color(0.55f, 0.48f, 0.38f, 0.8f);
            um.gravityModifier = 0.02f;
            ParticleSystem.EmissionModule ue = dust.emission;
            ue.rateOverTime = 0f;
            ue.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)(18 * Mathf.Sqrt(scale))) });
            ParticleSystem.ShapeModule us = dust.shape;
            us.shapeType = ParticleSystemShapeType.Circle;
            us.radius = 1.5f * scale;
            us.rotation = new Vector3(-90f, 0f, 0f);
            ParticleSystem.SizeOverLifetimeModule usl = dust.sizeOverLifetime;
            usl.enabled = true; usl.size = new ParticleSystem.MinMaxCurve(1f, Curve(0f, 0.5f, 1f, 2.2f));
            ParticleSystem.ColorOverLifetimeModule ucl = dust.colorOverLifetime;
            ucl.enabled = true;
            ucl.color = Grad(Color.white, Color.white, Color.white, 0.8f, 0.5f, 0f);
            ParticleSystem.LimitVelocityOverLifetimeModule ulv = dust.limitVelocityOverLifetime;
            ulv.enabled = true; ulv.dampen = 0.15f; ulv.limit = 0.5f;
            e.Systems.Add(dust);

            // smoke column
            ParticleSystem smoke = MakeSystem(e.Root.transform, "Smoke", smokeMat);
            ParticleSystem.MainModule sm = smoke.main;
            sm.duration = lingering ? 10f : 2.5f;
            sm.loop = lingering;
            // burning wrecks: a thinner, rising column; the detonation itself: one big dark puff
            float smokeSize = lingering ? 0.5f : 1f;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(7f, 13f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4f * Mathf.Sqrt(scale));
            sm.startSize = new ParticleSystem.MinMaxCurve(3f * scale * smokeSize, 6f * scale * smokeSize);
            sm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            sm.startColor = lingering
                ? new ParticleSystem.MinMaxGradient(new Color(0.17f, 0.16f, 0.15f, 0.55f), new Color(0.34f, 0.33f, 0.31f, 0.4f))
                : new ParticleSystem.MinMaxGradient(new Color(0.13f, 0.12f, 0.11f, 0.9f), new Color(0.3f, 0.29f, 0.27f, 0.75f));
            sm.gravityModifier = -0.05f;
            sm.maxParticles = 400;
            ParticleSystem.EmissionModule se = smoke.emission;
            se.rateOverTime = lingering ? 2.5f * scale : 0f;
            se.SetBursts(new[] { new ParticleSystem.Burst(0.05f, (short)(14 * Mathf.Sqrt(scale))) });
            ParticleSystem.ShapeModule ss = smoke.shape;
            ss.shapeType = ParticleSystemShapeType.Cone;
            ss.angle = 12f; ss.radius = 1.2f * scale;
            ss.rotation = new Vector3(-90f, 0f, 0f);
            ParticleSystem.SizeOverLifetimeModule ssl = smoke.sizeOverLifetime;
            ssl.enabled = true; ssl.size = new ParticleSystem.MinMaxCurve(1f, Curve(0f, 0.6f, 1f, lingering ? 3f : 4f));
            ParticleSystem.ColorOverLifetimeModule scl = smoke.colorOverLifetime;
            scl.enabled = true;
            scl.color = Grad(new Color(0.6f, 0.5f, 0.45f), Color.white, Color.white, 0f, 0.9f, 0f);
            ParticleSystem.VelocityOverLifetimeModule svl = smoke.velocityOverLifetime;
            svl.enabled = true; svl.space = ParticleSystemSimulationSpace.World;
            svl.x = new ParticleSystem.MinMaxCurve(1.6f, 2.4f);   // light wind drift
            svl.y = new ParticleSystem.MinMaxCurve(0.8f, 2.0f);
            svl.z = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
            ParticleSystem.NoiseModule sn = smoke.noise;
            sn.enabled = true; sn.strength = 0.6f; sn.frequency = 0.25f; sn.scrollSpeed = 0.2f;
            e.Systems.Add(smoke);

            if (lingering)
            {
                ParticleSystem flames = MakeSystem(e.Root.transform, "Flames", fireMat);
                ParticleSystem.MainModule lm = flames.main;
                lm.duration = 5f; lm.loop = true;
                lm.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.1f);
                lm.startSpeed = new ParticleSystem.MinMaxCurve(1f, 3f);
                lm.startSize = new ParticleSystem.MinMaxCurve(1.2f * scale, 2.6f * scale);
                lm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                lm.startColor = new Color(1f, 0.55f, 0.2f, 1f);
                lm.gravityModifier = -0.3f;
                ParticleSystem.EmissionModule le = flames.emission;
                le.rateOverTime = 22f * scale;
                ParticleSystem.ShapeModule ls = flames.shape;
                ls.shapeType = ParticleSystemShapeType.Box;
                ls.scale = new Vector3(3f * scale, 0.5f, 3f * scale);
                ParticleSystem.ColorOverLifetimeModule lcl = flames.colorOverLifetime;
                lcl.enabled = true;
                lcl.color = Grad(new Color(1f, 0.7f, 0.3f), new Color(0.9f, 0.3f, 0.07f), new Color(0.1f, 0.03f, 0.01f), 0f, 1f, 0f);
                ParticleSystem.SizeOverLifetimeModule lsl = flames.sizeOverLifetime;
                lsl.enabled = true; lsl.size = new ParticleSystem.MinMaxCurve(1f, Curve(0f, 1f, 1f, 0.3f));
                e.Systems.Add(flames);
            }

            // flash light (drives a short burst of light onto the ground and nearby objects)
            GameObject lg = new GameObject("Flash");
            lg.transform.SetParent(e.Root.transform, false);
            lg.transform.localPosition = new Vector3(0f, 2f * scale, 0f);
            e.Flash = lg.AddComponent<Light>();
            e.Flash.type = LightType.Point;
            e.Flash.color = new Color(1f, 0.6f, 0.3f);
            e.Flash.range = 60f * scale;
            e.Flash.shadows = LightShadows.None;
            e.Flash.enabled = false;
            e.FlashIntensity = 40f * scale;
            return e;
        }

        /// <summary>Thin grey smoke trail behind a falling, damaged drone.</summary>
        public static ParticleSystem SmokeTrail(Transform follow)
        {
            Init();
            ParticleSystem ps = MakeSystem(follow, "SmokeTrail", smokeMat);
            ParticleSystem.MainModule m = ps.main;
            m.duration = 5f; m.loop = true;
            m.startLifetime = new ParticleSystem.MinMaxCurve(2f, 4f);
            m.startSpeed = 0.3f;
            m.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1.2f);
            m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            m.startColor = new Color(0.18f, 0.17f, 0.16f, 0.8f);
            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = 0f;
            em.rateOverDistance = 2.5f;
            ParticleSystem.ShapeModule sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.1f;
            ParticleSystem.SizeOverLifetimeModule sl = ps.sizeOverLifetime;
            sl.enabled = true; sl.size = new ParticleSystem.MinMaxCurve(1f, Curve(0f, 0.5f, 1f, 3f));
            ParticleSystem.ColorOverLifetimeModule cl = ps.colorOverLifetime;
            cl.enabled = true;
            cl.color = Grad(Color.white, Color.white, Color.white, 0.9f, 0.6f, 0f);
            return ps;
        }

        static Transform MakeGroundPlane(Transform parent, Vector3 pos)
        {
            GameObject g = new GameObject("GroundPlane");
            g.transform.SetParent(parent, false);
            g.transform.position = new Vector3(pos.x, pos.y - 0.2f, pos.z);
            return g.transform;
        }

        static Mesh debris;
        static Mesh DebrisMesh()
        {
            if (debris != null) return debris;
            MeshBuilder mb = new MeshBuilder();
            mb.Box(0, Vector3.zero, new Vector3(1f, 0.25f, 0.6f), Quaternion.Euler(10f, 20f, 5f));
            debris = mb.ToMesh("debris");
            return debris;
        }
    }
}
