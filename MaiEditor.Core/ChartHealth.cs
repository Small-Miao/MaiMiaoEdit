namespace MaiEditor;

public enum ChartWarning { Duplicate, Overlap, PastAudio, InstantSlide, Stacked, SlideHeadTap, TapOnSlide, SlideTooFast, MultiTouch }
public readonly record struct ChartFinding(Note Note, ChartWarning Kind, Note? Related = null, int Hands = 0);
public readonly record struct DensityPoint(double Time, int Count);

// 语法由解析器负责。这里的提示只帮助定位，不改变谱面或阻止保存。
public sealed class ChartHealth
{
    const double epsilon = .00001;
    const int maxBuckets = 320;
    public IReadOnlyList<ChartFinding> Findings { get; }
    public IReadOnlyList<ChartFinding> Muri { get; }
    public IReadOnlyList<DensityPoint> Density { get; }
    public double BucketDuration { get; }
    public int PeakIndex { get; }
    public IReadOnlyDictionary<string, int> Objects { get; }
    public int ExCount { get; }
    public double End { get; }
    public double Span { get; }
    public double AudioLength { get; }

    public ChartHealth(Chart map, AutoPreview preview, double audioLength, IReadOnlyList<ChartFinding>? muri = null)
    {
        End = map.End;
        AudioLength = audioLength;
        var findings = new List<ChartFinding>();
        var objects = new Dictionary<string, int>();
        var held = new Dictionary<(string Zone, int Lane, bool DKey), (double Time, double Until)>();
        foreach (var n in map.Notes)
        {
            objects[n.Kind] = objects.GetValueOrDefault(n.Kind) + 1;
            if (n.PlayableHead && n.Flags.Contains('x')) ExCount++;
            // 仅依赖 Core 的调用方仍可检查精确重叠。有规则集时由完整的触区占用检测统一处理。
            if (muri == null && n.PlayableHead)
            {
                var key = (n.Zone, n.Lane, n.DKey);
                double until = n.Time + n.Hold;
                if (held.TryGetValue(key, out var last))
                {
                    if (Math.Abs(last.Time - n.Time) < epsilon)
                        findings.Add(new(n, ChartWarning.Duplicate));
                    else if (last.Until > n.Time + epsilon)
                        findings.Add(new(n, ChartWarning.Overlap));
                    until = Math.Max(until, last.Until);
                }
                held[key] = (n.Time, until);
            }
            if (audioLength > 0 && n.End > audioLength + epsilon)
                findings.Add(new(n, ChartWarning.PastAudio));
            if (n.Slides.Any(branch => !branch.Mine && !branch.VisualOnly && branch.Delay <= epsilon))
                findings.Add(new(n, ChartWarning.InstantSlide));
        }
        Muri = muri ?? [];
        Findings = Muri.Count == 0 ? findings :
            findings.Concat(Muri).OrderBy(f => f.Note.Time).ThenBy(f => f.Note.Position).ThenBy(f => f.Kind).ToArray();
        Objects = objects;

        // 按判定结算秒统计。长曲只保留各区间的单秒峰值和原时间，内存不随空白时长增长。
        Span = Math.Max(1000, Math.Max(audioLength, End));
        BucketDuration = 1000 * Math.Ceiling((Math.Floor((Span + epsilon) / 1000) + 1) / maxBuckets);
        var points = new DensityPoint[(int)Math.Floor((Span + epsilon) / BucketDuration) + 1];
        for (int i = 0; i < points.Length; i++)
            points[i] = new(BucketDuration * i, 0);
        var hits = preview.Hits;
        for (int i = 0; i < hits.Length;)
        {
            double time = Math.Max(0, hits[i].Time);
            double next = (Math.Floor((time + epsilon) / 1000) + 1) * 1000;
            int start = i++;
            while (i < hits.Length && hits[i].Time + epsilon < next) i++;
            int index = Math.Min((int)((time + epsilon) / BucketDuration), points.Length - 1);
            if (i - start <= points[index].Count) continue;
            points[index] = new(time, i - start);
            if (points[index].Count > points[PeakIndex].Count) PeakIndex = index;
        }
        Density = points;
    }
}
