using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Patr.Core;
using Patr.Viewer;

/// <summary>
/// The mission interface, organised in separate screens (top navigation, keys F1-F8):
///   3D VIEW, MAP (2D overhead), DRONES (a full page per drone), CHANNELS (the scheduler),
///   IDENTIFICATION (computer vision), FEEDS (monitor wall), SETUP, HELP.
/// Every screen shares the top bar (navigation, mission phases, clock) and the playback bar.
/// This file: framework, shared bars and shared helpers. Screens: ReplayViewer.UIMap.cs, ReplayViewer.UIPages.cs.
/// </summary>
public partial class ReplayViewer
{
    enum UiScreen { View3D, Map, Drones, Channels, Identification, Feeds, Setup, Help }

    const float TopH = 64f, BottomH = 56f;
    static readonly string[] ScreenNames = { "3D VIEW", "MAP", "DRONES", "CHANNELS", "IDENTIFICATION", "FEEDS", "SETUP", "HELP" };

    sealed class LogEvent
    {
        public double T;
        public string Text;
        public Color Color;
        public int DroneId = -1;
        public int Importance;      // 0 routine, 1 normal, 2 notable, 3 key moment
        public string Marker;       // mission-strip marker kind (null = none)
    }

    sealed class FeedView
    {
        public RectTransform Root;
        public RawImage Image;
        public Text Title, TopRight, BottomLeft, BottomRight, Center;
        public Image NoSignal;
        public Text NoSignalText;
        public readonly List<UiKit.Outline> Boxes = new List<UiKit.Outline>();
        public readonly List<Text> BoxLabels = new List<Text>();
        public float W, H;
    }

    // ---- framework
    Canvas canvas;
    RectTransform uiRoot, body;
    UiScreen screen = UiScreen.View3D;
    readonly Dictionary<UiScreen, RectTransform> pages = new Dictionary<UiScreen, RectTransform>();
    readonly List<UiKit.Btn> navBtns = new List<UiKit.Btn>();
    readonly List<Image> phaseChips = new List<Image>();
    readonly List<Text> phaseLabels = new List<Text>();
    Text clockText, statusText, configText;
    // playback bar
    UiKit.Btn playBtn;
    readonly List<UiKit.Btn> speedBtns = new List<UiKit.Btn>(), stratBtns = new List<UiKit.Btn>();
    readonly float[] speedValues = { 0.5f, 1f, 2f, 4f, 8f, 16f };
    RectTransform strip, stripMarkers;
    RawImage stripImage;
    Texture2D stripTex;
    Image stripHead;
    PointerRelay stripInput;
    Text tooltip;
    Image tooltipBg;

    readonly List<LogEvent> logEvents = new List<LogEvent>();
    float uiRefreshTimer;
    bool uiBuilt;
    readonly List<int> pinned = new List<int>();     // drones shown on the FEEDS screen

    // =====================================================================================
    // Construction

    /// <summary>Builds the whole uGUI canvas from code: top bar, playback bar and the eight screens.</summary>
    void UiBuild()
    {
        cam.cullingMask &= ~(1 << UiKit.UiLayer);
        GameObject canvasGo = new GameObject("Interface");
        canvasGo.layer = UiKit.UiLayer;
        canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;   // drawn over the game view, no post-processing
        canvas.sortingOrder = 10;
        CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGo.AddComponent<GraphicRaycaster>();
        uiRoot = (RectTransform)canvasGo.transform;
        if (FindObjectOfType<EventSystem>() == null)
        {
            GameObject es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }

        body = UiKit.Place(UiKit.Rect(uiRoot, "Screens"), 0, 0, 1, 1, 0, BottomH, 0, -TopH);
        for (int i = 0; i < ScreenNames.Length; i++)
        {
            RectTransform p = UiKit.Place(UiKit.Rect(body, "Screen " + ScreenNames[i]), 0, 0, 1, 1, 0, 0, 0, 0);
            pages[(UiScreen)i] = p;
        }
        BuildTopBar();
        BuildPlaybackBar();

        Build3DOverlay(pages[UiScreen.View3D]);
        BuildMapScreen(pages[UiScreen.Map]);
        BuildDronesScreen(pages[UiScreen.Drones]);
        BuildChannelsScreen(pages[UiScreen.Channels]);
        BuildIdentificationScreen(pages[UiScreen.Identification]);
        BuildFeedsScreen(pages[UiScreen.Feeds]);
        BuildSetupScreen(pages[UiScreen.Setup]);
        BuildHelpScreen(pages[UiScreen.Help]);

        tooltipBg = UiKit.Panel(uiRoot, "Tooltip", new Color(0.02f, 0.02f, 0.03f, 0.95f));
        tooltipBg.raycastTarget = false;
        tooltipBg.rectTransform.anchorMin = tooltipBg.rectTransform.anchorMax = Vector2.zero;
        tooltipBg.rectTransform.pivot = new Vector2(0f, 0f);
        tooltipBg.rectTransform.sizeDelta = new Vector2(440f, 44f);
        tooltip = UiKit.Label(tooltipBg.transform, "", 12, UiKit.CText, TextAnchor.MiddleLeft);
        UiKit.Place(tooltip.rectTransform, 0, 0, 1, 1, 8, 2, -8, -2);
        tooltipBg.gameObject.SetActive(false);

        ShowScreen(UiScreen.View3D);
        uiBuilt = true;
    }

    /// <summary>Screen buttons, mission phase chips, status line and clock.</summary>
    void BuildTopBar()
    {
        Image bar = UiKit.Panel(uiRoot, "Top bar", UiKit.CBg);
        UiKit.Place(bar.rectTransform, 0, 1, 1, 1, 0, -TopH, 0, 0);
        Text logo = UiKit.Label(bar.transform, "PATR", 20, UiKit.CAccent, TextAnchor.MiddleLeft, FontStyle.Bold);
        UiKit.TopLeft(logo.rectTransform, 14, 4, 70, 30);
        float x = 82;
        for (int i = 0; i < ScreenNames.Length; i++)
        {
            UiScreen s = (UiScreen)i;
            float w = ScreenNames[i].Length * 8.6f + 30f;
            UiKit.Btn b = UiKit.MakeButton(bar.transform, ScreenNames[i] + "  <size=9><color=#8a94a3>F" + (i + 1) + "</color></size>", () => ShowScreen(s), 13);
            UiKit.TopLeft(b.Image.rectTransform, x, 6, w, 28);
            navBtns.Add(b);
            x += w + 4;
        }
        configText = UiKit.Label(bar.transform, "", 12, UiKit.CDim, TextAnchor.MiddleLeft);
        UiKit.TopLeft(configText.rectTransform, 16, 38, 900, 22);

        string[] phases = { "RECON", "IDENTIFY", "STRIKE", "LOCK-ON", "IMPACT", "RESULT" };
        RectTransform chips = UiKit.Rect(bar.transform, "Phases");
        chips.anchorMin = chips.anchorMax = new Vector2(1f, 1f);
        chips.pivot = new Vector2(1f, 1f);
        chips.sizeDelta = new Vector2(560f, 28f);
        chips.anchoredPosition = new Vector2(-196f, -6f);
        for (int i = 0; i < phases.Length; i++)
        {
            Image c = UiKit.Panel(chips, "phase", UiKit.CBg2);
            UiKit.TopLeft(c.rectTransform, i * 93f, 0, 89, 28);
            Text t = UiKit.Label(c.transform, (i + 1) + " " + phases[i], 11, UiKit.CDim, TextAnchor.MiddleCenter, FontStyle.Bold);
            UiKit.Place(t.rectTransform, 0, 0, 1, 1, 0, 0, 0, 0);
            phaseChips.Add(c);
            phaseLabels.Add(t);
        }
        statusText = UiKit.Label(bar.transform, "", 12, UiKit.CDim, TextAnchor.MiddleRight);
        UiKit.Place(statusText.rectTransform, 1, 1, 1, 1, -900, -60, -196, -38);
        clockText = UiKit.Label(bar.transform, "t = 0.0 s", 22, UiKit.CText, TextAnchor.MiddleRight, FontStyle.Bold);
        UiKit.Place(clockText.rectTransform, 1, 1, 1, 1, -186, -56, -14, -8);
    }

    /// <summary>Play, speed, mission strip with scrubbing, and the strategy buttons.</summary>
    void BuildPlaybackBar()
    {
        Image bar = UiKit.Panel(uiRoot, "Playback bar", UiKit.CBg);
        UiKit.Place(bar.rectTransform, 0, 0, 1, 0, 0, 0, 0, BottomH);
        float x = 10;
        System.Func<string, System.Action, float, UiKit.Btn> add = (label, act, w) =>
        {
            UiKit.Btn b = UiKit.MakeButton(bar.transform, label, act, 12);
            UiKit.TopLeft(b.Image.rectTransform, x, 14, w, 28);
            x += w + 4;
            return b;
        };
        add("|<", () => { time = 0; paused = false; }, 32);
        playBtn = add("pause", () => { paused = !paused; }, 62);
        for (int i = 0; i < speedValues.Length; i++)
        {
            float v = speedValues[i];
            speedBtns.Add(add(v < 1f ? "0.5x" : ((int)v) + "x", () => { speed = v; }, 40));
        }

        // mission strip: phases coloured over time, event markers, playhead; click or drag to jump
        float right = 300f;
        strip = UiKit.Place(UiKit.Rect(bar.transform, "Mission strip"), 0, 0, 1, 1, x + 14, 10, -right, -18);
        stripImage = UiKit.Rect(strip, "phases").gameObject.AddComponent<RawImage>();
        UiKit.Place(stripImage.rectTransform, 0, 0, 1, 1, 0, 0, 0, 0);
        stripImage.raycastTarget = false;
        stripMarkers = UiKit.Place(UiKit.Rect(strip, "markers"), 0, 0, 1, 1, 0, 0, 0, 0);
        stripHead = UiKit.Panel(strip, "playhead", Color.white);
        stripHead.raycastTarget = false;
        stripHead.rectTransform.anchorMin = new Vector2(0f, 0f);
        stripHead.rectTransform.anchorMax = new Vector2(0f, 1f);
        stripHead.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        stripHead.rectTransform.sizeDelta = new Vector2(3f, 10f);
        Image hit = UiKit.Panel(strip, "scrub", new Color(0, 0, 0, 0.002f));
        hit.raycastTarget = true;
        UiKit.Place(hit.rectTransform, 0, 0, 1, 1, 0, -6, 0, 14);
        stripInput = hit.gameObject.AddComponent<PointerRelay>();
        stripInput.Down = e => ScrubStrip(e);
        stripInput.Drag = e => ScrubStrip(e);

        Text sl = UiKit.Label(bar.transform, "strategy", 11, UiKit.CDim, TextAnchor.MiddleRight);
        UiKit.Place(sl.rectTransform, 1, 0, 1, 0, -right + 6, 14, -right + 60, 42);
        string[] names = { "RR", "Fixed", "EDF", "Dyn", "Value" };
        float sx = -right + 60;
        for (int i = 0; i < names.Length && i < strategies.Count; i++)
        {
            int k = i;
            UiKit.Btn b = UiKit.MakeButton(bar.transform, names[i], () => SetStrategy(k), 12);
            UiKit.Place(b.Image.rectTransform, 1, 0, 1, 0, sx, 14, sx + 44, 42);
            sx += 47;
            stratBtns.Add(b);
        }
    }

    void SetStrategy(int k)
    {
        if (strategyIndex == k) return;
        strategyIndex = k;
        Rebuild(true);
    }

    /// <summary>Switches screen (F1 to F8). Non-3D screens switch the main camera to a solid colour and cull everything, so only feed renders cost anything.</summary>
    void ShowScreen(UiScreen s)
    {
        screen = s;
        foreach (KeyValuePair<UiScreen, RectTransform> kv in pages) kv.Value.gameObject.SetActive(kv.Key == s);
        for (int i = 0; i < navBtns.Count; i++) navBtns[i].On = (UiScreen)i == s;
        if (s == UiScreen.Drones) dronePageDirty = true;
        UiRefresh();
    }

    // =====================================================================================
    // Per-run data (after every Rebuild)

    readonly Dictionary<int, List<Interval>> intervalsByReq = new Dictionary<int, List<Interval>>();
    static readonly List<Interval> noIntervals = new List<Interval>();
    readonly Dictionary<int, double> completeAt = new Dictionary<int, double>(), missAt = new Dictionary<int, double>();
    SimEvent[] eventsIndexedFor;

    List<Interval> IntervalsOf(int req)
    {
        List<Interval> l;
        return intervalsByReq.TryGetValue(req, out l) ? l : noIntervals;
    }

    /// <summary>After a new run: indexes intervals and completion times, builds the plain-language log, the mission strip and every screen's data.</summary>
    void UiOnRebuild()
    {
        if (!uiBuilt) return;
        if (follow < 0 || follow >= drones.Count) follow = FirstOfType(DroneType.Recon);
        intervalsByReq.Clear();
        foreach (Interval iv in intervals)
        {
            List<Interval> l;
            if (!intervalsByReq.TryGetValue(iv.Req, out l)) { l = new List<Interval>(); intervalsByReq[iv.Req] = l; }
            l.Add(iv);
        }
        completeAt.Clear(); missAt.Clear();
        foreach (SimEvent e in res.Events)
        {
            if (e.Type == SimEventType.Complete) completeAt[e.RequestId] = e.Time;
            if (e.Type == SimEventType.Miss && !missAt.ContainsKey(e.RequestId)) missAt[e.RequestId] = e.Time;
        }
        eventsIndexedFor = res.Events.ToArray();
        BuildLog();
        BuildStrip();
        MapOnRebuild();
        MapBattleRebuild();
        DronesOnRebuild();
        ChannelsOnRebuild();
        IdentificationOnRebuild();
        UiRefresh();
    }

    double CompleteTime(int req) { double t; return completeAt.TryGetValue(req, out t) ? t : double.PositiveInfinity; }
    double MissTime(int req) { double t; return missAt.TryGetValue(req, out t) ? t : double.PositiveInfinity; }

    static string Kind(RequestKind k)
    {
        switch (k)
        {
            case RequestKind.ImageUpload: return "image upload";
            case RequestKind.TargetUpdate: return "target update";
            case RequestKind.Approval: return "approval";
            default: return "telemetry";
        }
    }

    static string Who(DroneType t, int id) { return t + " #" + id; }

    string VehicleName(int i)
    {
        return i >= 0 && i < world.TargetRenderers.Count ? world.TargetRenderers[i].gameObject.name.ToLowerInvariant() : "the target";
    }

    void Log(double t, string text, Color c, int drone, int importance, string marker = null)
    {
        LogEvent e = new LogEvent();
        e.T = t; e.Text = text; e.Color = c; e.DroneId = drone; e.Importance = importance; e.Marker = marker;
        logEvents.Add(e);
    }

    /// <summary>Turns the simulator's event log and the derived facts into readable sentences.</summary>
    void BuildLog()
    {
        logEvents.Clear();
        Log(0, "Mission starts: " + sc.Channels + " radio channels for " + sc.DroneCount + " drones, strategy " + strategies[strategyIndex].Name + ".", UiKit.CDim, -1, 2);
        foreach (ReconOrbit o in sc.ReconOrbits)
            Log(o.OnStation, "Recon #" + o.DroneId + " reached its orbit over the suspected target and starts imaging.", UiKit.CDim, o.DroneId, 1);
        if (ident != null)
        {
            for (int i = 0; i < ident.Steps.Count; i++)
            {
                IdentificationStep s = ident.Steps[i];
                Log(s.UploadedAt, "Server analysed image set " + (i + 1) + " from Recon #" + s.DroneId + ": score " + s.Score.ToString("F2") +
                    ", confidence now " + s.Confidence.ToString("F2") + " / " + ident.Threshold.ToString("F2") + ".", UiKit.CAccent, s.DroneId, 2, "look");
            }
            if (ident.Confirmed)
                Log(ident.ConfirmedAt, "TARGET CONFIRMED by computer vision. The " + prm.Strikers + " Kamikaze drones get the target and launch; all arrive at t = " +
                    strikeArrival.ToString("F0") + " s.", UiKit.CWarn, -1, 3, "confirm");
            else
                Log(prm.ReconHorizon, "Target NOT confirmed within " + prm.ReconHorizon.ToString("F0") + " s. Strike aborted.", UiKit.CBad, -1, 3, "abort");
        }
        foreach (JamWindow j in sc.Jams)
        {
            Log(j.Start, "JAMMING: " + j.ChannelsLost + " of " + sc.Channels + " channels unavailable until t = " + j.End.ToString("F0") + " s.", UiKit.CBad, -1, 3, "jam");
            Log(j.End, "Jamming ends; all channels available again.", UiKit.CGood, -1, 2);
        }
        foreach (SimEvent e in res.Events)
        {
            ChannelRequest r = reqById[e.RequestId];
            bool kami = r.DroneType == DroneType.Kamikaze, recon = r.DroneType == DroneType.Recon;
            string who = Who(r.DroneType, r.DroneId);
            switch (e.Type)
            {
                case SimEventType.Start:
                    if (kami) Log(e.Time, who + " got channel " + e.Channel + " for its " + Kind(r.Kind) + " (waited " + (e.Time - r.ReleaseTime).ToString("F1") + " s).", UiKit.CText, r.DroneId, 1);
                    else if (recon) Log(e.Time, who + " uploads an image set on channel " + e.Channel + ".", UiKit.CDim, r.DroneId, 0);
                    else Log(e.Time, who + " telemetry on channel " + e.Channel + ".", UiKit.CDim, r.DroneId, 0);
                    break;
                case SimEventType.Preempt:
                    // the simulator logs the channel number when jamming removed the channel, -1 when a higher-ranked request took it
                    Log(e.Time, e.Channel >= 0 ? who + " lost channel " + e.Channel + " to jamming during its " + Kind(r.Kind) + "."
                                               : who + " was preempted during its " + Kind(r.Kind) + ": a more urgent request took the channel.",
                        kami ? UiKit.CWarn : UiKit.CDim, r.DroneId, kami ? 1 : 0);
                    break;
                case SimEventType.Complete:
                    if (kami)
                    {
                        if (!double.IsInfinity(r.CriticalFrom))
                            Log(e.Time, who + " LOCKED ON: now autonomous (fire-and-forget), channel released.", UiKit.CGood, r.DroneId, 2);
                        else if (r.Kind == RequestKind.Approval)
                            Log(e.Time, "Operator approved the attack of " + who + ".", UiKit.CText, r.DroneId, 1);
                        else
                            Log(e.Time, who + " received the target position and flies towards it.", UiKit.CText, r.DroneId, 1);
                    }
                    break;
                case SimEventType.Miss:
                    if (r.LosesDroneOnMiss)
                        Log(e.Time, who + " MISSED the deadline of its " + Kind(r.Kind) + ": link lost, drone lost.", UiKit.CBad, r.DroneId, 3, "lost");
                    else
                        Log(e.Time, who + ": " + Kind(r.Kind) + " late (soft deadline, still useful).", UiKit.CDim, r.DroneId, 0);
                    break;
            }
        }
        int hits = 0;
        foreach (DroneView d in drones)
        {
            if (!double.IsInfinity(d.CrashAt)) Log(d.CrashAt, Who(d.Type, d.Id) + " crashed.", UiKit.CDim, d.Id, 2);
            else if (battle != null)
            {
                if (battle.ImpactAt.ContainsKey(d.Id)) hits++;      // the impact itself is logged from the battle's events
            }
            else if (d.Type == DroneType.Kamikaze && !double.IsInfinity(strikeArrival))
            {
                hits++;
                Log(strikeArrival, Who(d.Type, d.Id) + " IMPACT on the " + VehicleName(d.AimIndex) + ".", UiKit.CBad, d.Id, 2, "impact");
            }
        }
        for (int v = 0; v < vehicleHitAt.Length; v++)
            if (!double.IsInfinity(vehicleHitAt[v])) Log(vehicleHitAt[v] + 0.6, "Enemy " + VehicleName(v) + " destroyed and burning.", UiKit.CWarn, -1, 2);
        if (battle != null) BattleLog();
        if (!double.IsInfinity(strikeArrival))
            Log(strikeArrival + 8, res.MissionsSucceeded > 0
                ? "MISSION SUCCESS: " + hits + " of " + prm.Strikers + " Kamikaze drones reached their targets (needed " + ((prm.Strikers + 1) / 2) + ")."
                : "MISSION FAILED: only " + hits + " of " + prm.Strikers + " Kamikaze drones reached their targets (needed " + ((prm.Strikers + 1) / 2) + ").",
                res.MissionsSucceeded > 0 ? UiKit.CGood : UiKit.CBad, -1, 3, "result");
        logEvents.Sort((a, b) => a.T.CompareTo(b.T));
    }

    /// <summary>Last key events up to now, newest last, as rich text.</summary>
    string RecentEvents(int lines, int minImportance)
    {
        List<LogEvent> shown = new List<LogEvent>();
        for (int i = logEvents.Count - 1; i >= 0 && shown.Count < lines; i--)
        {
            LogEvent e = logEvents[i];
            if (e.T > time + 1e-6 || e.Importance < minImportance) continue;
            shown.Add(e);
        }
        shown.Reverse();
        StringBuilder sb = new StringBuilder();
        string dim = UiKit.Hex(UiKit.CDim);
        foreach (LogEvent e in shown)
        {
            sb.Append("<color=#").Append(dim).Append('>').Append(e.T.ToString("F1", CultureInfo.InvariantCulture).PadLeft(6)).Append("</color>  ")
              .Append("<color=#").Append(UiKit.Hex(e.Color)).Append('>').Append(e.Importance >= 3 ? "<b>" + e.Text + "</b>" : e.Text).Append("</color>\n");
        }
        return sb.ToString();
    }

    // ---- mission strip (bottom bar)

    /// <summary>Draws the mission-phase strip texture with event markers.</summary>
    void BuildStrip()
    {
        const int W = 1200, H = 8;
        if (stripTex == null) { stripTex = new Texture2D(W, H, TextureFormat.RGBA32, false); stripTex.wrapMode = TextureWrapMode.Clamp; }
        Color32[] px = new Color32[W * H];
        double total = sc.Duration;
        for (int x = 0; x < W; x++)
        {
            Color c = PhaseColor(PhaseAt(x / (double)W * total));
            for (int y = 0; y < H; y++) px[y * W + x] = c;
        }
        foreach (JamWindow j in sc.Jams)
            for (int x = (int)(j.Start / total * W); x < (int)(j.End / total * W) && x < W; x++)
                for (int y = 0; y < 3; y++) px[y * W + x] = new Color32(255, 60, 50, 255);
        stripTex.SetPixels32(px);
        stripTex.Apply();
        stripImage.texture = stripTex;
        UiKit.Place(stripImage.rectTransform, 0, 0, 1, 0, 0, 10, 0, 18);

        foreach (Transform c in stripMarkers) Destroy(c.gameObject);
        foreach (LogEvent e in logEvents)
        {
            if (e.Marker == null || e.Marker == "impact") continue;
            Color c = MarkerColor(e.Marker);
            Image m = UiKit.Icon(stripMarkers, UiKit.Diamond, c, e.Marker == "look" ? 8f : 12f);
            m.rectTransform.anchorMin = m.rectTransform.anchorMax = new Vector2((float)(e.T / total), 0f);
            m.rectTransform.anchoredPosition = new Vector2(0f, 14f);
            if (e.Marker == "look") continue;
            Text t = UiKit.Label(stripMarkers, MarkerLabel(e.Marker), 10, c, TextAnchor.LowerLeft, FontStyle.Bold);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.rectTransform.anchorMin = t.rectTransform.anchorMax = new Vector2((float)(e.T / total), 0f);
            t.rectTransform.pivot = new Vector2(0f, 0f);
            t.rectTransform.sizeDelta = new Vector2(110f, 14f);
            t.rectTransform.anchoredPosition = new Vector2(7f, 20f);
        }
        for (int s = 0; s <= (int)total; s += 20)
        {
            Text tk = UiKit.Label(stripMarkers, s + "s", 9, UiKit.CDim, TextAnchor.UpperCenter);
            tk.rectTransform.anchorMin = tk.rectTransform.anchorMax = new Vector2((float)(s / total), 0f);
            tk.rectTransform.pivot = new Vector2(0.5f, 1f);
            tk.rectTransform.sizeDelta = new Vector2(36f, 12f);
            tk.rectTransform.anchoredPosition = new Vector2(0f, 9f);
        }
    }

    Color MarkerColor(string marker)
    {
        switch (marker)
        {
            case "look": return UiKit.CAccent;
            case "confirm": return UiKit.CWarn;
            case "result": return res.MissionsSucceeded > 0 ? UiKit.CGood : UiKit.CBad;
            default: return UiKit.CBad;
        }
    }

    string MarkerLabel(string marker)
    {
        switch (marker)
        {
            case "confirm": return "target confirmed";
            case "jam": return "jamming";
            case "abort": return "aborted";
            case "lost": return "drone lost";
            case "result": return res.MissionsSucceeded > 0 ? "success" : "failed";
            default: return "";
        }
    }

    static Color PhaseColor(int phase)
    {
        switch (phase)
        {
            case 0: return new Color(0.35f, 0.42f, 0.52f);
            case 1: return new Color(0.2f, 0.55f, 0.8f);
            case 2: return new Color(0.85f, 0.5f, 0.15f);
            case 3: return new Color(0.9f, 0.3f, 0.15f);
            case 4: return new Color(0.75f, 0.12f, 0.1f);
            default: return new Color(0.25f, 0.55f, 0.3f);
        }
    }

    void ScrubStrip(PointerEventData e)
    {
        Vector2 local;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(strip, e.position, CanvasCam(), out local)) return;
        time = Mathf.Clamp01((local.x - strip.rect.xMin) / strip.rect.width) * sc.Duration;
        paused = true;
    }

    // =====================================================================================
    // Every frame

    /// <summary>Every frame: camera masks per screen, per-screen updates, slow refresh timer.</summary>
    void UiUpdate()
    {
        if (!uiBuilt) return;
        canvas.enabled = hud && !uiHiddenForShot;

        // the 3D scene is only drawn on the 3D VIEW screen (the other screens cover it)
        int baseMask = ~(1 << UiKit.UiLayer);
        bool view3D = screen == UiScreen.View3D || !canvas.enabled;
        if (view3D)
        {
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.cullingMask = camMode == CamMode.Fpv ? baseMask & ~(1 << ReconImager.OverlayLayer) : baseMask;
        }
        else
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.03f, 0.035f, 0.045f);
            cam.cullingMask = 0;
        }
        if (!canvas.enabled) return;

        clockText.text = "t = " + time.ToString("F1", CultureInfo.InvariantCulture) + " s";
        stripHead.rectTransform.anchoredPosition = new Vector2((float)(time / sc.Duration) * strip.rect.width, 0f);
        UpdateStripTooltip();

        switch (screen)
        {
            case UiScreen.View3D: Update3DOverlay(); break;
            case UiScreen.Map: UpdateMap(); break;
            case UiScreen.Drones: UpdateDronesScreen(); break;
            case UiScreen.Channels: UpdateChannelsScreen(); break;
            case UiScreen.Identification: UpdateIdentificationScreen(); break;
            case UiScreen.Feeds: UpdateFeedsScreen(); break;
        }

        uiRefreshTimer -= Time.unscaledDeltaTime;
        if (uiRefreshTimer <= 0f || shotMode) { uiRefreshTimer = 0.1f; UiRefresh(); }
    }

    /// <summary>Texts and lists, refreshed ten times a second.</summary>
    void UiRefresh()
    {
        if (!uiBuilt || sc == null) return;
        configText.text = StrategyLongName() + "   -   " + sc.Channels + " channels for " + sc.DroneCount + " drones   -   seed " + seed +
                          (jammed ? "   -   jamming 85-115 s" : "") + "   -   " + (cv.Client.Online ? "YOLO detector" : "statistical detector (CV server offline)");
        UpdatePhases();
        playBtn.Label.text = paused ? "play" : "pause";
        for (int i = 0; i < speedBtns.Count; i++) speedBtns[i].On = Mathf.Approximately(speed, speedValues[i]);
        for (int i = 0; i < stratBtns.Count; i++) stratBtns[i].On = i == strategyIndex;

        switch (screen)
        {
            case UiScreen.View3D: Refresh3DOverlay(); break;
            case UiScreen.Map: RefreshMapPanel(); break;
            case UiScreen.Drones: RefreshDronesScreen(); break;
            case UiScreen.Channels: RefreshChannelsScreen(); break;
            case UiScreen.Identification: RefreshIdentificationScreen(); break;
            case UiScreen.Feeds: RefreshFeedsScreen(); break;
            case UiScreen.Setup: RefreshSetupScreen(); break;
        }
    }

    void UpdatePhases()
    {
        int phase = CurrentPhase();
        for (int i = 0; i < phaseChips.Count; i++)
        {
            bool done = i < phase, now = i == phase;
            phaseChips[i].color = now ? (i == 5 && res.MissionsSucceeded == 0 ? new Color(0.55f, 0.12f, 0.1f) : UiKit.CButtonOn)
                                : done ? new Color(0.13f, 0.26f, 0.17f, 0.95f) : UiKit.CBg2;
            phaseLabels[i].color = now ? Color.white : done ? UiKit.CGood : UiKit.CDim;
        }
        string s;
        if (ident != null && !ident.Confirmed && time >= prm.ReconHorizon - 0.5) s = "<color=#" + UiKit.Hex(UiKit.CBad) + ">target not confirmed: strike aborted</color>";
        else if (ident != null && time < ident.ConfirmedAt) s = "identifying the target: confidence <b>" + ident.ConfidenceAt(time).ToString("F2") + "</b> / " + ident.Threshold.ToString("F2");
        else if (time < strikeArrival) s = "strike under way: impact in <b>" + (strikeArrival - time).ToString("F1") + " s</b>";
        else if (!double.IsInfinity(strikeArrival) && time >= strikeArrival + 8)
            s = res.MissionsSucceeded > 0 ? "<color=#" + UiKit.Hex(UiKit.CGood) + "><b>MISSION SUCCESS</b></color>" : "<color=#" + UiKit.Hex(UiKit.CBad) + "><b>MISSION FAILED</b></color>";
        else s = "impact";
        statusText.text = s + "      missed deadlines " + MissesUntil(time) + "   drones lost " + LostUntil(time);
    }

    /// <summary>Mission phase at time t: 0 recon, 1 identify, 2 strike en route, 3 lock-on, 4 impact, 5 result.</summary>
    int PhaseAt(double t)
    {
        double firstLook = ident != null && ident.Steps.Count > 0 ? ident.Steps[0].UploadedAt : double.PositiveInfinity;
        double confirm = ident != null ? ident.ConfirmedAt : 0;
        double lockOn = double.PositiveInfinity;
        foreach (DroneView d in drones) if (d.Type == DroneType.Kamikaze && d.FinalRelease < lockOn) lockOn = d.FinalRelease;
        if (t < firstLook && t < confirm) return 0;
        if (t < confirm) return 1;
        if (t < lockOn && t < strikeArrival) return 2;
        if (t < strikeArrival) return 3;
        if (t < strikeArrival + 8) return 4;
        return 5;
    }

    int CurrentPhase() { return PhaseAt(time); }

    int MissesUntil(double t)
    {
        int n = 0;
        foreach (SimEvent e in res.Events) if (e.Type == SimEventType.Miss && e.Time <= t) n++;
        return n;
    }

    int LostUntil(double t)
    {
        int n = 0;
        foreach (DroneView d in drones) if (d.LostAt <= t) n++;
        return n;
    }

    void UpdateStripTooltip()
    {
        if (!stripInput.Inside) { if (!mapHover) tooltipBg.gameObject.SetActive(false); return; }
        Vector2 mouse = Input.mousePosition, local;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(strip, mouse, CanvasCam(), out local)) return;
        double t = Mathf.Clamp01((local.x - strip.rect.xMin) / strip.rect.width) * sc.Duration;
        LogEvent best = null;
        foreach (LogEvent e in logEvents)
            if (e.Marker != null && System.Math.Abs(e.T - t) < sc.Duration * 0.008 && (best == null || e.Importance > best.Importance)) best = e;
        string[] names = { "Recon", "Identify", "Strike en route", "Lock-on", "Impact", "Result" };
        ShowTooltip(t.ToString("F1") + " s  -  " + names[PhaseAt(t)] + (best != null ? "\n" + best.Text : "   (click to jump here)"), mouse);
    }

    void ShowTooltip(string text, Vector2 mouse)
    {
        tooltip.text = text;
        Vector2 canvasLocal;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(uiRoot, mouse, CanvasCam(), out canvasLocal);
        Vector2 p = canvasLocal + uiRoot.rect.size * 0.5f + new Vector2(14f, 14f);
        p.x = Mathf.Min(p.x, uiRoot.rect.width - 450f);
        tooltipBg.rectTransform.anchoredPosition = p;
        tooltipBg.gameObject.SetActive(true);
    }

    // =====================================================================================
    // Shared drone helpers

    /// <summary>Camera for screen-to-canvas conversions (null for a screen-overlay canvas).</summary>
    Camera CanvasCam() { return canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null; }

    DroneView SelectedDrone() { return follow >= 0 && follow < drones.Count ? drones[follow] : null; }

    DroneView DroneById(int id)
    {
        foreach (DroneView d in drones) if (d.Id == id) return d;
        return null;
    }

    void Select(int index)
    {
        if (index < 0 || index >= drones.Count) return;
        follow = index;
        if (camMode != CamMode.Overview) snapCamera = true;
        dronePageDirty = true;
        UiRefresh();
    }

    void SelectStep(int dir)
    {
        if (drones.Count == 0) return;
        Select((follow + dir + drones.Count) % drones.Count);
    }

    bool PointerOverUi()
    {
        return uiBuilt && canvas.enabled && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
    }

    /// <summary>The 3D camera controls (orbit, zoom, pan, click-select) only act on the 3D VIEW screen.</summary>
    bool MouseFor3D() { return !uiBuilt || !canvas.enabled || screen == UiScreen.View3D; }

    Interval CurrentInterval(int droneId)
    {
        foreach (Interval iv in intervals) if (iv.Drone == droneId && time >= iv.A && time < iv.B) return iv;
        return null;
    }

    Interval CurrentRequestInterval(int reqId)
    {
        foreach (Interval iv in IntervalsOf(reqId)) if (time >= iv.A && time < iv.B) return iv;
        return null;
    }

    /// <summary>Kamikaze state: 0 waiting, 1 en route, 2 approach, 3 lock-on, 4 autonomous, 5 impact, 6 lost.</summary>
    int KamikazeStage(DroneView d)
    {
        if (time >= d.LostAt) return 6;
        if (time >= d.GoneAt) return 5;
        if (time < strikeLaunch) return 0;
        if (time >= d.FinalDone) return 4;
        if (time >= d.FinalRelease) return 3;
        if (time >= strikeLaunch + (d.GoneAt - strikeLaunch) * 0.6) return 2;
        return 1;
    }

    /// <summary>Short state text of any drone for lists and labels.</summary>
    string ShortState(DroneView d)
    {
        if (time >= d.LostAt)
        {
            bool shot = battle != null && battle.ShotDownAt.ContainsKey(d.Id);
            return time >= d.CrashAt ? (shot ? "shot down" : "lost (crashed)") : (shot ? "hit, falling" : "lost, falling");
        }
        if (d.Plan != null && d.Type != DroneType.Kamikaze && d.Type != DroneType.Recon) return PlanState(d);
        if (d.Type == DroneType.Kamikaze)
        {
            switch (KamikazeStage(d))
            {
                case 0: return "waiting for target";
                case 1: return "en route";
                case 2: return "approach";
                case 3: return "lock-on";
                case 4: return "autonomous";
                case 5: return "impact";
            }
        }
        if (d.Type == DroneType.Recon)
        {
            ReconOrbit o = sc.OrbitOf(d.Id);
            return o != null && time < o.OnStation ? "transit" : "imaging target";
        }
        return "on station";
    }

    /// <summary>What the drone's radio is doing: which channel, or why it has none.</summary>
    string LinkText(DroneView d)
    {
        Interval iv = CurrentInterval(d.Id);
        if (iv != null)
            return "<color=#" + UiKit.Hex(ChannelColors[iv.Channel % ChannelColors.Length]) + ">channel " + iv.Channel + " (" + Kind(iv.Kind) + ")</color>";
        if (time >= d.LostAt) return "<color=#" + UiKit.Hex(UiKit.CBad) + ">link lost</color>";
        if (d.Type == DroneType.Kamikaze && time >= d.FinalDone) return "autonomous, no channel needed";
        return "no channel at the moment";
    }

    Vector3 VelocityOf(DroneView d) { return (FlightPosition(d, time + 0.25) - FlightPosition(d, time - 0.25)) / 0.5f; }

    static string Describe(DroneType t)
    {
        switch (t)
        {
            case DroneType.Recon: return "Reconnaissance drone (fixed wing, EO camera). Passes over the target again and again; every image set it uploads takes a channel and is analysed by the server's detector, raising the identification confidence.";
            case DroneType.Kamikaze: return "FPV strike drone with a warhead. Waits until the server confirms the target, receives its position, flies to it, gets approval and a last update, then locks on: from there it is fire-and-forget and needs no channel.";
            case DroneType.Relay: return "Hovers on a station chosen for coverage and relays the radio signal: drones beyond the ground station's direct range (450 m) or behind a hill reach the server through it (650 m around the relay). Without a link a drone cannot use a channel. Sends short telemetry.";
            case DroneType.Logistics: return "Flies supply crates from the ground station to the friendly outpost. Over the drop zone it needs a short drop clearance over a channel; every crate delivered is one mortar fire mission that suppresses the enemy infantry.";
            case DroneType.Bomber: return "Heavy multicopter: hovers over the target, drops small munitions and returns (reusable).";
            case DroneType.Interceptor: return "Fast drone that chases and destroys enemy drones; needs frequent target updates until terminal phase.";
            default: return "Cheap decoy with a radar reflector: the enemy takes it for a Recon drone (decoys flying with the Recon drones) or a Kamikaze (decoys leading the strike) and wastes its fire on it. No radio traffic.";
        }
    }

    string StrategyLongName() { return StrategyLongName(strategies[strategyIndex].Name); }

    static string StrategyLongName(string n)
    {
        switch (n)
        {
            case "RoundRobin": return "Round-robin (TDMA)";
            case "FixedPrio": return "Fixed priority";
            case "EDF": return "EDF (earliest deadline first)";
            case "DynamicPrio": return "Dynamic priority";
            case "MissionValue": return "Mission value";
            default: return n;
        }
    }

    static string StrategyExplanation(string n)
    {
        switch (n)
        {
            case "RoundRobin": return "Every waiting request gets a channel in turn for a 1 s slice, then goes to the back of the queue. Fair, but blind to deadlines: the reference baseline.";
            case "FixedPrio": return "A free channel goes by drone type: Interceptor > Kamikaze > Recon > Bomber > Relay > Logistics. A higher type interrupts a lower one (preemptive).";
            case "EDF": return "A free channel goes to the request whose deadline is closest. An earlier deadline interrupts a running request (preemptive, 0.2 s handover).";
            case "DynamicPrio": return "Requests in a mission-critical phase (a Kamikaze's last update before lock-on) go first; the rest by earliest deadline. Preemptive.";
            case "MissionValue": return "Requests in a mission-critical phase first, the most valuable first: a Kamikaze's request is worth what its target is worth (threats to drones and expensive assets rank high). The rest by value per second of channel time. With too few channels it decides which targets still get hit.";
            default: return "";
        }
    }

    // =====================================================================================
    // Footage (drone cameras)

    string CameraName(DroneView d)
    {
        if (d.Type == DroneType.Kamikaze || d.Type == DroneType.Interceptor) return "FPV camera";
        if (d.Type == DroneType.Recon) return "EO gimbal camera";
        return "navigation camera";
    }

    /// <summary>Where the drone's camera is and where it looks (horizontal field of view in degrees).</summary>
    void FeedPose(DroneView d, out Vector3 pos, out Quaternion rot, out float hfov)
    {
        Transform root = d.Rig.Root.transform;
        if (d.Type == DroneType.Kamikaze || d.Type == DroneType.Interceptor)
        {
            pos = root.TransformPoint(d.Rig.FpvMount);
            rot = root.rotation * Quaternion.Euler(-d.Rig.FpvTilt, 0f, 0f);
            hfov = 110f;
            return;
        }
        if (d.Type == DroneType.Recon)
        {
            pos = root.position + Vector3.down * 0.3f;
            ReconOrbit o = sc.OrbitOf(d.Id);
            if (o != null && time >= o.OnStation && time < d.LostAt)
            {
                rot = Quaternion.LookRotation(world.Target + Vector3.up * 1.5f - pos);
                hfov = (float)prm.Camera.HfovDeg;
            }
            else
            {
                rot = Quaternion.Euler(25f, d.Yaw, 0f);
                hfov = 60f;
            }
            if (time >= d.LostAt) rot = root.rotation;
            return;
        }
        pos = root.position + Vector3.down * 0.4f;
        rot = time >= d.LostAt ? root.rotation : Quaternion.Euler(30f, d.Yaw, 0f);
        hfov = 75f;
    }

    FeedView MakeFeedView(Transform parent, float x, float y, float w, float h, int fontSize)
    {
        FeedView f = new FeedView();
        f.W = w; f.H = h;
        Image frame = UiKit.Panel(parent, "Feed", Color.black);
        f.Root = UiKit.TopLeft(frame.rectTransform, x, y, w, h);
        f.Root.gameObject.AddComponent<RectMask2D>();     // keep target boxes inside the picture
        f.Image = UiKit.Rect(f.Root, "Footage").gameObject.AddComponent<RawImage>();
        UiKit.Place(f.Image.rectTransform, 0, 0, 1, 1, 0, 0, 0, 0);
        f.Image.raycastTarget = false;
        for (int i = 0; i < 6; i++)
        {
            UiKit.Outline o = new UiKit.Outline(f.Root, UiKit.CBad, 1.5f);
            o.Hide();
            f.Boxes.Add(o);
            Text bl = UiKit.Label(f.Root, "", fontSize - 2, UiKit.CBad, TextAnchor.LowerLeft, FontStyle.Bold);
            bl.horizontalOverflow = HorizontalWrapMode.Overflow;
            bl.rectTransform.anchorMin = bl.rectTransform.anchorMax = new Vector2(0f, 1f);
            bl.rectTransform.pivot = new Vector2(0f, 0f);
            bl.rectTransform.sizeDelta = new Vector2(120f, 16f);
            f.BoxLabels.Add(bl);
        }
        System.Func<TextAnchor, Text> osd = a =>
        {
            Text t = UiKit.Label(f.Root, "", fontSize, new Color(0.75f, 1f, 0.75f), a, FontStyle.Bold);
            UiKit.Place(t.rectTransform, 0, 0, 1, 1, 8, 5, -8, -5);
            Shadow s = t.gameObject.AddComponent<Shadow>();
            s.effectColor = new Color(0, 0, 0, 0.85f);
            s.effectDistance = new Vector2(1f, -1f);
            return t;
        };
        f.Title = osd(TextAnchor.UpperLeft);
        f.TopRight = osd(TextAnchor.UpperRight);
        f.BottomLeft = osd(TextAnchor.LowerLeft);
        f.BottomRight = osd(TextAnchor.LowerRight);
        f.Center = osd(TextAnchor.MiddleCenter);
        f.NoSignal = UiKit.Panel(f.Root, "No signal", new Color(0.03f, 0.03f, 0.035f, 1f));
        UiKit.Place(f.NoSignal.rectTransform, 0, 0, 1, 1, 0, 0, 0, 0);
        f.NoSignalText = UiKit.Label(f.NoSignal.transform, "NO SIGNAL", fontSize + 4, UiKit.CBad, TextAnchor.MiddleCenter, FontStyle.Bold);
        UiKit.Place(f.NoSignalText.rectTransform, 0, 0, 1, 1, 10, 10, -10, -10);
        f.NoSignal.gameObject.SetActive(false);
        return f;
    }

    /// <summary>Renders the drone's camera (if feed != null) and updates the on-screen data and target boxes.</summary>
    void UpdateFeed(FeedView v, DroneFeed feed, DroneView d)
    {
        if (d == null) return;
        bool signal = d.Visible;
        v.NoSignal.gameObject.SetActive(!signal);
        if (!signal)
        {
            string why = time >= d.LostAt ? "crashed at " + d.CrashAt.ToString("F1") + " s" : "impact at " + d.GoneAt.ToString("F1") + " s";
            v.NoSignalText.text = "SIGNAL LOST\n<size=12>" + Who(d.Type, d.Id) + " - " + why + "</size>";
            for (int i = 0; i < v.Boxes.Count; i++) { v.Boxes[i].Hide(); v.BoxLabels[i].gameObject.SetActive(false); }
            return;
        }
        Vector3 pos; Quaternion rot; float hfov;
        FeedPose(d, out pos, out rot, out hfov);
        if (feed != null) feed.Render(pos, rot, feed.VerticalFov(hfov));

        float agl = Mathf.Max(0f, d.Pos.y - world.Ground(d.Pos.x, d.Pos.z));
        Vector3 vel = VelocityOf(d);
        Interval iv = CurrentInterval(d.Id);
        string link = iv != null ? "LINK ch" + iv.Channel + " " + Kind(iv.Kind).ToUpperInvariant()
                    : time >= d.LostAt ? "<color=#" + UiKit.Hex(UiKit.CBad) + ">LINK LOST</color>"
                    : d.Type == DroneType.Kamikaze && time >= d.FinalDone ? "FIRE-AND-FORGET" : "NO CHANNEL";
        v.Title.text = Who(d.Type, d.Id).ToUpperInvariant() + "  " + CameraName(d).ToUpperInvariant();
        v.TopRight.text = ShortState(d).ToUpperInvariant() + "\nT+" + time.ToString("F1", CultureInfo.InvariantCulture);
        v.BottomLeft.text = "ALT " + agl.ToString("F0") + " m   SPD " + new Vector2(vel.x, vel.z).magnitude.ToString("F0") + " m/s";
        v.BottomRight.text = link + "\nTGT " + Vector3.Distance(d.Pos, world.Target).ToString("F0") + " m";
        v.Center.text = d.Type == DroneType.Kamikaze ? "+" : d.Type == DroneType.Recon ? "[   ]" : "";

        if (feed == null) return;   // feed not re-rendered this frame: keep the boxes of its last image
        int used = 0;
        bool knows = d.Type == DroneType.Recon ? ident != null && time >= ident.ConfirmedAt
                   : d.Type == DroneType.Kamikaze && time >= strikeLaunch + 2.5 && time < d.LostAt;
        if (knows)
        {
            bool locked = d.Type == DroneType.Kamikaze && time >= d.FinalDone;
            for (int i = 0; i < world.TargetRenderers.Count && used < v.Boxes.Count; i++)
            {
                if (d.Type == DroneType.Kamikaze && i != d.AimIndex) continue;
                Rect r;
                if (!ProjectBounds(feed.Cam, world.TargetRenderers[i].bounds, v.W, v.H, out r)) continue;
                float grow = locked ? 6f : 3f;
                Color c = locked ? UiKit.CBad : UiKit.CWarn;
                v.Boxes[used].Set(r.x - grow, r.y - grow, r.width + 2 * grow, r.height + 2 * grow, c);
                v.BoxLabels[used].text = locked ? "LOCK" : "TGT";
                v.BoxLabels[used].color = c;
                v.BoxLabels[used].rectTransform.anchoredPosition = new Vector2(r.x - grow, -(r.y - grow));
                v.BoxLabels[used].gameObject.SetActive(true);
                used++;
            }
        }
        for (int i = used; i < v.Boxes.Count; i++) { v.Boxes[i].Hide(); v.BoxLabels[i].gameObject.SetActive(false); }
    }

    /// <summary>Screen rectangle (feed pixels, origin top-left) of a world bounding box.</summary>
    static bool ProjectBounds(Camera c, Bounds b, float w, float h, out Rect r)
    {
        r = new Rect();
        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
        for (int i = 0; i < 8; i++)
        {
            Vector3 p = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            Vector3 v = c.WorldToViewportPoint(p);
            if (v.z <= 0f) return false;
            x0 = Mathf.Min(x0, v.x); x1 = Mathf.Max(x1, v.x); y0 = Mathf.Min(y0, v.y); y1 = Mathf.Max(y1, v.y);
        }
        if (x1 < 0f || x0 > 1f || y1 < 0f || y0 > 1f) return false;
        r = Rect.MinMaxRect(x0 * w, (1f - y1) * h, x1 * w, (1f - y0) * h);
        return true;
    }

    void TogglePin(DroneView d)
    {
        if (d == null) return;
        if (pinned.Contains(d.Id)) pinned.Remove(d.Id);
        else
        {
            if (pinned.Count >= 4) pinned.RemoveAt(0);
            pinned.Add(d.Id);
        }
        UiRefresh();
    }

    /// <summary>A panel with a title, used by all screens.</summary>
    static Image Card(Transform parent, string title, float x, float y, float w, float h)
    {
        Image c = UiKit.Panel(parent, "Card " + title, UiKit.CBg);
        UiKit.TopLeft(c.rectTransform, x, y, w, h);
        if (!string.IsNullOrEmpty(title))
        {
            Text t = UiKit.Label(c.transform, title, 12, UiKit.CAccent, TextAnchor.MiddleLeft, FontStyle.Bold);
            UiKit.TopLeft(t.rectTransform, 12, 4, w - 24, 22);
        }
        return c;
    }
}
