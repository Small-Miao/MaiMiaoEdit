#if WEB
using RectangleF = System.Drawing.RectangleF;
#else
using osu.Framework.Graphics.Primitives;
#endif
namespace MaiEditor;

public partial class Studio
{
    // 轮廓跟随原物件的出场与淡出，只有被删除物件的内部贴图变淡。
    readonly record struct NoteHighlight(string? Edge, bool Removed = false)
    {
        public float Fill => Removed ? .30f : 1;
    }

    static string SkinVariant(bool isBreak, bool each, bool mine) => mine
        ? isBreak ? "_break_mine" : "_mine"
        : isBreak ? "_break" : each ? "_each" : "";

    readonly Dictionary<string, Texture[]> holdSlices = [];
    partial void ChangeEdge(string name, Vector2 position, float width, float angle, float opacity, bool mirror, string colour);
    partial void HoldEdge(string name, Vector2 mid, Vector2 dir, float body, float unit, float angle, float opacity, string colour);

    void HoldBody(string name, Vector2 head, Vector2 tail, float width, float alpha, NoteHighlight highlight = default, string? skin = null, Vector2? facing = null)
    {
        var custom = LocalImage(skin);
        var texture = custom ?? Skin(name);
        string sliceKey = custom == null ? SkinPath(name) : "alpha:" + skin;
        if (!holdSlices.TryGetValue(sliceKey, out var parts))
        {
            Texture Slice(float y, float height) => texture.Crop(new RectangleF(0, y, texture.Width, height), Axes.None);
            float edgeHeight = Math.Min(58 * texture.Width / 122f, texture.Height * .48f);
            parts = holdSlices[sliceKey] = [Slice(0, edgeHeight), Slice(edgeHeight, texture.Height - 2 * edgeHeight),
                Slice(texture.Height - edgeHeight, edgeHeight)];
        }
        float unit = width / 122;
        float cap = 58 * unit;
        float body = (head - tail).Length + 24 * unit;
        var mid = (head + tail) / 2;
        var dir = head - tail;
        if (dir.LengthSquared < .001f) dir = facing ?? head - centre;
        dir = dir.LengthSquared < .001f ? -Vector2.UnitY : dir.Normalized();
        float angle = Angle(dir) + 90;
        if (highlight.Edge is { } edge) HoldEdge(name, mid, dir, body, unit, angle, alpha, edge);
        alpha *= highlight.Fill;
        for (int i = 0; i < 3; i++)
        {
            var point = mid + dir * ((1 - i) * (body + cap) / 2);
            Draw(parts[i], point.X, point.Y, width, i == 1 ? body + .45f : cap, bright, alpha, angle);
        }
    }

    void DrawTouch(Chart map, Note n, Vector2 point, double now, double wait, NoteHighlight highlight, float? progress = null)
    {
        double phase = progress ?? ((now - n.Time) / wait + 1);
        float opacity = (float)Math.Clamp(phase / .2, 0, 1);
        float gap = (float)(.226 + Math.Clamp(.42 - Math.Exp(4 * (phase - 1) - .85), 0, .4)) * R / 4.8f;
        int count = n.IsHold ? 1 : map.Notes.Count(x => x.Zone == n.Zone && x.Lane == n.Lane && x.Time >= n.Time && x.Time - now <= wait);
        float elapsed = (float)Math.Clamp((now - n.Time) / Math.Max(1, n.Hold), 0, 1);
        TouchParts(n, point, n.IsHold, n.Each, map.Alpha == null && n.Mine, gap, opacity, highlight, elapsed,
            count, PreviewIndicatorsVisible && cfg.Markers && !n.IsHold && now - n.Time > -20);
    }

    void TouchParts(Note n, Vector2 point, bool hold, bool each, bool mineArt, float gap, float opacity,
        NoteHighlight highlight, float elapsed, int count = 1, bool just = false)
    {
        bool isBreak = n.Flags.Contains('b') && (!n.Mine || mineArt);
        float scale = R / 480;
        void DrawPart(string name, Vector2 pos, float angle = 0, bool petal = false)
        {
            var width = scale * Skin(name).Width;
            if (highlight.Edge is { } edge) ChangeEdge(name, pos, width, angle, opacity, false, edge);
            Pic(name, pos.X, pos.Y, width, angle, opacity * highlight.Fill,
                custom: petal ? LocalImage(n.Alpha?.noteSkin) : null);
        }
        if (hold && elapsed > 0)
        {
            // ViewX 的普通 Mine 没有独立进度贴图，沿用同形状的边框。
            string borderName = isBreak ? mineArt ? "touchhold_break_mine" : "touchhold_break_border" : "touchhold_border";
            var border = Skin(borderName);
            var mask = (AlphaSprite)Draw(border, point.X, point.Y, border.Width * scale, border.Height * scale,
                bright, opacity * highlight.Fill);
            mask.TouchProgress(elapsed);
        }
        if (!hold && count > 1)
        {
            string name = "touch" + SkinVariant(isBreak, false, mineArt) + "_border_" + Math.Min(count, 3);
            DrawPart(each && !n.Mine && !isBreak ? name + "_each" : name, point);
        }
        foreach (var piece in TouchPieces(hold, each && !n.Mine, isBreak, mineArt))
            DrawPart(piece.Name, point + piece.Direction * gap, piece.Angle, piece.Direction != Vector2.Zero);
        if (just) DrawPart("touch_just", point);
    }
}
