namespace MaiEditor;

// 自动演示在物件判定时结算。预存每个时间点的累计值，回拖和循环直接查询。
public readonly record struct PreviewCounts(int Tap, int Hold, int Slide, int Touch, int Break)
{
    public int Total => Tap + Hold + Slide + Touch + Break;
    int Weight => Tap + Hold * 2 + Slide * 3 + Touch + Break * 5;
    public decimal Finale(PreviewCounts total) => total.Weight == 0 ? 0 :
        Math.Truncate((Weight * 500m + Break * 100m) * 10000m / (total.Weight * 500m)) / 100m;
    public decimal Deluxe(PreviewCounts total) => total.Weight == 0 ? 0 :
        Math.Truncate((Weight * 100m / total.Weight + (total.Break == 0 ? 0 : (decimal)Break / total.Break)) * 10000m) / 10000m;
}

public sealed class AutoPreview
{
    enum Kind
    {
        Tap, Hold, Slide, Touch, Break
    }
    readonly (double Time, PreviewCounts Counts)[] timeline;
    public PreviewCounts Total => timeline.Length == 0 ? default : timeline[^1].Counts;

    public AutoPreview(IEnumerable<Note> notes)
    {
        var events = new List<(double Time, Kind Type)>();
        foreach (var n in notes)
        {
            if (n.PlayableHead)
            {
                var type = n.Flags.Contains('b') ? Kind.Break : n.IsHold ? Kind.Hold : n.Touch ? Kind.Touch : Kind.Tap;
                events.Add((n.Time + n.Hold, type));
            }
            foreach (var branch in n.Slides.Where(s => !s.Mine))
                events.Add((n.Time + branch.Delay + branch.Duration, branch.Break ? Kind.Break : Kind.Slide));
        }
        events.Sort((a, b) => a.Time.CompareTo(b.Time));
        timeline = new (double, PreviewCounts)[events.Count];
        var count = new int[5];
        for (int i = 0; i < events.Count; i++)
        {
            count[(int)events[i].Type]++;
            timeline[i] = (events[i].Time, new(count[0], count[1], count[2], count[3], count[4]));
        }
    }

    public PreviewCounts At(double time)
    {
        int lo = 0, hi = timeline.Length;
        while (lo < hi)
        {
            int mid = lo + (hi - lo) / 2;
            if (timeline[mid].Time <= time + .00001)
                lo = mid + 1;
            else
                hi = mid;
        }
        return lo == 0 ? default : timeline[lo - 1].Counts;
    }
}
