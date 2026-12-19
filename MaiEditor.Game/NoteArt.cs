using osu.Framework.Graphics.Primitives;
namespace MaiEditor;

public partial class Studio
{
    // 轮廓跟随原物件的出场与淡出，只有被删除物件的内部贴图变淡。
    readonly record struct NoteHighlight(string? Edge, bool Removed = false)
    {
        public float Fill => Removed ? .30f : 1;
    }

    readonly Dictionary<string, Texture[]> holdSlices = [];
    partial void ChangeEdge(string name, Vector2 position, float width, float angle, float opacity, bool mirror, string colour);
    partial void HoldEdge(string name, Vector2 mid, Vector2 dir, float body, float unit, float angle, float opacity, string colour);

    void HoldBody(string name, Vector2 head, Vector2 tail, float width, float alpha, NoteHighlight highlight = default)
    {
        var texture = Skin(name);
        if (!holdSlices.TryGetValue(name, out var parts))
        {
            Texture Slice(float y, float height) => texture.Crop(new RectangleF(0, y, texture.Width, height), Axes.None);
            parts = holdSlices[name] = [Slice(0, 58), Slice(58, texture.Height - 116), Slice(texture.Height - 58, 58)];
        }
        float unit = width / 122;
        float cap = 58 * unit;
        float body = (head - tail).Length + 24 * unit;
        var mid = (head + tail) / 2;
        var dir = (head - centre).Normalized();
        float angle = Angle(dir) + 90;
        if (highlight.Edge is { } edge) HoldEdge(name, mid, dir, body, unit, angle, alpha, edge);
        alpha *= highlight.Fill;
        for (int i = 0; i < 3; i++)
        {
            var point = mid + dir * ((1 - i) * (body + cap) / 2);
            Draw(parts[i], point.X, point.Y, texture.Width * unit, i == 1 ? body + .45f : cap, bright, alpha, angle);
        }
    }

    void DrawTouch(Chart map, Note n, Vector2 point, double now, double wait, NoteHighlight highlight)
    {
        float opacity = (float)Math.Clamp((now - n.Time + wait) / (.2 * wait), 0, 1);
        float gap = (float)(.226 + Math.Clamp(.42 - Math.Exp(4 * (now - n.Time) / wait - .85), 0, .4)) * R / 4.8f;
        string variant = n.Each && !n.IsHold ? "_each" : "";
        float scale = R / 480;
        void DrawPart(string name, Vector2 pos, float angle = 0)
        {
            var width = scale * Skin(name).Width;
            if (highlight.Edge is { } edge) ChangeEdge(name, pos, width, angle, opacity, false, edge);
            Pic(name, pos.X, pos.Y, width, angle, opacity * highlight.Fill);
        }
        if (n.IsHold && n.Time - now < wait * .8)
        {
            int frame = (int)(96 * Math.Clamp((now - n.Time) / Math.Max(1, n.Hold), 0, 1));
            var border = Skin("touchhold_border");
            if (frame > 0)
                border = Paint("touch-progress" + frame, border.Width, border.Height, g =>
                {
#if ANDROID
                    g.Progress(Path.Combine(AssetRoot, "Skin", "touchhold_border.png"), frame);
#else
                    using var src = D.Image.FromFile(Path.Combine(AssetRoot, "Skin", "touchhold_border.png"));
                    using var mask = new D.Drawing2D.GraphicsPath();
                    mask.AddPie(-src.Width / 2, -src.Height / 2, 2 * src.Width, 2 * src.Height, -90, 360 * frame / 96f);
                    g.SetClip(mask);
                    g.DrawImageUnscaled(src, 0, 0);
#endif
                });
            if (frame > 0)
                Draw(border, point.X, point.Y, border.Width * scale, border.Height * scale, bright, opacity * highlight.Fill);
        }
        if (!n.IsHold)
        {
            int count = map.Notes.Count(x => x.Zone == n.Zone && x.Lane == n.Lane && x.Time >= n.Time && x.Time - now <= wait);
            if (count > 1)
                DrawPart("touch_border_" + Math.Min(count, 3) + variant, point);
        }
        DrawPart("touch_point" + variant, point);
        for (int k = 0; k < 4; k++)
        {
            int degrees = 90 * k + (n.IsHold ? 45 : 0);
            var v = Geometry.Polar(degrees * Math.PI / 180, gap);
            DrawPart(n.IsHold ? "touchhold_" + k : "touch" + variant, point + new Vector2(v.X, v.Y), 180 + degrees);
        }
        if (!n.IsHold && now - n.Time > -20)
            DrawPart("touch_just", point);
    }
}
