using MajdataEdit;

namespace MaiEditor;

public partial class Studio
{
    readonly Dictionary<SubtitleChange, AlphaClip> captionClips = [];
    readonly List<(AlphaClip Clip, Vector2 Min, Vector2 Max)> captionHits = [];
    AlphaClip[] moveClips = [];
    (AlphaClip Clip, Vector2 Anchor)? movePivot;

    void CaptionBounds(AlphaClip clip, Vector2 min, Vector2 max)
    {
        min = Vector2.ComponentMax(captionLayer.Position, min - new Vector2(6));
        max = Vector2.ComponentMin(captionLayer.Position + captionLayer.Size, max + new Vector2(6));
        var size = max - min;
        if (size.X < 1 || size.Y < 1) return;
        captionHits.Add((clip, min, max));
        bool active = designSelection.Contains(clip.Token) || designDrag?.Current == clip.Token;
        if (!active && (modal || !Over(min.X, min.Y, size.X, size.Y))) return;
        Box(min.X, min.Y, size.X, size.Y, cyan, .07f, 3);
        Box(min.X, min.Y, size.X, 1.5f, cyan, .78f);
        Box(min.X, max.Y - 1.5f, size.X, 1.5f, cyan, .78f);
        Box(min.X, min.Y, 1.5f, size.Y, cyan, .78f);
        Box(max.X - 1.5f, min.Y, 1.5f, size.Y, cyan, .78f);
        foreach (float x in new[] { min.X, max.X })
            foreach (float y in new[] { min.Y, max.Y }) Dot(x, y, 3, cyan);
    }

    void DrawMoveHandle()
    {
        if (Playing || MotionMode) return;
        var clip = moveClips.FirstOrDefault(c => designSelection.Contains(c.Token) || c.Token == designDrag?.Current);
        if (clip == null || AlphaCoordinate.Read(clip.Token) is not { Move: true } coord) return;
        if (designDrag is { Coordinate.Move:true, LastPlacement:{} placement } drag &&
            AlphaCoordinate.Read(drag.Clip.Token with { Raw=placement }) is { } immediate)
            coord = immediate;
        var target = centre + new Vector2((float)coord.X, -(float)coord.Y) * backgroundArea.Size;
        var p = Vector2.ComponentMax(backgroundArea.Position + new Vector2(20),
            Vector2.ComponentMin(backgroundArea.Position + backgroundArea.Size - new Vector2(20), target));
        movePivot = (clip, p);
        if ((p - centre).Length > 15) Line(centre, p, 1.5f, cyan, .65f);
        Dot(p.X, p.Y, 17, ink, .92f);
        Ring(p.X, p.Y, 16, cyan, 2);
        Box(p.X - 9, p.Y - 1, 18, 2, cyan);
        Box(p.X - 1, p.Y - 9, 2, 18, cyan);
    }

    bool StartCoordinateDrag(Vector2 p)
    {
        if (page != 3 || !onAlphaSurface || full || p.X < 240 || p.X >= W - 360 || p.Y < NoteTracks.Bottom || p.Y >= H - 50)
            return false;
        var hit = movePivot is { } pivot && (p - pivot.Anchor).Length < 23 ? pivot.Clip :
            captionHits.LastOrDefault(h => p.X >= h.Min.X && p.X <= h.Max.X && p.Y >= h.Min.Y && p.Y <= h.Max.Y &&
                (alphaDesk == null || alphaDesk.Matches(h.Clip))).Clip;
        if (hit == null || AlphaCoordinate.Read(hit.Token) is not { } at) return false;
        if (Playing) Toggle();
        if (ShiftDown) { InspectDesign(hit.Token, true); return true; }
        designDrag = new(hit, false, p, alphaDesk?.PreviewBody ?? body, chart, chart) { Coordinate = at };
        return true;
    }

    string Translate(AlphaCoordinate coord, Vector2 delta)
    {
        var area = backgroundArea.Size;
        double bias = coord.Center ? .5 : 0;
        double x = coord.X + delta.X / area.X;
        double y = coord.Y + (coord.Move ? -1 : 1) * delta.Y / area.Y;
        double Align(double value, float size)
        {
            double center = .5 - bias;
            if (Math.Abs(value - center) * size < 5) return center;
            return coord.Move ? Math.Clamp(value, -1, 1) : Math.Clamp(value, -bias, 1 - bias);
        }
        return coord.At(Align(x, area.X), Align(y, area.Y));
    }
}
