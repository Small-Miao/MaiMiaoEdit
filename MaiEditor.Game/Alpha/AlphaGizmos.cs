using System.Globalization;
using MajdataCore;

namespace MaiEditor;

public partial class Studio
{
    enum GizmoKind { None, Rotate, Zoom, Flip, Spawn, Destroy, Shake }

    sealed class ActiveGizmo(AlphaClip clip, GizmoKind kind, Vector2 handle, float initialValue, float initialAux = 0)
    {
        public readonly AlphaClip Clip = clip;
        public readonly GizmoKind Kind = kind;
        public readonly Vector2 Handle = handle;
        public readonly float InitialValue = initialValue;
        public readonly float InitialAux = initialAux;
    }

    ActiveGizmo? activeGizmo;
    ActiveGizmo? draggingGizmo;

    void DrawAlphaGizmos()
    {
        activeGizmo = null;
        if (Playing || page != 3 || !onAlphaSurface || full) return;
        var token = designDrag?.Current ?? designSelection.FirstOrDefault();
        if (token == null) return;
        var clip = designRowsCache.SelectMany(r => r.Clips).FirstOrDefault(c => c.Token == token);
        if (clip == null) return;

        string name = token.Name.ToUpperInvariant();
        var args = AlphaArgument.Parse(token.Raw);
        float ReadFloat(string label, float fallback)
        {
            var arg = args.FirstOrDefault(a => a.Label.Contains(label, StringComparison.Ordinal));
            return arg != null && float.TryParse(arg.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && float.IsFinite(v) ? v : fallback;
        }

        if (name is "ROTATE" or "ANGLE" or "ANGLEV")
        {
            float deg = ReadFloat("角度", 0);
            float rad = (deg - 90f) * MathF.PI / 180f;
            float ringR = R * 1.04f;
            var knob = centre + new Vector2(MathF.Cos(rad), MathF.Sin(rad)) * ringR;
            Ring(centre.X, centre.Y, ringR, cyan, 1.5f, .45f);
            Line(centre, knob, 1.5f, cyan, .75f);
            Dot(knob.X, knob.Y, 12, ink, .94f);
            Ring(knob.X, knob.Y, 11, cyan, 2);
            Label($"{deg:0.#}°", knob.X, knob.Y - 22, 13, cyan, true, true);
            activeGizmo = new(clip, GizmoKind.Rotate, knob, deg);
        }
        else if (name is "ZOOM" or "SIZE" or "SIZEV")
        {
            float sx = name == "ZOOM" ? ReadFloat("倍率", 1f) : ReadFloat("X 倍率", ReadFloat("缩放", 1f));
            float sy = name == "ZOOM" ? sx : ReadFloat("Y 倍率", sx);
            float halfW = Math.Clamp(MathF.Abs(sx), .15f, 2.2f) * R * .72f;
            float halfH = Math.Clamp(MathF.Abs(sy), .15f, 2.2f) * R * .72f;
            var corner = centre + new Vector2(halfW, halfH);
            Box(centre.X - halfW, centre.Y - halfH, halfW * 2, 1.5f, cyan, .65f);
            Box(centre.X - halfW, centre.Y + halfH - 1.5f, halfW * 2, 1.5f, cyan, .65f);
            Box(centre.X - halfW, centre.Y - halfH, 1.5f, halfH * 2, cyan, .65f);
            Box(centre.X + halfW - 1.5f, centre.Y - halfH, 1.5f, halfH * 2, cyan, .65f);
            Dot(corner.X, corner.Y, 11, ink, .94f);
            Ring(corner.X, corner.Y, 10, cyan, 2);
            Label(name == "ZOOM" ? $"{sx:0.##}×" : $"{sx:0.##}×{sy:0.##}", corner.X + 26, corner.Y + 14, 13, cyan, true, true);
            activeGizmo = new(clip, GizmoKind.Zoom, corner, sx, sy);
        }
        else if (name == "FLIP")
        {
            float deg = ReadFloat("角度", 0);
            float rad = deg * MathF.PI / 180f;
            var dir = new Vector2(MathF.Cos(rad), MathF.Sin(rad));
            var a = centre - dir * (R * 1.06f);
            var b = centre + dir * (R * 1.06f);
            Line(a, b, 2f, gold, .78f);
            Dot(b.X, b.Y, 11, ink, .94f);
            Ring(b.X, b.Y, 10, gold, 2);
            Label($"镜像轴 {deg:0.#}°", b.X, b.Y - 20, 13, gold, true, true);
            activeGizmo = new(clip, GizmoKind.Flip, b, deg);
        }
        else if (name is "SPAWN" or "DESTROY")
        {
            bool isSpawn = name == "SPAWN";
            float radius = ReadFloat("半径", isSpawn ? 1.225f : 4.8f);
            float px = Math.Clamp(MathF.Abs(radius) / 4.8f, .06f, 1.35f) * R;
            string col = isSpawn ? cyan : gold;
            Ring(centre.X, centre.Y, px, col, 2f, .72f);
            var knob = centre + new Vector2(px, 0);
            Dot(knob.X, knob.Y, 11, ink, .94f);
            Ring(knob.X, knob.Y, 10, col, 2);
            Label($"{(isSpawn ? "出生" : "终点")} {radius:0.##}", knob.X, knob.Y - 20, 13, col, true, true);
            activeGizmo = new(clip, isSpawn ? GizmoKind.Spawn : GizmoKind.Destroy, knob, radius);
        }
        else if (name == "SHAKE")
        {
            float strength = ReadFloat("强度", .5f);
            float deg = ReadFloat("方向", 0);
            float rad = deg * MathF.PI / 180f;
            float len = Math.Clamp(strength, .1f, 2f) * R * .6f;
            var tip = centre + new Vector2(MathF.Cos(rad), MathF.Sin(rad)) * len;
            Line(centre, tip, 2f, gold, .82f);
            Dot(tip.X, tip.Y, 11, ink, .94f);
            Ring(tip.X, tip.Y, 10, gold, 2);
            Label($"抖动 {strength:0.##} · {deg:0.#}°", tip.X, tip.Y - 20, 13, gold, true, true);
            activeGizmo = new(clip, GizmoKind.Shake, tip, strength, deg);
        }
    }

    bool StartGizmoDrag(Vector2 p)
    {
        if (activeGizmo is not { } g || (p - g.Handle).Length > 24) return false;
        if (Playing) Toggle();
        draggingGizmo = g;
        designDrag = new(g.Clip, false, p, alphaDesk?.PreviewBody ?? body, chart, chart);
        return true;
    }

    string? ApplyGizmoDrag(ActiveGizmo g, Vector2 p)
    {
        string raw = g.Clip.Token.Raw;
        var args = AlphaArgument.Parse(raw);
        Vector2 rel = p - centre;
        if (rel.Length < 2) return null;

        string? ReplaceByLabel(string label, string val)
        {
            var arg = args.FirstOrDefault(a => a.Label.Contains(label, StringComparison.Ordinal));
            return arg?.Replace(raw, val);
        }

        switch (g.Kind)
        {
            case GizmoKind.Rotate:
            {
                double deg = Math.Atan2(rel.Y, rel.X) * 180 / Math.PI + 90;
                if (deg > 180) deg -= 360;
                if (ShiftDown) deg = Math.Round(deg / 15) * 15;
                return ReplaceByLabel("角度", Chart.Number(Math.Round(deg, 1)));
            }
            case GizmoKind.Flip:
            {
                double deg = Math.Atan2(rel.Y, rel.X) * 180 / Math.PI;
                if (ShiftDown) deg = Math.Round(deg / 45) * 45;
                return ReplaceByLabel("角度", Chart.Number(Math.Round(deg, 1)));
            }
            case GizmoKind.Zoom:
            {
                float sx = MathF.Round(Math.Clamp(MathF.Abs(rel.X) / (R * .72f), .1f, 3.5f), 2);
                float sy = MathF.Round(Math.Clamp(MathF.Abs(rel.Y) / (R * .72f), .1f, 3.5f), 2);
                if (g.Clip.Token.Name.Equals("ZOOM", StringComparison.OrdinalIgnoreCase))
                    return ReplaceByLabel("倍率", Chart.Number(MathF.Round((sx + sy) * .5f, 2)));
                var xArg = args.FirstOrDefault(a => a.Label.Contains("X 倍率", StringComparison.Ordinal));
                var yArg = args.FirstOrDefault(a => a.Label.Contains("Y 倍率", StringComparison.Ordinal));
                if (xArg != null && yArg != null)
                {
                    string updated = yArg.Replace(raw, Chart.Number(sy));
                    return xArg.Replace(updated, Chart.Number(sx));
                }
                return ReplaceByLabel("缩放", Chart.Number(MathF.Round((sx + sy) * .5f, 2)));
            }
            case GizmoKind.Spawn or GizmoKind.Destroy:
            {
                float r = MathF.Round(Math.Clamp(rel.Length / R * 4.8f, 0f, 8f) * (rel.X < -R * .2f ? -1f : 1f), 2);
                return ReplaceByLabel("半径", Chart.Number(r));
            }
            case GizmoKind.Shake:
            {
                float strength = MathF.Round(Math.Clamp(rel.Length / (R * .6f), .05f, 3f), 2);
                return ReplaceByLabel("强度", Chart.Number(strength));
            }
            default: return null;
        }
    }
}
