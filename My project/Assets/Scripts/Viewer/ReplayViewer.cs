using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Patr.Core;
using Patr.Viewer;

/// <summary>
/// 3D replay and mission interface of one run. Press Play in any scene and it builds itself (partial class,
/// one file per concern):
///   ReplayViewer.cs          clock, drones, flight paths, effects planning, camera, scripted screenshots
///   ReplayViewer.UI.cs       uGUI framework: top bar, playback bar, event log, shared helpers
///   ReplayViewer.UIMap.cs    F2 satellite map with overlays
///   ReplayViewer.UIPages.cs  the other screens (3D overlay, Drones, Channels, Identification, Feeds, Setup, Help)
///   ReplayViewer.Battle.cs   tracers, shoot-downs, impacts, outpost, battle log and map icons
/// What is drawn: the generated world (Realism/WorldBuilder*), the ground station (the "server") with its mast,
/// the enemy strongpoint, the friendly outpost, drones flying the core's flight plans, and a beam from the mast
/// to every drone currently holding a channel. All motion and effects are functions of the replay clock, so
/// pausing and scrubbing stay consistent. What matters for the results is computed by Patr.Core.
///
/// Keys: Space pause | 1-5 strategy | N next seed | J jamming | R restart | -/= speed
///       F1..F8 screens (3D view, map, drones, channels, identification, feeds, setup, help)
///       C camera overview/chase/FPV | Tab next drone | T top view | WASD pan | right mouse orbit | wheel zoom
///       V true/enlarged drone size | M detailed/Blender models | O overlays | H hide HUD | K reconnect CV | F12 screenshot
///       Esc back to the start menu (ReplayViewer.Menu.cs)
/// </summary>
public partial class ReplayViewer : MonoBehaviour
{

    // ---------- layout of the world (metres) ----------
    const float TargetZ = 700f;
    const int BeamPoints = 12;
    static readonly Vector3 Gravity = new Vector3(0f, -9.81f, 0f);
    readonly Keyframe[] beamKeys = new Keyframe[BeamPoints];

    // ---------- data ----------
    class Interval
    {
        public int Req, Drone, Channel;
        public double A, B;
        public DroneType Type;
        public RequestKind Kind;
    }

    class DroneView
    {
        public int Id;
        public DroneType Type;
        public DroneRig Rig;
        public Vector2 Start, End;          // horizontal positions (x, z)
        public Vector3 Aim;                 // Kamikaze: impact point
        public int AimIndex = -1;
        public float Alt;                   // flight height above ground (m)
        public float Phase;
        public double LostAt = double.PositiveInfinity;
        public Vector3 LostPos, LostVel;
        public Quaternion LostRot = Quaternion.identity;
        public double CrashAt = double.PositiveInfinity;
        public Vector3 CrashPos;
        public double FinalRelease = double.PositiveInfinity;   // Kamikaze: final (lock-on) request released
        public double FinalDone = double.PositiveInfinity;      // ... and completed: autonomous from here on
        public Vector3 Pos;
        public float Yaw;
        public Quaternion TargetRot = Quaternion.identity;
        public ParticleSystem Trail;
        public bool Visible = true;
        public DronePlan Plan;              // the core's flight plan (null in the channel-only scenario)
        public double GoneAt = double.PositiveInfinity;   // impact (Kamikaze) or expended (decoy leading the strike)
        public int AssetId = -1;            // enemy asset a Kamikaze is sent against
        public bool Airborne = true;
    }

    enum CamMode { Overview, Chase, Fpv }

    SyncStrikeParams prm = new SyncStrikeParams();
    List<IChannelStrategy> strategies;
    int strategyIndex = 2;                  // start with EDF
    int seed = 0;
    bool jammed = false;
    double jamStart = 85, jamEnd = 115;     // the jamming window and strength (from the start menu)
    int jamLost = 1;

    Scenario sc;
    RunResult res;
    MissionRun mission;
    Identification ident;                 // Recon target identification (computer vision on uploaded images)
    CvDetector cv;
    double strikeLaunch = double.PositiveInfinity, strikeArrival = double.PositiveInfinity;
    bool uiHiddenForShot;                 // scripted screenshots of the 3D scene without the interface
    Material ringSuspected, ringConfirmed;
    Dictionary<int, ChannelRequest> reqById = new Dictionary<int, ChannelRequest>();
    List<Interval> intervals = new List<Interval>();
    List<DroneView> drones = new List<DroneView>();
    Dictionary<int, DroneView> droneById = new Dictionary<int, DroneView>();
    List<FxEvent> fx = new List<FxEvent>();
    double[] vehicleHitAt = new double[0];

    public float modelYawOffset = 0f;   // Blender models only: change to 90 / 180 / -90 if they fly sideways or backwards
    bool blenderModels = false;

    double time;
    double lastTime = -1;
    float speed = 4f;
    bool paused;

    // ---------- scene objects ----------
    World world;
    Transform worldRoot;
    Transform droneRoot;
    Transform fxRoot;
    LineRenderer[] beams = new LineRenderer[0];
    LineRenderer targetRing;
    Camera cam;

    // ---------- camera ----------
    CamMode camMode = CamMode.Overview;
    int follow;                                   // index into drones
    float yaw = -12f, pitch = 30f, dist = 950f;
    Vector3 focus = new Vector3(0f, 0f, 330f);
    float chaseYaw = 0f, chasePitch = 14f, chaseScale = 1f;
    Vector3 camPos;
    bool snapCamera = true;
    bool autoScale = true, overlays = true, hud = true;
    bool shotMode;

    static readonly Color[] ChannelColors =
    {
        new Color(0.25f, 0.85f, 1f), new Color(1f, 0.85f, 0.2f), new Color(0.5f, 1f, 0.4f), new Color(1f, 0.45f, 0.8f),
        new Color(0.7f, 0.6f, 1f), new Color(1f, 0.6f, 0.25f), new Color(0.4f, 1f, 0.9f), new Color(0.9f, 0.9f, 0.9f)
    };


    // =====================================================================================

    void Awake()
    {
        strategies = Experiment.DefaultStrategies();
        if (BatchMode()) StartMission();       // scripted runs use the default choices
        else ShowMenu();                        // otherwise the start menu comes first (ReplayViewer.Menu.cs)
    }

    void Start()
    {
        string menuDir = CommandLineValue("-patrMenuShot");
        if (menuDir != null) StartCoroutine(MenuShotMode(menuDir));
        string shotDir = CommandLineValue("-patrShots");
        if (shotDir != null) StartCoroutine(ShotSequence(shotDir));
        string dataDir = CommandLineValue("-patrDataset");
        if (dataDir != null) StartCoroutine(DatasetMode(dataDir));
        string calib = CommandLineValue("-patrCalibrate");
        if (calib != null) StartCoroutine(CalibrationMode(calib));
    }

    string IdentificationReport()
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        sb.AppendLine("Strategy " + strategies[strategyIndex].Name + ", seed " + seed + ", detector: " + ident.DetectorName);
        sb.AppendLine("look  drone  taken_s  uploaded_s  range_m  elev_deg  score  fused");
        for (int i = 0; i < ident.Steps.Count; i++)
        {
            IdentificationStep s = ident.Steps[i];
            sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0,4}  {1,5}  {2,7:F1}  {3,10:F1}  {4,7:F0}  {5,8:F1}  {6,5:F2}  {7,5:F3}",
                i + 1, s.DroneId, s.CaptureTime, s.UploadedAt, s.Shot.SlantRange, s.Shot.ElevationDeg, s.Score, s.Confidence));
        }
        sb.AppendLine(ident.Confirmed ? "Confirmed at " + ident.ConfirmedAt.ToString("F1") + " s; strike arrival " + strikeArrival.ToString("F1") + " s"
                                      : "Not confirmed within " + prm.ReconHorizon + " s: strike aborted");
        sb.AppendLine("Mission: " + (res.MissionsSucceeded > 0 ? "SUCCESS" : "FAILED") + ", missed deadlines " + res.MissedDeadlines + ", drones lost " + res.DronesLost);
        return sb.ToString();
    }

    /// <summary>
    /// Scores random Recon viewpoints of the target with the detector and writes a CSV, used by
    /// Tools/CV/calibrate.py to fit the statistical stand-in detector of the headless batch runs.
    /// </summary>
    IEnumerator CalibrationMode(string csvPath)
    {
        shotMode = true;
#if UNITY_EDITOR
        UnityEditor.ShaderUtil.allowAsyncCompilation = false;
#endif
        yield return null;
        int count;
        if (!int.TryParse(CommandLineValue("-patrCount") ?? "300", out count)) count = 300;
        string frames = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(csvPath)), "calib_frames");
        System.IO.Directory.CreateDirectory(frames);
        System.Text.StringBuilder sb = new System.Text.StringBuilder("slant_m,elevation_deg,pan_err_deg,tilt_err_deg,hfov_deg,image_px,score,false_alarms,simulated\n");
        System.Random rng = new System.Random(777);
        try
        {
            for (int i = 0; i < count; i++)
            {
                // wide sweep of range and zoom, so the fall-off in pixels-on-target is measured
                ReconShot s = new ReconShot();
                s.Seed = -1; s.DroneId = 900; s.RequestId = i; s.CaptureTime = i;
                s.ImagePx = CvDetector.Px;
                double radius = 250 + rng.NextDouble() * 1350, height = 150 + rng.NextDouble() * 850, az = rng.NextDouble() * System.Math.PI * 2;
                s.X = System.Math.Cos(az) * radius; s.Y = height; s.Z = -60 + System.Math.Sin(az) * radius;
                double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble(), u3 = 1.0 - rng.NextDouble(), u4 = rng.NextDouble();
                s.PanErrDeg = System.Math.Sqrt(-2 * System.Math.Log(u1)) * System.Math.Cos(2 * System.Math.PI * u2) * prm.Camera.PointingSigmaDeg;
                s.TiltErrDeg = System.Math.Sqrt(-2 * System.Math.Log(u3)) * System.Math.Cos(2 * System.Math.PI * u4) * prm.Camera.PointingSigmaDeg;
                s.HfovDeg = 8 + rng.NextDouble() * 22;
                ShotRecord r = cv.Analyse(s);
                sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:F1},{1:F2},{2:F3},{3:F3},{4:F1},{5},{6:F4},{7},{8}",
                    s.SlantRange, s.ElevationDeg, s.PanErrDeg, s.TiltErrDeg, s.HfovDeg, s.ImagePx, r.Score, r.FalseAlarms, r.Simulated ? 1 : 0));
                if (i < 24) SaveAnnotated(r, System.IO.Path.Combine(frames, "calib_" + i.ToString("D3") + ".png"));
                Destroy(r.Image);
                if (i % 5 == 4) yield return null;
            }
            System.IO.File.WriteAllText(csvPath, sb.ToString());
            Debug.Log("PATR calibration: " + count + " shots scored by " + cv.Name + " -> " + csvPath);
        }
        finally
        {
#if UNITY_EDITOR
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(0);
#else
            Application.Quit();
#endif
        }
    }

    ReconImager imager;
    ReconImager Imager { get { if (imager == null) imager = new ReconImager(); return imager; } }

    /// <summary>Renders the labelled CV training set, then exits (batch mode).</summary>
    IEnumerator DatasetMode(string dir)
    {
        shotMode = true;
#if UNITY_EDITOR
        UnityEditor.ShaderUtil.allowAsyncCompilation = false;
#endif
        yield return null;
        int count;
        if (!int.TryParse(CommandLineValue("-patrCount") ?? "1000", out count)) count = 1000;
        try
        {
            yield return DatasetGenerator.Generate(world, Imager, dir, count, 12345);
        }
        finally
        {
#if UNITY_EDITOR
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(0);
#else
            Application.Quit();
#endif
        }
    }

    void BuildEnvironment()
    {
        worldRoot = new GameObject("World").transform;
        droneRoot = new GameObject("Drones").transform;
        fxRoot = new GameObject("Effects").transform;

        cam = Camera.main;
        if (cam == null)
        {
            GameObject c = new GameObject("Main Camera");
            c.tag = "MainCamera";
            cam = c.AddComponent<Camera>();
            c.AddComponent<AudioListener>();
        }

        Atmosphere.Setup(cam);
        world = WorldBuilder.Build(worldRoot, new Vector3(0f, 0f, TargetZ));
        focus = new Vector3(0f, world.Ground(0f, 330f), 330f);
        cv = new CvDetector(world, Imager);
        Debug.Log("PATR target identification: " + cv.Name);
        UiBuild();

        GameObject ring = new GameObject("Target marker");
        ring.layer = ReconImager.OverlayLayer;
        ring.transform.SetParent(worldRoot);
        targetRing = ring.AddComponent<LineRenderer>();
        targetRing.loop = true;
        targetRing.positionCount = 64;
        targetRing.useWorldSpace = true;
        ringSuspected = Mats.Line(new Color(1f, 0.7f, 0.1f, 0.9f), 2f);
        ringConfirmed = Mats.Line(new Color(1f, 0.2f, 0.15f, 0.9f), 2f);
        targetRing.sharedMaterial = ringSuspected;
        targetRing.startColor = targetRing.endColor = Color.white;
        targetRing.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        for (int i = 0; i < 64; i++)
        {
            float a = i * Mathf.PI * 2f / 64f;
            float x = world.Target.x + Mathf.Sin(a) * 48f, z = world.Target.z + Mathf.Cos(a) * 48f;
            targetRing.SetPosition(i, new Vector3(x, world.Ground(x, z) + 0.6f, z));
        }
    }

    // =====================================================================================
    // Run the scheduler and prepare everything the replay needs

    void Rebuild(bool keepTime)
    {
        double keep = time;
        for (int i = 0; i < drones.Count; i++) Destroy(drones[i].Rig.Root);
        drones.Clear();
        droneById.Clear();
        intervals.Clear();
        reqById.Clear();
        for (int i = 0; i < fx.Count; i++) Destroy(fx[i].Root);
        fx.Clear();
        BattleReset();

        prm.JamStart = jammed ? jamStart : -1;
        prm.JamEnd = jammed ? jamEnd : -1;
        prm.JamChannelsLost = jammed ? jamLost : 0;

        // Recon images are analysed by the CV detector as their uploads get through the channels; the strike
        // is launched when the target is confirmed (two-stage run, see Patr.Core.Missions)
        mission = Missions.TimeOnTarget(prm, seed, strategies[strategyIndex], cv, 0.05, true);
        sc = mission.Scenario;
        res = mission.Result;
        ident = mission.Identification;
        strikeLaunch = double.IsNaN(sc.StrikeLaunch) ? double.PositiveInfinity : sc.StrikeLaunch;
        strikeArrival = double.IsNaN(sc.StrikeArrival) ? double.PositiveInfinity : sc.StrikeArrival;

        for (int i = 0; i < sc.Requests.Count; i++) reqById[sc.Requests[i].Id] = sc.Requests[i];

        // drones: from the core's flight plans, or (channel-only scenario) one per drone that has requests
        battle = res.Battle;
        if (sc.Battle != null)
        {
            BattleDrones();
        }
        else
        {
            int kamikazeIndex = 0;
            foreach (ChannelRequest r in sc.Requests)
            {
                if (droneById.ContainsKey(r.DroneId)) continue;
                DroneView d = MakeDrone(r.DroneId, r.DroneType, r.DroneType == DroneType.Kamikaze ? kamikazeIndex++ : -1);
                if (d.Type == DroneType.Kamikaze) d.GoneAt = strikeArrival;
                drones.Add(d);
                droneById[r.DroneId] = d;
            }
        }
        foreach (ChannelRequest r in sc.Requests)
        {
            if (r.DroneType == DroneType.Kamikaze && !double.IsInfinity(r.CriticalFrom))
                droneById[r.DroneId].FinalRelease = r.ReleaseTime;
        }

        // service intervals and lost drones, from the event log
        Dictionary<int, Interval> open = new Dictionary<int, Interval>();
        foreach (SimEvent e in res.Events)
        {
            ChannelRequest r = reqById[e.RequestId];
            switch (e.Type)
            {
                case SimEventType.Start:
                    Interval iv = new Interval();
                    iv.Req = r.Id; iv.Drone = r.DroneId; iv.Channel = e.Channel;
                    iv.A = e.Time; iv.Type = r.DroneType; iv.Kind = r.Kind;
                    open[r.Id] = iv;
                    break;
                case SimEventType.Preempt:
                case SimEventType.Cancel:
                    CloseInterval(open, r.Id, e.Time);
                    break;
                case SimEventType.Complete:
                    CloseInterval(open, r.Id, e.Time);
                    if (!double.IsInfinity(r.CriticalFrom) && !r.DeadlineMissed) droneById[r.DroneId].FinalDone = e.Time;
                    break;
                case SimEventType.Miss:
                    if (r.DeadlineClass != DeadlineClass.Soft) CloseInterval(open, r.Id, e.Time);
                    if (r.LosesDroneOnMiss && e.Time < droneById[r.DroneId].LostAt)
                        droneById[r.DroneId].LostAt = e.Time;
                    break;
            }
        }
        List<int> still = new List<int>(open.Keys);
        for (int i = 0; i < still.Count; i++) CloseInterval(open, still[i], sc.Duration);
        // drones shot down by the enemy
        if (battle != null)
            foreach (KeyValuePair<int, double> kv in battle.ShotDownAt)
                if (droneById.ContainsKey(kv.Key) && kv.Value < droneById[kv.Key].LostAt) droneById[kv.Key].LostAt = kv.Value;

        PlanEffects();

        // one beam per channel
        for (int i = 0; i < beams.Length; i++) if (beams[i] != null) Destroy(beams[i].gameObject);
        beams = new LineRenderer[sc.Channels];
        for (int ch = 0; ch < sc.Channels; ch++)
        {
            GameObject g = new GameObject("Beam " + ch);
            g.layer = ReconImager.OverlayLayer;
            g.transform.SetParent(worldRoot);
            LineRenderer lr = g.AddComponent<LineRenderer>();
            lr.positionCount = BeamPoints;
            lr.widthMultiplier = 1f;
            Color c = ChannelColors[ch % ChannelColors.Length];
            lr.material = Mats.Line(c, 2.2f);
            lr.startColor = new Color(1f, 1f, 1f, 0.9f);
            lr.endColor = new Color(1f, 1f, 1f, 0.55f);
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.enabled = false;
            beams[ch] = lr;
        }

        if (follow < 0 || follow >= drones.Count) follow = FirstOfType(DroneType.Recon);
        time = keepTime ? keep : 0;
        lastTime = -1;
        if (!keepTime) paused = false;
        snapCamera = true;
        eventsIndexedFor = null;
        UiOnRebuild();
    }

    int FirstOfType(DroneType t)
    {
        for (int i = 0; i < drones.Count; i++) if (drones[i].Type == t) return i;
        return 0;
    }

    void CloseInterval(Dictionary<int, Interval> open, int reqId, double t)
    {
        Interval iv;
        if (!open.TryGetValue(reqId, out iv)) return;
        iv.B = t;
        if (iv.B > iv.A) intervals.Add(iv);
        open.Remove(reqId);
    }

    /// <summary>Impacts on the target, crashes of lost drones, burning vehicles.</summary>
    void PlanEffects()
    {
        vehicleHitAt = new double[world.AimPoints.Count];
        for (int i = 0; i < vehicleHitAt.Length; i++) vehicleHitAt[i] = double.PositiveInfinity;

        for (int i = 0; i < drones.Count; i++)
        {
            DroneView d = drones[i];
            if (!double.IsInfinity(d.LostAt))
            {
                // the drone missed a link deadline (link lost / aborted): it falls from where it was and crashes
                d.LostPos = FlightPosition(d, d.LostAt);
                d.LostVel = (FlightPosition(d, d.LostAt + 0.1) - FlightPosition(d, d.LostAt - 0.1)) / 0.2f;
                d.LostRot = FlightRotation(d, d.LostAt);
                double tau = 0;
                Vector3 p = d.LostPos;
                while (tau < 60)
                {
                    tau += 0.02;
                    p = FallPosition(d, tau);
                    if (p.y <= world.Ground(p.x, p.z) + 0.15f) break;
                }
                d.CrashAt = d.LostAt + tau;
                d.CrashPos = new Vector3(p.x, world.Ground(p.x, p.z) + 0.2f, p.z);
                fx.Add(Fx.Explosion(fxRoot, d.CrashPos, d.CrashAt, d.Type == DroneType.Kamikaze ? 0.6f : 0.25f, false, d.Id));
                d.Trail = Fx.SmokeTrail(d.Rig.Root.transform);
            }
            else if (battle == null && d.Type == DroneType.Kamikaze && !double.IsInfinity(strikeArrival))
            {
                fx.Add(Fx.Explosion(fxRoot, d.Aim, strikeArrival, 1f, false, d.Id));
                if (d.AimIndex >= 0 && strikeArrival < vehicleHitAt[d.AimIndex]) vehicleHitAt[d.AimIndex] = strikeArrival;
            }
        }
        // destroyed vehicles: secondary explosion (fuel, ammunition) and a fire that keeps burning
        for (int v = 0; v < vehicleHitAt.Length; v++)
        {
            if (double.IsInfinity(vehicleHitAt[v])) continue;
            Vector3 p = world.AimPoints[v] + new Vector3(0f, -1.6f, 0f);
            fx.Add(Fx.Explosion(fxRoot, p, vehicleHitAt[v] + 0.6, 2.2f, true, 900 + v));
        }
        if (battle != null) BattleEffects();
    }

    // =====================================================================================
    // Drones: placement and flight paths (presentation only)

    DroneView MakeDrone(int id, DroneType type, int kamikazeIndex)
    {
        DroneView d = new DroneView();
        d.Id = id;
        d.Type = type;
        System.Random rng = new System.Random(id * 7919 + 13);
        d.Rig = DroneModels.Create(type, droneRoot, "Drone " + id + " (" + type + ")", blenderModels, modelYawOffset);
        ReconImager.SetLayerRecursive(d.Rig.Root, ReconImager.OverlayLayer);   // the Recon camera does not see drones
        d.Phase = (float)(rng.NextDouble() * Mathf.PI * 2f);

        switch (type)
        {
            case DroneType.Kamikaze:
                d.Start = new Vector2(Rnd(rng, -520, 520), Rnd(rng, -120, 260));
                d.AimIndex = world.AimPoints.Count > 0 ? kamikazeIndex % world.AimPoints.Count : -1;
                d.Aim = d.AimIndex >= 0 ? world.AimPoints[d.AimIndex] : world.Target + Vector3.up * 2f;
                d.Aim += new Vector3(Rnd(rng, -1.2f, 1.2f), Rnd(rng, -0.4f, 0.4f), Rnd(rng, -1.2f, 1.2f));
                d.End = new Vector2(d.Aim.x, d.Aim.z);
                d.Alt = Rnd(rng, 38f, 55f);
                break;
            case DroneType.Recon:
                d.Alt = 150f + (id % 3) * 25f;
                break;
            case DroneType.Relay:
                d.Start = new Vector2(((id % 2 == 0) ? -1f : 1f) * Rnd(rng, 140, 260), Rnd(rng, 200, 520));
                d.Alt = Rnd(rng, 95f, 130f);
                break;
            case DroneType.Logistics:
                d.Start = new Vector2(Rnd(rng, -6, 6), Rnd(rng, -6, 6));
                d.End = new Vector2(((id % 2 == 0) ? -1f : 1f) * Rnd(rng, 150, 380), Rnd(rng, 250, 480));
                d.Alt = Rnd(rng, 25f, 40f);
                break;
            default:
                d.Start = new Vector2(Rnd(rng, -60, 60), Rnd(rng, -60, 60));
                d.Alt = 30f;
                break;
        }
        return d;
    }

    static float Rnd(System.Random r, float lo, float hi) { return lo + (float)r.NextDouble() * (hi - lo); }

    static Color TypeColor(DroneType t)
    {
        switch (t)
        {
            case DroneType.Kamikaze: return new Color(1f, 0.55f, 0.1f);
            case DroneType.Recon: return new Color(0.2f, 0.8f, 1f);
            case DroneType.Relay: return new Color(0.7f, 0.5f, 1f);
            case DroneType.Logistics: return new Color(0.7f, 0.9f, 0.3f);
            case DroneType.Decoy: return new Color(1f, 0.5f, 0.8f);
            default: return Color.white;
        }
    }

    /// <summary>Where the drone would be at time t on its planned path (ignores loss).</summary>
    Vector3 FlightPosition(DroneView d, double t)
    {
        if (d.Plan != null) return PlanPosition(d, t);
        switch (d.Type)
        {
            case DroneType.Kamikaze:
            {
                // waits at its position until the target is confirmed ("Așteptare"), then cruises at
                // constant height above ground and ends with a terminal dive onto the aim point
                if (t < strikeLaunch)
                {
                    float a = d.Phase + 0.25f * (float)t;
                    Vector2 hp = d.Start + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 3f;
                    return new Vector3(hp.x, world.Ground(d.Start.x, d.Start.y) + d.Alt, hp.y);
                }
                float f = Mathf.Clamp01((float)((t - strikeLaunch) / (strikeArrival - strikeLaunch)));
                Vector2 h = Vector2.Lerp(d.Start, d.End, f);
                float cruise = world.Ground(h.x, h.y) + d.Alt;
                float dive = Noise.Smooth(0.86f, 1f, f);
                return new Vector3(h.x, Mathf.Lerp(cruise, d.Aim.y, Mathf.Pow(dive, 1.25f)), h.y);
            }
            case DroneType.Recon:
            {
                // fixed-wing transit then orbit, from the core (the same geometry the images are rendered from)
                ReconOrbit o = sc.OrbitOf(d.Id);
                if (o == null) return world.Target + new Vector3(0f, d.Alt, 0f);
                double x, y, z;
                o.Position(t, out x, out y, out z);
                return world.Target + new Vector3((float)x, (float)y, (float)z);
            }
            case DroneType.Relay:
            {
                // station keeping with slow drift
                float a = d.Phase + 0.15f * (float)t;
                Vector2 h = d.Start + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 4f;
                return new Vector3(h.x, world.Ground(d.Start.x, d.Start.y) + d.Alt + Mathf.Sin(0.4f * (float)t + d.Phase) * 1.2f, h.y);
            }
            case DroneType.Logistics:
            {
                // shuttle between the GCS and a front position
                float f = 0.5f - 0.5f * Mathf.Cos(0.05f * (float)t + d.Phase);
                Vector2 h = Vector2.Lerp(d.Start, d.End, f);
                return new Vector3(h.x, world.Ground(h.x, h.y) + d.Alt, h.y);
            }
            default:
                return new Vector3(d.Start.x, world.Ground(d.Start.x, d.Start.y) + d.Alt, d.Start.y);
        }
    }

    Vector3 FallPosition(DroneView d, double tau)
    {
        float s = (float)tau;
        Vector3 v = d.LostVel * Mathf.Exp(-0.3f * s);   // drag slows the forward motion
        return d.LostPos + v * s + 0.5f * Gravity * s * s * 0.85f;
    }

    /// <summary>Attitude from the path: heading along the velocity, pitch from speed/climb, bank from turn rate.</summary>
    Quaternion FlightRotation(DroneView d, double t)
    {
        const double h = 0.25;
        Vector3 p0 = FlightPosition(d, t - h), p1 = FlightPosition(d, t), p2 = FlightPosition(d, t + h);
        Vector3 v = (p2 - p0) / (float)(2 * h);
        Vector3 va = (p1 - p0) / (float)h, vb = (p2 - p1) / (float)h;
        float speedH = new Vector2(v.x, v.z).magnitude;
        float yawDeg = speedH > 0.3f ? Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg : d.Yaw;
        d.Yaw = yawDeg;
        float ya = Mathf.Atan2(va.x, va.z), yb = Mathf.Atan2(vb.x, vb.z);
        float yawRate = Mathf.DeltaAngle(ya * Mathf.Rad2Deg, yb * Mathf.Rad2Deg) * Mathf.Deg2Rad / (float)h;
        float bank = Mathf.Atan(speedH * yawRate / 9.81f) * Mathf.Rad2Deg;
        float gamma = Mathf.Atan2(-v.y, Mathf.Max(0.1f, speedH)) * Mathf.Rad2Deg;   // > 0 when descending

        float pitchDeg;
        if (d.Rig.FixedWing)
        {
            pitchDeg = gamma;
        }
        else
        {
            // a multirotor tilts forward to fly; the steeper the dive the more nose-down
            pitchDeg = Mathf.Clamp(speedH * 1.6f, 0f, 32f) + Mathf.Max(0f, gamma) * 0.85f;
            bank = Mathf.Clamp(bank, -30f, 30f);
        }
        return Quaternion.Euler(pitchDeg, yawDeg, -Mathf.Clamp(bank, -45f, 45f));
    }

    // =====================================================================================

    /// <summary>
    /// Unity can recompile scripts while playing and reload them ("Recompile And Continue Playing").
    /// The generated world and the run are not serialisable, so they are lost; stop Play mode cleanly
    /// instead of failing every frame.
    /// </summary>
    bool LostToHotReload()
    {
        if (world != null && sc != null && strategies != null && cam != null) return false;
        if (!hotReloadReported)
        {
            hotReloadReported = true;
            Debug.LogWarning("PATR viewer: scripts were recompiled while playing, so the generated world was lost. " +
                             "Press Play again. (To avoid this: Edit > Preferences > General > Script Changes While Playing > Recompile After Finished Playing.)");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.ExitPlaymode();
#endif
        }
        return true;
    }

    bool hotReloadReported;

    void Update()
    {
        if (menuActive) { MenuUpdate(); return; }
        if (LostToHotReload()) return;
        HandleInput();

        if (!paused && !shotMode)
        {
            time += Time.deltaTime * speed;
            if (time >= sc.Duration) { time = sc.Duration; paused = true; }
        }

        // a jump of the replay clock (scrubbing, restart, scripted shot) snaps poses and re-simulates effects
        double step = System.Math.Abs(time - lastTime);
        bool jump = lastTime < 0 || (paused ? step > 0.05 : step > 1.0 + Time.deltaTime * speed);
        lastTime = time;
        float k = jump || snapCamera ? 1f : 1f - Mathf.Exp(-10f * Time.deltaTime);
        Vector3 camP = cam.transform.position;

        for (int i = 0; i < drones.Count; i++)
        {
            DroneView d = drones[i];
            Transform root = d.Rig.Root.transform;
            bool lost = time >= d.LostAt;
            bool falling = lost && time < d.CrashAt;
            bool impacted = !lost && time >= d.GoneAt;
            d.Visible = !impacted && !(lost && time >= d.CrashAt);
            if (d.Rig.Root.activeSelf != d.Visible) d.Rig.Root.SetActive(d.Visible);

            if (lost)
            {
                double tau = System.Math.Min(time, d.CrashAt) - d.LostAt;
                d.Pos = FallPosition(d, tau);
                float s = (float)tau;
                d.TargetRot = d.LostRot * Quaternion.Euler(s * 70f, s * 160f, s * 110f);
            }
            else
            {
                d.Pos = FlightPosition(d, time);
                d.TargetRot = FlightRotation(d, time);
                d.Airborne = d.Plan == null || PlanAirborne(d, time);
            }
            if (d.Trail != null)
            {
                ParticleSystem.EmissionModule em = d.Trail.emission;
                em.enabled = falling && !paused;
                if (falling && !d.Trail.isPlaying) d.Trail.Play();
                else if (!lost && d.Trail.isPlaying) d.Trail.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            if (!d.Visible) continue;

            root.position = d.Pos;
            root.rotation = (lost || k >= 1f) ? d.TargetRot : Quaternion.Slerp(root.rotation, d.TargetRot, k);

            // display scale: enlarge distant drones so they stay visible (V toggles true size)
            bool followed = camMode != CamMode.Overview && i == follow;
            float scale = 1f;
            if (autoScale && !followed)
            {
                float dd = Vector3.Distance(camP, d.Pos);
                scale = Mathf.Clamp(0.012f * dd / d.Rig.Span, 1f, 40f);
            }
            d.Rig.Model.localScale = Vector3.one * scale;

            // rotors: translucent discs while spinning, still blades when paused or after loss
            bool spinning = !paused && !lost && d.Airborne;
            bool hasDiscs = d.Rig.Discs.Count == d.Rig.Blades.Count && d.Rig.Discs.Count > 0;
            for (int r = 0; r < d.Rig.Blades.Count; r++)
            {
                Transform b = d.Rig.Blades[r];
                if (hasDiscs)
                {
                    d.Rig.Discs[r].enabled = spinning;
                    if (b.gameObject.activeSelf == spinning) b.gameObject.SetActive(!spinning);
                    if (lost && !paused) b.Rotate(d.Rig.SpinAxis[r] * (240f * Time.deltaTime * d.Rig.SpinDir[r]), Space.Self);
                }
                else if (spinning)
                {
                    b.Rotate(d.Rig.SpinAxis[r] * (1200f * Time.deltaTime * d.Rig.SpinDir[r]), Space.Self);
                }
            }
            bool strobeOn = Mathf.Repeat(Time.time * 1.1f + d.Phase, 1f) < 0.07f;
            for (int s = 0; s < d.Rig.Strobes.Count; s++) d.Rig.Strobes[s].enabled = strobeOn;
        }

        for (int i = 0; i < fx.Count; i++) fx[i].Sync(time, paused || shotMode, speed, jump);
        if (battle != null) BattleUpdate();
        else for (int v = 0; v < vehicleHitAt.Length; v++) world.SetDestroyed(v, time >= vehicleHitAt[v] + 0.6);
        if (world.Animate != null) world.Animate(time);

        UpdateBeams();
    }

    void UpdateBeams()
    {
        for (int ch = 0; ch < beams.Length; ch++) beams[ch].enabled = false;
        targetRing.enabled = overlays && camMode == CamMode.Overview;
        // amber while the target is only suspected, red once the server has confirmed it
        bool confirmed = ident == null || time >= ident.ConfirmedAt;
        targetRing.sharedMaterial = confirmed ? ringConfirmed : ringSuspected;
        if (!overlays) return;
        Vector3 cp = cam.transform.position;
        targetRing.widthMultiplier = Mathf.Clamp(0.0025f * Vector3.Distance(cp, world.Target), 0.2f, 5f);
        for (int i = 0; i < intervals.Count; i++)
        {
            Interval iv = intervals[i];
            if (time < iv.A || time >= iv.B) continue;
            if (iv.Channel < 0 || iv.Channel >= beams.Length) continue;
            DroneView d = droneById[iv.Drone];
            if (!d.Visible) continue;
            LineRenderer lr = beams[iv.Channel];
            lr.enabled = true;
            // width grows with distance from the camera, point by point, so the link looks equally thin
            // on screen whether it passes next to the camera or 2 km away
            for (int k = 0; k < BeamPoints; k++)
            {
                float u = k / (BeamPoints - 1f);
                Vector3 p = Vector3.Lerp(world.MastTop, d.Pos, u);
                lr.SetPosition(k, p);
                beamKeys[k] = new Keyframe(u, Mathf.Clamp(0.0015f * Vector3.Distance(cp, p), 0.004f, 4f));
            }
            lr.widthCurve = new AnimationCurve(beamKeys);
        }
    }

    void HandleInput()
    {
        if (shotMode) return;
        if (Input.GetKeyDown(KeyCode.Escape)) { ReturnToMenu(); return; }
        if (Input.GetKeyDown(KeyCode.Space)) paused = !paused;
        if (Input.GetKeyDown(KeyCode.R)) { time = 0; paused = false; }
        if (Input.GetKeyDown(KeyCode.N)) { seed++; Rebuild(false); }
        if (Input.GetKeyDown(KeyCode.J)) { jammed = !jammed; Rebuild(false); }
        if (Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus)) speed = Mathf.Min(64f, speed * 2f);
        if (Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus)) speed = Mathf.Max(0.25f, speed / 2f);
        for (int i = 0; i < strategies.Count && i < 9; i++)
        {
            if (Input.GetKeyDown(KeyCode.Alpha1 + i) && strategyIndex != i) { strategyIndex = i; Rebuild(false); }
        }
        if (Input.GetKeyDown(KeyCode.T)) { camMode = CamMode.Overview; pitch = 89f; yaw = 0f; dist = 1300f; snapCamera = true; }
        if (Input.GetKeyDown(KeyCode.C))
        {
            camMode = camMode == CamMode.Overview ? CamMode.Chase : camMode == CamMode.Chase ? CamMode.Fpv : CamMode.Overview;
            snapCamera = true;
        }
        if (Input.GetKeyDown(KeyCode.Tab) && drones.Count > 0)
        {
            int dir = (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) ? -1 : 1;
            for (int n = 0; n < drones.Count; n++)
            {
                follow = (follow + dir + drones.Count) % drones.Count;
                if (drones[follow].Visible) break;
            }
            if (camMode == CamMode.Overview) camMode = CamMode.Chase;
            snapCamera = true;
        }
        if (Input.GetKeyDown(KeyCode.V)) autoScale = !autoScale;
        if (Input.GetKeyDown(KeyCode.M) && DroneModels.BlenderModelsAvailable) { blenderModels = !blenderModels; Rebuild(true); }
        if (Input.GetKeyDown(KeyCode.O)) overlays = !overlays;
        if (Input.GetKeyDown(KeyCode.H)) hud = !hud;
        if (Input.GetKeyDown(KeyCode.I)) ShowScreen(UiScreen.Identification);
        if (Input.GetKeyDown(KeyCode.G)) ShowScreen(UiScreen.Feeds);
        for (int i = 0; i < 8; i++) if (Input.GetKeyDown(KeyCode.F1 + i)) ShowScreen((UiScreen)i);
        if (Input.GetKeyDown(KeyCode.K))
        {
            // (re)connect to the CV server, e.g. after starting Tools/CV/start_cv_server.bat
            cv.Clear();
            cv.Client.CheckHealth();
            Debug.Log("PATR target identification: " + cv.Name);
            Rebuild(true);
        }
        if (Input.GetKeyDown(KeyCode.F12)) SaveScreenshot();

        // the mouse belongs to the interface while it is over a panel
        bool overUi = PointerOverUi() || !MouseFor3D();
        if (Input.GetMouseButtonDown(0) && !overUi) ClickSelect();
        if (Input.GetMouseButton(1) && !overUi)
        {
            if (camMode == CamMode.Overview)
            {
                yaw += Input.GetAxis("Mouse X") * 3f;
                pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * 3f, 3f, 89f);
            }
            else
            {
                chaseYaw += Input.GetAxis("Mouse X") * 3f;
                chasePitch = Mathf.Clamp(chasePitch - Input.GetAxis("Mouse Y") * 3f, -20f, 80f);
            }
        }
        float wheel = overUi ? 0f : Input.mouseScrollDelta.y;
        if (camMode == CamMode.Overview) dist = Mathf.Clamp(dist * Mathf.Pow(0.9f, wheel), 30f, 4000f);
        else chaseScale = Mathf.Clamp(chaseScale * Mathf.Pow(0.9f, wheel), 0.3f, 20f);

        if (camMode == CamMode.Overview && MouseFor3D())
        {
            Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, right = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            Vector3 move = Vector3.zero;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) move += fwd;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) move -= fwd;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) move += right;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) move -= right;
            if (move != Vector3.zero)
            {
                focus += move.normalized * dist * 0.6f * Time.deltaTime;
                focus.y = world.Ground(focus.x, focus.z);
            }
        }
    }

    void LateUpdate()
    {
        if (menuActive) return;
        if (LostToHotReload()) return;
        float k = snapCamera ? 1f : 1f - Mathf.Exp(-6f * Time.deltaTime);
        DroneView d = drones.Count > 0 ? drones[Mathf.Clamp(follow, 0, drones.Count - 1)] : null;
        if (d != null && camMode != CamMode.Overview && !d.Visible)
        {
            // followed drone is gone (impact/crash): keep looking at where it ended
            Vector3 end = double.IsInfinity(d.CrashAt) ? d.Aim : d.CrashPos;
            Vector3 look = end + new Vector3(0f, 3f, 0f);
            Vector3 back = Quaternion.Euler(18f, d.Yaw + chaseYaw + 35f, 0f) * Vector3.forward;
            Vector3 want = look - back * 45f;
            camPos = Vector3.Lerp(camPos, want, k);
            cam.transform.position = camPos;
            cam.transform.rotation = Quaternion.LookRotation(look - camPos);
            SetLens(55f, 0.3f);
        }
        else if (d != null && camMode == CamMode.Chase)
        {
            Transform root = d.Rig.Root.transform;
            float back = Mathf.Max(2.2f, d.Rig.Span * 5f) * chaseScale;
            Vector3 dir = Quaternion.Euler(chasePitch, d.Yaw + chaseYaw, 0f) * Vector3.forward;
            Vector3 want = root.position - dir * back;
            float gy = world.Ground(want.x, want.z) + 1.5f;
            if (want.y < gy) want.y = gy;
            camPos = Vector3.Lerp(camPos, want, k);
            cam.transform.position = camPos;
            cam.transform.rotation = Quaternion.LookRotation(root.position + Vector3.up * d.Rig.Span * 0.15f - camPos);
            SetLens(55f, 0.05f);
        }
        else if (d != null && camMode == CamMode.Fpv)
        {
            // the drone's own camera, the same view as its footage in the interface
            Vector3 p; Quaternion q; float hfov;
            FeedPose(d, out p, out q, out hfov);
            camPos = p;
            cam.transform.SetPositionAndRotation(p, q);
            float vfov = 2f * Mathf.Atan(Mathf.Tan(hfov * 0.5f * Mathf.Deg2Rad) / Mathf.Max(0.1f, cam.aspect)) * Mathf.Rad2Deg;
            SetLens(vfov, 0.05f);
        }
        else
        {
            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 want = focus - rot * Vector3.forward * dist;
            float gy = world.Ground(want.x, want.z) + 2f;
            if (want.y < gy) want.y = gy;
            camPos = want;
            cam.transform.position = want;
            cam.transform.rotation = Quaternion.LookRotation(focus - want);
            SetLens(50f, dist > 300f ? 0.5f : 0.1f);
        }
        Atmosphere.SetMotionBlur(camMode == CamMode.Overview || paused || shotMode || snapCamera ? 0f : 0.15f);
        snapCamera = false;
        UiUpdate();
    }

    void SetLens(float fov, float near)
    {
        cam.fieldOfView = fov;
        cam.nearClipPlane = near;
    }

    // =====================================================================================
    // Text used by the interface (ReplayViewer.UI.cs) and the reports

    // ---------------------------------------------------------------- Recon target identification

    string IdentificationLine()
    {
        if (ident == null) return "Target: fixed timeline (no Recon identification)";
        if (ident.Confirmed && time >= ident.ConfirmedAt)
            return "Target CONFIRMED at " + ident.ConfirmedAt.ToString("F1") + " s after " + ident.LooksUsed +
                   " image sets  ->  strike arrival " + strikeArrival.ToString("F0") + " s";
        string c = "Target identification: confidence " + ident.ConfidenceAt(time).ToString("F2") + " / " + ident.Threshold.ToString("F2");
        if (!ident.Confirmed && time >= prm.ReconHorizon - 1) c += "   NOT CONFIRMED - strike aborted";
        return c;
    }

    /// <summary>Writes an analysed Recon frame with its boxes drawn in (for the report / checking).</summary>
    static void SaveAnnotated(ShotRecord rec, string path)
    {
        if (rec == null || rec.Image == null) return;
        Texture2D t = new Texture2D(rec.Image.width, rec.Image.height, TextureFormat.RGB24, false);
        t.SetPixels32(rec.Image.GetPixels32());
        int px = rec.Image.width;
        if (rec.Zone != null)
            foreach (Vector2 p in rec.Zone) Fill(t, (int)p.x - 1, px - 1 - (int)p.y - 1, 3, 3, new Color(1f, 0.75f, 0.1f));
        foreach (CvDetection d in rec.Detections)
        {
            if (d.conf < 0.25f) continue;
            Color c = d.cls == 0 ? new Color(1f, 0.15f, 0.1f) : new Color(0.2f, 0.85f, 1f);
            int x1 = (int)d.x1, x2 = (int)d.x2, y1 = px - 1 - (int)d.y2, y2 = px - 1 - (int)d.y1;   // texture origin is bottom-left
            Fill(t, x1, y1, x2 - x1, 2, c); Fill(t, x1, y2 - 1, x2 - x1, 2, c);
            Fill(t, x1, y1, 2, y2 - y1, c); Fill(t, x2 - 1, y1, 2, y2 - y1, c);
        }
        t.Apply();
        System.IO.File.WriteAllBytes(path, t.EncodeToPNG());
        Destroy(t);
    }

    static void Fill(Texture2D t, int x, int y, int w, int h, Color c)
    {
        for (int j = Mathf.Max(0, y); j < Mathf.Min(t.height, y + h); j++)
            for (int i = Mathf.Max(0, x); i < Mathf.Min(t.width, x + w); i++) t.SetPixel(i, j, c);
    }

    /// <summary>Phase of the drone, following the Kamikaze states in the project document.</summary>
    string StateOf(DroneView d)
    {
        if (time >= d.LostAt) return time >= d.CrashAt ? "Lost (crashed)" : "Lost - link deadline missed, falling";
        if (d.Type == DroneType.Recon)
        {
            ReconOrbit o = sc.OrbitOf(d.Id);
            return o != null && time < o.OnStation ? "Transit to orbit" : "Orbiting target, imaging";
        }
        if (d.Type != DroneType.Kamikaze) return "On station";
        if (time >= strikeArrival) return "Impact";
        if (time < strikeLaunch) return "Waiting for the confirmed target";
        if (time >= d.FinalDone) return "Autonomous after lock-on (channel released)";
        if (time >= d.FinalRelease) return "Lock-on (needs channel)";
        if (time >= strikeLaunch + (strikeArrival - strikeLaunch) * 0.6) return "Approach";
        return "En route to target";
    }

    bool HoldsChannel(int droneId)
    {
        for (int i = 0; i < intervals.Count; i++)
            if (intervals[i].Drone == droneId && time >= intervals[i].A && time < intervals[i].B) return true;
        return false;
    }

    // =====================================================================================
    // Screenshots: F12 in play mode (with HUD), or a scripted set from the command line:
    //   Unity.exe -batchmode -projectPath <project> -executeMethod PatrBatch.Screenshots -patrShots <folder>

    void SaveScreenshot()
    {
        string dir = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), "Screenshots");
        System.IO.Directory.CreateDirectory(dir);
        string file = System.IO.Path.Combine(dir, "patr_" + System.DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png");
        ScreenCapture.CaptureScreenshot(file);
        Debug.Log("Screenshot saved: " + file);
    }

    static string CommandLineValue(string name)
    {
        string[] args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++) if (args[i] == name) return args[i + 1];
        return null;
    }

    IEnumerator ShotSequence(string dir)
    {
        shotMode = true;
        System.IO.Directory.CreateDirectory(dir);
#if UNITY_EDITOR
        // render with every shader variant ready (the editor otherwise skips objects while variants compile)
        UnityEditor.ShaderUtil.allowAsyncCompilation = false;
#endif
        yield return null;
        int kami = FirstOfType(DroneType.Kamikaze), recon = FirstOfType(DroneType.Recon), relay = FirstOfType(DroneType.Relay);
        double A = double.IsInfinity(strikeArrival) ? 120.0 : strikeArrival;   // strike arrival of this run
        try
        {
            yield return Shot(dir, "01_overview", A - 50, CamMode.Overview, 0, -12f, 30f, 950f, new Vector3(0, 0, 330));
            yield return Shot(dir, "02_overview_low", A - 20, CamMode.Overview, 0, 35f, 9f, 700f, new Vector3(0, 0, 450));
            yield return Shot(dir, "03_chase_kamikaze", A - 25, CamMode.Chase, kami, 0, 0, 0, Vector3.zero);
            yield return Shot(dir, "04_fpv_kamikaze", A - 3.5, CamMode.Fpv, kami, 0, 0, 0, Vector3.zero);
            yield return Shot(dir, "05_chase_recon", A - 50, CamMode.Chase, recon, 0, 0, 0, Vector3.zero);
            yield return Shot(dir, "06_impact", A + 1.2, CamMode.Overview, 0, 200f, 14f, 260f, new Vector3(0, 0, TargetZ));
            yield return Shot(dir, "07_burning", A + 20, CamMode.Overview, 0, 150f, 22f, 160f, new Vector3(0, 0, TargetZ));
            yield return Shot(dir, "08_gcs", 40, CamMode.Overview, 0, 30f, 10f, 65f, new Vector3(0, 0, 0));
            yield return Shot(dir, "09_relay", 50, CamMode.Chase, relay, 0, 0, 0, Vector3.zero);
            yield return Shot(dir, "10_village", 30, CamMode.Overview, 0, -160f, 16f, 220f, new Vector3(-300, 0, 760));
            // the enemy strongpoint (before the strike)
            yield return Shot(dir, "30_strongpoint", 30, CamMode.Overview, 0, 195f, 26f, 210f, new Vector3(0, 0, TargetZ - 25));
            yield return Shot(dir, "31_trench", 30, CamMode.Overview, 0, 160f, 17f, 32f, new Vector3(6, 0, TargetZ - 84));
            yield return Shot(dir, "32_tanks", 30, CamMode.Overview, 0, 215f, 18f, 30f, new Vector3(-24, 0, TargetZ - 18));
            yield return Shot(dir, "33_mg_nest", 30, CamMode.Overview, 0, 150f, 24f, 13f, new Vector3(67, 0, TargetZ - 61));
            yield return Shot(dir, "34_dugout", 30, CamMode.Overview, 0, 165f, 16f, 20f, new Vector3(44, 0, TargetZ - 6));
            yield return Shot(dir, "35_supply_dump", 30, CamMode.Overview, 0, 120f, 25f, 22f, new Vector3(25, 0, TargetZ + 36));
            yield return Shot(dir, "36_pillbox", 30, CamMode.Overview, 0, 200f, 11f, 18f, new Vector3(0, 0, TargetZ - 93));
            yield return Shot(dir, "37_topdown", 30, CamMode.Overview, 0, 180f, 84f, 240f, new Vector3(0, 0, TargetZ - 20));
            yield return Shot(dir, "38_hills", 30, CamMode.Overview, 0, 230f, 6f, 1100f, new Vector3(0, 0, 500));
            // the fight: enemy fire, the friendly outpost, grass and scrub up close
            yield return Shot(dir, "43_grass", 30, CamMode.Overview, 0, 25f, 7f, 22f, new Vector3(-170, 0, 330));
            yield return Shot(dir, "44_outpost", 62, CamMode.Overview, 0, 235f, 17f, 36f, new Vector3(-440, 0, 430));
            yield return Shot(dir, "45_outpost_to_enemy", 62, CamMode.Overview, 0, 59f, 5f, 42f, new Vector3(-440, 0, 430));
            if (battle != null)
            {
                double fire = BurstTimeAfter(A - 40, true);
                yield return Shot(dir, "40_aa_fire", fire, CamMode.Overview, 0, 205f, 7f, 120f, new Vector3(-9, 0, TargetZ + 2));
                yield return Shot(dir, "41_fire_wide", BurstTimeAfter(A - 20, false), CamMode.Overview, 0, 170f, 14f, 520f, new Vector3(0, 0, TargetZ - 60));
                int logi = FirstOfType(DroneType.Logistics), decoy = FirstOfType(DroneType.Decoy);
                DronePlan lp = drones[logi].Plan;
                if (lp != null && lp.Sorties != null && lp.Sorties.Count > 0)
                    yield return Shot(dir, "42_supply_drop", lp.Sorties[0].Arrive + 6, CamMode.Chase, logi, 0, 0, 0, Vector3.zero);
                yield return Shot(dir, "46_chase_decoy", 50, CamMode.Chase, decoy, 0, 0, 0, Vector3.zero);
                yield return Shot(dir, "28_ui_map_battle", fire, CamMode.Overview, kami, -12f, 30f, 950f, new Vector3(0, 0, 330), true, () => ShowScreen(UiScreen.Map));
            }
            // the interface screens at key moments
            double look1 = ident != null && ident.Steps.Count > 0 ? ident.Steps[0].UploadedAt + 1.0 : 40.0;
            yield return Shot(dir, "20_ui_3d_view", A - 14, CamMode.Chase, kami, 0, 0, 0, Vector3.zero, true, () => ShowScreen(UiScreen.View3D));
            yield return Shot(dir, "21_ui_map_strike", A - 20, CamMode.Overview, kami, -12f, 30f, 950f, new Vector3(0, 0, 330), true, () => ShowScreen(UiScreen.Map));
            yield return Shot(dir, "22_ui_map_recon", look1, CamMode.Overview, recon, -12f, 30f, 950f, new Vector3(0, 0, 330), true, () => ShowScreen(UiScreen.Map));
            yield return Shot(dir, "23_ui_drone_page", A - 4, CamMode.Overview, kami, -12f, 30f, 950f, new Vector3(0, 0, 330), true, () => ShowScreen(UiScreen.Drones));
            yield return Shot(dir, "24_ui_channels", A - 14, CamMode.Overview, kami, -12f, 30f, 950f, new Vector3(0, 0, 330), true, () => ShowScreen(UiScreen.Channels));
            yield return Shot(dir, "25_ui_identification", look1 + 4, CamMode.Overview, recon, -12f, 30f, 950f, new Vector3(0, 0, 330), true, () => ShowScreen(UiScreen.Identification));
            yield return Shot(dir, "26_ui_feeds", A - 6, CamMode.Overview, kami, -12f, 30f, 950f, new Vector3(0, 0, 330), true, () => ShowScreen(UiScreen.Feeds));
            yield return Shot(dir, "27_ui_setup", A - 6, CamMode.Overview, kami, -12f, 30f, 950f, new Vector3(0, 0, 330), true, () => ShowScreen(UiScreen.Setup));
            ShowScreen(UiScreen.View3D);
            // the image sets the server analysed, with the detector's boxes
            if (ident != null)
            {
                for (int i = 0; i < ident.Steps.Count; i++)
                    SaveAnnotated(cv.Record(ident.Steps[i].Shot), System.IO.Path.Combine(dir, "11_recon_look_" + (i + 1) + ".png"));
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "identification.txt"), IdentificationReport());
            }
        }
        finally
        {
            Debug.Log("PATR screenshots written to " + dir);
#if UNITY_EDITOR
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(0);
#else
            Application.Quit();
#endif
        }
    }

    IEnumerator Shot(string dir, string name, double t, CamMode mode, int followIndex, float y, float p, float dst, Vector3 f,
        bool ui = false, System.Action setup = null)
    {
        time = t;
        camMode = mode;
        follow = followIndex;
        if (mode == CamMode.Overview)
        {
            yaw = y; pitch = p; dist = dst;
            focus = new Vector3(f.x, world.Ground(f.x, f.z), f.z);
        }
        else { chaseYaw = 20f; chasePitch = 12f; chaseScale = 1f; }
        uiHiddenForShot = !ui;
        if (setup != null) setup();
        lastTime = -1;

        // render the settle frames into the final target too, so the interface lays out for 1920x1080
        const int W = 1920, H = 1080;
        RenderTexture rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        rt.antiAliasing = 4;
        RenderTexture prevTarget = cam.targetTexture;
        cam.targetTexture = rt;
        int mask = cam.cullingMask;
        if (ui && canvas != null)
        {
            // a screen-overlay canvas is not part of a camera render: draw it with the main camera for the shot
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
        }
        for (int i = 0; i < 4; i++) { snapCamera = true; yield return null; }
        if (ui && canvas != null)
        {
            canvas.planeDistance = cam.nearClipPlane + 0.02f;
            cam.cullingMask = cam.cullingMask | (1 << UiKit.UiLayer);
        }

        InstancedTrees trees = FindObjectOfType<InstancedTrees>();
        if (trees != null) trees.Submit(cam.transform.position, cam);   // instanced draws are per frame; queue them before rendering
        if (canvas != null) Canvas.ForceUpdateCanvases();
        cam.Render();
        cam.targetTexture = prevTarget;
        cam.cullingMask = mask;
        if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.worldCamera = null;
        }
        RenderTexture prevActive = RenderTexture.active;
        RenderTexture.active = rt;
        Texture2D tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
        tex.Apply();
        RenderTexture.active = prevActive;
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
        Destroy(tex);
        rt.Release();
        Destroy(rt);
    }
}
