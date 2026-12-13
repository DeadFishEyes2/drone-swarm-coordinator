using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Patr.Core;
using Patr.Viewer;

/// <summary>
/// The start menu: shown before anything is built. The user picks the map and the enemy garrison, how many
/// drones of each type fly, the radio channels and jamming, the strategy and the rules of the mission.
/// "Start" applies the choices (<see cref="ApplyChoices"/>), builds the chosen map and runs the mission.
/// Esc during the mission reloads the scene and comes back here; the choices are remembered.
/// Batch commands (-patrShots, -patrDataset, -patrCalibrate) skip the menu and use the defaults.
/// </summary>
public partial class ReplayViewer
{
    sealed class MenuChoices
    {
        public int Terrain, Garrison = 1;
        public int Channels = 4, Recons = 6, Strikers = 8, Relays = 3, Logistics = 4, Decoys = 4;
        public int Strategy = 2, Plan, Doctrine, RelayPlacement;
        public bool Battle = true, Jam, Approval = true;
        public int JamLost = 1, JamStart = 85, JamLen = 30;
        public int Threshold = 2, ReconPeriod = 15, Transit = 60, Hfov = 14, Seed;
    }

    static MenuChoices choices = new MenuChoices();
    static readonly float[] Thresholds = { 0.80f, 0.90f, 0.95f, 0.99f };

    bool menuActive, leaving, starting;
    GameObject menuRoot;
    Text menuSummary, menuStatus, menuTerrainText, menuGarrisonText, menuStrategyText;
    readonly List<System.Action> menuRefresh = new List<System.Action>();

    // ------------------------------------------------------------------ start and restart

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoStart()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        CreateViewer();
    }

    static void OnSceneLoaded(Scene s, LoadSceneMode m) { CreateViewer(); }

    static void CreateViewer()
    {
        foreach (ReplayViewer v in FindObjectsOfType<ReplayViewer>()) if (!v.leaving) return;
        new GameObject("ReplayViewer").AddComponent<ReplayViewer>();
    }

    static bool BatchMode()
    {
        return CommandLineValue("-patrShots") != null || CommandLineValue("-patrDataset") != null || CommandLineValue("-patrCalibrate") != null;
    }

    /// <summary>Leaves the mission and shows the menu again (the scene is reloaded; the choices are kept).</summary>
    void ReturnToMenu()
    {
        leaving = true;
        SceneManager.LoadScene(0);
    }

    // ------------------------------------------------------------------ applying the choices

    /// <summary>Turns the menu choices into the scenario parameters, the map and the garrison.</summary>
    void ApplyChoices()
    {
        MenuChoices c = choices;
        prm = new SyncStrikeParams();
        prm.Channels = c.Channels;
        prm.Recons = c.Recons;
        prm.Strikers = c.Strikers;
        prm.Relays = c.Relays;
        prm.Logistics = c.Logistics;
        prm.Decoys = c.Decoys;
        prm.Battle = c.Battle;
        prm.StrikePlan = (StrikePlanKind)c.Plan;
        prm.Doctrine = (EnemyDoctrine)c.Doctrine;
        prm.RelayPlacement = (RelayPlacement)c.RelayPlacement;
        prm.RequireApproval = c.Approval;
        prm.ConfirmThreshold = Thresholds[c.Threshold];
        prm.ReconPeriod = c.ReconPeriod;
        prm.StrikeTransit = c.Transit;
        prm.Camera.HfovDeg = c.Hfov;
        strategyIndex = Mathf.Clamp(c.Strategy, 0, strategies.Count - 1);
        seed = c.Seed;
        jammed = c.Jam;
        jamLost = Mathf.Min(c.JamLost, c.Channels);
        jamStart = c.JamStart;
        jamEnd = c.JamStart + c.JamLen;
        Maps.Apply(Maps.All[c.Terrain], (Garrison)c.Garrison);
    }

    void StartMission()
    {
        ApplyChoices();
        BuildEnvironment();
        Rebuild(false);
    }

    System.Collections.IEnumerator StartFromMenu()
    {
        menuStatus.text = "<b>Building the world...</b> this takes a little while.";
        yield return null;       // let the message be drawn before the build blocks the frame
        yield return null;
        StartMission();
        Destroy(menuRoot);
        menuActive = false;
    }

    void MenuUpdate()
    {
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) BeginMission();
    }

    void BeginMission()
    {
        if (starting) return;
        starting = true;
        StartCoroutine(StartFromMenu());
    }

    // ------------------------------------------------------------------ building the menu

    void ShowMenu()
    {
        menuActive = true;
        menuRoot = new GameObject("Start menu");
        Canvas canvas = menuRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20;
        CanvasScaler scaler = menuRoot.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        menuRoot.AddComponent<GraphicRaycaster>();
        if (FindObjectOfType<EventSystem>() == null)
        {
            GameObject es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }
        RectTransform root = (RectTransform)menuRoot.transform;
        Image bg = UiKit.Panel(root, "Background", new Color(0.03f, 0.04f, 0.06f, 1f));
        UiKit.Place(bg.rectTransform, 0, 0, 1, 1, 0, 0, 0, 0);

        Text title = UiKit.Label(root, "PATR   MISSION SETUP", 34, UiKit.CAccent, TextAnchor.UpperLeft, FontStyle.Bold);
        UiKit.TopLeft(title.rectTransform, 30, 16, 900, 48);
        Text sub = UiKit.Label(root, "Choose the map, the forces and the rules, then start. A channel scheduler shares M radio channels between all the drones; the enemy fights back.", 14, UiKit.CDim);
        UiKit.TopLeft(sub.rectTransform, 30, 64, 1500, 24);

        // presets
        Text pl = UiKit.Label(root, "presets", 13, UiKit.CDim, TextAnchor.MiddleLeft);
        UiKit.TopLeft(pl.rectTransform, 30, 100, 70, 30);
        string[] presets = { "Default", "Scarce channels", "Jammed radio", "Heavy strike", "Hill country", "Scheduling only" };
        for (int i = 0; i < presets.Length; i++)
        {
            int k = i;
            UiKit.Btn b = UiKit.MakeButton(root, presets[i], () => { MenuPreset(k); MenuChanged(); }, 13);
            UiKit.TopLeft(b.Image.rectTransform, 104 + i * 190, 100, 184, 30);
        }

        BuildMenuMapCard(Card(root, "MAP AND ENEMY", 20, 146, 610, 700));
        BuildMenuForcesCard(Card(root, "DRONES AND RADIO", 645, 146, 610, 700));
        BuildMenuRulesCard(Card(root, "STRATEGY AND RULES", 1270, 146, 630, 700));

        menuSummary = UiKit.Label(root, "", 14, UiKit.CText);
        UiKit.TopLeft(menuSummary.rectTransform, 30, 860, 1400, 120);
        menuStatus = UiKit.Label(root, "", 16, UiKit.CWarn, TextAnchor.MiddleRight);
        UiKit.TopLeft(menuStatus.rectTransform, 1100, 990, 790, 30);
        UiKit.Btn start = UiKit.MakeButton(root, "<b>START MISSION</b>   (Enter)", BeginMission, 20);
        UiKit.TopLeft(start.Image.rectTransform, 1480, 868, 420, 74);
        start.On = true;
        Text hint = UiKit.Label(root, "In the mission: Esc returns here. F7 SETUP changes strategy, jamming, seed and the fight rules without leaving.", 12, UiKit.CDim);
        UiKit.TopLeft(hint.rectTransform, 30, 1040, 1400, 24);

        MenuChanged();
    }

    void BuildMenuMapCard(Image card)
    {
        string[] maps = new string[Maps.All.Length];
        for (int i = 0; i < maps.Length; i++) maps[i] = Maps.All[i].Name;
        MenuChoice(card, 38, "terrain", maps, () => choices.Terrain, v => choices.Terrain = v, 150);
        menuTerrainText = UiKit.Label(card.transform, "", 13, UiKit.CDim);
        UiKit.TopLeft(menuTerrainText.rectTransform, 14, 80, 580, 70);

        MenuChoice(card, 170, "enemy garrison", Maps.GarrisonNames, () => choices.Garrison, v => choices.Garrison = v, 150);
        menuGarrisonText = UiKit.Label(card.transform, "", 13, UiKit.CDim);
        UiKit.TopLeft(menuGarrisonText.rectTransform, 14, 212, 580, 70);

        MenuToggle(card, 310, "enemy fights back", () => choices.Battle, v => choices.Battle = v);
        Text bh = UiKit.Label(card.transform, "off: the pure scheduling problem (no enemy, no radio coverage, telemetry drones only)", 12, UiKit.CDim);
        UiKit.TopLeft(bh.rectTransform, 14, 346, 580, 36);
        MenuChoice(card, 392, "enemy fire", new[] { "most dangerous", "most expensive", "nearest", "holds fire" }, () => choices.Doctrine, v => choices.Doctrine = v, 112);
        Text dh = UiKit.Label(card.transform, "which drone an enemy weapon picks when it can engage several: the one that threatens the position most, the costliest, or the closest", 12, UiKit.CDim);
        UiKit.TopLeft(dh.rectTransform, 14, 428, 580, 40);
        Text key = UiKit.Label(card.transform,
            "<b>What the enemy can do</b>\nRadar and crews detect drones. The AA gun, machine guns, the pillbox, tank machine guns and riflemen fire bursts at them. " +
            "Hills block lines of sight for both sides. The friendly mortar suppresses the enemy infantry while it has ammunition, and every supply crate a " +
            "Logistics drone delivers to the outpost gives it more.", 13, UiKit.CDim);
        UiKit.TopLeft(key.rectTransform, 14, 490, 580, 190);
    }

    void BuildMenuForcesCard(Image card)
    {
        MenuStepper(card, 38, "Recon drones", "fixed-wing, identify the target", () => choices.Recons, v => choices.Recons = v, 1, 8, 1);
        MenuStepper(card, 76, "Kamikaze drones", "the strike force (at least half must hit)", () => choices.Strikers, v => choices.Strikers = v, 2, 16, 1);
        MenuStepper(card, 114, "Relay drones", "extend the radio range", () => choices.Relays, v => choices.Relays = v, 0, 5, 1);
        MenuStepper(card, 152, "Logistics drones", "supply the outpost", () => choices.Logistics, v => choices.Logistics = v, 0, 5, 1);
        MenuStepper(card, 190, "Decoys", "draw enemy fire", () => choices.Decoys, v => choices.Decoys = v, 0, 8, 2);
        MenuChoice(card, 232, "relay stations", new[] { "planned for coverage", "around the ground station" }, () => choices.RelayPlacement, v => choices.RelayPlacement = v, 210);

        Text rad = UiKit.Label(card.transform, "<b>RADIO</b>", 13, UiKit.CAccent);
        UiKit.TopLeft(rad.rectTransform, 14, 296, 300, 20);
        MenuStepper(card, 322, "Channels (M)", "radio channels at the ground station", () => choices.Channels, v => choices.Channels = v, 1, 8, 1);
        MenuToggle(card, 362, "jamming", () => choices.Jam, v => choices.Jam = v);
        MenuStepper(card, 402, "channels jammed", "taken away while it lasts", () => choices.JamLost, v => choices.JamLost = v, 1, 8, 1);
        MenuStepper(card, 440, "jamming starts", "seconds into the mission", () => choices.JamStart, v => choices.JamStart = v, 10, 200, 5);
        MenuStepper(card, 478, "jamming lasts", "seconds", () => choices.JamLen, v => choices.JamLen = v, 5, 120, 5);

        Text note = UiKit.Label(card.transform,
            "Every drone needs a channel for its image uploads, target updates, approvals, telemetry and supply clearances. With fewer channels than drones the " +
            "strategy decides who waits. A drone with no radio coverage (too far, or behind a hill, and no relay in reach) cannot use a channel at all.", 13, UiKit.CDim);
        UiKit.TopLeft(note.rectTransform, 14, 530, 580, 150);
    }

    void BuildMenuRulesCard(Image card)
    {
        string[] names = new string[strategies.Count];
        for (int i = 0; i < names.Length; i++) names[i] = StrategyShort(strategies[i].Name);
        MenuChoice(card, 38, "channel strategy", names, () => choices.Strategy, v => choices.Strategy = v, 92);
        menuStrategyText = UiKit.Label(card.transform, "", 13, UiKit.CDim);
        UiKit.TopLeft(menuStrategyText.rectTransform, 14, 80, 600, 130);

        MenuChoice(card, 222, "strike plan", new[] { "balanced", "threats first", "value first" }, () => choices.Plan, v => choices.Plan = v, 150);
        Text sp = UiKit.Label(card.transform, "which enemy assets the Kamikaze drones are sent against: the AA gun and radar first then the costliest, everything that shoots at drones first, or the costliest assets", 12, UiKit.CDim);
        UiKit.TopLeft(sp.rectTransform, 14, 258, 600, 40);
        MenuChoice(card, 306, "identify at", new[] { "0.80", "0.90", "0.95", "0.99" }, () => choices.Threshold, v => choices.Threshold = v, 100);
        Text th = UiKit.Label(card.transform, "fused confidence the detector must reach before the strike is launched (higher = more image sets, later strike)", 12, UiKit.CDim);
        UiKit.TopLeft(th.rectTransform, 14, 342, 600, 30);
        MenuToggle(card, 380, "operator approval", () => choices.Approval, v => choices.Approval = v);
        MenuStepper(card, 420, "image set every", "seconds, per Recon drone", () => choices.ReconPeriod, v => choices.ReconPeriod = v, 5, 60, 5);
        MenuStepper(card, 458, "strike flight", "seconds from confirmation to impact", () => choices.Transit, v => choices.Transit = v, 30, 120, 10);
        MenuChoice(card, 498, "recon zoom", new[] { "wide 20", "default 14", "narrow 8" }, () => choices.Hfov == 20 ? 0 : choices.Hfov == 8 ? 2 : 1, v => choices.Hfov = v == 0 ? 20 : v == 2 ? 8 : 14, 120);
        Text zh = UiKit.Label(card.transform, "field of view in degrees: a narrow lens sees more detail but needs better aiming", 12, UiKit.CDim);
        UiKit.TopLeft(zh.rectTransform, 14, 534, 600, 30);
        MenuStepper(card, 580, "random seed", "another variant of timings and positions", () => choices.Seed, v => choices.Seed = v, 0, 99, 1);
        Text det = UiKit.Label(card.transform, "Target detector: the YOLO server is used when it is running (Tools/CV/start_cv_server.bat), otherwise the calibrated statistical stand-in.", 12, UiKit.CDim);
        UiKit.TopLeft(det.rectTransform, 14, 626, 600, 50);
    }

    static string StrategyShort(string n)
    {
        switch (n)
        {
            case "RoundRobin": return "Round-robin";
            case "FixedPrio": return "Fixed";
            case "DynamicPrio": return "Dynamic";
            case "MissionValue": return "Value";
            default: return n;
        }
    }

    // ------------------------------------------------------------------ widgets

    void MenuStepper(Image card, float y, string label, string hint, System.Func<int> get, System.Action<int> set, int min, int max, int step)
    {
        Text n = UiKit.Label(card.transform, label, 14, UiKit.CText, TextAnchor.MiddleLeft);
        UiKit.TopLeft(n.rectTransform, 14, y, 170, 30);
        UiKit.Btn minus = UiKit.MakeButton(card.transform, "-", () => { set(Mathf.Max(min, get() - step)); MenuChanged(); }, 18);
        UiKit.TopLeft(minus.Image.rectTransform, 190, y, 34, 30);
        Text v = UiKit.Label(card.transform, "", 16, UiKit.CAccent, TextAnchor.MiddleCenter, FontStyle.Bold);
        UiKit.TopLeft(v.rectTransform, 228, y, 56, 30);
        UiKit.Btn plus = UiKit.MakeButton(card.transform, "+", () => { set(Mathf.Min(max, get() + step)); MenuChanged(); }, 18);
        UiKit.TopLeft(plus.Image.rectTransform, 288, y, 34, 30);
        Text h = UiKit.Label(card.transform, hint, 12, UiKit.CDim, TextAnchor.MiddleLeft);
        UiKit.TopLeft(h.rectTransform, 334, y, 270, 30);
        menuRefresh.Add(() => v.text = get().ToString());
    }

    void MenuChoice(Image card, float y, string label, string[] options, System.Func<int> get, System.Action<int> set, float width)
    {
        Text n = UiKit.Label(card.transform, label, 14, UiKit.CText, TextAnchor.MiddleLeft);
        UiKit.TopLeft(n.rectTransform, 14, y, 130, 30);
        List<UiKit.Btn> btns = new List<UiKit.Btn>();
        float x = 148;
        for (int i = 0; i < options.Length; i++)
        {
            int k = i;
            UiKit.Btn b = UiKit.MakeButton(card.transform, options[i], () => { set(k); MenuChanged(); }, 13);
            UiKit.TopLeft(b.Image.rectTransform, x, y, width, 30);
            x += width + 4;
            btns.Add(b);
        }
        menuRefresh.Add(() => { for (int i = 0; i < btns.Count; i++) btns[i].On = get() == i; });
    }

    void MenuToggle(Image card, float y, string label, System.Func<bool> get, System.Action<bool> set)
    {
        MenuChoice(card, y, label, new[] { "off", "on" }, () => get() ? 1 : 0, v => set(v == 1), 80);
    }

    // ------------------------------------------------------------------ keeping the menu consistent

    void MenuPreset(int k)
    {
        choices = new MenuChoices();
        MenuChoices c = choices;
        switch (k)
        {
            case 1: c.Channels = 2; break;
            case 2: c.Jam = true; break;
            case 3: c.Strikers = 16; c.Channels = 6; c.Decoys = 8; c.Garrison = 2; break;
            case 4: c.Terrain = 1; c.Relays = 4; break;
            case 5: c.Battle = false; break;
        }
    }

    void MenuChanged()
    {
        MenuChoices c = choices;
        c.JamLost = Mathf.Min(c.JamLost, c.Channels);
        foreach (System.Action a in menuRefresh) a();
        menuTerrainText.text = Maps.All[c.Terrain].Description;
        menuGarrisonText.text = Maps.GarrisonDescriptions[c.Garrison];
        menuStrategyText.text = "<b>" + StrategyLongName(strategies[c.Strategy].Name) + "</b>\n" + StrategyExplanation(strategies[c.Strategy].Name);

        int total = c.Recons + c.Strikers + c.Relays + c.Logistics + c.Decoys;
        string s = "<b>" + (c.Battle ? total : c.Recons + c.Strikers + 10) + " drones</b> share <b>" + c.Channels + " channel" + (c.Channels == 1 ? "" : "s") + "</b>   -   " +
                   c.Recons + " Recon, " + c.Strikers + " Kamikaze" + (c.Battle ? ", " + c.Relays + " Relay, " + c.Logistics + " Logistics, " + c.Decoys + " Decoy" : ", 10 telemetry drones") +
                   "   -   " + Maps.All[c.Terrain].Name + ", " + Maps.GarrisonNames[c.Garrison].ToLowerInvariant() + " garrison" +
                   (c.Jam ? "   -   jamming " + Mathf.Min(c.JamLost, c.Channels) + " channel(s) from " + c.JamStart + " to " + (c.JamStart + c.JamLen) + " s" : "") + "\n";
        string warn = "";
        if (c.Battle && c.Relays == 0) warn += "Without relays, drones beyond 450 m or behind a hill have no radio: the strike very likely fails and no supplies reach the outpost.\n";
        if (c.Battle && c.Logistics == 0) warn += "Without Logistics drones the outpost's mortar has only its first rounds.\n";
        if (c.Channels <= 2 && c.Strikers >= 8) warn += "Few channels for this many drones: the choice of strategy will decide the outcome.\n";
        if (c.Jam && c.JamLost >= c.Channels) warn += "All channels are jammed during the jamming window.\n";
        menuSummary.text = s + (warn.Length > 0 ? "<color=#" + UiKit.Hex(UiKit.CWarn) + ">" + warn + "</color>" : "");
    }

    // ------------------------------------------------------------------ scripted check (batch)

    /// <summary>
    /// -patrMenuShot &lt;dir&gt;: screenshots of the menu (default and the Hill country preset), then starts that
    /// preset and shoots the new map, so the menu and the maps can be checked headless.
    /// </summary>
    System.Collections.IEnumerator MenuShotMode(string dir)
    {
        System.IO.Directory.CreateDirectory(dir);
        try
        {
            yield return null; yield return null;
            yield return SaveMenuShot(dir, "50_menu_default");
            MenuPreset(4); MenuChanged();
            yield return SaveMenuShot(dir, "51_menu_hill_country");
            choices.Garrison = 2; MenuChanged();
            BeginMission();
            while (menuActive) yield return null;
            shotMode = true;
            double a = double.IsInfinity(strikeArrival) ? 120.0 : strikeArrival;
            yield return Shot(dir, "52_hills_overview", a - 50, CamMode.Overview, 0, -12f, 30f, 950f, new Vector3(0, 0, 330));
            yield return Shot(dir, "53_hills_strongpoint", 30, CamMode.Overview, 0, 195f, 26f, 210f, new Vector3(0, 0, TargetZ - 25));
            yield return Shot(dir, "54_hills_map", a - 20, CamMode.Overview, 0, -12f, 30f, 950f, new Vector3(0, 0, 330), true, () => ShowScreen(UiScreen.Map));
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

    System.Collections.IEnumerator SaveMenuShot(string dir, string name)
    {
        Camera c = Camera.main;
        Canvas canvas = menuRoot.GetComponent<Canvas>();
        const int W = 1920, H = 1080;
        RenderTexture rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        c.targetTexture = rt;
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = c;
        for (int i = 0; i < 3; i++) yield return null;
        canvas.planeDistance = c.nearClipPlane + 0.02f;
        int mask = c.cullingMask;
        c.cullingMask = c.cullingMask | (1 << UiKit.UiLayer) | 1;
        Canvas.ForceUpdateCanvases();
        c.Render();
        c.targetTexture = null;
        c.cullingMask = mask;
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.worldCamera = null;
        RenderTexture.active = rt;
        Texture2D tex = new Texture2D(W, H, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
        Destroy(tex);
        rt.Release();
        Destroy(rt);
    }
}
