using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Patr.Viewer
{
    /// <summary>
    /// Lighting, sky, haze and post-processing for a realistic daylight look in URP:
    /// a CC0 HDRI sky (Poly Haven "Kloofendal 48d Partly Cloudy (Pure Sky)") with the sun light aligned
    /// to the sun in the image, exponential haze matched to the horizon colour, a sky reflection probe,
    /// ACES tonemapping, bloom, mild colour grading and SMAA.
    /// Falls back to Unity's procedural sky when the HDRI is not in Resources.
    /// </summary>
    public static class Atmosphere
    {
        const string SkyFile = "kloofendal_48d_partly_cloudy_puresky_4k";

        // Sun position measured in the HDRI (brightest pixel), as a direction in the panorama's own frame
        // (Unity Skybox/Panoramic convention: u = 0.5 - atan2(z, x) / 2pi, v = 1 - acos(y) / pi).
        static readonly Vector3 SunInImage = new Vector3(0.5530f, 0.7430f, -0.3769f);

        // Where we want the sun in the world: compass bearing from +z (north) towards +x (east).
        const float SunBearing = 56f;

        public static Light Sun { get; private set; }
        public static Volume Post { get; private set; }
        static MotionBlur motionBlur;

        public static void Setup(Camera cam)
        {
            // Turn off lights and volumes that came with the scene template.
            foreach (Light l in Object.FindObjectsOfType<Light>())
                if (l.type == LightType.Directional) l.gameObject.SetActive(false);
            foreach (Volume v in Object.FindObjectsOfType<Volume>()) v.enabled = false;

            Vector3 toSun = SetupSky();

            GameObject sg = new GameObject("Sun");
            Sun = sg.AddComponent<Light>();
            Sun.type = LightType.Directional;
            Sun.color = new Color(1f, 0.955f, 0.89f);
            Sun.intensity = 2.1f;
            Sun.shadows = LightShadows.Soft;
            Sun.shadowStrength = 0.9f;
            sg.transform.rotation = Quaternion.LookRotation(-toSun);
            RenderSettings.sun = Sun;

            // Ambient light: sky / horizon / ground gradient taken from the HDRI (zenith, horizon) and the terrain.
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.50f, 0.58f, 0.72f);
            RenderSettings.ambientEquatorColor = new Color(0.55f, 0.58f, 0.60f);
            RenderSettings.ambientGroundColor = new Color(0.23f, 0.22f, 0.17f);
            RenderSettings.ambientIntensity = 1f;

            // Aerial perspective: exponential-squared haze in the horizon colour of the sky.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.00028f;
            RenderSettings.fogColor = new Color(0.68f, 0.72f, 0.79f);

            // Reflections of the sky on glossy surfaces (canopies, glass, wet-looking metal).
            GameObject pg = new GameObject("Sky reflection probe");
            pg.transform.position = new Vector3(0f, 200f, 350f);
            ReflectionProbe probe = pg.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.size = new Vector3(20000f, 4000f, 20000f);
            probe.resolution = 256;
            probe.hdr = true;
            probe.cullingMask = 0;           // sky only
            probe.clearFlags = ReflectionProbeClearFlags.Skybox;
            probe.importance = 0;
            probe.RenderProbe();

            SetupPost();
            SetupCamera(cam);
        }

        /// <summary>Configures the skybox and returns the direction towards the sun (world space).</summary>
        static Vector3 SetupSky()
        {
            Texture2D hdri = Resources.Load<Texture2D>(Mats.SkyFolder + SkyFile);
            Shader pano = Shader.Find("Skybox/Panoramic");
            if (hdri != null && pano != null)
            {
                // Rotate the panorama so its sun sits at SunBearing. The shader shows image direction t at
                // world direction R(rot) * t, where R rotates about +y (angles measured from +x towards +z).
                float imageAngle = Mathf.Atan2(SunInImage.z, SunInImage.x) * Mathf.Rad2Deg;
                Vector3 wantedFlat = Quaternion.Euler(0f, SunBearing, 0f) * Vector3.forward;
                float worldAngle = Mathf.Atan2(wantedFlat.z, wantedFlat.x) * Mathf.Rad2Deg;
                float rot = Mathf.Repeat(worldAngle - imageAngle, 360f);

                Material sky = new Material(pano);
                sky.SetTexture("_MainTex", hdri);
                sky.SetFloat("_Mapping", 1f);      // latitude-longitude layout
                sky.SetFloat("_ImageType", 0f);    // 360 degrees
                sky.SetFloat("_Rotation", rot);
                sky.SetFloat("_Exposure", 1.0f);
                sky.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f, 0.5f));
                RenderSettings.skybox = sky;

                float elev = Mathf.Asin(Mathf.Clamp(SunInImage.y, -1f, 1f));
                return new Vector3(wantedFlat.x * Mathf.Cos(elev), Mathf.Sin(elev), wantedFlat.z * Mathf.Cos(elev)).normalized;
            }

            Shader proc = Shader.Find("Skybox/Procedural");
            Vector3 dir = (Quaternion.Euler(0f, SunBearing, 0f) * new Vector3(0f, 0.74f, 0.67f)).normalized;
            if (proc != null)
            {
                Material sky = new Material(proc);
                sky.SetFloat("_SunSize", 0.035f);
                sky.SetFloat("_AtmosphereThickness", 0.9f);
                sky.SetColor("_SkyTint", new Color(0.5f, 0.55f, 0.65f));
                sky.SetColor("_GroundColor", new Color(0.37f, 0.36f, 0.33f));
                sky.SetFloat("_Exposure", 1.25f);
                RenderSettings.skybox = sky;
            }
            return dir;
        }

        static void SetupPost()
        {
            VolumeProfile prof = ScriptableObject.CreateInstance<VolumeProfile>();

            Tonemapping tm = prof.Add<Tonemapping>(true);
            tm.mode.Override(TonemappingMode.ACES);

            ColorAdjustments ca = prof.Add<ColorAdjustments>(true);
            ca.postExposure.Override(0.15f);
            ca.contrast.Override(12f);
            ca.saturation.Override(-4f);
            ca.colorFilter.Override(Color.white);
            ca.hueShift.Override(0f);

            WhiteBalance wb = prof.Add<WhiteBalance>(true);
            wb.temperature.Override(0f);
            wb.tint.Override(0f);

            Bloom bloom = prof.Add<Bloom>(true);
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.35f);
            bloom.scatter.Override(0.68f);
            bloom.highQualityFiltering.Override(true);
            bloom.tint.Override(Color.white);
            bloom.dirtIntensity.Override(0f);

            Vignette vig = prof.Add<Vignette>(true);
            vig.intensity.Override(0.2f);
            vig.smoothness.Override(0.45f);
            vig.color.Override(Color.black);
            vig.center.Override(new Vector2(0.5f, 0.5f));
            vig.rounded.Override(false);

            motionBlur = prof.Add<MotionBlur>(true);
            motionBlur.mode.Override(MotionBlurMode.CameraOnly);
            motionBlur.quality.Override(MotionBlurQuality.Medium);
            motionBlur.intensity.Override(0f);
            motionBlur.clamp.Override(0.05f);

            GameObject vg = new GameObject("Post-processing");
            Post = vg.AddComponent<Volume>();
            Post.isGlobal = true;
            Post.priority = 100f;
            Post.sharedProfile = prof;
        }

        /// <summary>Camera motion blur: on for the chase/FPV cameras, off for the overview.</summary>
        public static void SetMotionBlur(float intensity)
        {
            if (motionBlur != null) motionBlur.intensity.Override(intensity);
        }

        static void SetupCamera(Camera cam)
        {
            cam.allowHDR = true;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.nearClipPlane = 0.5f;
            cam.farClipPlane = 12000f;
            UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
            if (data != null)
            {
                data.renderPostProcessing = true;
                data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                data.antialiasingQuality = AntialiasingQuality.High;
                data.renderShadows = true;
                data.stopNaN = true;
            }
        }
    }
}
