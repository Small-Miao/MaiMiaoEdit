using System.Numerics;

namespace MaiEditor;

public sealed record EquivalenceReport(bool Passed, List<string> Differences, int CheckedNotes, int CheckedEvents)
{
    public string Summary => Passed
        ? $"等价校验通过（{CheckedNotes} 物件 · {CheckedEvents} 事件）"
        : $"发现 {Differences.Count} 处语义偏差：{Differences[0]}";
}

// 合并叠加流或编译伴随工程后的确定性语义等价门禁。
// 回读标准文本后，按物件身份、入画时刻、关键帧位置与样式、全局事件逐项比对。
public static class EquivalenceVerifier
{
    public static EquivalenceReport Verify(Chart before, Chart after, float rate = 7.5f, float touch = 7.5f)
    {
        List<string> diffs = [];
        if (after.Errors.Count > 0)
        {
            diffs.Add("编译结果存在语法错误：" + after.Errors[0].Message);
            return new(false, diffs, 0, 0);
        }

        if (before.Notes.Count != after.Notes.Count)
        {
            diffs.Add($"物件总数不一致：原 {before.Notes.Count}，新 {after.Notes.Count}");
            return new(false, diffs, Math.Min(before.Notes.Count, after.Notes.Count), 0);
        }

        var oldNotes = OrderNotes(before.Notes);
        var newNotes = OrderNotes(after.Notes);
        var oldPlay = before.Alpha != null ? new AlphaPlayback(before, rate, touch) : null;
        var newPlay = after.Alpha != null ? new AlphaPlayback(after, rate, touch) : null;

        int stride = oldNotes.Length > 6000 ? Math.Max(1, oldNotes.Length / 3000) : 1;
        int checkedNotes = 0;

        for (int i = 0; i < oldNotes.Length; i++)
        {
            var a = oldNotes[i];
            var b = newNotes[i];
            checkedNotes++;
            if (Math.Abs(a.Time - b.Time) > .08)
            {
                diffs.Add($"第 {i + 1} 颗物件时间偏差：{a.Time:0.###}ms -> {b.Time:0.###}ms ({a.Raw})");
                if (diffs.Count >= 8) break;
                continue;
            }
            if (Math.Abs(a.End - b.End) > .15 || a.Zone != b.Zone || a.Lane != b.Lane ||
                a.Noise != b.Noise || a.Carrier != b.Carrier || a.Slides.Count != b.Slides.Count ||
                (a.Alpha?.isFake ?? false) != (b.Alpha?.isFake ?? false))
            {
                diffs.Add($"第 {i + 1} 颗物件结构偏差 @ {a.Time:0.#}ms：{a.Raw} -> {b.Raw}");
                if (diffs.Count >= 8) break;
                continue;
            }

            if (oldPlay != null && newPlay != null && (i % stride == 0 || i == oldNotes.Length - 1))
            {
                double birthA = oldPlay.Appearance(a);
                double birthB = newPlay.Appearance(b);
                if (double.IsFinite(birthA) && double.IsFinite(birthB) && Math.Abs(birthA - birthB) > 1.5)
                {
                    diffs.Add($"物件入画时刻偏差 @ {a.Time:0.#}ms：{birthA:0.#}ms -> {birthB:0.#}ms ({a.Raw})");
                    if (diffs.Count >= 8) break;
                    continue;
                }

                double sampleAt = double.IsFinite(birthA) && birthA < a.Time ? (birthA + a.Time) * .5 : a.Time;
                var posA = oldPlay.Position(a, sampleAt);
                var posB = newPlay.Position(b, sampleAt);
                if (posA.Visible != posB.Visible ||
                    posA.Visible && (MathF.Abs(posA.Radius - posB.Radius) > .02f ||
                        MathF.Abs(posA.Scale - posB.Scale) > .02f ||
                        MathF.Abs(posA.TouchProgress - posB.TouchProgress) > .02f))
                {
                    diffs.Add($"物件运动位置偏差 @ {a.Time:0.#}ms ({a.Raw})");
                    if (diffs.Count >= 8) break;
                    continue;
                }

                var styleA = oldPlay.Style(a, a.Time);
                var styleB = newPlay.Style(b, b.Time);
                if (!SameStyle(styleA, styleB))
                {
                    diffs.Add($"物件外观样式偏差 @ {a.Time:0.#}ms ({a.Raw})");
                    if (diffs.Count >= 8) break;
                    continue;
                }

                float lineA = oldPlay.LineOpacity(a, a.Time);
                float lineB = newPlay.LineOpacity(b, b.Time);
                if (MathF.Abs(lineA - lineB) > .01f)
                {
                    diffs.Add($"引导线透明度偏差 @ {a.Time:0.#}ms ({a.Raw})");
                    if (diffs.Count >= 8) break;
                }
            }
        }

        int checkedEvents = 0;
        if (diffs.Count < 8 && (before.Alpha != null || after.Alpha != null))
        {
            var a = before.Alpha;
            var b = after.Alpha;
            checkedEvents += CompareTimes("滤镜事件", a?.Effects.Select(x => (x.time, x.effect)), b?.Effects.Select(x => (x.time, x.effect)), diffs);
            checkedEvents += CompareTimes("显示事件", a?.Displays.Select(x => (x.time, x.property)), b?.Displays.Select(x => (x.time, x.property)), diffs);
            checkedEvents += CompareTimes("字幕事件", a?.Captions.Select(x => (x.time, x.text)), b?.Captions.Select(x => (x.time, x.text)), diffs);
            checkedEvents += CompareTimes("媒体事件", a?.Media.Select(x => (x.time, x.kind + ":" + x.enabled)), b?.Media.Select(x => (x.time, x.kind + ":" + x.enabled)), diffs);
        }

        return new(diffs.Count == 0, diffs, checkedNotes, checkedEvents);
    }

    static bool SameStyle(AlphaStyle a, AlphaStyle b) =>
        Vector2.Distance(a.Size, b.Size) <= .01f &&
        MathF.Abs(a.Opacity - b.Opacity) <= .01f &&
        MathF.Abs(((a.Angle - b.Angle + 540) % 360) - 180) <= .2f &&
        Vector4.Distance(a.Tint, b.Tint) <= .02f &&
        a.Grayscale == b.Grayscale;

    static int CompareTimes(string label, IEnumerable<(double Time, string Key)>? left,
        IEnumerable<(double Time, string Key)>? right, List<string> diffs)
    {
        var a = (left ?? []).OrderBy(x => Math.Round(x.Time, 4)).ThenBy(x => x.Key, StringComparer.OrdinalIgnoreCase).ToArray();
        var b = (right ?? []).OrderBy(x => Math.Round(x.Time, 4)).ThenBy(x => x.Key, StringComparer.OrdinalIgnoreCase).ToArray();
        if (a.Length != b.Length)
        {
            diffs.Add($"{label}数量不一致：原 {a.Length}，新 {b.Length}");
            return Math.Min(a.Length, b.Length);
        }
        for (int i = 0; i < a.Length; i++)
        {
            if (Math.Abs(a[i].Time - b[i].Time) > .001 || !string.Equals(a[i].Key, b[i].Key, StringComparison.OrdinalIgnoreCase))
            {
                diffs.Add($"{label}偏差 @ {a[i].Time * 1000:0.#}ms：{a[i].Key} -> {b[i].Key}");
                break;
            }
        }
        return a.Length;
    }

    static Note[] OrderNotes(List<Note> notes) => notes
        .OrderBy(n => Math.Round(n.Time, 2))
        .ThenBy(n => n.Zone, StringComparer.Ordinal)
        .ThenBy(n => n.Lane)
        .ThenBy(n => n.Noise)
        .ThenBy(n => n.Carrier)
        .ThenBy(n => Math.Round(n.End, 2))
        .ThenBy(n => n.Flags, StringComparer.Ordinal)
        .ThenBy(n => n.Slides.Count)
        .ToArray();
}
