using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Patr.Core;
using Patr.Viewer;

/// <summary>
/// The battle around the channel schedule, as computed by Patr.Core.Battle: every drone flies the core's
/// flight plan; enemy bursts are drawn as tracers; shoot-downs, impacts on the assigned assets, mortar fire
/// from the friendly outpost and the supply crates delivered there all follow the core's event log.
/// </summary>
public partial class ReplayViewer
{
    BattleResult battle;                       // null when the scenario has no battle (channel traffic only)

    struct Tracer
    {
        public double T;
        public Vector3 From, To;
        public bool Heavy;
    }

    const double TracerTime = 0.55;
    readonly List<Tracer> tracers = new List<Tracer>();
    readonly List<LineRenderer> tracerLines = new List<LineRenderer>();
    readonly List<double> crateTimes = new List<double>();
    readonly List<KeyValuePair<int, double>> assetDestroyedAt = new List<KeyValuePair<int, double>>();
    Material tracerHeavy, tracerLight;

    // ------------------------------------------------------------------ drones from the core's flight plans

    /// <summary>Creates the drone views from the core's flight plans (one per DronePlan).</summary>
    void BattleDrones()
    {
        List<DronePlan> plans = new List<DronePlan>(sc.Battle.Drones);
        plans.Sort((a, b) => a.Id.CompareTo(b.Id));
        foreach (DronePlan p in plans)
        {
            DroneView d = MakeDrone(p.Id, p.Type, -1);
            d.Plan = p;
            if (p.Strike)
            {
                d.GoneAt = p.Arrival;
                d.Start = new Vector2((float)p.StartX, (float)p.StartZ);
                d.AssetId = p.TargetAsset;
                World.AssetView av;
                float ax = (float)p.AimX, az = (float)p.AimZ;
                if (p.TargetAsset >= 0 && world.Assets.TryGetValue(p.TargetAsset, out av))
                {
                    d.Aim = new Vector3(ax, av.Aim.y, az);
                    d.AimIndex = world.TargetAssetIds.IndexOf(p.TargetAsset);
                }
                else
                {
                    d.Aim = new Vector3(ax, world.Ground(ax, az) + (float)p.AimAgl, az);
                    d.AimIndex = -1;
                }
                d.End = new Vector2(ax, az);
                d.Alt = (float)p.CruiseAgl;
            }
            drones.Add(d);
            droneById[d.Id] = d;
        }
    }

    /// <summary>Where a planned drone is at time t (the core's plan, placed on the viewer's terrain).</summary>
    Vector3 PlanPosition(DroneView d, double t)
    {
        DronePlan p = d.Plan;
        if (p.Orbit != null)
        {
            double ox, oy, oz;
            p.Orbit.Position(t, out ox, out oy, out oz);
            return world.Target + new Vector3((float)ox, (float)oy, (float)oz);
        }
        double x, z, agl;
        p.Position(t, out x, out z, out agl);
        float fx = (float)x, fz = (float)z;
        float gy = world.Ground(fx, fz);
        if (p.Strike)
        {
            // same profile as the core: climb out, cruise above the ground, terminal dive that ends on the aim point
            float f = Mathf.Clamp01((float)((t - p.Launch) / (p.Arrival - p.Launch)));
            float cruise = gy + 0.15f + (float)p.CruiseAgl * Noise.Smooth(0f, 0.07f, f);
            float dive = Mathf.Pow(Noise.Smooth(0.86f, 1f, f), 1.25f);
            return new Vector3(fx, Mathf.Lerp(cruise, d.Aim.y, dive), fz);
        }
        Vector3 pos = new Vector3(fx, gy + (float)agl + 0.12f, fz);
        if (p.Type == DroneType.Relay && t >= p.OnStation)
        {
            // station keeping: a slow drift around the station
            float a = d.Phase + 0.15f * (float)t;
            pos += new Vector3(Mathf.Cos(a) * 4f, Mathf.Sin(0.4f * (float)t + d.Phase) * 1.2f, Mathf.Sin(a) * 4f);
        }
        return pos;
    }

    /// <summary>False while a planned drone is still on the ground (rotors stay still).</summary>
    bool PlanAirborne(DroneView d, double t)
    {
        double x, z, agl;
        return d.Plan.Position(t, out x, out z, out agl);
    }

    // ------------------------------------------------------------------ effects from the core's event log

    /// <summary>Clears tracers, crates and destroyed-asset states before a new run.</summary>
    void BattleReset()
    {
        for (int i = 0; i < tracerLines.Count; i++) if (tracerLines[i] != null) tracerLines[i].enabled = false;
        tracers.Clear();
        crateTimes.Clear();
        assetDestroyedAt.Clear();
        if (world != null)
        {
            foreach (int id in world.Assets.Keys) world.SetAssetDestroyed(id, false);
            for (int i = 0; i < world.SupplyCrates.Count; i++) world.SupplyCrates[i].SetActive(false);
        }
    }

    /// <summary>Turns the core's battle events into replay-time effects: tracers, shoot-down and impact explosions, burning assets, mortar bursts, crate deliveries.</summary>
    void BattleEffects()
    {
        System.Random rng = new System.Random(seed * 31 + 7);
        foreach (BattleEvent e in battle.Events)
        {
            World.AssetView av = null;
            if (e.AssetId >= 0) world.Assets.TryGetValue(e.AssetId, out av);
            DroneView d = null;
            if (e.DroneId >= 0) droneById.TryGetValue(e.DroneId, out d);
            switch (e.Type)
            {
                case BattleEventType.Burst:
                {
                    if (av == null || d == null) break;
                    Vector3 to = FlightPosition(d, e.Time);
                    Vector3 dir = to - av.Muzzle;
                    if (!e.Hit)
                    {
                        // a miss passes a few metres off and carries on beyond the drone
                        Vector3 side = Vector3.Cross(dir.normalized, Vector3.up);
                        to += side * ((float)rng.NextDouble() * 8f - 4f) + Vector3.up * ((float)rng.NextDouble() * 6f - 3f);
                        to = av.Muzzle + (to - av.Muzzle) * 1.3f;
                    }
                    Tracer t = new Tracer();
                    t.T = e.Time; t.From = av.Muzzle; t.To = to;
                    t.Heavy = av.Asset.Kind == AssetKind.AaGun;
                    tracers.Add(t);
                    break;
                }
                case BattleEventType.ShotDown:
                    if (d != null) fx.Add(Fx.Explosion(fxRoot, FlightPosition(d, e.Time), e.Time, 0.2f, false, 300 + d.Id));
                    break;
                case BattleEventType.Impact:
                    if (d != null) fx.Add(Fx.Explosion(fxRoot, d.Aim, e.Time, 1f, false, d.Id));
                    break;
                case BattleEventType.DecoyExpended:
                    if (d != null) fx.Add(Fx.Explosion(fxRoot, d.Aim, e.Time, 0.25f, false, d.Id));
                    break;
                case BattleEventType.AssetDestroyed:
                {
                    if (av == null) break;
                    float scale = 1.1f;
                    switch (av.Asset.Kind)
                    {
                        case AssetKind.Tank: case AssetKind.Launcher: case AssetKind.Radar: case AssetKind.Truck: case AssetKind.AaGun: scale = 2.2f; break;
                        case AssetKind.SupplyDump: scale = 3.2f; break;
                    }
                    fx.Add(Fx.Explosion(fxRoot, av.Aim + new Vector3(0f, -0.8f, 0f), e.Time + 0.6, scale, true, 900 + e.AssetId));
                    assetDestroyedAt.Add(new KeyValuePair<int, double>(e.AssetId, e.Time + 0.6));
                    break;
                }
                case BattleEventType.Delivery:
                    crateTimes.Add(e.Time);
                    break;
                case BattleEventType.MortarFire:
                    // three bombs per fire mission, landing along the enemy fire trench
                    for (int k = 0; k < 3; k++)
                    {
                        float b = (112f + (float)rng.NextDouble() * 136f) * Mathf.Deg2Rad, r = 80f + (float)rng.NextDouble() * 14f;
                        float px = world.Target.x + Mathf.Sin(b) * r, pz = world.Target.z + Mathf.Cos(b) * r;
                        fx.Add(Fx.Explosion(fxRoot, new Vector3(px, world.Ground(px, pz) + 0.3f, pz), e.Time + 0.4 + k * 3.6, 0.75f, false, 700 + fx.Count));
                    }
                    break;
            }
        }
        crateTimes.Sort();
    }

    /// <summary>Per frame: burnt-out assets, supply crates at the outpost, tracers.</summary>
    void BattleUpdate()
    {
        for (int i = 0; i < assetDestroyedAt.Count; i++)
            world.SetAssetDestroyed(assetDestroyedAt[i].Key, time >= assetDestroyedAt[i].Value);
        // the outpost starts with two crates; each delivery adds one
        for (int i = 0; i < world.SupplyCrates.Count; i++)
        {
            bool on = i < 2 || (i - 2 < crateTimes.Count && time >= crateTimes[i - 2]);
            if (world.SupplyCrates[i].activeSelf != on) world.SupplyCrates[i].SetActive(on);
        }
        DrawTracers();
    }

    /// <summary>Each burst is a few tracer rounds flying from the weapon to (or past) the drone.</summary>
    void DrawTracers()
    {
        if (tracerHeavy == null)
        {
            tracerHeavy = Mats.Line(new Color(1f, 0.82f, 0.45f, 1f), 4f);
            tracerLight = Mats.Line(new Color(1f, 0.35f, 0.15f, 1f), 3.5f);
        }
        int used = 0;
        Vector3 cp = cam.transform.position;
        // first burst that can still be on screen
        int lo = 0, hi = tracers.Count;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (tracers[mid].T < time - TracerTime - 0.5) lo = mid + 1; else hi = mid;
        }
        for (int i = lo; i < tracers.Count && tracers[i].T <= time; i++)
        {
            Tracer t = tracers[i];
            int rounds = t.Heavy ? 4 : 3;
            for (int k = 0; k < rounds; k++)
            {
                float u = (float)((time - t.T) / TracerTime) - k * 0.16f;
                if (u < 0f || u > 1f) continue;
                if (used >= tracerLines.Count)
                {
                    if (tracerLines.Count >= 48) break;
                    GameObject g = new GameObject("Tracer");
                    g.transform.SetParent(fxRoot, false);
                    LineRenderer nl = g.AddComponent<LineRenderer>();
                    nl.positionCount = 2;
                    nl.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    nl.receiveShadows = false;
                    nl.numCapVertices = 2;
                    tracerLines.Add(nl);
                }
                LineRenderer lr = tracerLines[used++];
                Vector3 head = Vector3.Lerp(t.From, t.To, u), tail = Vector3.Lerp(t.From, t.To, Mathf.Max(0f, u - 0.07f));
                lr.sharedMaterial = t.Heavy ? tracerHeavy : tracerLight;
                lr.SetPosition(0, tail);
                lr.SetPosition(1, head);
                float w = Mathf.Clamp(0.0016f * Vector3.Distance(cp, head), 0.05f, 2.5f) * (t.Heavy ? 1.3f : 1f);
                lr.startWidth = w * 0.4f;
                lr.endWidth = w;
                lr.enabled = true;
            }
        }
        for (int i = used; i < tracerLines.Count; i++) tracerLines[i].enabled = false;
    }

    /// <summary>A moment with enemy fire in the air, at or after t (for scripted screenshots).</summary>
    double BurstTimeAfter(double t, bool heavy)
    {
        for (int i = 0; i < tracers.Count; i++)
            if (tracers[i].T >= t && (!heavy || tracers[i].Heavy)) return tracers[i].T + TracerTime * 0.55;
        return t;
    }

    // ------------------------------------------------------------------ what happened, in words

    string AssetName(int assetId)
    {
        World.AssetView av;
        return world.Assets.TryGetValue(assetId, out av) ? av.Asset.Name.ToLowerInvariant() : "the target";
    }

    string TargetName(DroneView d)
    {
        return battle != null && d.AssetId >= 0 ? AssetName(d.AssetId) : VehicleName(d.AimIndex);
    }

    static string PlanName(StrikePlanKind k)
    {
        return k == StrikePlanKind.ThreatFirst ? "threats to drones first" : k == StrikePlanKind.ValueFirst ? "most expensive targets first" : "balanced";
    }

    static string DoctrineName(EnemyDoctrine k)
    {
        switch (k)
        {
            case EnemyDoctrine.ThreatFirst: return "most dangerous drone first";
            case EnemyDoctrine.ValueFirst: return "most expensive drone first";
            case EnemyDoctrine.Nearest: return "nearest drone first";
            default: return "holds its fire";
        }
    }

    /// <summary>Adds the battle's sentences to the event log (relays on station, strike plan, enemy fire, shoot-downs, deliveries, mortar, totals).</summary>
    void BattleLog()
    {
        foreach (DronePlan p in sc.Battle.Drones)
        {
            if (p.Type == DroneType.Relay)
                Log(p.OnStation, "Relay #" + p.Id + " on station: it now links drones beyond the ground station's direct range.", UiKit.CDim, p.Id, 1);
            if (p.Sorties != null)
                foreach (Sortie so in p.Sorties)
                    Log(so.Depart, "Logistics #" + p.Id + " takes off with supplies for the outpost.", UiKit.CDim, p.Id, 0);
        }
        if (ident != null && ident.Confirmed)
        {
            Dictionary<int, int> perAsset = new Dictionary<int, int>();
            foreach (DronePlan p in sc.Battle.Drones)
                if (p.Type == DroneType.Kamikaze && p.TargetAsset >= 0)
                    perAsset[p.TargetAsset] = (perAsset.ContainsKey(p.TargetAsset) ? perAsset[p.TargetAsset] : 0) + 1;
            List<string> parts = new List<string>();
            foreach (KeyValuePair<int, int> kv in perAsset) parts.Add(AssetName(kv.Key) + (kv.Value > 1 ? " x" + kv.Value : ""));
            Log(ident.ConfirmedAt + 0.05, "Strike plan (" + PlanName(prm.StrikePlan) + "): " + string.Join(", ", parts.ToArray()) + ".", UiKit.CText, -1, 2);
        }
        HashSet<int> opened = new HashSet<int>();
        int crates = 0;
        foreach (BattleEvent e in battle.Events)
        {
            DroneView d = null;
            if (e.DroneId >= 0) droneById.TryGetValue(e.DroneId, out d);
            string who = d != null ? Who(d.Type, d.Id) : "";
            switch (e.Type)
            {
                case BattleEventType.Burst:
                    if (opened.Add(e.AssetId)) Log(e.Time, "Enemy " + AssetName(e.AssetId) + " opens fire on " + who + ".", UiKit.CWarn, e.DroneId, 1);
                    break;
                case BattleEventType.ShotDown:
                    if (d != null && d.Plan != null && d.Plan.Decoy != DecoyRole.None)
                        Log(e.Time, who + " shot down by the " + AssetName(e.AssetId) + ": it drew the fire, as a decoy should.", UiKit.CWarn, e.DroneId, 2);
                    else
                        Log(e.Time, who + " SHOT DOWN by the enemy " + AssetName(e.AssetId) + ".", UiKit.CBad, e.DroneId, 3, "lost");
                    break;
                case BattleEventType.Impact:
                    Log(e.Time, who + " IMPACT on the " + AssetName(e.AssetId) + (e.Hit ? ": destroyed." : ": hit, but not destroyed."),
                        e.Hit ? UiKit.CBad : UiKit.CWarn, e.DroneId, 2, "impact");
                    break;
                case BattleEventType.DecoyExpended:
                    Log(e.Time, who + " reached the position ahead of the strike and is expended.", UiKit.CDim, e.DroneId, 1);
                    break;
                case BattleEventType.Delivery:
                    crates++;
                    Log(e.Time, who + " delivered a supply crate to the outpost (" + crates + " so far).", UiKit.CGood, e.DroneId, 2);
                    break;
                case BattleEventType.MortarFire:
                    Log(e.Time, "Outpost mortar fires on the enemy trench: its machine guns and riflemen are suppressed for " +
                                battle.MortarPerCrate.ToString("F0") + " s.", UiKit.CAccent, -1, 2);
                    break;
            }
        }
        if (!double.IsInfinity(strikeArrival))
            Log(strikeArrival + 8.1, "Enemy assets destroyed: " + battle.EnemyValueDestroyed.ToString("F0") + " of " + battle.EnemyValueTotal.ToString("F0") +
                " thousand $ (" + battle.ThreatsDestroyed + " of " + battle.ThreatsTotal + " threats to drones). Own losses: " + battle.OwnValueLost.ToString("F0") +
                " thousand $ (" + battle.ShotDown + " shot down, " + battle.DecoysShotDown + " decoys).", UiKit.CText, -1, 3);
    }

    /// <summary>State of the drone types the battle added, for lists and labels.</summary>
    string PlanState(DroneView d)
    {
        DronePlan p = d.Plan;
        if (p.Type == DroneType.Relay) return time < p.OnStation ? "flying to its station" : "relaying";
        if (p.Type == DroneType.Decoy)
        {
            if (p.Decoy == DecoyRole.Screen) return "drawing fire (looks like a Recon)";
            return time < p.Launch ? "waiting for target" : time >= p.Arrival ? "expended" : "leading the strike (looks like a Kamikaze)";
        }
        if (p.Sorties != null)
        {
            foreach (Sortie so in p.Sorties)
            {
                if (time < so.Depart) return "loading supplies";
                if (time < so.Arrive) return "flying supplies to the outpost";
                if (time < so.Leave) return "over the drop zone";
                if (time < so.Back) return "returning";
            }
            return "on the pad";
        }
        return "on station";
    }

    /// <summary>One-line battle totals at the current time.</summary>
    string BattleSummary()
    {
        if (battle == null) return "";
        int shot = 0, decoys = 0, crates = 0, destroyed = 0;
        double value = 0;
        foreach (KeyValuePair<int, double> kv in battle.ShotDownAt)
        {
            if (kv.Value > time) continue;
            DronePlan p = sc.Battle.PlanOf(kv.Key);
            if (p != null && p.Decoy != DecoyRole.None) decoys++; else shot++;
        }
        foreach (double t in battle.DeliveryTimes) if (t <= time) crates++;
        foreach (KeyValuePair<int, double> kv in battle.DestroyedAt)
            if (kv.Value <= time) { destroyed++; value += battle.Enemy[kv.Key].Value; }
        return "shot down " + shot + " (+" + decoys + " decoys)   enemy assets destroyed " + destroyed + " (" + value.ToString("F0") + "k$)   crates delivered " + crates +
               (battle.SuppressedAt(time) ? "   <color=#" + UiKit.Hex(UiKit.CAccent) + ">MORTAR SUPPRESSING</color>" : "");
    }

    // ------------------------------------------------------------------ map: enemy positions, outpost, fire

    readonly List<Image> mapAssetIcons = new List<Image>();
    readonly List<int> mapAssetIds = new List<int>();
    readonly List<Image> mapFireLines = new List<Image>();
    Image mapOutpost;
    Text mapOutpostLabel;

    /// <summary>Creates the map icons for enemy positions, the outpost and enemy fire lines.</summary>
    void MapBattleRebuild()
    {
        foreach (Image i in mapAssetIcons) if (i != null) Destroy(i.gameObject);
        foreach (Image i in mapFireLines) if (i != null) Destroy(i.gameObject);
        mapAssetIcons.Clear(); mapAssetIds.Clear(); mapFireLines.Clear();
        if (mapOutpost != null) Destroy(mapOutpost.gameObject);
        if (mapOutpostLabel != null) Destroy(mapOutpostLabel.gameObject);
        mapOutpost = null; mapOutpostLabel = null;
        if (battle == null) return;
        foreach (KeyValuePair<int, World.AssetView> kv in world.Assets)
        {
            if (world.TargetAssetIds.Contains(kv.Key)) continue;       // vehicles already have their own icon
            if (kv.Value.Asset.Kind == AssetKind.Squad) continue;
            mapAssetIcons.Add(UiKit.Icon(mapOverlay, UiKit.Diamond, new Color(0.9f, 0.25f, 0.2f), 9f));
            mapAssetIds.Add(kv.Key);
        }
        for (int i = 0; i < 6; i++)
        {
            Image l = UiKit.Panel(mapOverlay, "fire", Color.white);
            l.raycastTarget = false;
            mapFireLines.Add(l);
        }
        mapOutpost = UiKit.Icon(mapOverlay, UiKit.Square, new Color(0.3f, 0.6f, 1f), 11f);
        mapOutpostLabel = MapLabel("OUTPOST", new Color(0.55f, 0.75f, 1f), 11);
    }

    /// <summary>Updates those map icons each frame.</summary>
    void MapBattleUpdate()
    {
        if (battle == null || mapOutpost == null) return;
        for (int i = 0; i < mapAssetIcons.Count; i++)
        {
            World.AssetView av = world.Assets[mapAssetIds[i]];
            Image ic = mapAssetIcons[i];
            ic.rectTransform.anchoredPosition = ToMap(av.Aim);
            ic.sprite = av.Destroyed ? UiKit.Cross : UiKit.Diamond;
            ic.color = av.Destroyed ? new Color(0.1f, 0.1f, 0.1f) : av.Asset.Armed ? new Color(0.95f, 0.2f, 0.15f) : new Color(0.6f, 0.2f, 0.18f);
            float s = Mathf.Clamp(7f * mapK, 6f, 15f);
            ic.rectTransform.sizeDelta = new Vector2(s, s);
        }
        Vector2 op = ToMap(world.Outpost);
        mapOutpost.rectTransform.anchoredPosition = op;
        mapOutpost.rectTransform.sizeDelta = new Vector2(11f, 11f);
        mapOutpost.color = new Color(0.3f, 0.6f, 1f);
        mapOutpostLabel.rectTransform.anchoredPosition = op + new Vector2(10f, 0f);
        // enemy fire in the last half second
        int used = 0;
        for (int i = tracers.Count - 1; i >= 0 && used < mapFireLines.Count; i--)
        {
            if (tracers[i].T > time) continue;
            if (tracers[i].T < time - 0.6) break;
            Image l = mapFireLines[used++];
            if (!l.gameObject.activeSelf) l.gameObject.SetActive(true);
            UiKit.SetLine(l, ToMap(tracers[i].From), ToMap(tracers[i].To), 1.5f, new Color(1f, 0.85f, 0.3f, 0.9f));
        }
        for (int i = used; i < mapFireLines.Count; i++) if (mapFireLines[i].gameObject.activeSelf) mapFireLines[i].gameObject.SetActive(false);
    }

    // ------------------------------------------------------------------ setup: how each side fights

    readonly List<UiKit.Btn> setupPlanBtns = new List<UiKit.Btn>(), setupDoctrineBtns = new List<UiKit.Btn>(), setupRelayBtns = new List<UiKit.Btn>();
    Text setupBattleText;

    /// <summary>SETUP controls: strike plan, enemy doctrine, relay placement.</summary>
    void BuildBattleSetup(RectTransform page)
    {
        Image c = Card(page, "THE FIGHT: HOW EACH SIDE USES ITS FORCES", 10, 610, 1900, 330);
        Row(c, 34, "strike plan", "which enemy assets the Kamikaze drones are sent against",
            new[] { "balanced", "threats to drones first", "most expensive first" }, setupPlanBtns,
            k => { prm.StrikePlan = (StrikePlanKind)k; Rebuild(false); });
        Row(c, 74, "enemy fire", "which drone an enemy weapon picks when it can engage several",
            new[] { "most dangerous first", "most expensive first", "nearest first", "holds its fire" }, setupDoctrineBtns,
            k => { prm.Doctrine = (EnemyDoctrine)k; Rebuild(false); });
        Row(c, 114, "relays", "where the relay drones hover",
            new[] { "planned stations", "around the ground station" }, setupRelayBtns,
            k => { prm.RelayPlacement = (RelayPlacement)k; Rebuild(false); });
        UiKit.Btn back = UiKit.MakeButton(c.transform, "start menu (Esc)", ReturnToMenu, 13);
        UiKit.TopLeft(back.Image.rectTransform, 1660, 34, 220, 30);
        setupBattleText = UiKit.Label(c.transform, "", 13, UiKit.CText);
        UiKit.TopLeft(setupBattleText.rectTransform, 14, 160, 1860, 160);
    }

    void Row(Image card, float y, string name, string hint, string[] options, List<UiKit.Btn> into, System.Action<int> pick)
    {
        Text n = UiKit.Label(card.transform, "<b>" + name + "</b>", 13, UiKit.CText, TextAnchor.MiddleLeft);
        UiKit.TopLeft(n.rectTransform, 14, y, 110, 30);
        float x = 128;
        for (int i = 0; i < options.Length; i++)
        {
            int k = i;
            UiKit.Btn b = UiKit.MakeButton(card.transform, options[i], () => pick(k), 13);
            UiKit.TopLeft(b.Image.rectTransform, x, y, 210, 30);
            x += 216;
            into.Add(b);
        }
        Text h = UiKit.Label(card.transform, hint, 12, UiKit.CDim, TextAnchor.MiddleLeft);
        UiKit.TopLeft(h.rectTransform, x + 10, y, 700, 30);
    }

    /// <summary>Button states and the result-of-this-run text on SETUP.</summary>
    void RefreshBattleSetup()
    {
        if (setupBattleText == null) return;
        for (int i = 0; i < setupPlanBtns.Count; i++) setupPlanBtns[i].On = (int)prm.StrikePlan == i;
        for (int i = 0; i < setupDoctrineBtns.Count; i++) setupDoctrineBtns[i].On = (int)prm.Doctrine == i;
        for (int i = 0; i < setupRelayBtns.Count; i++) setupRelayBtns[i].On = (int)prm.RelayPlacement == i;
        if (battle == null) { setupBattleText.text = ""; return; }
        setupBattleText.text =
            "<b>Result of this run</b>   enemy assets destroyed " + battle.EnemyValueDestroyed.ToString("F0") + " of " + battle.EnemyValueTotal.ToString("F0") +
            " thousand $, " + battle.ThreatsDestroyed + " of " + battle.ThreatsTotal + " threats to drones   |   own losses " + battle.OwnValueLost.ToString("F0") +
            " thousand $: " + battle.ShotDown + " shot down, " + battle.LinkLostAt.Count + " lost with their link, " + battle.DecoysShotDown + " decoys   |   " +
            battle.Deliveries + " crates delivered, " + battle.MortarMissions.Count + " mortar fire missions, " + battle.Bursts + " enemy bursts\n\n" +
            "<color=#" + UiKit.Hex(UiKit.CDim) + ">" +
            "Radio: a drone can use a channel only while it reaches the ground station (450 m, line of sight) or a relay on station (650 m). Hills block links.\n" +
            "Enemy: the radar and the crews detect drones; the AA gun (900 m), machine guns (500 m), tank guns and riflemen fire bursts. Decoys look like Recon or Kamikaze drones.\n" +
            "Threat-first sends a leading wave " + prm.SeadLead.ToString("F0") + " s ahead against what shoots at drones; the rest follows through weaker fire.\n" +
            "Outpost: every crate a Logistics drone delivers (it needs a short drop clearance over a channel) is one mortar fire mission that suppresses the enemy infantry." +
            "</color>";
    }
}
