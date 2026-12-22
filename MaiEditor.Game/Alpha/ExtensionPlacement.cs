using MajdataCore;

namespace MaiEditor;

public partial class Studio
{
    Note? extensionPreview, extensionHandle;
    Geometry[] extensionPaths = [];
    double extensionBeat;
    bool noiseBrushMode { get; set; }
    readonly List<string> noiseBrushSensors = [];
    bool ExtensionDrag => drag is "alpha-point" or "alpha-hold" or "alpha-start" or "alpha-end" or "noise-brush";

    void ClearExtensionStroke()
    {
        extensionPoints.Clear();
        noiseBrushSensors.Clear();
        extensionHandle = extensionPreview = null;
        extensionPaths = [];
        if (ExtensionDrag) drag = "";
    }

    void UndoExtensionPoint()
    {
        if (extensionPoints.Count <= 1) ClearExtensionStroke();
        else
        {
            extensionPoints.RemoveAt(extensionPoints.Count - 1);
            drag = "";
            RefreshExtension();
        }
    }

    int HalfLane(Vector2 p) => 1 + (int)Math.Floor((Angle(p - centre) + 472.5f) / 45) % 8;
    AlphaAnchor AnchorAt(Vector2 p) =>
        new(Lane(p), HalfLane(p), SensorAt(p).Name, (p - centre).Length / R, extensionShape, extensionTarget);

    void BeginExtension()
    {
        var at = AlphaLocal(down);
        if ((at - centre).Length > R * 1.18f) return;
        if (Playing) Toggle();
        if (!DrawingExtension)
        {
            selected.Clear();
            extensionTime = PlacementSnap(at)?.Time ?? Snap(Time);
        }
        if (extensionTool == AlphaTool.Skin && extensionSkin == "")
        {
            extensionShelf!.ChooseSkin();
            return;
        }
        extensionPoints.Add(AnchorAt(at));
        if (extensionTool == AlphaTool.Noise && noiseBrushMode)
        {
            noiseBrushSensors.Clear();
            noiseBrushSensors.Add(extensionPoints[^1].Sensor);
            drag = "noise-brush";
            return;
        }
        if (extensionTool is AlphaTool.DHold or AlphaTool.Noise) drag = "alpha-hold";
        else if (AlphaStroke.IsPath(extensionTool)) drag = "alpha-point";
        else
        {
            try { FinishExtension(); }
            finally { ClearExtensionStroke(); }
        }
    }

    void EndExtension()
    {
        if (drag is "alpha-end" or "alpha-start") ResizeExtension();
        string gesture = drag;
        drag = "";
        extensionHandle = null;
        if (gesture == "noise-brush")
        {
            try
            {
                if (noiseBrushSensors.Count > 0)
                {
                    string dur = length.Length > 0 ? $"[{length}]" : "";
                    string combined = string.Join("/", noiseBrushSensors.Distinct().Select(s => "X" + s + dur));
                    Put(combined, extensionTime);
                    Msg($"噪域笔刷已放置 {noiseBrushSensors.Distinct().Count()} 个区域");
                }
            }
            finally { ClearExtensionStroke(); }
            return;
        }
        if (gesture == "alpha-hold")
        {
            try { FinishExtension(HoldSpanAt(extensionTime, AlphaLocal(mouse), mouse.X - down.X)); }
            finally { ClearExtensionStroke(); }
            return;
        }
        var p = AlphaLocal(mouse);
        if (gesture == "alpha-point" && (mouse - down).Length > 12 && (p - centre).Length <= R * 1.18f)
            extensionPoints.Add(AnchorAt(p));
        RefreshExtension();
    }

    void PlaceNoiseRingPreset(string zone)
    {
        double when = Snap(Time);
        string dur = length.Length > 0 ? $"[{length}]" : "";
        string combined = string.Join("/", Enumerable.Range(1, 8).Select(i => $"X{zone}{i}{dur}"));
        Put(combined, when);
        Msg($"已放置全圈 {zone}1–{zone}8 噪域");
    }

    void PlaceNoiseSweepPreset()
    {
        double when = Snap(Time);
        double bpm = EditMap.At(when).Bpm;
        string stepBeat = $"{divisor * 4}:1";
        var pat = new AlphaPatternBlock
        {
            StartMs = when, Bpm = bpm, Count = 8, StepBeat = stepBeat, RotateStep = 1,
            TemplateRaw = $"XD1[{stepBeat}]/XE1[{stepBeat}]"
        };
        double firstMs = (double)doc.FirstMilliseconds(doc.Level);
        string updated = body;
        foreach (var (ms, raw) in AlphaCompiler.ExpandPattern(pat))
        {
            var cur = new Codec().Parse(updated, firstMs);
            updated = AlphaEditing.Write(updated, cur, ms, EditStream, raw, isNote: true);
        }
        Commit(updated);
        Msg("已生成 8 步顺时针噪域扫圈");
    }

    string BuildExtension(string duration) =>
        AlphaStroke.Build(extensionTool, extensionPoints, duration,
            HeadFlagsFor(tool).Replace("$", "").Replace("@", ""), ModifiersForPlacement.Path, extensionSkin);

    void FinishExtension((double Start, string? Span)? hold = null)
    {
        if (!DrawingExtension) return;
        double when = hold?.Start ?? extensionTime;
        string raw = BuildExtension(hold?.Span ?? (AlphaStroke.IsPath(extensionTool) ? slideLength : length));
        // 放置前先验证整条路径，失败时保留可以撤点的草稿。
        Codec.ParseNote(raw, 0, when, EditMap.At(when).Beat);
        Put(raw, when);
        ClearExtensionStroke();
    }

    void RefreshExtension()
    {
        if (!DrawingExtension) return;
        bool hold = drag == "alpha-hold";
        (double when, string? span) = hold
            ? HoldSpanAt(extensionTime, AlphaLocal(mouse), mouse.X - down.X)
            : (extensionTime, slideLength);
        var local = AlphaLocal(mouse);
        bool extra = drag is "" or "alpha-point" && (!AlphaStroke.Complete(extensionTool, extensionPoints.Count) ||
            drag == "alpha-point" && (down - mouse).Length > 12) && (local - centre).Length <= R * 1.18f &&
            (down - mouse).Length > 6;
        if (extra) extensionPoints.Add(AnchorAt(local));
        try
        {
            if (!AlphaStroke.Complete(extensionTool, extensionPoints.Count)) { extensionPreview = null; return; }
            string raw = BuildExtension(span ?? length);
            double beat = EditMap.At(when).Beat;
            if (extensionPreview != null && raw == extensionPreview.Raw && Math.Abs(when - extensionPreview.Time) < .001 &&
                Math.Abs(extensionBeat - beat) < .001) return;
            extensionBeat = beat;
            extensionPreview = Codec.ParseNote(raw, 0, when, beat);
            extensionPaths = extensionPreview.Slides.Count == 0 ? [] :
                extensionPreview.Slides[0].Parts is [{ Shape: "w" }] && extensionPreview.Slides[0] is { } wifi
                    ? [new(wifi, -1), new(wifi), new(wifi, 1)] : [new(extensionPreview.Slides[0])];
        }
        catch (FormatException) { extensionPreview = null; }
        finally { if (extra) extensionPoints.RemoveAt(extensionPoints.Count - 1); }
    }

    // 草稿与正式物件使用同一套等待和时长吸附规则。拖动过程只更新草稿。
    void BeginExtensionTrack()
    {
        if (extensionPreview is not { Slides.Count: > 0 } n ||
            !AlphaStroke.Complete(extensionTool, extensionPoints.Count) || Math.Abs(NoteTracks.Y(n) - mouse.Y) > 10) return;
        float head = Math.Abs(Tx(n.Time + n.Slides[0].Delay) - mouse.X);
        float tail = Math.Abs(Tx(n.End) - mouse.X);
        if (Math.Min(head, tail) > 10) return;
        extensionHandle = n;
        drag = head < tail ? "alpha-start" : "alpha-end";
    }

    void ResizeExtension()
    {
        if (extensionHandle is not { } note) return;
        double beat = EditMap.At(note.Time).Beat;
        double delta = Ms(mouse.X) - Ms(down.X);
        string changed = drag == "alpha-start"
            ? SlideTiming.SetDelay(note, 0, SlideTiming.SnapDelay(note.Slides[0], delta, beat, divisor), beat)
            : SlideTiming.ResizeTail(note, 0, delta, beat, divisor);
        var span = AlphaNodes.Read(changed).FirstOrDefault(n => n.Kind == AlphaPart.Duration);
        if (span.Value != null) slideLength = span.Value;
    }

    void DrawExtensionTimeline()
    {
        if (extensionShelf == null || !DrawingExtension) return;
        RefreshExtension();
        if (extensionPreview is not { } n || Tx(n.End) < NoteTracks.Gutter || Tx(n.Time) > timelineW) return;
        DrawTrackNote(new(n, n.End, NoteTracks.Y(n), NoteTracks.LaneHeight), true);
        if (drag is not ("alpha-hold" or "alpha-start" or "alpha-end")) return;
        double span = n.Slides.Count == 0 ? n.Hold : drag == "alpha-start" ? n.Slides[0].Delay : n.Slides[0].Duration;
        float x = Math.Clamp(Tx(drag == "alpha-start" ? n.Time + span : n.End), NoteTracks.Gutter + 103, timelineW - 103);
        float y = NoteTracks.Y(n) + (NoteTracks.Y(n) < 115 ? 29 : -29);
        Box(x - 100, y - 14, 200, 28, ink, .96f, 5);
        Label((drag == "alpha-start" ? "等待    " : "时长    ") + DragDuration(span, EditMap.At(n.Time).Beat), x, y, 16, cyan, true, true);
    }

    void DrawExtension()
    {
        if (drag == "noise-brush")
        {
            var brushPos = AlphaLocal(mouse);
            if ((brushPos - centre).Length <= R * 1.18f)
            {
                string sensor = SensorAt(brushPos).Name;
                if (!noiseBrushSensors.Contains(sensor)) noiseBrushSensors.Add(sensor);
            }
            foreach (var s in noiseBrushSensors)
                if (SlidePathParser.TryReadPosition(s, 0, out var ep, out _))
                    HighlightSensor(SensorAt(OnDisc(Geometry.Pad(ep))), "FF6B8A", .72f);
            return;
        }
        if (ObjectDrag || Playing || popup != null) return;
        var local = AlphaLocal(mouse);
        bool hover = (local - centre).Length <= R * 1.18f && mouse.Y >= NoteTracks.Bottom && mouse.Y < H - 50 && !modal;
        if (hover && tool >= 3 && drag != "alpha-hold") HighlightSensor(SensorAt(local), cyan, .48f);
        if (extensionPreview is { } n)
        {
            foreach (var path in extensionPaths)
                foreach (var bar in path.Bars)
                {
                    var p = OnDisc(bar.Position);
                    var texture = Skin(bar.Wifi < 0 ? "slide" : "wifi_" + bar.Wifi);
                    var icon = Draw(texture, p.X, p.Y, texture.Width * R / 480, texture.Height * R / 480, bright, .78f, bar.Angle);
                    if (bar.Wifi >= 0) icon.Scale = new(-1, 1);
                }
            var head = AlphaPoint(n, n.Touch ? n.Alpha?.touchRadius ?? 0 : 4.8f);
            if (n.IsHold) HoldBody("hold", head, AlphaPoint(n, Math.Max(1.225f, 4.8f - (float)(n.Hold * Speed(n, cfg) / 1000))), R * .22f, .68f);
            else if (n.Noise) HighlightSensor(SensorAt(head), "FF6B8A", .7f);
            else if (n.Touch) DrawTouchIcon(n, head, R * .24f, .85f);
            else Pic("star", head.X, head.Y, R * .22f, 0, .8f);
        }
        for (int index = 0; index < extensionPoints.Count; index++)
        {
            var a = extensionPoints[index];
            if (extensionTool == AlphaTool.Orbit && index % 2 == 1)
            {
                var origin = a.Orbit is "0" or "9" ? centre : OnDisc(Geometry.Axis(a.Half, true), .53806f);
                Ring(origin.X, origin.Y, R * (a.Orbit == "0" ? .38268f : a.Orbit == "9" ? 1 : .46194f), gold, 2, .72f);
                Dot(origin.X, origin.Y, 6, gold);
                continue;
            }
            string pad = extensionTool switch
            {
                AlphaTool.Noise or AlphaTool.Loops => a.Sensor,
                AlphaTool.DHold => a.Half + "d",
                AlphaTool.Code when index > 0 && index < extensionPoints.Count - 1 => a.Control,
                _ => a.Zone(extensionTool == AlphaTool.DSlide, extensionTool == AlphaTool.TouchSlide)
            };
            if (!SlidePathParser.TryReadPosition(pad, 0, out var endpoint, out _)) continue;
            var p = OnDisc(Geometry.Pad(endpoint));
            Dot(p.X, p.Y, 11, ink, .86f);
            Ring(p.X, p.Y, 12, cyan, 2, .94f);
            Label((index + 1).ToString(), p.X, p.Y, 14, bright, true, true);
        }
        if (!hover || drag == "alpha-hold") return;
        var at = AnchorAt(local);
        if (extensionTool is AlphaTool.DTap or AlphaTool.DHold or AlphaTool.DSlide)
        {
            var p = OnDisc(Geometry.Axis(at.Half, true), (PlacementSnap(local)?.Radius ?? R) / R);
            Pic(tool == 1 ? "tap" : tool == 2 ? "hold" : "star", p.X, p.Y, R * .22f, 0, .72f);
        }
        else if (extensionTool == AlphaTool.Radius && at.Sensor != "C")
        {
            var d = OnDisc(Geometry.Key(SensorAt(local).Lane, SensorAt(local).Zone));
            var p = centre + Vector2.Normalize(d - centre) * (at.Radius * R);
            Line(centre, p, 2, cyan, .55f);
            Ring(p.X, p.Y, 12, cyan, 3, .92f);
        }
    }
}
