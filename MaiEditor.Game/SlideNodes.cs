namespace MaiEditor;

public partial class Studio
{
    readonly List<(Vector2 Position, SlideNode Node)> nodeHits = [];
    SlideNode? activeNode;
    Note? nodeOwner;
    // 控制点的位置以当前段的起始键为基准，左右镜像的弯道成对排列。
    static readonly (string Shape, float Angle, float Radius)[] bends = [
        ("-",0,.56f),(">",37,.56f),("qq",74,.56f),("q",111,.56f),("z",148,.56f),
        ("w",180,.56f),("s",-148,.56f),("p",-111,.56f),("pp",-74,.56f),("<",-37,.56f),
        ("^",0,.25f),("v",120,.25f),("V",-120,.25f)];
    Vector2 BendPoint(int from, float angle, float radius) => OnDisc(Geometry.Polar(((from - .5) * 45 + angle) * Math.PI / 180, radius));
    string? BendAt(int from, Vector2 point)
    {
        foreach (var bend in bends)
            if (Vector2.Distance(BendPoint(from, bend.Angle, bend.Radius), point) < Math.Max(21, R * .105f))
                return bend.Shape;
        return null;
    }
    void DrawBends(int from, string current)
    {
        var hover = BendAt(from, DiscPointer);
        foreach (var b in bends)
        {
            var point = BendPoint(from, b.Angle, b.Radius);
            bool hot = b.Shape == hover, selected = b.Shape == current;
            float radius = Math.Clamp(.075f * R, 13, 19);
            Dot(point.X, point.Y, radius + 2, hot ? bright : selected ? gold : cyan);
            Dot(point.X, point.Y, radius, hot ? cyan : ink);
            Label(b.Shape, point.X, point.Y, 15, hot ? ink : selected ? gold : bright, true, true);
        }
    }
    void DrawNodes()
    {
        nodeHits.Clear();
        var owner = session?.Current ?? focus;
        if (nodeOwner != owner)
        {
            activeNode = null;
            nodeOwner = owner;
        }
        if (full || !ComposeSurface || Playing || tool is not (0 or 3) || splitting || connection != null)
            return;
        if (pending.Active)
        {
            if (slideMode == SlideMode.Points)
                DrawBends(pending.Last, routes[route]);
            return;
        }
        if (owner is not { } n || selected.Count != 1 || n.Slides.Count == 0 || Codec.Extended(n.Raw))
            return;
        if (activeNode is { } editing)
        {
            var part = n.Slides[editing.Branch].Parts[editing.Part];
            string? shape = editing.Kind == NodeKind.Curve ? BendAt(part.From, DiscPointer) : null;
            if (shape != null || editing.Kind != NodeKind.Curve && Vector2.Distance(centre, DiscPointer) > .7f * R)
            {
                try
                {
                    var raw = Codec.EditNode(n, editing, Lane(DiscPointer), shape);
                    var next = Codec.ParseNote(raw, 0, n.Time, 500);
                    foreach (var segment in next.Slides[editing.Branch].Parts)
                        DrawSegment(segment with
                        {
                            Duration = 1
                        }, .88f);
                }
                catch (FormatException)
                {
                    var point = KeyAt(Lane(DiscPointer));
                    Ring(point.X, point.Y, 30, blockedZone, 28);
                }
            }
            if (editing.Kind == NodeKind.Curve)
                DrawBends(part.From, part.Shape);
            else
            {
                var p = KeyAt(Lane(DiscPointer));
                Ring(p.X, p.Y, 24, gold, 28);
            }
            return;
        }
        void Handle(Vector2 point, string text, SlideNode id, bool curve = false)
        {
            nodeHits.Add((point, id));
            Dot(point.X, point.Y, 16, Vector2.Distance(DiscPointer, point) < 21 ? bright : curve ? gold : cyan);
            Dot(point.X, point.Y, 14, ink);
            Label(text, point.X, point.Y, 14, curve ? gold : cyan, true, true);
        }
        Handle(KeyAt(n.Lane), "S", new(session?.Branch ?? 0, 0, NodeKind.Start));
        for (int b = 0; b < n.Slides.Count; b++)
        {
            if (session != null && session.Branch != b)
                continue;
            var parts = n.Slides[b].Parts;
            for (int i = 0; i < parts.Count; i++)
            {
                var s = parts[i];
                var path = DraftPath(s with
                {
                    Duration = 1
                });
                var position = OnDisc(path.Point(.47));
                if (nodeHits.Any(h => Vector2.Distance(h.Position, position) < 34))
                    position = OnDisc(path.Point(.68));
                Handle(position, s.Shape, new(b, i, NodeKind.Curve), true);
                if (s.Via != 0)
                    Handle(KeyAt(s.Via), "V", new(b, i, NodeKind.Turn));
                var end = KeyAt(s.To);
                if (nodeHits.Any(h => Vector2.Distance(h.Position, end) < 32))
                    end = KeyAt(s.To, "", .84f);
                Handle(end, (i + 1).ToString(), new(b, i, NodeKind.End));
            }
        }
    }
    void ApplyNode()
    {
        if (activeNode is not { } id || nodeOwner == null || nodeOwner != (session?.Current ?? focus))
            return;
        var n = nodeOwner;
        var part = n.Slides[id.Branch].Parts[id.Part];
        var bend = BendAt(part.From, DiscPointer);
        activeNode = null;
        if (id.Kind == NodeKind.Curve ? bend == null : Vector2.Distance(centre, DiscPointer) < .7f * R)
            return;
        if (session != null)
            session.EditNode(id, Lane(DiscPointer), bend);
        else
            ReplaceOne(n, Codec.EditNode(n, id, Lane(DiscPointer), bend));
    }
    bool SelectNode()
    {
        if (activeNode != null)
        {
            Safe(ApplyNode);
            return true;
        }
        foreach (var (point, id) in nodeHits)
        {
            if (Vector2.Distance(point, DiscPointer) > 20)
                continue;
            if (session != null && id.Kind != NodeKind.Start)
                SelectPart(id.Branch, id.Part);
            activeNode = id;
            drag = "node";
            return true;
        }
        return false;
    }
    Geometry DraftPath(Segment s)
    {
        if (!draftPaths.TryGetValue(s, out var g))
            draftPaths[s] = g = new Geometry(new Slide(0, [s], false, false));
        return g;
    }
    void DrawSegment(Segment s, float alpha)
    {
        foreach (var b in DraftPath(s).Bars)
        {
            var p = OnDisc(b.Position);
            var texture = Skin(b.Wifi < 0 ? "slide" : "wifi_" + b.Wifi);
            var icon = Draw(texture, p.X, p.Y, texture.Width * R / 480, texture.Height * R / 480, bright, alpha, b.Angle);
            if (b.Wifi >= 0)
                icon.Scale = new(-1, 1);
        }
    }
}
