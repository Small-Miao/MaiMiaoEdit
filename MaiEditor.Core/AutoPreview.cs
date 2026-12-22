using MajdataEdit;

namespace MaiEditor;

// 自动演示在物件判定时结算。预存每个时间点的累计值，回拖和循环直接查询。
public readonly record struct PreviewCounts(int Tap, int Hold, int Slide, int Touch, int Break)
{
    public int Total => Tap + Hold + Slide + Touch + Break;
    int Weight => Tap + Hold * 2 + Slide * 3 + Touch + Break * 5;
    public decimal BreakBasePercent => Weight == 0 ? 0 : Break * 500m / Weight;
    public decimal BreakBonusPercent => BreakRate(this);
    public int ClassicScore => Weight * 500 + Break * 100;
    decimal BreakRate(PreviewCounts total) => total.Break == 0 ? 0 : (decimal)Break / total.Break;

    // 左右两侧的达成率截断显示。圆心达成率按原值舍入，倒扣模式从 100% 开始逐个累加已命中的 Break 奖励。
    public decimal Finale(PreviewCounts total) => Math.Truncate(Rate(total, false, false) * 100m) / 100m;
    public decimal Deluxe(PreviewCounts total) => Math.Truncate(Rate(total, true, false) * 10000m) / 10000m;

    decimal Rate(PreviewCounts total, bool deluxe, bool down)
    {
        if (total.Weight == 0) return 0;
        var weight = down ? total.Weight : Weight;
        return deluxe ? weight * 100m / total.Weight + BreakRate(total)
            : (weight * 100m + Break * 20m) / total.Weight;
    }

    public decimal Indicator(PreviewCounts total, EditorComboIndicator mode) => mode switch
    {
        EditorComboIndicator.Combo => Total,
        EditorComboIndicator.ScoreClassic => ClassicScore,
        EditorComboIndicator.ScoreDeluxe => Total * 3,
        EditorComboIndicator.AchievementClassic => Rate(total, false, false),
        EditorComboIndicator.AchievementDownClassic => Rate(total, false, true),
        EditorComboIndicator.AchievementDeluxe => Rate(total, true, false),
        EditorComboIndicator.AchievementDownDeluxe => Rate(total, true, true),
        EditorComboIndicator.CScoreDedeluxe or EditorComboIndicator.CScoreDownDedeluxe =>
            Math.Round((mode == EditorComboIndicator.CScoreDedeluxe ? Weight : total.Weight) * 100m +
                total.Weight * BreakRate(total)) * 5m,
        _ => 0
    };
}

public readonly record struct PreviewHit(double Time, Note Note, Slide? Branch)
{
    public bool Break => Branch?.Break ?? Note.Flags.Contains('b');
}

public sealed class AutoPreview
{
    readonly PreviewHit[] hits;
    readonly PreviewCounts[] timeline;
    internal ReadOnlySpan<PreviewHit> Hits => hits;
    public PreviewCounts Total => timeline.Length == 0 ? default : timeline[^1];

    public AutoPreview(IEnumerable<Note> notes)
    {
        var events = new List<PreviewHit>();
        foreach (var n in notes)
        {
            if (n.PlayableHead)
                events.Add(new(n.Time + n.Hold, n, null));
            foreach (var branch in n.Slides)
                if (!branch.Mine && !branch.VisualOnly)
                    events.Add(new(n.Time + branch.Delay + branch.Duration, n, branch));
        }
        hits = events.OrderBy(e => e.Time).ToArray();
        timeline = new PreviewCounts[hits.Length];
        int taps = 0, holds = 0, slides = 0, touches = 0, breaks = 0;
        for (int i = 0; i < hits.Length; i++)
        {
            var hit = hits[i];
            if (hit.Break) breaks++;
            else if (hit.Branch != null) slides++;
            else if (hit.Note.IsHold) holds++;
            else if (hit.Note.Touch) touches++;
            else taps++;
            timeline[i] = new(taps, holds, slides, touches, breaks);
        }
    }

    public PreviewCounts At(double time)
    {
        int end = UpperBound(time);
        return end == 0 ? default : timeline[end - 1];
    }

    // 直接从谱面时间重建仍可见的判定。暂停、循环、逐帧定位和变速都无需维护动画队列。
    public ReadOnlySpan<PreviewHit> Recent(double time, double duration)
        => duration > 0 ? hits.AsSpan(UpperBound(time - duration)..UpperBound(time)) : [];

    int UpperBound(double time)
    {
        int lo = 0, hi = timeline.Length;
        while (lo < hi)
        {
            int mid = lo + (hi - lo) / 2;
            if (hits[mid].Time <= time + .00001)
                lo = mid + 1;
            else
                hi = mid;
        }
        return lo;
    }
}
