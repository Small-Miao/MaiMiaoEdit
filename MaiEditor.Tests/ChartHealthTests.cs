using MaiEditor;

static class ChartHealthTests
{
    public static void Run(Action<bool, string> check)
    {
        var chart = new Chart();
        Note Add(string text, double when)
        {
            var note = Codec.ParseNote(text, chart.Notes.Count, when, 500);
            chart.Notes.Add(note);
            return note;
        }
        Add("1h[4:4]", 0);
        var duplicate = Add("1", 0);
        Add("A1", 0);
        Add("1d", 0);
        Add("D1", 0);
        Add("1m", 0);
        Add("1!-3[4:1]", 0);
        Add("1", 500);
        var overlap = Add("1", 1000);
        Add("1", 2000);
        var slide = Add("2b-6[0##4:1]b*-5[4:1]b", 2500);
        var preview = new AutoPreview(chart.Notes);
        var health = new ChartHealth(chart, preview, 3100);
        check(health.Findings.SequenceEqual(new ChartFinding[]
        {
            new(duplicate, ChartWarning.Duplicate), new(chart.Notes[7], ChartWarning.Overlap),
            new(overlap, ChartWarning.Overlap), new(slide, ChartWarning.PastAudio), new(slide, ChartWarning.InstantSlide)
        }), "校验分辨触摸、D 键、地雷和隐头，跨多物件检查长按重叠，尾端相接不误报");
        check(health.End == 3500 && health.Density.Count == 4 && health.Density[3].Count == 2 &&
            health.Density.Sum(p => p.Count) == preview.Total.Total, "NPS 与长按尾、多分支及整秒判定一致");
        check(preview.Total.Break == 3 && preview.Total.BreakBonusPercent == 1 &&
            preview.Total.BreakBasePercent == 1500m / (preview.Total.Tap + preview.Total.Touch + 2 + 3 + 15),
            "Break 含头部和独立分支，按 DX 加权，附加值共一点");
        var noTrack = new ChartHealth(chart, preview, 0);
        check(noTrack.Findings.All(f => f.Kind != ChartWarning.PastAudio), "无音频不检查尾端越界");
        var empty = new ChartHealth(new(), new([]), 0);
        check(empty.Density[empty.PeakIndex].Count == 0 && default(PreviewCounts).BreakBasePercent == 0 &&
            default(PreviewCounts).BreakBonusPercent == 0, "空谱密度与 Break 权重为零");
        var sparse = new Chart();
        for (int i = 0; i < 8; i++)
            sparse.Notes.Add(Codec.ParseNote((i + 1).ToString(), i, 123456789, 500));
        sparse.Notes.Add(Codec.ParseNote("1", 8, 123457100, 500));
        var longTrack = new ChartHealth(sparse, new(sparse.Notes), 1e10);
        check(longTrack.Density.Count <= 320 && longTrack.Density[longTrack.PeakIndex] == new DensityPoint(123456789, 8),
            "稀疏长曲保留单秒峰值和精确跳转位置");
        var changes = new Codec().Parse("(120){8}\n@3/4\n1,2,3,4,5,6,7,\n@7/8\n1,2,3,4,5,6,7,8,E");
        var bars = new MeasureMap(changes, 4);
        check(bars.At(1500).Number == 2 && bars.At(1500).End == 1750 && bars.At(2000) is { Number: 3, Beat: 2 } &&
            bars.At(3500) is { Number: 4, Beat: 1, Start: 3500 }, "速览拍号变化和不完整小节与时间轴重拍一致");
        var tempos = new MeasureMap(new Codec().Parse("(120){4}1,2,3,4,(240)1,2,E"), 4);
        check(tempos.At(2250) is { Number: 2, Beat: 2, Start: 2000, End: 3000 }, "变速后延续小节计数");
    }
}
