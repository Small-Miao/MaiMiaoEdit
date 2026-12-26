namespace MaiEditor;

public partial class Studio
{
    readonly SlideDraft pending = new();
    Note? converting;
    readonly Dictionary<Segment, Geometry> draftPaths = [];
    void AppendSegment(Segment s)
    {
        if (s.Via != 0)
            pending.Add(s.Via, "V", pending.Time);
        pending.Add(s.To, s.Shape, pending.Time);
    }
    void RemoveSegment()
    {
        pending.Undo();
        if (pending.Via != 0)
            pending.Undo();
    }
    void FinishSlide()
    {
        if (!pending.Active)
            return;
        if (slideMode == SlideMode.Sensors && touchRoute?.Preview is { } preview)
        {
            AppendSegment(preview);
            priorRoutes.Push(touchRoute);
            StartZoneRoute();
        }
        if (!pending.Complete)
        {
            CancelDrawing();
            return;
        }
        if (session != null)
        {
            CommitInsert();
            return;
        }
        string raw = pending.Build(HeadFlagsFor(3), slideLength) + ModifiersForPlacement.Path;
        if (converting is { } source)
        {
            ReplaceOne(source, raw);
            tool = 0;
        }
        else
        {
            Put(raw, pending.Time);
            if (slideMode == SlideMode.Sensors)
                selected.Clear();
        }
        // 单机提交会立即重载，房间要等回执。成功发送后立刻收起草稿，否则绘制状态会阻止套用回执。
        // 验证或发送抛错时保留原草稿，方便调整后重试。
        pending.Clear();
        ResetDrawing();
    }
    void DrawDraft()
    {
        if (!pending.Active || tool != 3 || full || !ComposeSurface)
            return;
        void AnchorPoint(int lane, string label)
        {
            var point = KeyAt(lane);
            Dot(point.X, point.Y, 16, ink);
            Ring(point.X, point.Y, 17, cyan, 34);
            Label(label, point.X, point.Y, 13, bright, true, true);
        }
        foreach (var s in pending.Segments)
            DrawSegment(s, PickingZones ? .78f : .9f);
        if (slideMode == SlideMode.Points && Vector2.Distance(DiscPointer, centre) < R * 1.18f && Vector2.Distance(DiscPointer, centre) > R * .26f)
        {
            int next = Lane(DiscPointer);
            try
            {
                string shape = BendAt(pending.Last, DiscPointer) ?? routes[route];
                if ((DiscPointer - centre).Length < .74f * R)
                    next = (pending.Last + 3) % 8 + 1;
                DrawSegment(pending.Next(next, shape), .48f);
            }
            catch (FormatException) { Line(KeyAt(pending.Via == 0 ? pending.Last : pending.Via), KeyAt(next), 2, muted); }
        }
        AnchorPoint(pending.Start, "S");
        for (int i = 0; i < pending.Segments.Count; i++)
        {
            var s = pending.Segments[i];
            if (s.Via != 0)
                AnchorPoint(s.Via, "V");
            AnchorPoint(s.To, (i + 1).ToString());
        }
        if (pending.Via != 0)
            AnchorPoint(pending.Via, "V");
        Box(centre.X - 211, H - 99, 422, 36, ink, .94f, 8);
        Label(slideMode == SlideMode.Sensors ? Ui.Tr("点 A 区定终点    右键 / Enter 完成    Backspace 回退") : brushMode ? Ui.Tr("从终点续画     右键 / Enter 完成     Esc 取消") : Ui.Tr("左键加点     Backspace 撤回     右键 / Enter 完成"), centre.X, H - 81, 14, cyan, true, true);
    }
}
