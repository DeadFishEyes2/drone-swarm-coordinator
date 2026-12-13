using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Patr.Core;
using Patr.Viewer;

/// <summary>
/// MAP screen: a 2D overhead tactical map. The background is a top-down orthographic render of the real
/// terrain (made once); drones, the target, the ground station, radio links, Recon orbits and strike routes
/// are drawn over it every frame. Drag to pan, wheel to zoom, click a drone to select it.
/// </summary>
public partial class ReplayViewer
{
    const float MapSizeM = 1800f;                       // metres covered by the map image
    static readonly Vector2 MapCenter = new Vector2(0f, 430f);
    const float MapPanelW = 360f;

    RectTransform mapView, mapContent, mapOverlay;
    RawImage mapImage;
    RenderTexture mapTex;
    float mapK = 0.5f;                                  // canvas pixels per metre
    Vector2 mapPan;
    bool mapHover, mapFollow;
    PointerRelay mapInput;
    bool mapDragged;
    bool mapAutoFit = true;                             // fit to the panel until the user pans or zooms

    readonly List<Image> mapDroneIcons = new List<Image>();
    readonly List<Text> mapDroneLabels = new List<Text>();
    readonly List<Image> mapLinks = new List<Image>(), mapRoutes = new List<Image>(), mapOrbits = new List<Image>();
    readonly List<Image> mapVehicles = new List<Image>(), mapCivilians = new List<Image>();
    Image mapSelRing, mapZone, mapGcs;
    Text mapGcsLabel, mapZoneLabel, mapNarration, mapJam, mapScaleText, mapInfo, mapCounts;
    Image mapScaleBar;
    UiKit.Btn mapFollowBtn;

    /// <summary>F2 MAP: builds the satellite-view panel, its overlay layer and the side panel.</summary>
    void BuildMapScreen(RectTransform page)
    {
        Image bg = UiKit.Panel(page, "Map background", new Color(0.04f, 0.05f, 0.05f, 1f));
        mapView = UiKit.Place(bg.rectTransform, 0, 0, 1, 1, 0, 0, -MapPanelW, 0);
        bg.raycastTarget = true;
        bg.gameObject.AddComponent<RectMask2D>();
        mapInput = bg.gameObject.AddComponent<PointerRelay>();
        mapInput.Down = e => { mapDragged = false; };
        mapInput.Drag = e => { mapDragged = true; mapFollow = false; mapAutoFit = false; mapPan += e.delta / Mathf.Max(0.01f, canvas.scaleFactor); };
        mapInput.Click = e => { if (!mapDragged) MapClick(e.position); };

        mapContent = UiKit.Rect(mapView, "Map content");
        mapContent.anchorMin = mapContent.anchorMax = new Vector2(0.5f, 0.5f);
        mapContent.pivot = new Vector2(0.5f, 0.5f);
        mapImage = UiKit.Rect(mapContent, "Satellite").gameObject.AddComponent<RawImage>();
        UiKit.Place(mapImage.rectTransform, 0, 0, 1, 1, 0, 0, 0, 0);
        mapImage.raycastTarget = false;
        mapImage.color = new Color(0.92f, 0.92f, 0.92f);    // slightly darker so icons stand out
        mapOverlay = UiKit.Rect(mapContent, "Overlay");
        mapOverlay.anchorMin = mapOverlay.anchorMax = new Vector2(0.5f, 0.5f);
        mapOverlay.sizeDelta = Vector2.zero;

        mapZone = UiKit.Icon(mapOverlay, UiKit.Ring, UiKit.CWarn, 10f);
        mapZoneLabel = MapLabel("TARGET", UiKit.CWarn, 12);
        mapGcs = UiKit.Icon(mapOverlay, UiKit.Square, new Color(0.3f, 0.6f, 1f), 16f);
        mapGcsLabel = MapLabel("GCS (server)", new Color(0.5f, 0.75f, 1f), 12);
        mapSelRing = UiKit.Icon(mapOverlay, UiKit.RingSmall, Color.white, 34f);

        // overlays in screen space on top of the map
        Image narr = UiKit.Panel(mapView, "Narration", new Color(0, 0, 0, 0.6f));
        UiKit.Place(narr.rectTransform, 0, 1, 1, 1, 0, -54, 0, 0);
        narr.raycastTarget = false;
        mapNarration = UiKit.Label(narr.transform, "", 14, UiKit.CText, TextAnchor.MiddleLeft);
        UiKit.Place(mapNarration.rectTransform, 0, 0, 1, 1, 16, 4, -16, -4);
        mapJam = UiKit.Label(mapView, "", 18, UiKit.CBad, TextAnchor.UpperCenter, FontStyle.Bold);
        UiKit.Place(mapJam.rectTransform, 0, 1, 1, 1, 0, -96, 0, -60);
        mapScaleBar = UiKit.Panel(mapView, "Scale", Color.white);
        mapScaleBar.raycastTarget = false;
        mapScaleBar.rectTransform.anchorMin = mapScaleBar.rectTransform.anchorMax = new Vector2(0f, 0f);
        mapScaleBar.rectTransform.pivot = new Vector2(0f, 0f);
        mapScaleBar.rectTransform.anchoredPosition = new Vector2(20f, 20f);
        mapScaleText = UiKit.Label(mapView, "", 12, Color.white, TextAnchor.LowerLeft, FontStyle.Bold);
        UiKit.Place(mapScaleText.rectTransform, 0, 0, 0, 0, 20, 26, 220, 46);
        Text north = UiKit.Label(mapView, "N\n^", 16, Color.white, TextAnchor.UpperCenter, FontStyle.Bold);
        UiKit.Place(north.rectTransform, 1, 1, 1, 1, -50, -110, -14, -62);

        // side panel: legend, selected drone, controls
        Image side = UiKit.Panel(page, "Map panel", UiKit.CBg);
        UiKit.Place(side.rectTransform, 1, 0, 1, 1, -MapPanelW, 0, 0, 0);
        Text lt = UiKit.Label(side.transform, "LEGEND", 13, UiKit.CAccent, TextAnchor.MiddleLeft, FontStyle.Bold);
        UiKit.TopLeft(lt.rectTransform, 16, 10, 300, 22);
        float y = 40;
        System.Action<Sprite, Color, float, string> legend = (s, c, size, text) =>
        {
            Image i = UiKit.Panel(side.transform, "legend icon", c);
            i.sprite = s;
            i.raycastTarget = false;
            if (s == null) UiKit.TopLeft(i.rectTransform, 22, y + (18 - size) * 0.5f, 18, size);   // a line sample
            else UiKit.TopLeft(i.rectTransform, 22 + (18 - size) * 0.5f, y + (18 - size) * 0.5f, size, size);
            Text t = UiKit.Label(side.transform, text, 12, UiKit.CText, TextAnchor.MiddleLeft);
            UiKit.TopLeft(t.rectTransform, 50, y - 2, 300, 22);
            y += 22;
        };
        legend(UiKit.Arrow, TypeColor(DroneType.Recon), 16, "Recon drone (arrow = heading)");
        legend(UiKit.Arrow, TypeColor(DroneType.Kamikaze), 16, "Kamikaze strike drone");
        legend(UiKit.Arrow, TypeColor(DroneType.Relay), 16, "Relay drone");
        legend(UiKit.Arrow, TypeColor(DroneType.Logistics), 16, "Logistics drone");
        legend(UiKit.Square, new Color(0.3f, 0.6f, 1f), 14, "ground control station (the server)");
        legend(null, ChannelColors[0], 4, "radio link: drone holding a channel");
        legend(UiKit.RingSmall, UiKit.CWarn, 16, "target area: amber suspected, red confirmed");
        legend(UiKit.Square, new Color(0.85f, 0.15f, 0.12f), 10, "enemy vehicle");
        legend(UiKit.Cross, new Color(0.6f, 0.6f, 0.6f), 14, "destroyed vehicle (grey) / crashed drone (red)");
        legend(UiKit.Dot, new Color(0.75f, 0.75f, 0.75f), 8, "civilian vehicle");
        legend(UiKit.RingSmall, new Color(0.3f, 0.8f, 1f, 0.8f), 16, "Recon orbit");
        legend(null, new Color(1f, 0.6f, 0.2f, 0.7f), 3, "Kamikaze route (after launch)");

        mapCounts = UiKit.Label(side.transform, "", 12, UiKit.CDim);
        UiKit.TopLeft(mapCounts.rectTransform, 16, y + 8, 330, 40);
        y += 54;
        Image sep = UiKit.Panel(side.transform, "sep", UiKit.CLine);
        UiKit.TopLeft(sep.rectTransform, 12, y, 336, 1);
        Text st = UiKit.Label(side.transform, "SELECTED DRONE", 13, UiKit.CAccent, TextAnchor.MiddleLeft, FontStyle.Bold);
        UiKit.TopLeft(st.rectTransform, 16, y + 8, 300, 22);
        mapInfo = UiKit.Label(side.transform, "", 13, UiKit.CText);
        UiKit.TopLeft(mapInfo.rectTransform, 16, y + 34, 330, 130);
        y += 170;
        UiKit.Btn open = UiKit.MakeButton(side.transform, "open drone page", () => ShowScreen(UiScreen.Drones), 12);
        UiKit.TopLeft(open.Image.rectTransform, 16, y, 160, 28);
        UiKit.Btn watch = UiKit.MakeButton(side.transform, "watch in 3D", () => { camMode = CamMode.Chase; snapCamera = true; ShowScreen(UiScreen.View3D); }, 12);
        UiKit.TopLeft(watch.Image.rectTransform, 184, y, 160, 28);
        y += 34;
        UiKit.Btn prev = UiKit.MakeButton(side.transform, "< previous", () => SelectStep(-1), 12);
        UiKit.TopLeft(prev.Image.rectTransform, 16, y, 160, 28);
        UiKit.Btn next = UiKit.MakeButton(side.transform, "next >", () => SelectStep(1), 12);
        UiKit.TopLeft(next.Image.rectTransform, 184, y, 160, 28);
        y += 46;
        UiKit.Btn fit = UiKit.MakeButton(side.transform, "fit map", MapFit, 12);
        UiKit.TopLeft(fit.Image.rectTransform, 16, y, 160, 28);
        mapFollowBtn = UiKit.MakeButton(side.transform, "follow selected", () => { mapFollow = !mapFollow; }, 12);
        UiKit.TopLeft(mapFollowBtn.Image.rectTransform, 184, y, 160, 28);
        Text hint = UiKit.Label(side.transform, "drag to pan  -  wheel to zoom  -  click a drone to select it", 11, UiKit.CDim);
        UiKit.TopLeft(hint.rectTransform, 16, y + 36, 330, 20);

        RenderSatellite();
    }

    /// <summary>Creates a small text label on the map overlay.</summary>
    Text MapLabel(string s, Color c, int size)
    {
        Text t = UiKit.Label(mapOverlay, s, size, c, TextAnchor.MiddleLeft, FontStyle.Bold);
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.rectTransform.anchorMin = t.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        t.rectTransform.pivot = new Vector2(0f, 0.5f);
        t.rectTransform.sizeDelta = new Vector2(200f, 18f);
        Shadow sh = t.gameObject.AddComponent<Shadow>();
        sh.effectColor = new Color(0, 0, 0, 0.9f);
        sh.effectDistance = new Vector2(1f, -1f);
        return t;
    }

    /// <summary>Top-down orthographic render of the terrain, used as the map background (made once).</summary>
    void RenderSatellite()
    {
        GameObject g = new GameObject("Map camera");
        Camera mc = g.AddComponent<Camera>();
        mc.enabled = false;
        mc.orthographic = true;
        mc.orthographicSize = MapSizeM * 0.5f;
        mc.aspect = 1f;
        float gy = world.Ground(MapCenter.x, MapCenter.y);
        g.transform.position = new Vector3(MapCenter.x, gy + 700f, MapCenter.y);
        g.transform.rotation = Quaternion.Euler(90f, 0f, 0f);       // looking down, north up
        mc.nearClipPlane = 10f;
        mc.farClipPlane = 1500f;
        mc.cullingMask = ~((1 << ReconImager.OverlayLayer) | (1 << UiKit.UiLayer));
        mc.clearFlags = CameraClearFlags.SolidColor;
        mc.backgroundColor = new Color(0.25f, 0.28f, 0.2f);
        UniversalAdditionalCameraData data = mc.GetUniversalAdditionalCameraData();
        if (data != null) { data.renderPostProcessing = true; data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing; data.renderShadows = true; }
        mapTex = new RenderTexture(2048, 2048, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        mapTex.antiAliasing = 2;
        mc.targetTexture = mapTex;
        bool fog = RenderSettings.fog;
        RenderSettings.fog = false;                                  // no haze from 700 m straight above
#if UNITY_EDITOR
        bool async = UnityEditor.ShaderUtil.allowAsyncCompilation;
        UnityEditor.ShaderUtil.allowAsyncCompilation = false;
#endif
        InstancedTrees trees = FindObjectOfType<InstancedTrees>();
        if (trees != null) trees.Submit(new Vector3(MapCenter.x, gy, MapCenter.y), mc);
        mc.Render();
#if UNITY_EDITOR
        UnityEditor.ShaderUtil.allowAsyncCompilation = async;
#endif
        RenderSettings.fog = fog;
        mc.targetTexture = null;
        Destroy(g);
        mapImage.texture = mapTex;
    }

    /// <summary>Zoom and pan so the whole area fits the panel (re-applied lazily when the layout changes).</summary>
    void MapFit()
    {
        mapAutoFit = true;
        mapFollow = false;
    }

    /// <summary>Whole map area in the panel (below the narration banner).</summary>
    void ApplyMapFit()
    {
        Rect r = mapView.rect;
        if (r.width < 10f) return;
        mapK = Mathf.Min(r.width, r.height - 56f) / MapSizeM;
        mapPan = new Vector2(0f, -28f);
    }

    /// <summary>World position to map canvas position (north up).</summary>
    Vector2 ToMap(Vector3 world3)
    {
        return new Vector2((world3.x - MapCenter.x) * mapK, (world3.z - MapCenter.y) * mapK);
    }

    /// <summary>Creates the map overlay objects for the run: drone arrows, orbit rings, links, routes, vehicles, zone ring.</summary>
    void MapOnRebuild()
    {
        if (mapOverlay == null) return;
        foreach (Image i in mapDroneIcons) Destroy(i.gameObject);
        foreach (Text t in mapDroneLabels) Destroy(t.gameObject);
        foreach (Image i in mapOrbits) Destroy(i.gameObject);
        foreach (Image i in mapRoutes) Destroy(i.gameObject);
        foreach (Image i in mapVehicles) Destroy(i.gameObject);
        foreach (Image i in mapCivilians) Destroy(i.gameObject);
        mapDroneIcons.Clear(); mapDroneLabels.Clear(); mapOrbits.Clear(); mapRoutes.Clear(); mapVehicles.Clear(); mapCivilians.Clear();

        foreach (ReconOrbit o in sc.ReconOrbits) mapOrbits.Add(UiKit.Icon(mapOverlay, UiKit.Ring, new Color(0.3f, 0.8f, 1f, 0.35f), 10f));
        foreach (DroneView d in drones)
            if (d.Type == DroneType.Kamikaze)
            {
                Image l = UiKit.Panel(mapOverlay, "route", new Color(1f, 0.6f, 0.2f, 0.45f));
                l.raycastTarget = false;
                mapRoutes.Add(l);
            }
        while (mapLinks.Count < 8)
        {
            Image l = UiKit.Panel(mapOverlay, "link", Color.white);
            l.raycastTarget = false;
            mapLinks.Add(l);
        }
        foreach (Renderer r in world.CivilianRenderers) mapCivilians.Add(UiKit.Icon(mapOverlay, UiKit.Dot, new Color(0.78f, 0.78f, 0.78f, 0.9f), 7f));
        foreach (Renderer r in world.TargetRenderers) mapVehicles.Add(UiKit.Icon(mapOverlay, UiKit.Square, new Color(0.85f, 0.15f, 0.12f), 10f));
        foreach (DroneView d in drones)
        {
            mapDroneIcons.Add(UiKit.Icon(mapOverlay, UiKit.Arrow, TypeColor(d.Type), 18f));
            mapDroneLabels.Add(MapLabel("#" + d.Id, Color.white, 11));
        }
        // draw order: routes and links under the icons
        foreach (Image i in mapRoutes) i.transform.SetAsFirstSibling();
        foreach (Image i in mapLinks) i.transform.SetAsFirstSibling();
        foreach (Image i in mapOrbits) i.transform.SetAsFirstSibling();
        mapSelRing.transform.SetAsLastSibling();
    }

    /// <summary>Per-frame map: pan, zoom about the cursor, drone arrows (rotated by heading), radio links, Kamikaze routes, target zone, narration and jamming banners.</summary>
    void UpdateMap()
    {
        if (mapOverlay == null) return;
        // zoom about the cursor
        if (mapInput.Inside)
        {
            float wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) > 0.01f)
            {
                Vector2 local;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(mapView, Input.mousePosition, CanvasCam(), out local);
                Vector2 worldPt = (local - mapPan) / mapK;
                mapK = Mathf.Clamp(mapK * Mathf.Pow(1.15f, wheel), 0.2f, 8f);
                mapPan = local - worldPt * mapK;
                mapFollow = false;
                mapAutoFit = false;
            }
        }
        if (mapAutoFit) ApplyMapFit();
        DroneView sel = SelectedDrone();
        if (mapFollow && sel != null) mapPan = -ToMap(sel.Pos);
        mapContent.sizeDelta = new Vector2(MapSizeM * mapK, MapSizeM * mapK);
        mapContent.anchoredPosition = mapPan;
        mapOverlay.anchoredPosition = Vector2.zero;

        // target area and vehicles
        bool confirmed = ident == null || time >= ident.ConfirmedAt;
        Color zc = confirmed ? UiKit.CBad : UiKit.CWarn;
        Vector2 tp = ToMap(world.Target);
        float zr = CvDetector.ZoneRadius * 2f * mapK;
        mapZone.rectTransform.anchoredPosition = tp;
        mapZone.rectTransform.sizeDelta = new Vector2(Mathf.Max(zr, 16f), Mathf.Max(zr, 16f));
        mapZone.sprite = zr < 150f ? UiKit.RingSmall : UiKit.Ring;
        mapZone.color = zc;
        mapZoneLabel.text = confirmed ? "TARGET (confirmed)" : "TARGET (suspected)";
        mapZoneLabel.color = zc;
        mapZoneLabel.rectTransform.anchoredPosition = tp + new Vector2(Mathf.Max(zr, 16f) * 0.5f + 6f, 0f);
        for (int i = 0; i < mapVehicles.Count; i++)
        {
            bool dead = battle != null ? (i < world.TargetAssetIds.Count && world.Assets[world.TargetAssetIds[i]].Destroyed)
                                       : (i < vehicleHitAt.Length && time >= vehicleHitAt[i] + 0.6);
            Image v = mapVehicles[i];
            v.sprite = dead ? UiKit.Cross : UiKit.Square;
            v.color = dead ? new Color(0.1f, 0.1f, 0.1f) : new Color(0.85f, 0.15f, 0.12f);
            float s = Mathf.Clamp(8f * mapK, 7f, 18f) * (dead ? 1.4f : 1f);
            v.rectTransform.sizeDelta = new Vector2(s, s);
            v.rectTransform.anchoredPosition = ToMap(world.TargetRenderers[i].transform.position);
        }
        for (int i = 0; i < mapCivilians.Count; i++)
            mapCivilians[i].rectTransform.anchoredPosition = ToMap(world.CivilianRenderers[i].transform.position);

        // ground station
        Vector2 gp = ToMap(world.Gcs);
        mapGcs.rectTransform.anchoredPosition = gp;
        mapGcsLabel.rectTransform.anchoredPosition = gp + new Vector2(12f, -2f);

        // Recon orbits, Kamikaze routes
        for (int i = 0; i < mapOrbits.Count && i < sc.ReconOrbits.Count; i++)
        {
            ReconOrbit o = sc.ReconOrbits[i];
            float d = (float)o.Radius * 2f * mapK;
            mapOrbits[i].rectTransform.anchoredPosition = ToMap(world.Target + new Vector3(0f, 0f, (float)o.CenterOffsetZ));
            mapOrbits[i].rectTransform.sizeDelta = new Vector2(d, d);
            mapOrbits[i].sprite = d < 150f ? UiKit.RingSmall : UiKit.Ring;
        }
        int ri = 0;
        foreach (DroneView d in drones)
        {
            if (d.Type != DroneType.Kamikaze) continue;
            Image l = mapRoutes[ri++];
            bool show = time >= strikeLaunch && time < d.GoneAt && time < d.LostAt;
            if (!show) { if (l.gameObject.activeSelf) l.gameObject.SetActive(false); continue; }
            UiKit.SetLine(l, ToMap(new Vector3(d.Start.x, 0f, d.Start.y)), ToMap(d.Aim), 1.5f, new Color(1f, 0.6f, 0.2f, 0.45f));
        }

        // radio links (drones holding a channel)
        int li = 0;
        foreach (Interval iv in intervals)
        {
            if (time < iv.A || time >= iv.B || li >= mapLinks.Count) continue;
            DroneView d = DroneById(iv.Drone);
            if (d == null || !d.Visible) continue;
            UiKit.SetLine(mapLinks[li++], gp, ToMap(d.Pos), 2.5f, ChannelColors[iv.Channel % ChannelColors.Length]);
        }
        for (int i = li; i < mapLinks.Count; i++) if (mapLinks[i].gameObject.activeSelf) mapLinks[i].gameObject.SetActive(false);

        // drones
        for (int i = 0; i < drones.Count && i < mapDroneIcons.Count; i++)
        {
            DroneView d = drones[i];
            Image icon = mapDroneIcons[i];
            Text label = mapDroneLabels[i];
            bool isSel = d == sel;
            bool crashed = time >= d.CrashAt;
            bool impacted = time >= d.GoneAt && time < d.LostAt;
            if (impacted)
            {
                icon.gameObject.SetActive(false);
                label.gameObject.SetActive(false);
                continue;
            }
            icon.gameObject.SetActive(true);
            label.gameObject.SetActive(true);
            Vector2 p = ToMap(crashed ? d.CrashPos : d.Pos);
            icon.rectTransform.anchoredPosition = p;
            if (crashed || time >= d.LostAt)
            {
                icon.sprite = UiKit.Cross;
                icon.color = UiKit.CBad;
                icon.rectTransform.localRotation = Quaternion.identity;
                icon.rectTransform.sizeDelta = new Vector2(16f, 16f);
            }
            else
            {
                icon.sprite = UiKit.Arrow;
                icon.color = TypeColor(d.Type);
                icon.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -d.Yaw);
                float s = isSel ? 24f : 18f;
                icon.rectTransform.sizeDelta = new Vector2(s, s);
            }
            label.gameObject.SetActive(isSel || mapK >= 1.0f);   // labels only when zoomed in (or the selected drone)
            label.rectTransform.anchoredPosition = p + new Vector2(11f, 8f);
            label.text = isSel ? "#" + d.Id + "  " + ShortState(d) : "#" + d.Id;
            label.fontStyle = isSel ? FontStyle.Bold : FontStyle.Normal;
            if (isSel)
            {
                mapSelRing.gameObject.SetActive(true);
                mapSelRing.rectTransform.anchoredPosition = p;
            }
        }
        if (sel == null || !sel.Visible) mapSelRing.gameObject.SetActive(false);

        // scale bar: a round length about 120 px long
        float[] lengths = { 25, 50, 100, 200, 250, 500, 1000 };
        float len = lengths[0];
        foreach (float l in lengths) if (l * mapK <= 160f) len = l;
        mapScaleBar.rectTransform.sizeDelta = new Vector2(len * mapK, 4f);
        mapScaleText.text = len.ToString("F0") + " m";

        // hover: tooltip for the drone under the cursor
        mapHover = false;
        if (mapInput.Inside)
        {
            int h = DroneUnderCursor(Input.mousePosition, 14f);
            if (h >= 0)
            {
                DroneView d = drones[h];
                mapHover = true;
                ShowTooltip("<b>" + Who(d.Type, d.Id) + "</b>  " + ShortState(d) + "\nradio: " + LinkText(d) + "   (click to select)", Input.mousePosition);
            }
        }
        MapBattleUpdate();
    }

    /// <summary>Nearest visible drone within a radius of the cursor, for click selection and tooltips.</summary>
    int DroneUnderCursor(Vector2 screenPos, float radius)
    {
        Vector2 local;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(mapView, screenPos, CanvasCam(), out local)) return -1;
        Vector2 m = local - mapPan;
        int best = -1;
        float bestD = radius * radius;
        for (int i = 0; i < drones.Count; i++)
        {
            if (!drones[i].Visible) continue;
            float d2 = (ToMap(drones[i].Pos) - m).sqrMagnitude;
            if (d2 < bestD) { bestD = d2; best = i; }
        }
        return best;
    }

    /// <summary>Click on the map selects the drone under the cursor.</summary>
    void MapClick(Vector2 screenPos)
    {
        int i = DroneUnderCursor(screenPos, 18f);
        if (i >= 0) Select(i);
    }

    /// <summary>One-sentence explanation of the current mission phase, shown above the map.</summary>
    string PhaseNarration(int phase)
    {
        switch (phase)
        {
            case 0: return "<b>1  RECON</b>   Recon drones fly from the ground station to the suspected target. The Kamikaze drones wait at their positions.";
            case 1: return "<b>2  IDENTIFY</b>   Recon drones circle the target and upload image sets; the server's detector scores each one until the target is confirmed.";
            case 2: return "<b>3  STRIKE</b>   Target confirmed: the Kamikaze drones received its position and fly towards it, timed to arrive together.";
            case 3: return "<b>4  LOCK-ON</b>   Each Kamikaze needs operator approval and a last target update over a channel before its deadline: the channel crunch.";
            case 4: return "<b>5  IMPACT</b>   The surviving Kamikaze drones hit the target at the same moment.";
            default:
                if (ident != null && !ident.Confirmed) return "<b>RESULT</b>   The target was never confirmed, so no strike was launched.";
                return "<b>6  RESULT</b>   " + (res.MissionsSucceeded > 0 ? "Mission success: enough drones arrived together." : "Mission failed: too few drones got through their deadlines.");
        }
    }

    /// <summary>Side panel: counts, battle summary and the selected drone's state.</summary>
    void RefreshMapPanel()
    {
        mapNarration.text = PhaseNarration(CurrentPhase());
        string jam = "";
        foreach (JamWindow j in sc.Jams)
            if (time >= j.Start && time < j.End) jam = "JAMMING: " + j.ChannelsLost + " of " + sc.Channels + " channels lost until " + j.End.ToString("F0") + " s";
        mapJam.text = jam;
        mapFollowBtn.On = mapFollow;

        int air = 0, lost = 0, hits = 0, links = 0;
        foreach (DroneView d in drones)
        {
            if (time >= d.LostAt) lost++;
            else if (time >= d.GoneAt) { if (d.Type == DroneType.Kamikaze) hits++; }
            else air++;
            if (CurrentInterval(d.Id) != null) links++;
        }
        mapCounts.text = "in the air " + air + "   -   on channels " + links + " of " + sc.AvailableChannels(time) + "\nlost " + lost + "   -   impacts " + hits +
                         (battle != null ? "\n" + BattleSummary().Replace("   ", "\n") : "");

        DroneView sel = SelectedDrone();
        if (sel == null) { mapInfo.text = ""; return; }
        float agl = Mathf.Max(0f, sel.Pos.y - world.Ground(sel.Pos.x, sel.Pos.z));
        Vector3 v = VelocityOf(sel);
        mapInfo.text = "<b><size=16>" + Who(sel.Type, sel.Id) + "</size></b>\n" + ShortState(sel) + "\n\n" +
                       "radio: " + LinkText(sel) + "\n" +
                       "height " + agl.ToString("F0") + " m   speed " + new Vector2(v.x, v.z).magnitude.ToString("F0") + " m/s\n" +
                       Vector3.Distance(sel.Pos, world.Target).ToString("F0") + " m from the target";
    }
}
