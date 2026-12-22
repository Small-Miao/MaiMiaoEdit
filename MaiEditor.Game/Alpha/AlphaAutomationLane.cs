using MajdataCore;

namespace MaiEditor;

public partial class Studio
{
    static readonly string[] automationChannels = ["SV", "HS", "ALPHA", "ALPHAV", "SIZE", "SIZEV", "ANGLE", "ANGLEV"];
    int automationChannel;

    string ActiveAutomationName => automationChannels[automationChannel % automationChannels.Length];

    void DrawAutomationLane()
    {
        if (!showAutomationLane) return;
        float top = NoteTracks.Top + (designRows - 2) * designHeight;
        float height = designHeight * 2f;
        float bottom = top + height;
        Box(0, top, trackGutter, height, EditorTheme.Base, 1f);
        Box(trackGutter, top, trackWidth, height, EditorTheme.Input, 1f);
        Box(trackGutter, top, 1, height, muted, .22f);
        Box(0, top, timelineW, 1.5f, cyan, .75f);
        Box(1, top + 4, 3, height - 8, gold, 1);

        string channel = ActiveAutomationName;
        Label("曲线  " + channel, 10, top + 14, 13, gold, true, false, trackGutter - 16);
        Label("点击切换 ›", 10, top + 31, 12, muted, false, false, trackGutter - 16);
        Hit(0, top, trackGutter, height, () =>
        {
            ShowPopup("选择自动化曲线通道", automationChannels.Select((name, idx) =>
                new Option(name + "  ·  " + AlphaWorkbench.NameOf(name), () => automationChannel = idx,
                    idx == automationChannel ? "当前" : "")), mouse);
        });

        var (minVal, maxVal, baseline) = channel switch
        {
            "SV" or "HS" => (-2f, 4f, 1f),
            "ALPHA" or "ALPHAV" => (0f, 1f, 1f),
            "SIZE" or "SIZEV" => (0f, 3f, 1f),
            _ => (-180f, 180f, 0f)
        };

        float PlotY(float val) => bottom - 6 - Math.Clamp((val - minVal) / (maxVal - minVal), 0f, 1f) * (height - 12);
        float baseY = PlotY(baseline);
        Box(trackGutter, baseY, trackWidth, 1, muted, .28f);
        if (minVal < 0 && maxVal > 0 && baseline != 0)
            Box(trackGutter, PlotY(0), trackWidth, 1, EditorTheme.Danger, .25f);

        // 收集该通道的全部节点并绘制折线与可点击关键帧圆点。
        int streamFilter = designStreamFilter >= 0 ? designStreamFilter : 0;
        var points = ReadAutomationPoints(channel, streamFilter);
        Vector2? prev = null;
        float prevVal = baseline;
        foreach (var pt in points)
        {
            float px = Tx(pt.TimeMs);
            float py = PlotY(pt.Value);
            if (prev is { } last && px >= trackGutter && last.X <= timelineW)
            {
                if (pt.HasPrevCurve && pt.PrevCurve != null)
                {
                    int steps = 16;
                    var a = last;
                    for (int s = 1; s <= steps; s++)
                    {
                        double frac = (double)s / steps;
                        float cx = a.X + (px - a.X) * (float)frac;
                        float cv = pt.PrevCurve.Evaluate(pt.PrevCurve.duration * frac);
                        var b = new Vector2(Math.Clamp(cx, trackGutter, timelineW), PlotY(cv));
                        Line(a, b, 2f, gold, .9f);
                        a = b;
                    }
                }
                else
                {
                    // 阶跃保持直到下一个节点。
                    float midX = Math.Clamp(px, trackGutter, timelineW);
                    float startX = Math.Clamp(last.X, trackGutter, timelineW);
                    if (midX > startX) Line(new(startX, last.Y), new(midX, last.Y), 1.8f, cyan, .8f);
                    if (px >= trackGutter && px <= timelineW) Line(new(px, last.Y), new(px, py), 1.5f, cyan, .5f);
                }
            }
            if (px >= trackGutter && px <= timelineW)
            {
                Dot(px, py, 5, ink, .95f);
                Ring(px, py, 5, gold, 1.8f);
                var tokenRef = pt.Token;
                Hit(px - 8, py - 8, 16, 16, () =>
                {
                    if (tokenRef != null) ShowAlpha(token: tokenRef, inDesign: true);
                });
            }
            prev = new(px, py);
            prevVal = pt.Value;
        }
        if (prev is { } tail && tail.X < timelineW)
        {
            float startX = Math.Clamp(tail.X, trackGutter, timelineW);
            Line(new(startX, tail.Y), new(timelineW, tail.Y), 1.5f, cyan, .55f);
        }

        // 点击曲线轨空白处可直接在该拍点与纵坐标值插入新关键帧。
        Hit(trackGutter, top, trackWidth, height, () =>
        {
            double at = Snap(Ms(mouse.X));
            float norm = 1f - Math.Clamp((mouse.Y - (top + 6)) / (height - 12), 0f, 1f);
            float val = MathF.Round(minVal + norm * (maxVal - minVal), channel is "ANGLE" or "ANGLEV" ? 0 : 2);
            string raw = $"<{channel}*{Chart.Number(val)}>";
            string next = AlphaEditing.Write(body, chart, at, streamFilter, raw);
            Commit(next);
            Msg($"已添加 {channel} 关键帧：{Chart.Number(val)} @ {Stamp(at)}");
        });
    }

    readonly record struct AutoNode(double TimeMs, float Value, AlphaToken? Token, bool HasPrevCurve, NoteValueTransition? PrevCurve);

    List<AutoNode> ReadAutomationPoints(string channel, int stream)
    {
        List<AutoNode> list = [];
        if (chart.Alpha == null) return list;
        var tokens = chart.Alpha.Tokens
            .Where(t => t.Stream == stream && t.Name.Equals(channel, StringComparison.OrdinalIgnoreCase))
            .OrderBy(t => t.Time).ThenBy(t => t.Position);
        NoteValueTransition? pendingCurve = null;
        foreach (var t in tokens)
        {
            string inner = t.Raw[(t.Raw.IndexOf('*') + 1)..^1].Trim();
            if (inner.Contains('=')) continue;
            var args = AlphaArgument.Parse(t.Raw);
            if (args.Count >= 4 && args.Any(a => a.Label == "缓动") &&
                AlphaCommandGrammar.TryFind(channel, out var cmd) && cmd?.scalar != null &&
                NoteValueTransition.TryParse(inner, (float)AlphaEditing.EventBpm(chart, t), cmd.scalar, out var tr) && tr != null)
            {
                list.Add(new(t.Time, tr.from, t, false, null));
                list.Add(new(t.Time + tr.duration * 1000d, tr.to, t, true, tr));
                pendingCurve = null;
            }
            else if (float.TryParse(inner.Trim('(', ')'), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float v) && float.IsFinite(v))
            {
                list.Add(new(t.Time, v, t, pendingCurve != null, pendingCurve));
                pendingCurve = null;
            }
        }
        return list;
    }
}
