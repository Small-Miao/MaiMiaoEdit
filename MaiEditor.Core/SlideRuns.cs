namespace MaiEditor;

// 合并同一物件中连续、完全重合的大组分支的绘制。源列表、分支序号、音效和累计判定不变。
public sealed class SlideRuns
{
    readonly int[] counts;
    readonly Dictionary<Slide, int> endings = new(ReferenceEqualityComparer.Instance);

    public SlideRuns(IReadOnlyList<Slide> slides)
    {
        counts = new int[slides.Count];
        for (int i = 0; i < slides.Count;)
        {
            int end = i + 1;
            while (end < slides.Count && Same(slides[i], slides[end])) end++;
            if (end - i >= 16)
            {
                counts[i] = end - i;
                endings[slides[end - 1]] = end - i;
            }
            i = end;
        }
    }

    public int At(int index) => Math.Max(counts[index], 1);
    public int EndingAt(Slide slide) => endings.GetValueOrDefault(slide, 1);

    static bool Same(Slide a, Slide b)
    {
        if (a.Delay != b.Delay || a.Shared != b.Shared || a.Each != b.Each || a.Break != b.Break ||
            a.Mine != b.Mine || a.VisualOnly != b.VisualOnly || a.Parts.Count != b.Parts.Count ||
            a.Alpha?.suppressSlideGuideStarFade != b.Alpha?.suppressSlideGuideStarFade) return false;
        // Alpha 保留完整分支表达式，含 D 键、轨迹样式、自定义半径和贴图。
        if (a.Alpha != null || b.Alpha != null)
        {
            if (string.IsNullOrEmpty(a.Alpha?.pathExpression) || a.Alpha.pathExpression != b.Alpha?.pathExpression)
                return false;
        }
        for (int i = 0; i < a.Parts.Count; i++)
        {
            var p = a.Parts[i];
            var q = b.Parts[i];
            if (p.Shape != q.Shape || p.Duration != q.Duration || p.From != q.From || p.Via != q.Via || p.To != q.To)
                return false;
        }
        return true;
    }
}
