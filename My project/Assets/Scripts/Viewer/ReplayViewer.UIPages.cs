using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using Patr.Core;
using Patr.Viewer;

/// <summary>The screens other than the map: 3D VIEW overlay, DRONES, CHANNELS, IDENTIFICATION, FEEDS, SETUP, HELP.</summary>
public partial class ReplayViewer
{
    // =====================================================================================
    // 3D VIEW: the scene with a light overlay

    RectTransform labelLayer;
    readonly List<Text> worldLabels = new List<Text>();
    readonly List<Vector2> placedLabels = new List<Vector2>();
    UiKit.Outline selectionBox;
    Text tickerText, cardTitle, cardBody;
    readonly List<UiKit.Btn> camBtns = new List<UiKit.Btn>();
    UiKit.Btn labelsBtn, sizeBtn;

    /// <summary>F1 3D VIEW: labels above the drones, narration ticker, camera buttons and the selected-drone card, drawn over the 3D scene.</summary>
    void Build3DOverlay(RectTransform page)
    {
        labelLayer = UiKit.Place(UiKit.Rect(page, "3D labels"), 0, 0, 1, 1, 0, 0, 0, 0);
        for (int i = 0; i < 28; i++)
        {
            Text t = UiKit.Label(labelLayer, "", 12, Color.white, TextAnchor.MiddleLeft);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.rectTransform.anchorMin = t.rectTransform.anchorMax = Vector2.zero;
            t.rectTransform.pivot = new Vector2(0f, 0.5f);
            t.rectTransform.sizeDelta = new Vector2(260f, 18f);
            Shadow sh = t.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0, 0, 0, 0.9f);
            sh.effectDistance = new Vector2(1f, -1f);
            worldLabels.Add(t);
        }
        selectionBox = new UiKit.Outline(labelLayer, UiKit.CAccent, 2f);
        selectionBox.Root.anchorMin = selectionBox.Root.anchorMax = Vector2.zero;
        selectionBox.Root.pivot = new Vector2(0.5f, 0.5f);

        // what is happening now + the latest key events
        Image ticker = UiKit.Panel(page, "Ticker", new Color(0.05f, 0.06f, 0.08f, 0.75f));
        UiKit.TopLeft(ticker.rectTransform, 12, 12, 620, 132);
        ticker.raycastTarget = false;
        tickerText = UiKit.Label(ticker.transform, "", 13, UiKit.CText);
        UiKit.Place(tickerText.rectTransform, 0, 0, 1, 1, 12, 8, -12, -8);

        // camera controls
        Image tools = UiKit.Panel(page, "Camera tools", new Color(0.05f, 0.06f, 0.08f, 0.75f));
        UiKit.Place(tools.rectTransform, 1, 1, 1, 1, -560, -48, -12, -12);
        string[] names = { "overview", "follow", "drone camera", "top" };
        float[] w = { 84, 66, 110, 46 };
        float x = 8;
        for (int i = 0; i < names.Length; i++)
        {
            int k = i;
            UiKit.Btn b = UiKit.MakeButton(tools.transform, names[i], () => SetCamera(k), 12);
            UiKit.TopLeft(b.Image.rectTransform, x, 4, w[i], 28);
            x += w[i] + 4;
            camBtns.Add(b);
        }
        labelsBtn = UiKit.MakeButton(tools.transform, "labels", () => { overlays = !overlays; }, 12);
        UiKit.TopLeft(labelsBtn.Image.rectTransform, x + 10, 4, 60, 28);
        sizeBtn = UiKit.MakeButton(tools.transform, "true size", () => { autoScale = !autoScale; }, 12);
        UiKit.TopLeft(sizeBtn.Image.rectTransform, x + 74, 4, 80, 28);

        // selected drone card
        Image card = UiKit.Panel(page, "Selected drone", new Color(0.05f, 0.06f, 0.08f, 0.85f));
        UiKit.Place(card.rectTransform, 0, 0, 0, 0, 12, 12, 452, 142);
        cardTitle = UiKit.Label(card.transform, "", 16, UiKit.CText, TextAnchor.UpperLeft, FontStyle.Bold);
        UiKit.TopLeft(cardTitle.rectTransform, 12, 8, 420, 22);
        cardBody = UiKit.Label(card.transform, "", 12, UiKit.CDim);
        UiKit.TopLeft(cardBody.rectTransform, 12, 32, 420, 54);
        UiKit.Btn prev = UiKit.MakeButton(card.transform, "<", () => SelectStep(-1), 14);
        UiKit.TopLeft(prev.Image.rectTransform, 12, 94, 34, 28);
        UiKit.Btn next = UiKit.MakeButton(card.transform, ">", () => SelectStep(1), 14);
        UiKit.TopLeft(next.Image.rectTransform, 50, 94, 34, 28);
        UiKit.Btn open = UiKit.MakeButton(card.transform, "open drone page", () => ShowScreen(UiScreen.Drones), 12);
        UiKit.TopLeft(open.Image.rectTransform, 92, 94, 160, 28);
        UiKit.Btn map = UiKit.MakeButton(card.transform, "show on map", () => { mapFollow = true; ShowScreen(UiScreen.Map); }, 12);
        UiKit.TopLeft(map.Image.rectTransform, 258, 94, 170, 28);
    }

    /// <summary>Switches between overview, chase and FPV camera for the selected drone.</summary>
    void SetCamera(int k)
    {
        if (k == 3) { camMode = CamMode.Overview; pitch = 89f; yaw = 0f; dist = 1300f; }
        else camMode = k == 0 ? CamMode.Overview : k == 1 ? CamMode.Chase : CamMode.Fpv;
        snapCamera = true;
        UiRefresh();
    }

    /// <summary>Per-frame placement of the 3D labels and the selection box (cheap; text is refreshed less often by Refresh3DOverlay).</summary>
    void Update3DOverlay()
    {
        DroneView sel = SelectedDrone();
        int used = 0;
        bool showSel = false;
        placedLabels.Clear();
        Rect area = labelLayer.rect;
        for (int i = 0; i < drones.Count; i++)
        {
            DroneView d = drones[i];
            if (!d.Visible) continue;
            bool isSel = d == sel;
            Interval iv = overlays ? CurrentInterval(d.Id) : null;
            if (!isSel && iv == null) continue;
            if (isSel && camMode == CamMode.Fpv) continue;
            Vector3 s = cam.WorldToScreenPoint(d.Pos);
            if (s.z <= 0f) continue;
            Vector2 local;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(labelLayer, new Vector2(s.x, s.y), CanvasCam(), out local);
            Vector2 p = local - area.min;
            if (isSel)
            {
                selectionBox.Set(p.x, -p.y, 30f, 30f, UiKit.CAccent);
                selectionBox.Root.anchoredPosition = p;
                showSel = true;
            }
            if (used >= worldLabels.Count) continue;
            Text t = worldLabels[used++];
            t.gameObject.SetActive(true);
            Vector2 at = p + new Vector2(18f, 0f);
            for (int k = 0; k < 6; k++)
            {
                bool clash = false;
                foreach (Vector2 q in placedLabels) if (Mathf.Abs(q.x - at.x) < 170f && Mathf.Abs(q.y - at.y) < 15f) { clash = true; break; }
                if (!clash) break;
                at.y -= 16f;
            }
            placedLabels.Add(at);
            t.rectTransform.anchoredPosition = at;
            t.text = "#" + d.Id + (iv != null ? "  <color=#" + UiKit.Hex(ChannelColors[iv.Channel % ChannelColors.Length]) + ">ch" + iv.Channel + " " + Kind(iv.Kind) + "</color>" : "") +
                     (isSel ? "  <color=#" + UiKit.Hex(UiKit.CAccent) + ">" + ShortState(d) + "</color>" : "");
            t.fontStyle = isSel ? FontStyle.Bold : FontStyle.Normal;
        }
        for (int i = used; i < worldLabels.Count; i++) if (worldLabels[i].gameObject.activeSelf) worldLabels[i].gameObject.SetActive(false);
        if (!showSel) selectionBox.Hide();
    }

    /// <summary>Left click in the 3D view selects the drone closest to the cursor.</summary>
    void ClickSelect()
    {
        Vector2 m = Input.mousePosition;
        float best = 40f * 40f;
        int pick = -1;
        for (int i = 0; i < drones.Count; i++)
        {
            if (!drones[i].Visible) continue;
            Vector3 s = cam.WorldToScreenPoint(drones[i].Pos);
            if (s.z <= 0f) continue;
            float d2 = (new Vector2(s.x, s.y) - m).sqrMagnitude;
            if (d2 < best) { best = d2; pick = i; }
        }
        if (pick >= 0) Select(pick);
    }

    /// <summary>Slow refresh (about 5 times per second) of the 3D overlay texts.</summary>
    void Refresh3DOverlay()
    {
        tickerText.text = PhaseNarration(CurrentPhase()) + "\n<size=12>" + RecentEvents(4, 2) + "</size>";
        camBtns[0].On = camMode == CamMode.Overview;
        camBtns[1].On = camMode == CamMode.Chase;
        camBtns[2].On = camMode == CamMode.Fpv;
        labelsBtn.On = overlays;
        sizeBtn.On = !autoScale;
        DroneView d = SelectedDrone();
        if (d == null) return;
        cardTitle.text = Who(d.Type, d.Id) + "   <size=12><color=#" + UiKit.Hex(UiKit.CAccent) + ">" + ShortState(d) + "</color></size>";
        cardBody.text = "radio: " + LinkText(d) + "\n" + Vector3.Distance(d.Pos, world.Target).ToString("F0") + " m from the target   -   camera: " +
                        (camMode == CamMode.Overview ? "overview" : camMode == CamMode.Chase ? "following this drone" : "this drone's camera");
    }

    // =====================================================================================
    // DRONES: a full page for each drone

    RectTransform droneListContent;
    sealed class DroneRow { public DroneView Drone; public Image Bg; public Text State, Channel; }
    readonly List<DroneRow> droneRows = new List<DroneRow>();
    FeedView pageFeedView;
    DroneFeed pageFeed;
    Text pageTitle, pageSubtitle, pageTelemetry, pageDesc, pageRequests, pageRadio;
    readonly List<Image> pageChips = new List<Image>();
    readonly List<Text> pageChipLabels = new List<Text>();
    RawImage pageTimeline;
    Texture2D pageTimelineTex;
    Image pageTimelineHead;
    UiKit.Btn pagePinBtn;
    bool dronePageDirty = true;
    int pageTimelineFor = -1;

    /// <summary>F3 DRONES: grouped drone list, and for the selected drone a full page: live camera, state chips, telemetry, radio explanation, role and request timeline.</summary>
    void BuildDronesScreen(RectTransform page)
    {
        Image list = UiKit.Panel(page, "Drone list", UiKit.CBg);
        UiKit.Place(list.rectTransform, 0, 0, 0, 1, 0, 0, 300, 0);
        Text lh = UiKit.Label(list.transform, "ALL DRONES", 13, UiKit.CAccent, TextAnchor.MiddleLeft, FontStyle.Bold);
        UiKit.TopLeft(lh.rectTransform, 14, 8, 260, 22);
        ScrollRect sr;
        droneListContent = UiKit.Scroll(list.transform, "List", out sr);
        UiKit.Place((RectTransform)sr.transform, 0, 0, 1, 1, 6, 6, -6, -34);

        RectTransform p = UiKit.Place(UiKit.Rect(page, "Drone page"), 0, 0, 1, 1, 310, 0, -10, 0);
        // header
        pageTitle = UiKit.Label(p, "", 28, UiKit.CText, TextAnchor.UpperLeft, FontStyle.Bold);
        UiKit.TopLeft(pageTitle.rectTransform, 6, 8, 700, 36);
        pageSubtitle = UiKit.Label(p, "", 14, UiKit.CAccent);
        UiKit.TopLeft(pageSubtitle.rectTransform, 8, 44, 900, 22);
        float bx = 900;
        System.Func<string, System.Action, float, UiKit.Btn> add = (label, act, w) =>
        {
            UiKit.Btn b = UiKit.MakeButton(p, label, act, 12);
            UiKit.TopLeft(b.Image.rectTransform, bx, 14, w, 30);
            bx += w + 6;
            return b;
        };
        add("< previous", () => SelectStep(-1), 100);
        add("next >", () => SelectStep(1), 80);
        add("watch in 3D", () => { camMode = CamMode.Fpv; snapCamera = true; ShowScreen(UiScreen.View3D); }, 110);
        add("show on map", () => { mapFollow = true; ShowScreen(UiScreen.Map); }, 110);
        pagePinBtn = add("add to feeds", () => TogglePin(SelectedDrone()), 186);

        // camera footage
        Text ch = UiKit.Label(p, "LIVE CAMERA", 12, UiKit.CAccent, TextAnchor.MiddleLeft, FontStyle.Bold);
        UiKit.TopLeft(ch.rectTransform, 6, 76, 400, 20);
        pageFeedView = MakeFeedView(p, 0, 98, 960, 540, 15);
        pageFeed = new DroneFeed("drone page", 960, 540);
        pageFeedView.Image.texture = pageFeed.Texture;

        // status card
        Image status = Card(p, "STATUS", 976, 76, 624, 562);
        for (int i = 0; i < 7; i++)
        {
            Image c = UiKit.Panel(status.transform, "state", UiKit.CBg2);
            UiKit.TopLeft(c.rectTransform, 12 + i * 86, 34, 82, 40);
            Text t = UiKit.Label(c.transform, "", 11, UiKit.CDim, TextAnchor.MiddleCenter, FontStyle.Bold);
            UiKit.Place(t.rectTransform, 0, 0, 1, 1, 2, 0, -2, 0);
            pageChips.Add(c);
            pageChipLabels.Add(t);
        }
        pageTelemetry = UiKit.Label(status.transform, "", 15, UiKit.CText);
        UiKit.TopLeft(pageTelemetry.rectTransform, 14, 86, 596, 130);
        pageRadio = UiKit.Label(status.transform, "", 14, UiKit.CText);
        UiKit.TopLeft(pageRadio.rectTransform, 14, 222, 596, 60);
        Text dh = UiKit.Label(status.transform, "ROLE", 11, UiKit.CAccent, TextAnchor.UpperLeft, FontStyle.Bold);
        UiKit.TopLeft(dh.rectTransform, 14, 296, 300, 16);
        pageDesc = UiKit.Label(status.transform, "", 13, UiKit.CDim);
        UiKit.TopLeft(pageDesc.rectTransform, 14, 314, 596, 240);

        // channel requests: timeline + list
        Image req = Card(p, "CHANNEL REQUESTS OF THIS DRONE  (grey: request open until its deadline, colour: served on that channel, green tick: done, red: missed)", 0, 648, 1600, 306);
        Image tlBg = UiKit.Panel(req.transform, "timeline", new Color(1, 1, 1, 0.04f));
        UiKit.TopLeft(tlBg.rectTransform, 12, 32, 1576, 34);
        pageTimeline = UiKit.Rect(tlBg.transform, "bars").gameObject.AddComponent<RawImage>();
        UiKit.Place(pageTimeline.rectTransform, 0, 0, 1, 1, 0, 0, 0, 0);
        pageTimelineHead = UiKit.Panel(tlBg.transform, "now", Color.white);
        pageTimelineHead.rectTransform.anchorMin = new Vector2(0f, 0f);
        pageTimelineHead.rectTransform.anchorMax = new Vector2(0f, 1f);
        pageTimelineHead.rectTransform.sizeDelta = new Vector2(2f, 6f);
        pageRequests = UiKit.Label(req.transform, "", 12, UiKit.CText);
        UiKit.TopLeft(pageRequests.rectTransform, 14, 74, 1576, 228);
    }

    /// <summary>Rebuilds the drone list after a new run.</summary>
    void DronesOnRebuild()
    {
        if (droneListContent == null) return;
        foreach (Transform c in droneListContent) Destroy(c.gameObject);
        droneRows.Clear();
        DroneType[] order = { DroneType.Recon, DroneType.Kamikaze, DroneType.Relay, DroneType.Logistics, DroneType.Bomber, DroneType.Interceptor, DroneType.Decoy };
        float y = 0;
        foreach (DroneType type in order)
        {
            int n = 0;
            foreach (DroneView d in drones) if (d.Type == type) n++;
            if (n == 0) continue;
            Text h = UiKit.Label(droneListContent, "<b>" + type.ToString().ToUpperInvariant() + "</b>  x" + n, 12, TypeColor(type));
            UiKit.TopLeft(h.rectTransform, 6, y + 6, 260, 18);
            y += 28;
            for (int i = 0; i < drones.Count; i++)
            {
                if (drones[i].Type != type) continue;
                int index = i;
                DroneRow row = new DroneRow();
                row.Drone = drones[i];
                row.Bg = UiKit.Panel(droneListContent, "row", UiKit.CBg2);
                UiKit.TopLeft(row.Bg.rectTransform, 0, y, 276, 30);
                Button b = row.Bg.gameObject.AddComponent<Button>();
                b.targetGraphic = row.Bg;
                b.onClick.AddListener(() => Select(index));
                Image bar = UiKit.Panel(row.Bg.transform, "type", TypeColor(type));
                UiKit.Place(bar.rectTransform, 0, 0, 0, 1, 0, 0, 4, 0);
                bar.raycastTarget = false;
                Text name = UiKit.Label(row.Bg.transform, "#" + drones[i].Id, 14, UiKit.CText, TextAnchor.MiddleLeft, FontStyle.Bold);
                UiKit.TopLeft(name.rectTransform, 12, 0, 50, 30);
                row.State = UiKit.Label(row.Bg.transform, "", 11, UiKit.CDim, TextAnchor.MiddleLeft);
                UiKit.TopLeft(row.State.rectTransform, 62, 0, 160, 30);
                row.Channel = UiKit.Label(row.Bg.transform, "", 11, UiKit.CText, TextAnchor.MiddleCenter, FontStyle.Bold);
                UiKit.TopLeft(row.Channel.rectTransform, 224, 0, 48, 30);
                droneRows.Add(row);
                y += 32;
            }
            y += 6;
        }
        UiKit.SetHeight(droneListContent, y);
        dronePageDirty = true;
    }

    /// <summary>Per-frame work of the DRONES page (its camera feed).</summary>
    void UpdateDronesScreen()
    {
        DroneView d = SelectedDrone();
        UpdateFeed(pageFeedView, pageFeed, d);
        if (dronePageDirty || pageTimelineFor != (d != null ? d.Id : -1)) BuildPageTimeline(d);
        pageTimelineHead.rectTransform.anchoredPosition = new Vector2((float)(time / sc.Duration) * 1576f, 0f);
    }

    /// <summary>Slow refresh of the DRONES page: state chips, telemetry, radio text, request list.</summary>
    void RefreshDronesScreen()
    {
        DroneView sel = SelectedDrone();
        foreach (DroneRow r in droneRows)
        {
            DroneView d = r.Drone;
            r.Bg.color = d == sel ? new Color(0.16f, 0.32f, 0.48f, 0.95f) : UiKit.CBg2;
            r.State.text = ShortState(d);
            r.State.color = time >= d.LostAt ? UiKit.CBad : time >= d.GoneAt ? UiKit.CWarn : UiKit.CDim;
            Interval iv = CurrentInterval(d.Id);
            r.Channel.text = iv != null ? "ch" + iv.Channel : "";
            r.Channel.color = iv != null ? ChannelColors[iv.Channel % ChannelColors.Length] : UiKit.CDim;
        }
        if (sel == null) return;
        pageTitle.text = Who(sel.Type, sel.Id).ToUpperInvariant();
        pageSubtitle.text = ShortState(sel) + "   -   " + CameraName(sel);
        pagePinBtn.Label.text = pinned.Contains(sel.Id) ? "remove from feeds" : "add to feeds";
        pagePinBtn.On = pinned.Contains(sel.Id);

        // state machine
        string[] chips;
        int stage;
        if (sel.Type == DroneType.Kamikaze)
        {
            chips = new[] { "WAITING", "EN ROUTE", "APPROACH", "LOCK-ON", "AUTO-\nNOMOUS", "IMPACT", "LOST" };
            stage = KamikazeStage(sel);
        }
        else if (sel.Type == DroneType.Recon)
        {
            chips = new[] { "TRANSIT", "IMAGING", "TARGET\nCONFIRMED", "", "", "", "LOST" };
            ReconOrbit o = sc.OrbitOf(sel.Id);
            stage = time >= sel.LostAt ? 6 : ident != null && time >= ident.ConfirmedAt ? 2 : o != null && time >= o.OnStation ? 1 : 0;
        }
        else
        {
            chips = new[] { "ON STATION", "", "", "", "", "", "LOST" };
            stage = time >= sel.LostAt ? 6 : 0;
        }
        for (int i = 0; i < pageChips.Count; i++)
        {
            bool show = chips[i].Length > 0;
            pageChips[i].gameObject.SetActive(show);
            if (!show) continue;
            pageChipLabels[i].text = chips[i];
            bool now = i == stage, done = i < stage && stage != 6 && i != 6;
            pageChips[i].color = now ? (i == 6 ? new Color(0.55f, 0.12f, 0.1f) : UiKit.CButtonOn) : done ? new Color(0.13f, 0.26f, 0.17f, 0.95f) : UiKit.CBg2;
            pageChipLabels[i].color = now ? Color.white : done ? UiKit.CGood : UiKit.CDim;
        }

        float agl = Mathf.Max(0f, sel.Pos.y - world.Ground(sel.Pos.x, sel.Pos.z));
        Vector3 v = VelocityOf(sel);
        float dist = Vector3.Distance(sel.Pos, world.Target);
        string eta = sel.Type == DroneType.Kamikaze && time >= strikeLaunch && time < sel.GoneAt ? "\nimpact in <b>" + (sel.GoneAt - time).ToString("F1") + " s</b>" : "";
        pageTelemetry.text = "height above ground: <b>" + agl.ToString("F0") + " m</b>\n" +
                             "ground speed: <b>" + new Vector2(v.x, v.z).magnitude.ToString("F0") + " m/s</b>\n" +
                             "heading: <b>" + Mathf.Repeat(sel.Yaw, 360f).ToString("F0") + " deg</b>\n" +
                             "distance to target: <b>" + dist.ToString("F0") + " m</b>" + eta;
        pageRadio.text = "<b>RADIO</b>   " + LinkText(sel) + "\n" + RadioExplanation(sel);
        pageDesc.text = Describe(sel.Type);

        // request list: the ones around now
        List<ChannelRequest> mine = new List<ChannelRequest>();
        foreach (ChannelRequest r in sc.Requests) if (r.DroneId == sel.Id) mine.Add(r);
        mine.Sort((a, b) => a.ReleaseTime.CompareTo(b.ReleaseTime));
        int firstFuture = mine.FindIndex(r => r.ReleaseTime > time);
        if (firstFuture < 0) firstFuture = mine.Count;
        int from = Mathf.Max(0, firstFuture - 4), to = Mathf.Min(mine.Count, firstFuture + 1);
        StringBuilder sb = new StringBuilder();
        if (from > 0) sb.Append("<color=#").Append(UiKit.Hex(UiKit.CDim)).Append(">... ").Append(from).Append(" earlier requests</color>\n");
        for (int i = from; i < to; i++) sb.Append(RequestLine(mine[i])).Append('\n');
        if (mine.Count == 0) sb.Append("<color=#").Append(UiKit.Hex(UiKit.CDim)).Append(">no channel requests in this run</color>");
        pageRequests.text = sb.ToString();
    }

    /// <summary>Plain-language explanation of what the drone's radio is doing right now.</summary>
    string RadioExplanation(DroneView d)
    {
        string dim = "<color=#" + UiKit.Hex(UiKit.CDim) + ">";
        if (time >= d.LostAt) return dim + "It missed a firm/hard deadline: without its update it could not continue and was lost.</color>";
        Interval iv = CurrentInterval(d.Id);
        if (iv != null) return dim + "It is sending/receiving now; other requests wait or are preempted by the strategy.</color>";
        foreach (ChannelRequest r in sc.Requests)
            if (r.DroneId == d.Id && r.ReleaseTime <= time && CompleteTime(r.Id) > time && !(MissTime(r.Id) <= time && r.DeadlineClass != DeadlineClass.Soft))
                return "<color=#" + UiKit.Hex(UiKit.CWarn) + ">Waiting for a free channel: " + Kind(r.Kind) + ", deadline in " + (r.Deadline - time).ToString("F1") + " s.</color>";
        if (d.Type == DroneType.Kamikaze && time >= d.FinalDone) return dim + "Locked on: it needs no more communication.</color>";
        return dim + "Nothing to send right now.</color>";
    }

    /// <summary>One request with what happened to it by now (served where, on time or missed).</summary>
    string RequestLine(ChannelRequest r)
    {
        string dim = UiKit.Hex(UiKit.CDim);
        StringBuilder sb = new StringBuilder();
        string cls = r.DeadlineClass == DeadlineClass.Hard ? "hard" : r.DeadlineClass == DeadlineClass.Firm ? "firm" : "soft";
        sb.Append("<b>").Append(Kind(r.Kind)).Append("</b> <color=#").Append(dim).Append(">released ").Append(r.ReleaseTime.ToString("F1"))
          .Append(" s, deadline ").Append(r.Deadline.ToString("F1")).Append(" s (").Append(cls).Append("), needs ").Append(r.Duration.ToString("F1")).Append(" s of channel time</color>   ");
        if (r.ReleaseTime > time) { sb.Append("<color=#").Append(dim).Append(">next: not yet requested</color>"); return sb.ToString(); }
        double served = 0, firstStart = -1;
        int lastCh = -1;
        bool serving = false;
        foreach (Interval iv in IntervalsOf(r.Id))
        {
            if (iv.A > time) continue;
            served += System.Math.Min(iv.B, time) - iv.A;
            if (firstStart < 0) firstStart = iv.A;
            lastCh = iv.Channel;
            if (time >= iv.A && time < iv.B) serving = true;
        }
        double done = CompleteTime(r.Id), missed = MissTime(r.Id);
        if (done <= time)
            sb.Append(done <= r.Deadline + 1e-6 ? "<color=#" + UiKit.Hex(UiKit.CGood) + ">done on time" : "<color=#" + UiKit.Hex(UiKit.CWarn) + ">done late")
              .Append("</color> at ").Append(done.ToString("F1")).Append(" s (waited ").Append((firstStart - r.ReleaseTime).ToString("F1")).Append(" s, channel ").Append(lastCh).Append(")");
        else if (missed <= time && r.DeadlineClass != DeadlineClass.Soft)
            sb.Append("<color=#").Append(UiKit.Hex(UiKit.CBad)).Append(">MISSED its deadline").Append(r.LosesDroneOnMiss ? ": drone lost" : "").Append("</color>");
        else if (serving)
            sb.Append("<color=#").Append(UiKit.Hex(UiKit.CAccent)).Append(">on channel ").Append(lastCh).Append(": ").Append(System.Math.Min(100, served / (r.Duration + 0.2) * 100).ToString("F0"))
              .Append("% sent</color>, deadline in ").Append((r.Deadline - time).ToString("F1")).Append(" s");
        else
            sb.Append("<color=#").Append(UiKit.Hex(UiKit.CWarn)).Append(">waiting for a channel</color> for ").Append((time - r.ReleaseTime).ToString("F1"))
              .Append(" s, deadline in ").Append((r.Deadline - time).ToString("F1")).Append(" s");
        if (r.Kind == RequestKind.ImageUpload && ident != null)
            foreach (IdentificationStep s in ident.Steps)
                if (s.RequestId == r.Id && s.UploadedAt <= time) sb.Append("   <color=#").Append(UiKit.Hex(UiKit.CAccent)).Append(">server score ").Append(s.Score.ToString("F2")).Append("</color>");
        return sb.ToString();
    }

    /// <summary>The strip of one drone's requests over time (grey: open until the deadline, colour: served on that channel, tick: done or missed).</summary>
    void BuildPageTimeline(DroneView d)
    {
        dronePageDirty = false;
        pageTimelineFor = d != null ? d.Id : -1;
        const int W = 1576, H = 34;
        if (pageTimelineTex == null) { pageTimelineTex = new Texture2D(W, H, TextureFormat.RGBA32, false); pageTimelineTex.wrapMode = TextureWrapMode.Clamp; }
        Color32[] px = new Color32[W * H];
        for (int i = 0; i < px.Length; i++) px[i] = new Color32(0, 0, 0, 0);
        if (d != null)
        {
            double total = sc.Duration;
            System.Func<double, int> X = t => Mathf.Clamp((int)(t / total * W), 0, W - 1);
            foreach (ChannelRequest r in sc.Requests)
            {
                if (r.DroneId != d.Id) continue;
                for (int x = X(r.ReleaseTime); x <= X(r.Deadline); x++) for (int y = 12; y < 22; y++) px[y * W + x] = new Color32(255, 255, 255, 40);
                foreach (Interval iv in IntervalsOf(r.Id))
                {
                    Color32 c = ChannelColors[iv.Channel % ChannelColors.Length];
                    for (int x = X(iv.A); x <= X(iv.B); x++) for (int y = 8; y < 26; y++) px[y * W + x] = c;
                }
                double done = CompleteTime(r.Id), miss = MissTime(r.Id);
                Color32 tick = done < double.PositiveInfinity && done <= r.Deadline + 1e-6 ? new Color32(90, 220, 110, 255)
                             : miss < double.PositiveInfinity ? new Color32(255, 80, 70, 255) : new Color32(0, 0, 0, 0);
                double tt = done < double.PositiveInfinity ? done : miss;
                if (tick.a > 0) for (int x = X(tt) - 1; x <= X(tt) + 1; x++) for (int y = 2; y < 32; y++) if (x >= 0 && x < W) px[y * W + x] = tick;
            }
        }
        pageTimelineTex.SetPixels32(px);
        pageTimelineTex.Apply();
        pageTimeline.texture = pageTimelineTex;
    }

    // =====================================================================================
    // CHANNELS: the scheduler

    Text chStrategy, chQueue;
    readonly List<Image> chRowBg = new List<Image>(), chFill = new List<Image>();
    readonly List<Text> chText = new List<Text>();
    RectTransform ganttRect, ganttAxis, ganttMarkers;
    RawImage gantt;
    Texture2D ganttTex;
    Image ganttHead;
    PointerRelay ganttInput;
    readonly List<Text> ganttRowLabels = new List<Text>();

    /// <summary>F4 CHANNELS: strategy card, one row per channel, waiting queue in the strategy's order, and a large Gantt chart with hover tooltip and scrubbing.</summary>
    void BuildChannelsScreen(RectTransform page)
    {
        Image s = Card(page, "STRATEGY", 10, 10, 1900, 74);
        chStrategy = UiKit.Label(s.transform, "", 14, UiKit.CText);
        UiKit.TopLeft(chStrategy.rectTransform, 14, 28, 1870, 44);

        Image chans = Card(page, "CHANNELS RIGHT NOW", 10, 94, 940, 430);
        for (int i = 0; i < 8; i++)
        {
            Image bg = UiKit.Panel(chans.transform, "channel", UiKit.CBg2);
            UiKit.TopLeft(bg.rectTransform, 12, 32 + i * 49, 916, 44);
            Image sw = UiKit.Panel(bg.transform, "swatch", ChannelColors[i % ChannelColors.Length]);
            UiKit.Place(sw.rectTransform, 0, 0, 0, 1, 0, 0, 6, 0);
            Text t = UiKit.Label(bg.transform, "", 14, UiKit.CText, TextAnchor.UpperLeft);
            UiKit.Place(t.rectTransform, 0, 0, 1, 1, 16, 10, -10, -4);
            Image barBg = UiKit.Panel(bg.transform, "bar", new Color(1, 1, 1, 0.06f));
            UiKit.Place(barBg.rectTransform, 0, 0, 1, 0, 16, 4, -10, 9);
            Image fill = UiKit.Panel(barBg.transform, "fill", ChannelColors[i % ChannelColors.Length]);
            UiKit.Place(fill.rectTransform, 0, 0, 0, 1, 0, 0, 0, 0);
            chRowBg.Add(bg); chText.Add(t); chFill.Add(fill);
        }
        Image q = Card(page, "WAITING FOR A CHANNEL  (in the order the strategy will serve them; red = about to miss its deadline)", 960, 94, 950, 430);
        chQueue = UiKit.Label(q.transform, "", 14, UiKit.CText);
        UiKit.TopLeft(chQueue.rectTransform, 14, 32, 920, 392);

        Image g = Card(page, "CHANNEL TIMELINE  (rows = channels, colour = drone type: cyan Recon, orange Kamikaze, purple Relay, green Logistics; red hatching = jammed)   hover for details, click to jump", 10, 534, 1900, 416);
        ganttMarkers = UiKit.Place(UiKit.Rect(g.transform, "markers"), 0, 1, 1, 1, 80, -58, -14, -30);
        Image gbg = UiKit.Panel(g.transform, "Gantt", new Color(1, 1, 1, 0.03f));
        ganttRect = UiKit.Place(gbg.rectTransform, 0, 1, 1, 1, 80, -380, -14, -60);
        gantt = UiKit.Rect(ganttRect, "bars").gameObject.AddComponent<RawImage>();
        UiKit.Place(gantt.rectTransform, 0, 0, 1, 1, 0, 0, 0, 0);
        gantt.raycastTarget = false;
        ganttAxis = UiKit.Place(UiKit.Rect(g.transform, "axis"), 0, 1, 1, 1, 80, -400, -14, -382);
        ganttHead = UiKit.Panel(gbg.transform, "now", Color.white);
        ganttHead.raycastTarget = false;
        ganttHead.rectTransform.anchorMin = new Vector2(0f, 0f);
        ganttHead.rectTransform.anchorMax = new Vector2(0f, 1f);
        ganttHead.rectTransform.sizeDelta = new Vector2(2f, 0f);
        gbg.raycastTarget = true;
        ganttInput = gbg.gameObject.AddComponent<PointerRelay>();
        ganttInput.Down = e => ScrubGantt(e.position);
        ganttInput.Drag = e => ScrubGantt(e.position);
        for (int i = 0; i < 8; i++)
        {
            Text l = UiKit.Label(g.transform, "ch " + i, 12, ChannelColors[i], TextAnchor.MiddleRight, FontStyle.Bold);
            ganttRowLabels.Add(l);
        }
    }

    /// <summary>Draws the Gantt texture for the run (service intervals per channel, deadlines, jamming).</summary>
    void ChannelsOnRebuild()
    {
        if (gantt == null) return;
        int rows = Mathf.Max(1, sc.Channels);
        const int W = 1800, H = 320;
        if (ganttTex == null) { ganttTex = new Texture2D(W, H, TextureFormat.RGBA32, false); ganttTex.wrapMode = TextureWrapMode.Clamp; }
        int rowH = H / rows;
        Color32[] px = new Color32[W * H];
        for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 8);
        double total = sc.Duration;
        foreach (JamWindow j in sc.Jams)
        {
            int x0 = (int)(j.Start / total * W), x1 = (int)(j.End / total * W);
            for (int ch = rows - j.ChannelsLost; ch < rows; ch++)
                for (int y = 0; y < rowH; y++)
                    for (int x = Mathf.Max(0, x0); x < Mathf.Min(W, x1); x++)
                        px[(H - 1 - (ch * rowH + y)) * W + x] = ((x + y) / 4) % 2 == 0 ? new Color32(255, 60, 50, 110) : new Color32(255, 60, 50, 40);
        }
        foreach (Interval iv in intervals)
        {
            if (iv.Channel < 0 || iv.Channel >= rows) continue;
            int x0 = (int)(iv.A / total * W), x1 = Mathf.Max(x0 + 1, (int)(iv.B / total * W));
            Color32 c = TypeColor(iv.Type);
            for (int y = 3; y < rowH - 3; y++)
                for (int x = Mathf.Max(0, x0); x < Mathf.Min(W, x1); x++)
                    px[(H - 1 - (iv.Channel * rowH + y)) * W + x] = x == x0 ? new Color32(0, 0, 0, 140) : c;
        }
        ganttTex.SetPixels32(px);
        ganttTex.Apply();
        gantt.texture = ganttTex;
        for (int i = 0; i < ganttRowLabels.Count; i++)
        {
            bool show = i < rows;
            ganttRowLabels[i].gameObject.SetActive(show);
            if (show) UiKit.Place(ganttRowLabels[i].rectTransform, 0, 1, 0, 1, 8, -60 - (i + 1) * 320f / rows, 72, -60 - i * 320f / rows);
        }
        foreach (Transform c in ganttAxis) Destroy(c.gameObject);
        for (int s = 0; s <= (int)total; s += 10)
        {
            Text tk = UiKit.Label(ganttAxis, s + " s", 11, UiKit.CDim, TextAnchor.UpperCenter);
            tk.rectTransform.anchorMin = tk.rectTransform.anchorMax = new Vector2((float)(s / total), 1f);
            tk.rectTransform.pivot = new Vector2(0.5f, 1f);
            tk.rectTransform.sizeDelta = new Vector2(48f, 16f);
        }
        foreach (Transform c in ganttMarkers) Destroy(c.gameObject);
        foreach (LogEvent e in logEvents)
        {
            if (e.Marker == null || e.Marker == "impact") continue;
            Color c = MarkerColor(e.Marker);
            Image m = UiKit.Icon(ganttMarkers, UiKit.Diamond, c, e.Marker == "look" ? 9f : 13f);
            m.rectTransform.anchorMin = m.rectTransform.anchorMax = new Vector2((float)(e.T / total), 0f);
            m.rectTransform.anchoredPosition = new Vector2(0f, 8f);
            if (e.Marker == "look") continue;
            Text t = UiKit.Label(ganttMarkers, MarkerLabel(e.Marker), 11, c, TextAnchor.LowerLeft, FontStyle.Bold);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.rectTransform.anchorMin = t.rectTransform.anchorMax = new Vector2((float)(e.T / total), 0f);
            t.rectTransform.pivot = new Vector2(0f, 0f);
            t.rectTransform.sizeDelta = new Vector2(120f, 16f);
            t.rectTransform.anchoredPosition = new Vector2(8f, 2f);
        }
    }

    /// <summary>Click or drag on the Gantt moves the replay clock.</summary>
    void ScrubGantt(Vector2 screenPos)
    {
        Vector2 local;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(ganttRect, screenPos, CanvasCam(), out local)) return;
        time = Mathf.Clamp01((local.x - ganttRect.rect.xMin) / ganttRect.rect.width) * sc.Duration;
        paused = true;
    }

    /// <summary>Per-frame work of the CHANNELS screen (playhead, hover tooltip).</summary>
    void UpdateChannelsScreen()
    {
        ganttHead.rectTransform.anchoredPosition = new Vector2((float)(time / sc.Duration) * ganttRect.rect.width, 0f);
        if (!ganttInput.Inside) return;
        Vector2 local;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(ganttRect, Input.mousePosition, CanvasCam(), out local)) return;
        double t = Mathf.Clamp01((local.x - ganttRect.rect.xMin) / ganttRect.rect.width) * sc.Duration;
        int rows = Mathf.Max(1, sc.Channels);
        int ch = Mathf.FloorToInt((ganttRect.rect.yMax - local.y) / (ganttRect.rect.height / rows));
        Interval hit = null;
        foreach (Interval iv in intervals) if (iv.Channel == ch && t >= iv.A && t < iv.B) { hit = iv; break; }
        string text;
        if (hit != null)
        {
            ChannelRequest q = reqById[hit.Req];
            text = "<b>channel " + ch + "</b>   " + Who(q.DroneType, q.DroneId) + "  " + Kind(q.Kind) + "\nserved " + hit.A.ToString("F1") + " - " + hit.B.ToString("F1") +
                   " s   (released " + q.ReleaseTime.ToString("F1") + " s, deadline " + q.Deadline.ToString("F1") + " s)";
        }
        else text = t.ToString("F1") + " s   channel " + ch + " free" + (sc.AvailableChannels(t) <= ch ? " (jammed)" : "");
        ShowTooltip(text, Input.mousePosition);
        mapHover = true;   // keep the tooltip on
    }

    /// <summary>Slow refresh: channel occupancy and the waiting queue. Exact for Fixed, EDF, Dynamic and Value; round-robin is approximated from service history.</summary>
    void RefreshChannelsScreen()
    {
        if (!ganttInput.Inside) mapHover = false;
        chStrategy.text = "<b>" + StrategyLongName() + "</b>   " + StrategyExplanation(strategies[strategyIndex].Name) +
                          "\n<color=#" + UiKit.Hex(UiKit.CDim) + ">" + sc.Channels + " channels shared by " + sc.DroneCount + " drones. Change the strategy at the bottom right or in SETUP.</color>";
        int avail = sc.AvailableChannels(time);
        for (int ch = 0; ch < chRowBg.Count; ch++)
        {
            bool exists = ch < sc.Channels;
            chRowBg[ch].gameObject.SetActive(exists);
            if (!exists) continue;
            Interval iv = null;
            foreach (Interval x in intervals) if (x.Channel == ch && time >= x.A && time < x.B) { iv = x; break; }
            float fill = 0f;
            string txt;
            if (ch >= avail) txt = "<b>channel " + ch + "</b>     <color=#" + UiKit.Hex(UiKit.CBad) + ">JAMMED</color>";
            else if (iv == null) txt = "<b>channel " + ch + "</b>     <color=#" + UiKit.Hex(UiKit.CDim) + ">idle</color>";
            else
            {
                ChannelRequest r = reqById[iv.Req];
                double served = 0;
                foreach (Interval x in IntervalsOf(r.Id)) if (x.A <= time) served += System.Math.Min(x.B, time) - x.A;
                fill = Mathf.Clamp01((float)(served / (r.Duration + 0.2)));
                txt = "<b>channel " + ch + "</b>     " + Who(r.DroneType, r.DroneId) + "  -  " + Kind(r.Kind) + "     <color=#" + UiKit.Hex(UiKit.CDim) + ">" +
                      (fill * 100f).ToString("F0") + "% sent, deadline in " + (r.Deadline - time).ToString("F1") + " s</color>";
            }
            chText[ch].text = txt;
            chFill[ch].rectTransform.anchorMax = new Vector2(fill, 1f);
        }

        List<ChannelRequest> waiting = new List<ChannelRequest>();
        foreach (ChannelRequest r in sc.Requests)
        {
            if (r.ReleaseTime > time || CompleteTime(r.Id) <= time) continue;
            if (MissTime(r.Id) <= time && r.DeadlineClass != DeadlineClass.Soft) continue;
            if (CurrentRequestInterval(r.Id) != null) continue;
            waiting.Add(r);
        }
        IChannelStrategy st = strategies[strategyIndex];
        bool rr = st.Name == "RoundRobin";
        double now = time;
        waiting.Sort((a, b) => rr ? LastServed(a).CompareTo(LastServed(b)) : st.Compare(now, a, b));
        StringBuilder sb = new StringBuilder();
        for (int i = 0; i < waiting.Count && i < 18; i++)
        {
            ChannelRequest r = waiting[i];
            double slack = r.Deadline - time;
            bool danger = slack < r.Duration + 0.2 && r.DeadlineClass != DeadlineClass.Soft;
            sb.Append((i + 1).ToString().PadLeft(2)).Append(".  ").Append(danger ? "<color=#" + UiKit.Hex(UiKit.CBad) + ">" : "<b>").Append(Who(r.DroneType, r.DroneId)).Append("  ").Append(Kind(r.Kind))
              .Append(danger ? "</color>" : "</b>").Append("     <color=#").Append(UiKit.Hex(UiKit.CDim)).Append(">waiting ").Append((time - r.ReleaseTime).ToString("F1"))
              .Append(" s, deadline in ").Append(slack.ToString("F1")).Append(" s").Append(r.DeadlineClass == DeadlineClass.Soft ? " (soft)" : "").Append("</color>\n");
        }
        if (waiting.Count == 0) sb.Append("<color=#").Append(UiKit.Hex(UiKit.CDim)).Append(">Nobody is waiting: the channels keep up with the traffic.</color>");
        else if (waiting.Count > 18) sb.Append("<color=#").Append(UiKit.Hex(UiKit.CDim)).Append(">... and ").Append(waiting.Count - 18).Append(" more</color>");
        chQueue.text = sb.ToString();
    }

    /// <summary>Last time a request was served, to reproduce round-robin's queue order.</summary>
    double LastServed(ChannelRequest r)
    {
        double t = r.ReleaseTime;
        foreach (Interval iv in IntervalsOf(r.Id)) if (iv.B <= time && iv.B > t) t = iv.B;
        return t;
    }

    // =====================================================================================
    // IDENTIFICATION: the computer-vision pipeline

    Text idPipeline, idGraphLabel;
    RawImage idGraph;
    Texture2D idGraphTex;
    Image idGraphHead;
    sealed class IdCell { public RectTransform Root; public RawImage Image; public Text Caption; public Text Placeholder; public readonly List<UiKit.Outline> Boxes = new List<UiKit.Outline>(); public readonly List<Text> Labels = new List<Text>(); }
    readonly List<IdCell> idCells = new List<IdCell>();

    /// <summary>F5 IDENTIFICATION: pipeline text, confidence-over-time graph and the analysed image sets with the detector's boxes.</summary>
    void BuildIdentificationScreen(RectTransform page)
    {
        Image p = Card(page, "HOW THE TARGET IS IDENTIFIED", 10, 10, 1900, 92);
        idPipeline = UiKit.Label(p.transform, "", 14, UiKit.CText);
        UiKit.TopLeft(idPipeline.rectTransform, 14, 28, 1870, 60);

        Image g = Card(page, "IDENTIFICATION CONFIDENCE OVER TIME  (bars: score of each image set, white line: fused confidence, amber: threshold)", 10, 112, 1900, 206);
        Image gbg = UiKit.Panel(g.transform, "graph", new Color(1, 1, 1, 0.04f));
        UiKit.TopLeft(gbg.rectTransform, 14, 32, 1872, 150);
        idGraph = UiKit.Rect(gbg.transform, "graph").gameObject.AddComponent<RawImage>();
        UiKit.Place(idGraph.rectTransform, 0, 0, 1, 1, 0, 0, 0, 0);
        idGraphHead = UiKit.Panel(gbg.transform, "now", new Color(1, 1, 1, 0.7f));
        idGraphHead.rectTransform.anchorMin = new Vector2(0f, 0f);
        idGraphHead.rectTransform.anchorMax = new Vector2(0f, 1f);
        idGraphHead.rectTransform.sizeDelta = new Vector2(2f, 0f);
        idGraphLabel = UiKit.Label(g.transform, "", 11, UiKit.CDim);
        UiKit.TopLeft(idGraphLabel.rectTransform, 14, 184, 1870, 18);

        Image gal = Card(page, "IMAGE SETS ANALYSED BY THE SERVER  (red: military vehicle, cyan: civilian; dots: the suspected target area)", 10, 328, 1900, 622);
        for (int i = 0; i < 4; i++)
        {
            IdCell c = new IdCell();
            Image frame = UiKit.Panel(gal.transform, "frame", Color.black);
            c.Root = UiKit.TopLeft(frame.rectTransform, 14 + i * 470, 32, 460, 460);
            c.Image = UiKit.Rect(c.Root, "image").gameObject.AddComponent<RawImage>();
            UiKit.Place(c.Image.rectTransform, 0, 0, 1, 1, 0, 0, 0, 0);
            c.Placeholder = UiKit.Label(c.Root, "", 14, UiKit.CDim, TextAnchor.MiddleCenter);
            UiKit.Place(c.Placeholder.rectTransform, 0, 0, 1, 1, 20, 20, -20, -20);
            for (int k = 0; k < 10; k++)
            {
                UiKit.Outline o = new UiKit.Outline(c.Root, UiKit.CBad, 2f);
                o.Hide();
                c.Boxes.Add(o);
                Text t = UiKit.Label(c.Root, "", 11, UiKit.CBad, TextAnchor.LowerLeft, FontStyle.Bold);
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                t.rectTransform.anchorMin = t.rectTransform.anchorMax = new Vector2(0f, 1f);
                t.rectTransform.pivot = new Vector2(0f, 0f);
                t.rectTransform.sizeDelta = new Vector2(90f, 14f);
                c.Labels.Add(t);
            }
            c.Caption = UiKit.Label(gal.transform, "", 12, UiKit.CText);
            UiKit.TopLeft(c.Caption.rectTransform, 14 + i * 470, 498, 460, 120);
            idCells.Add(c);
        }
    }

    /// <summary>Time span shown by the confidence graph.</summary>
    double IdGraphSpan()
    {
        if (ident == null) return 60.0;
        return System.Math.Max(60.0, ident.Confirmed ? ident.ConfirmedAt + 20.0 : prm.ReconHorizon);
    }

    /// <summary>Builds the confidence graph texture and the image gallery for the run.</summary>
    void IdentificationOnRebuild()
    {
        if (idGraph == null) return;
        const int W = 1872, H = 150;
        if (idGraphTex == null) { idGraphTex = new Texture2D(W, H, TextureFormat.RGBA32, false); idGraphTex.wrapMode = TextureWrapMode.Clamp; }
        Color32[] px = new Color32[W * H];
        for (int i = 0; i < px.Length; i++) px[i] = new Color32(0, 0, 0, 0);
        if (ident != null)
        {
            double span = IdGraphSpan();
            System.Func<double, int> X = t => Mathf.Clamp((int)(t / span * (W - 1)), 0, W - 1);
            System.Func<double, int> Y = v => Mathf.Clamp((int)(v * (H - 8)) + 4, 0, H - 1);
            for (int x = 0; x < W; x += 3) { px[Y(ident.Threshold) * W + x] = (Color32)UiKit.CWarn; px[(Y(ident.Threshold) + 1) * W + x] = (Color32)UiKit.CWarn; }
            for (int s = 0; s <= (int)span; s += 10) for (int y = 0; y < H; y += 4) px[y * W + X(s)] = new Color32(255, 255, 255, 30);
            double c = 0, tPrev = 0;
            foreach (IdentificationStep s in ident.Steps)
            {
                int bx = X(s.UploadedAt);
                for (int y = 4; y <= Y(s.Score); y++) for (int dx = -5; dx <= 5; dx++) if (bx + dx >= 0 && bx + dx < W) px[y * W + bx + dx] = new Color32(70, 180, 255, 160);
                for (int x = X(tPrev); x <= bx; x++) for (int w = 0; w < 3; w++) px[Mathf.Min(H - 1, Y(c) + w) * W + x] = Color.white;
                for (int y = Y(c); y <= Y(s.Confidence); y++) for (int w = 0; w < 3; w++) if (bx + w < W) px[y * W + bx + w] = Color.white;
                c = s.Confidence;
                tPrev = s.UploadedAt;
            }
            for (int x = X(tPrev); x < W; x++) px[Y(c) * W + x] = new Color32(255, 255, 255, 90);
            idGraphLabel.text = "0 s" + new string(' ', 8) + "time axis: one tick every 10 s up to " + span.ToString("F0") + " s";
        }
        idGraphTex.SetPixels32(px);
        idGraphTex.Apply();
        idGraph.texture = idGraphTex;
    }

    /// <summary>Per-frame work of the IDENTIFICATION screen.</summary>
    void UpdateIdentificationScreen()
    {
        idGraphHead.rectTransform.anchoredPosition = new Vector2((float)System.Math.Min(1.0, time / IdGraphSpan()) * 1872f, 0f);
    }

    /// <summary>Slow refresh: current fused confidence and the gallery captions.</summary>
    void RefreshIdentificationScreen()
    {
        if (ident == null) { idPipeline.text = "This run has no Recon identification (fixed timeline)."; return; }
        double c = ident.ConfidenceAt(time);
        int seen = 0;
        foreach (IdentificationStep s in ident.Steps) if (s.UploadedAt <= time) seen++;
        idPipeline.text = "Recon EO camera  >  image set sent over a radio channel  >  server runs " + (cv.Client.Online ? "the YOLO detector" : "the statistical detector (CV server offline)") + "  >  score q per image set  >  " +
                          "fused confidence <b>1 - (1 - q1)(1 - q2)...</b>  >  when it reaches " + ident.Threshold.ToString("F2") + " the strike is launched.\n" +
                          "Now: <b>" + c.ToString("F2") + "</b> after " + seen + " image set(s)" +
                          (ident.Confirmed ? (time >= ident.ConfirmedAt ? "   -   <color=#" + UiKit.Hex(UiKit.CGood) + ">confirmed at " + ident.ConfirmedAt.ToString("F1") + " s</color>"
                                                                         : "   -   confirmation expected at " + ident.ConfirmedAt.ToString("F1") + " s")
                                             : "   -   <color=#" + UiKit.Hex(UiKit.CBad) + ">never confirmed in this run</color>");

        // the latest four analysed image sets (those already uploaded)
        List<IdentificationStep> shown = new List<IdentificationStep>();
        foreach (IdentificationStep s in ident.Steps) if (s.UploadedAt <= time) shown.Add(s);
        int start = Mathf.Max(0, shown.Count - idCells.Count);
        for (int i = 0; i < idCells.Count; i++)
        {
            IdCell cell = idCells[i];
            int k = start + i;
            IdentificationStep step = k < shown.Count ? shown[k] : null;
            ShotRecord rec = step != null ? cv.Record(step.Shot) : null;
            int used = 0;
            if (rec != null && rec.Image != null)
            {
                cell.Image.texture = rec.Image;
                cell.Image.color = Color.white;
                cell.Placeholder.text = "";
                float s = 460f / CvDetector.Px;
                foreach (CvDetection d in rec.Detections)
                {
                    if (d.conf < 0.25f || used >= cell.Boxes.Count) continue;
                    Color col = d.cls == 0 ? UiKit.CBad : new Color(0.2f, 0.85f, 1f);
                    cell.Boxes[used].Set(d.x1 * s, d.y1 * s, (d.x2 - d.x1) * s, (d.y2 - d.y1) * s, col);
                    cell.Labels[used].text = (d.cls == 0 ? "MIL " : "CIV ") + d.conf.ToString("F2");
                    cell.Labels[used].color = col;
                    cell.Labels[used].rectTransform.anchoredPosition = new Vector2(d.x1 * s, -d.y1 * s);
                    cell.Labels[used].gameObject.SetActive(true);
                    used++;
                }
                cell.Caption.text = "<b>Image set " + (ident.Steps.IndexOf(step) + 1) + "</b>  from Recon #" + step.DroneId + "   -   <b>score " + step.Score.ToString("F2") +
                                    "</b>   -   confidence after it " + step.Confidence.ToString("F2") + "\n<color=#" + UiKit.Hex(UiKit.CDim) + ">taken " + step.CaptureTime.ToString("F1") +
                                    " s, uploaded " + step.UploadedAt.ToString("F1") + " s (it needed a channel)\nrange " + step.Shot.SlantRange.ToString("F0") + " m, " +
                                    step.Shot.ElevationDeg.ToString("F0") + " deg down, about " + step.Shot.PixelsOnTarget(8).ToString("F0") + " px across a vehicle" +
                                    (rec.FalseAlarms > 0 ? "\n" + rec.FalseAlarms + " false alarm(s) outside the target area" : "") +
                                    (rec.Simulated ? "\n(simulated detector: CV server offline)" : "") + "</color>";
            }
            else
            {
                cell.Image.texture = null;
                cell.Image.color = new Color(0.08f, 0.09f, 0.11f);
                cell.Placeholder.text = i == 0 && shown.Count == 0 ? "No image set has reached the server yet.\nThe Recon drones are flying to the target; each upload needs a free channel." : "";
                cell.Caption.text = "";
            }
            for (int b = used; b < cell.Boxes.Count; b++) { cell.Boxes[b].Hide(); cell.Labels[b].gameObject.SetActive(false); }
        }
    }

    // =====================================================================================
    // FEEDS: monitor wall

    readonly List<FeedView> wallViews = new List<FeedView>();
    readonly List<DroneFeed> wallFeeds = new List<DroneFeed>();
    Text feedsHint;
    int wallRound;

    /// <summary>F6 FEEDS: 2x2 wall of live camera feeds (pinned drones or a default set).</summary>
    void BuildFeedsScreen(RectTransform page)
    {
        feedsHint = UiKit.Label(page, "", 13, UiKit.CDim, TextAnchor.MiddleLeft);
        UiKit.TopLeft(feedsHint.rectTransform, 14, 4, 1880, 24);
        const float w = 944, h = 456;
        for (int i = 0; i < 4; i++)
        {
            FeedView v = MakeFeedView(page, 10 + (i % 2) * (w + 12), 32 + (i / 2) * (h + 10), w, h, 14);
            wallViews.Add(v);
            wallFeeds.Add(new DroneFeed("wall " + i, 960, 464));
            v.Image.texture = wallFeeds[i].Texture;
        }
    }

    /// <summary>The four drones on the wall: pinned ones first, then defaults (Recon, two Kamikaze, Relay).</summary>
    List<DroneView> WallDrones()
    {
        List<DroneView> l = new List<DroneView>();
        foreach (int id in pinned) { DroneView d = DroneById(id); if (d != null) l.Add(d); }
        DroneType[] defaults = { DroneType.Recon, DroneType.Kamikaze, DroneType.Kamikaze, DroneType.Relay };
        foreach (DroneType t in defaults)
        {
            if (l.Count >= 4) break;
            foreach (DroneView d in drones) if (d.Type == t && !l.Contains(d)) { l.Add(d); break; }
        }
        return l;
    }

    /// <summary>Re-renders two of the four feeds per frame (the other two alternate).</summary>
    void UpdateFeedsScreen()
    {
        List<DroneView> wd = WallDrones();
        for (int i = 0; i < 4; i++)
        {
            bool has = i < wd.Count;
            wallViews[i].Root.gameObject.SetActive(has);
            if (!has) continue;
            bool render = (i % 2) == (wallRound % 2) || shotMode;      // two feeds per frame
            UpdateFeed(wallViews[i], render ? wallFeeds[i] : null, wd[i]);
        }
        wallRound++;
    }

    /// <summary>Slow refresh of the feed captions.</summary>
    void RefreshFeedsScreen()
    {
        feedsHint.text = pinned.Count > 0
            ? "Pinned: " + string.Join(", ", pinned.ConvertAll(id => "#" + id).ToArray()) + "   (add or remove drones with \"add to feeds\" on the DRONES page; empty slots show a default selection)"
            : "Default selection. Choose your own drones with \"add to feeds\" on the DRONES page.";
    }

    // =====================================================================================
    // SETUP

    readonly List<Image> setupStratCards = new List<Image>();
    Text setupScenario, setupDetector, setupDisplay;
    UiKit.Btn setupJam, setupModels, setupSize;

    /// <summary>F7 SETUP: strategy cards, scenario controls (jamming, seed, channels), detector reconnect, display options and the fight settings.</summary>
    void BuildSetupScreen(RectTransform page)
    {
        Image s = Card(page, "CHANNEL ALLOCATION STRATEGY", 10, 10, 1900, 250);
        for (int i = 0; i < strategies.Count && i < 5; i++)
        {
            int k = i;
            string n = strategies[i].Name;
            Image c = UiKit.Panel(s.transform, "strategy", UiKit.CBg2);
            UiKit.TopLeft(c.rectTransform, 14 + i * 376, 34, 368, 200);
            Text t = UiKit.Label(c.transform, "<b><size=16>" + StrategyLongName(n) + "</size></b>\n\n" + StrategyExplanation(n), 12, UiKit.CText);
            UiKit.Place(t.rectTransform, 0, 0, 1, 1, 14, 50, -14, -12);
            UiKit.Btn b = UiKit.MakeButton(c.transform, "use this strategy", () => SetStrategy(k), 13);
            UiKit.Place(b.Image.rectTransform, 0, 0, 1, 0, 14, 12, -14, 42);
            setupStratCards.Add(c);
        }

        Image sc2 = Card(page, "SCENARIO", 10, 270, 940, 330);
        setupScenario = UiKit.Label(sc2.transform, "", 14, UiKit.CText);
        UiKit.TopLeft(setupScenario.rectTransform, 14, 30, 900, 160);
        setupJam = UiKit.MakeButton(sc2.transform, "jamming", () => { jammed = !jammed; Rebuild(true); }, 13);
        UiKit.TopLeft(setupJam.Image.rectTransform, 14, 200, 140, 30);
        Text jh = UiKit.Label(sc2.transform, "the window and strength are set in the start menu", 12, UiKit.CDim, TextAnchor.MiddleLeft);
        UiKit.TopLeft(jh.rectTransform, 164, 200, 400, 30);
        UiKit.Btn sm = UiKit.MakeButton(sc2.transform, "seed -", () => { seed = System.Math.Max(0, seed - 1); Rebuild(false); }, 13);
        UiKit.TopLeft(sm.Image.rectTransform, 14, 240, 90, 30);
        UiKit.Btn sp = UiKit.MakeButton(sc2.transform, "seed +", () => { seed++; Rebuild(false); }, 13);
        UiKit.TopLeft(sp.Image.rectTransform, 108, 240, 90, 30);
        Text sh = UiKit.Label(sc2.transform, "another random variant of the timings and positions", 12, UiKit.CDim, TextAnchor.MiddleLeft);
        UiKit.TopLeft(sh.rectTransform, 208, 240, 420, 30);
        UiKit.Btn cm = UiKit.MakeButton(sc2.transform, "channels -", () => { prm.Channels = System.Math.Max(1, prm.Channels - 1); Rebuild(false); }, 13);
        UiKit.TopLeft(cm.Image.rectTransform, 14, 280, 90, 30);
        UiKit.Btn cp = UiKit.MakeButton(sc2.transform, "channels +", () => { prm.Channels = System.Math.Min(8, prm.Channels + 1); Rebuild(false); }, 13);
        UiKit.TopLeft(cp.Image.rectTransform, 108, 280, 90, 30);
        Text chh = UiKit.Label(sc2.transform, "M, the number of radio channels the server has", 12, UiKit.CDim, TextAnchor.MiddleLeft);
        UiKit.TopLeft(chh.rectTransform, 208, 280, 420, 30);

        Image det = Card(page, "TARGET DETECTOR", 960, 270, 950, 160);
        setupDetector = UiKit.Label(det.transform, "", 14, UiKit.CText);
        UiKit.TopLeft(setupDetector.rectTransform, 14, 30, 920, 80);
        UiKit.Btn rc = UiKit.MakeButton(det.transform, "reconnect CV server", () => { cv.Clear(); cv.Client.CheckHealth(); Rebuild(true); }, 13);
        UiKit.TopLeft(rc.Image.rectTransform, 14, 118, 200, 30);

        Image disp = Card(page, "DISPLAY", 960, 440, 950, 160);
        setupDisplay = UiKit.Label(disp.transform, "", 13, UiKit.CDim);
        UiKit.TopLeft(setupDisplay.rectTransform, 14, 30, 920, 70);
        setupSize = UiKit.MakeButton(disp.transform, "true drone size", () => { autoScale = !autoScale; }, 13);
        UiKit.TopLeft(setupSize.Image.rectTransform, 14, 118, 170, 30);
        setupModels = UiKit.MakeButton(disp.transform, "Blender models", () => { if (DroneModels.BlenderModelsAvailable) { blenderModels = !blenderModels; Rebuild(true); } }, 13);
        UiKit.TopLeft(setupModels.Image.rectTransform, 190, 118, 170, 30);

        BuildBattleSetup(page);
    }

    /// <summary>Slow refresh of the SETUP texts and button states.</summary>
    void RefreshSetupScreen()
    {
        for (int i = 0; i < setupStratCards.Count; i++)
            setupStratCards[i].color = i == strategyIndex ? new Color(0.14f, 0.3f, 0.45f, 0.95f) : UiKit.CBg2;
        RefreshBattleSetup();
        setupScenario.text = "<b>" + sc.Name + "</b>   seed " + seed + "\n" +
                             sc.Channels + " channels, " + sc.DroneCount + " drones (" + prm.Recons + " Recon, " + prm.Strikers + " Kamikaze, " + prm.Relays + " Relay, " + prm.Logistics + " Logistics, " + prm.Decoys + " Decoy)\n" +
                             "target confirmed when the fused confidence reaches " + prm.ConfirmThreshold.ToString("F2") + "; the strike arrives " + prm.StrikeTransit.ToString("F0") + " s later\n" +
                             "the mission succeeds if at least " + ((prm.Strikers + 1) / 2) + " of the " + prm.Strikers + " Kamikaze drones get all their requests through in time and reach their targets";
        setupJam.On = jammed;
        setupDetector.text = cv.Client.Online
            ? "<color=#" + UiKit.Hex(UiKit.CGood) + ">YOLO detector online</color> (Tools/CV/cv_server.py, trained on images from this simulator)."
            : "<color=#" + UiKit.Hex(UiKit.CWarn) + ">CV server offline</color>: using the statistical detector calibrated on the YOLO results.\nStart Tools/CV/start_cv_server.bat, then press the button.";
        setupDisplay.text = "Distant drones are drawn larger in the 3D view so they stay visible; \"true drone size\" turns that off.\n" +
                            (DroneModels.BlenderModelsAvailable ? "\"Blender models\" switches to the low-poly models from Tools/Blender." : "");
        setupSize.On = !autoScale;
        setupModels.On = blenderModels;
    }

    // =====================================================================================
    // HELP

    /// <summary>F8 HELP: keys and a legend of everything on screen.</summary>
    void BuildHelpScreen(RectTransform page)
    {
        Image a = Card(page, "", 10, 10, 940, 940);
        Text ta = UiKit.Label(a.transform, HelpLeft(), 14, UiKit.CText);
        UiKit.Place(ta.rectTransform, 0, 0, 1, 1, 18, 14, -18, -14);
        Image b = Card(page, "", 960, 10, 950, 940);
        Text tb = UiKit.Label(b.transform, HelpRight(), 14, UiKit.CText);
        UiKit.Place(tb.rectTransform, 0, 0, 1, 1, 18, 14, -18, -14);
    }

    static string HelpLeft()
    {
        return "<b><size=18>WHAT YOU ARE WATCHING</size></b>\n\n" +
               "A <b>Time-on-Target</b> mission run by a scheduler. N drones share M radio channels (M < N). A drone can talk to the " +
               "server (the ground control station with the mast) only while it holds a channel. Who gets a channel, and when, is decided " +
               "by the <b>strategy</b>: Round-robin, Fixed priority, EDF or Dynamic priority.\n\n" +
               "<b>THE MISSION, PHASE BY PHASE</b> (top bar)\n" +
               "1  <b>Recon</b>: fixed-wing Recon drones fly from the station to the suspected target. The Kamikaze drones wait.\n" +
               "2  <b>Identify</b>: each image set a Recon drone uploads takes a channel; the server runs a YOLO detector on it. The scores add up until the target is confirmed.\n" +
               "3  <b>Strike</b>: the Kamikaze drones receive the target position and launch, all timed to arrive at the same moment.\n" +
               "4  <b>Lock-on</b>: each Kamikaze needs operator approval and a last target update before its deadline. This is the channel crunch: " +
               "a missed firm/hard deadline means the link is lost and the drone is lost.\n" +
               "5  <b>Impact</b>: the surviving drones hit the target together.\n" +
               "6  <b>Result</b>: success if at least half of the Kamikaze drones got through.\n\n" +
               "<b>THE PLAYBACK BAR</b> (bottom)\n" +
               "Play/pause and speed. The coloured strip is the mission over time (colour = phase, diamonds = events): click or drag it to jump. " +
               "The strategy buttons on the right re-run the same mission with another strategy.";
    }

    static string HelpRight()
    {
        return "<b><size=18>THE SCREENS</size></b>   (top bar, or keys F1-F8)\n\n" +
               "<b>3D VIEW</b>: the scene. Coloured lines from the mast are channels in use (colour = channel). Click a drone to select it; " +
               "the card bottom-left shows it. Camera: overview, follow, the drone's own camera, top view.\n\n" +
               "<b>MAP</b>: the same mission from above. Arrows are drones (colour = type, pointing where they fly), lines from the station are " +
               "radio links, rings are the Recon orbits and the target area (amber suspected, red confirmed). Drag, zoom, click.\n\n" +
               "<b>DRONES</b>: one full page per drone: its live camera, state machine, flight data, role, and every channel request it made " +
               "(when it asked, its deadline, on which channel it was served, done or missed).\n\n" +
               "<b>CHANNELS</b>: who holds each channel now, the waiting queue in the exact order the strategy serves it, and the timeline of all channels.\n\n" +
               "<b>IDENTIFICATION</b>: the images the server analysed, the detector's boxes and how the confidence grew to the threshold.\n\n" +
               "<b>FEEDS</b>: four live cameras side by side (choose them with \"add to feeds\" on the DRONES page).\n\n" +
               "<b>SETUP</b>: strategy, jamming, seed, number of channels, detector, display options.\n\n" +
               "<b>KEYS</b>\nSpace pause   R restart   -/= speed   1-4 strategy   N next seed   J jamming   C camera mode   Tab next drone\n" +
               "H hide the interface   V true drone size   K reconnect CV server   F12 screenshot\n" +
               "3D view: right-drag orbit, wheel zoom, WASD pan.";
    }
}
