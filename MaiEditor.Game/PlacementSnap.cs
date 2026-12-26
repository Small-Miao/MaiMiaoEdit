namespace MaiEditor;

public partial class Studio
{
    readonly List<RingSnap> visibleRings = [];
    RingSnap? holdStart;
    Vector2 holdPoint;
    RingSnap? PlacementSnap(Vector2 point)
    {
        if (!cfg.RhythmLines || cfg.RingBrightness <= 0 || full || !ComposeSurface || tool is not (1 or 2) || modal || welcome != null)
            return null;
        return RingSnap.Nearest(visibleRings, (point - centre).Length, Math.Max(8, R * .04f));
    }
    void BeginHold()
    {
        holdPoint = AlphaLocal(down);
        holdStart = PlacementSnap(holdPoint);
        if (holdStart != null && Playing)
            Toggle();
        drag = "hold";
    }
    void FinishHold(float dx)
    {
        var start = holdStart;
        holdStart = null;
        double time = start?.Time ?? Snap(Time);
        var (from, duration) = HoldSpanAt(time, DiscPointer, dx);
        Place(holdPoint, duration, from);
    }

    (double Start, string? Span) HoldSpanAt(double time, Vector2 point, float dx)
    {
        if (tool == 2 && Vector2.Distance(mouse, down) > 5 && PlacementSnap(point) is { } end && Math.Abs(time - end.Time) > .001)
        {
            double from = Math.Min(time, end.Time);
            return (from, SlideTiming.Span(Math.Abs(time - end.Time), EditMap.At(from).Beat, divisor));
        }
        int count = Math.Max(1, (int)Math.Round(dx * zoom / trackWidth / EditMap.At(time).Beat * divisor));
        return (time, dx > 5 ? $"{4 * divisor}:{count}" : null);
    }
    void DrawPlacementSnap()
    {
        if (PlacementSnap(DiscPointer) is not { } hit)
            return;
        bool holding = drag == "hold" && tool == 2;
        int lane = Lane(holding ? holdPoint : DiscPointer);
        var point = KeyAt(lane, "", hit.Radius / R);
        if (holding && holdStart is { } start && start.Time != hit.Time)
        {
            var head = KeyAt(lane, "", start.Radius / R);
            Line(head, point, 4, cyan, .7f);
            Dot(head.X, head.Y, 7, cyan);
        }
        if (tool == 2)
            HoldBody("hold", point, point, R * .21f, .72f);
        else
            Pic("tap", point.X, point.Y, R * .21f, 0, .72f);
        Box(centre.X - 117, NoteTracks.Bottom + 10, 234, 33, ink, .94f, 7);
        Label(Ui.F($"吸附   {lane}     {DragAt(hit.Time)}"), centre.X, NoteTracks.Bottom + 26, 16, cyan, true, true);
    }
}
