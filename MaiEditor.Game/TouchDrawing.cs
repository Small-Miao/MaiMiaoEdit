namespace MaiEditor;

public partial class Studio
{
    enum SlideMode
    {
        Sensors, Points, Brush
    }
    SlideMode slideMode = SlideMode.Sensors;
    bool PickingZones => extensionShelf == null && slideMode == SlideMode.Sensors && tool == 3 && ComposeSurface && !full && !Playing &&
                         activeNode == null && connection == null && (focus == null || pending.Active);
    const string allowedZone = "97F1B0", blockedZone = "FFA5AD";
    TouchRoute? touchRoute;
    readonly Stack<TouchRoute> priorRoutes = [];
    bool FanComplete => pending.Complete && pending.Segments[^1].Shape == "w";
    bool CanPick(Sensor cell) => !pending.Active ? cell.Zone == "A" : !FanComplete && touchRoute?.At(cell) != null;
    Sensor? HoverZone()
    {
        var point = (DiscPointer - centre) / R;
        float distance = point.Length;
        if (modal || distance > 1.1f)
            return null;
        if (distance > .995f)
            point *= .995f / distance;
        return Sensor.At(new(point.X, point.Y));
    }
    void StartZoneRoute()
    {
        touchRoute = pending.Active && !FanComplete ? new TouchRoute(pending.Last, !pending.Complete && (session == null || insertAt < 0)) : null;
    }
    void PickZone()
    {
        var cell = HoverZone();
        if (cell == null || !CanPick(cell))
            return;
        if (Playing)
            Toggle();
        if (!pending.Active)
        {
            selected.Clear();
            pending.Add(cell.Lane, "auto", Snap(Time));
            StartZoneRoute();
            return;
        }
        if (cell.Zone != "A")
        {
            touchRoute = touchRoute!.Through(cell)!;
            return;
        }
        AppendSegment(touchRoute!.At(cell)!);
        priorRoutes.Push(touchRoute);
        StartZoneRoute();
    }
    void UndoZone()
    {
        if (touchRoute?.Previous is { } previous)
        {
            touchRoute = previous;
            return;
        }
        RemoveSegment();
        if (!priorRoutes.TryPop(out touchRoute))
            StartZoneRoute();
    }
    // 已点击的途经点锁定推荐轨迹。仅悬停时的淡色提示不改变提交结果。
    Segment? ZonePreview(Sensor? hover) => touchRoute?.Preview ?? (hover == null ? null : touchRoute?.At(hover));
    void DrawZoneGuide()
    {
        var hover = HoverZone();
        foreach (var cell in Sensor.All)
        {
            bool valid = CanPick(cell);
            bool picked = (cell.Zone == "A" && pending.Last == cell.Lane) || touchRoute?.Waypoints.Contains(cell) == true;
            string colour = valid ? allowedZone : picked ? "FFE391" : blockedZone;
            HighlightSensor(cell, colour, picked || hover == cell && valid ? 1 : valid ? .76f : .62f, true);
            if (pending.Active)
            {
                var pos = OnDisc(cell.Centre);
                if (cell.Zone == "C")
                    pos.Y -= R * .20f;
                float scale = cell.Zone switch
                {
                    "A" => .14f,
                    "D" => .068f,
                    _ => .092f
                };
                int size = (int)(R * scale);
                Label(cell.Name, pos.X + 1, pos.Y + 1, size, "111917", true, true);
                Label(cell.Name, pos.X, pos.Y, size, valid ? "A1DCB3" : picked ? "F3DA94" : "C39299", true, true);
            }
        }
        if (hover != null && CanPick(hover))
        {
            var at = OnDisc(hover.Centre);
            Ring(at.X, at.Y, R * .106f, bright, 24);
        }
        if (!pending.Active || FanComplete)
            return;
        var preview = ZonePreview(hover);
        if (preview != null)
        {
            DrawSegment(preview, touchRoute?.Preview == null ? .43f : .85f);
            var end = KeyAt(preview.To);
            Ring(end.X, end.Y, 18, cyan, 26);
        }
    }
    void ZoneTools()
    {
        Dot(25 + shiftX, 332 + shiftY, 6, allowedZone);
        Label(Ui.Tr("可选"), 39, 332, 15, allowedZone);
        Dot(115 + shiftX, 332 + shiftY, 6, blockedZone);
        Label(Ui.Tr("不可选"), 129, 332, 15, blockedZone);
        Dot(235 + shiftX, 332 + shiftY, 6, gold);
        Label(Ui.Tr("已选"), 249, 332, 15, gold);
        var hover = HoverZone();
        var preview = ZonePreview(hover);
        string hint = !pending.Active ? Ui.Tr("点击外圈 A 区确定起点") :
            FanComplete ? Ui.Tr("扇形已就绪，按 Enter 完成") :
            preview != null ? Ui.F($"预览    {preview.From}{SlideDraft.Token(preview)}    →    A{preview.To}") :
            pending.Complete ? Ui.F($"已绘制 {pending.Segments.Count} 段，可从 A{pending.Last} 续画") : Ui.Tr("点途经区改变轨迹，点 A 区定终点");
        Label(hint, 18, 364, 16, bright, true, false, 322);
        var waypoints = touchRoute?.Waypoints;
        string path = waypoints?.Count > 0 ? $"A{pending.Last}  →  " + string.Join("  →  ", waypoints.Select(s => s.Name)) :
            Ui.Tr("Backspace 回退    ·    Esc 取消");
        Label(path, 18, 397, 15, muted, false, false, 322);
    }
}
