using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;

namespace MaiEditor;

public partial class Studio
{
    const float comparisonWidth = 344, comparisonHeight = 180;
    const float waveOffset = 20;
    double? lockedOffset;
    double lockStarted, metronomeChanged;
    double shownBpm, startBpm, targetBpm, weight, startWeight;
    readonly SlideValue[] rowOffsets = Enumerable.Range(0, 8).Select(_ => new SlideValue()).ToArray();

    // 锁定对拍时调整控制点，保留每行上次显示的位置。正常播放和鼠标浏览按整拍直接切换。
    sealed class SlideValue
    {
        double start, value, target = double.NaN, changed;
        public double Move(Studio app, double next, bool animate)
        {
            if (!animate || double.IsNaN(target)) return start = target = value = next;
            if (next != target)
            {
                start = value;
                target = next;
                changed = Clock.CurrentTime;
            }
            return value = start == target ? next : start + (target - start) * OutQuint(app.Progress(changed, 300));
        }

        public void Reset() => target = double.NaN;
    }
    double swing, stoppedAngle, stoppedAt = double.NegativeInfinity;
    bool swinging;
    int MetroDivisor => fastMetronome && page == 2 ? divisor % 3 == 0 ? 3 : divisor % 2 == 0 ? 2 : 1 : 1;

    void ResetTiming()
    {
        lockedOffset = null;
        foreach (var row in rowOffsets) row.Reset();
        targetBpm = 0;
        tapButton.Reset();
        taps.Clear();
        swinging = false;
        swing = stoppedAngle = 0;
        stoppedAt = double.NegativeInfinity;
        previousPlaybackTime = double.NaN;
    }

    // 对照桌面 WaveformComparisonDisplay。悬停沿整条音轨浏览，锁定后跟随所选控制点的偏移。
    double ComparisonOffset(float left, float top)
    {
        var p = Point;
        if (lockedOffset is { } offset) return offset;
        if (!modal && popup == null && Over(left, top, comparisonWidth, comparisonHeight))
        {
            double beats = Math.Truncate((Duration - p.Time) / p.Beat);
            return Math.Truncate((mouse.X - left) / comparisonWidth * beats) * p.Beat;
        }
        return Math.Floor((Time - p.Time) / p.Beat) * p.Beat;
    }

    void DrawComparison(float x, float y)
    {
        var p = Point;
        int next = chart.TempoAfter(p.Time);
        double end = next < chart.Tempos.Count ? chart.Tempos[next].Time : Duration;
        double offset = ComparisonOffset(x, y);
        const float rowHeight = comparisonHeight / 8;
        for (int i = 0; i < 8; i++)
        {
            float top = y + i * rowHeight;
            double time = p.Time + offset + (i - 4) * p.Beat;
            float opacity = time < p.Time || time > end ? .2f : 1;
            if (i == 4) Box(x, top, comparisonWidth, rowHeight, EditorTheme.Button, opacity);
            var row = Add(Primitive.Wave, x, top, comparisonWidth, rowHeight, EditorTheme.Accent, opacity);
            row.Effect = 1;
            row.Value = (float)rowOffsets[i].Move(this, time + waveOffset, lockedOffset.HasValue);
            row.Detail = 300;
            Label(Math.Round(offset / p.Beat + i - 4).ToString(), x + 5, top + rowHeight / 2, 12, EditorTheme.Code);
            pool[used - 1].Alpha = opacity;
        }
        Box(x + comparisonWidth / 2 - 1.5f, y, 3, comparisonHeight, "FFFFFF", 1, 1.5f);
        float locked = Emphasis(new(x, y, comparisonWidth, comparisonHeight), lockedOffset.HasValue, 100, 100, 3);
        if (locked > 0)
        {
            const string red = "F84161";
            Box(x, y, comparisonWidth, 3, red, locked);
            Box(x, y + comparisonHeight - 3, comparisonWidth, 3, red, locked);
            Box(x, y, 3, comparisonHeight, red, locked);
            Box(x + comparisonWidth - 3, y, 3, comparisonHeight, red, locked);
            Box(x + comparisonWidth - 55, y, 55, 22, red, locked, 3);
            if (reducedMotion || (Clock.CurrentTime - lockStarted) % 1200 < 600)
            {
                Label("Locked", x + comparisonWidth - 27, y + 11, 12, bright, true, true);
                pool[used - 1].Alpha = locked;
            }
        }
        Hit(x, y, comparisonWidth, comparisonHeight, () =>
        {
            lockedOffset = lockedOffset.HasValue ? null : ComparisonOffset(x, y);
            lockStarted = Clock.CurrentTime;
        });
    }

    void DrawTiming()
    {
        float y = extraY / 2;
        DrawComparison(W - 367, y + 188);
        double now = Time - cfg.GlobalOffset;
        var current = chart.At(now);
        double bpm = current.Bpm * MetroDivisor;
        if (targetBpm != bpm)
        {
            startBpm = targetBpm == 0 ? bpm : shownBpm;
            startWeight = targetBpm == 0 ? Weight(bpm) : weight;
            targetBpm = bpm;
            metronomeChanged = Clock.CurrentTime;
        }
        static double Weight(double bpm) => 1 - Math.Pow(1 - Math.Clamp((bpm - 30) / 480, 0, 1), 2);
        float numberTime = Progress(metronomeChanged, 300);
        shownBpm = numberTime == 1 ? bpm : bpm + (startBpm - bpm) * Math.Pow(2, -10 * numberTime);
        weight = startWeight + (Weight(bpm) - startWeight) * OutQuint(Progress(metronomeChanged, 600));
        if (Playing)
        {
            double phase = (now - current.Time) * MetroDivisor / current.Beat + .5;
            double t = phase - Math.Floor(phase);
            double eased = t < .5 ? 2 * t * t : 1 - 2 * (1 - t) * (1 - t);
            swing = (eased * 2 - 1) * 27.5 * (((long)Math.Floor(phase) & 1) == 0 ? 1 : -1);
            swinging = true;
        }
        else
        {
            if (swinging)
            {
                swinging = false;
                stoppedAngle = swing;
                stoppedAt = Clock.CurrentTime;
            }
            bool near = Math.Abs(stoppedAngle) < 1;
            float t = Progress(stoppedAt + (near ? 0 : 350), near ? 60 : 1000);
            swing = stoppedAngle * Math.Pow(1 - t, 5);
        }
        var metro = Add(Primitive.Metronome, W - 467, y + 218, 90, 120, cyan, 1, (float)swing);
        metro.Value = (float)weight;
        metro.Detail = 1 - OutQuint(Progress(lastTick, 60000 / bpm));
        Label($"{shownBpm:0.##} BPM", W - 422, y + 327, 15, bright, false, true, 84);
        DrawTap(new(W - 250, y + 536));
    }

    // 使用输入发生时刻计时，暂停时浏览器会减少重绘，不能用上一帧的时间代替点击时间。
    static double TapTime => Stopwatch.GetTimestamp() * 1000d / Stopwatch.Frequency;
    static double TapBpm(List<double> times) => 60000 * (times.Count - 5) / Math.Max(1, times[^1] - times[4]);
    readonly List<double> taps = [];
    void Tap()
    {
        var now = TapTime;
        if (taps.Count > 0 && now - taps[^1] > 2000) taps.Clear();
        taps.Add(now);
        if (taps.Count > 132) taps.RemoveAt(0);
        Sound("clock");
        if (taps.Count < 8) { Msg(Ui.F($"继续打拍  {taps.Count} / 8")); return; }
        SetTempo(Math.Round(TapBpm(taps) / (Playing ? rate : 1)), 0);
    }

    sealed class TapControl
    {
        public readonly List<double> Times = [];
        public int Light;
        public bool PointerDown, KeyDown;
        public double HitAt = double.NegativeInfinity;
        double released;
        public bool Down => PointerDown || KeyDown;
        public void Press(KeyDownEvent e) { Expire(); KeyDown = true; Hit(); }
        public void Release(KeyUpEvent e) { KeyDown = false; released = TapTime; }
        public void PointerRelease() { PointerDown = false; released = TapTime; }
        public void Reset()
        {
            Times.Clear();
            Light = 0;
            HitAt = double.NegativeInfinity;
            PointerDown = KeyDown = false;
        }
        public void Expire()
        {
            if (!Down && Times.Count > 0 && TapTime - released >= 1000) Reset();
        }
        public void Hit()
        {
            HitAt = Clock.CurrentTime;
            Times.Add(TapTime);
            if (Times.Count > 132) Times.RemoveAt(0);
            Light = (Light + 1) % 8;
            if (Times.Count >= 8) Instance.SetTempo(Math.Round(TapBpm(Times)), 0);
        }
    }
    readonly TapControl tapButton = new();

    void DrawTap(Vector2 centre)
    {
        const float radius = 70;
        tapButton.Expire();
        var times = tapButton.Times;
        bool hover = !modal && popup == null && (mouse - centre).Length <= radius;
        var bounds = new D.RectangleF(centre.X - radius, centre.Y - radius, radius*2, radius*2);
        float over = Emphasis(bounds, hover, 100, 240);
        float press = Emphasis(bounds, tapButton.Down, 100, 800, 1);
        float pulse = 1 - OutQuint(Progress(tapButton.HitAt, 800));
        float scale = 1 - .01f * press;
        Dot(centre.X, centre.Y, radius * scale, EditorTheme.Base);
        Arc(centre, radius * scale, 2.5f, cyan, 1, 0, 1);
        for (int i = 0; i < 8; i++)
        {
            bool lit = times.Count != 0 && (i - tapButton.Light) % 4 == 0;
            Arc(centre, 67 * scale, 16, EditorTheme.Border, 1, (i + 1) * 45 + 1.26f, .118f);
            MixLast(cyan, Emphasis(bounds, lit, 70, 300, 10 + i));
        }
        Dot(centre.X, centre.Y, 48 * (1 - .04f * press), "1B3B33");
        MixLast(cyan, Math.Max(press, pulse));
        MixLast(bright, pulse * .65f);
        if (over > 0) Dot(centre.X, centre.Y, radius, "C3DDCE", .08f * over);
        string colour = Math.Max(press, pulse) > .47f ? ink : "E9FFF7";
        Label(Ui.Tr("打拍"), centre.X, centre.Y - 11, 29, colour, true, true, 88);
        var value = times.Count == 0 ? "(T)" : times.Count < 8 ? new string('.', times.Count) : $"{Math.Round(TapBpm(times))} BPM";
        Label(value, centre.X, centre.Y + 12, 19, colour, false, true, 88);
        Hit(centre.X - radius, centre.Y - radius, radius * 2, radius * 2, () =>
        {
            if ((mouse - centre).Length > radius) return;
            tapButton.Expire();
            tapButton.PointerDown = true;
            tapButton.Hit();
        });
    }

    void AnalyzeBpm() => Signal("bpm", "");
    [JSExport]
    public static void Estimate(byte[] audio) =>
        Instance.ShowEstimate(MemoryMarshal.Cast<byte, BpmAnalyzer.Frame>(audio));

    void ShowEstimate(ReadOnlySpan<BpmAnalyzer.Frame> frames)
    {
        bool loop = loopA >= 0 && loopB > loopA;
        double start = loop ? loopA : 0, end = loop ? Math.Min(loopB, Duration) : Duration;
        if (end - start < BpmAnalyzer.MinimumMs)
        {
            Msg(loop ? Ui.Tr("请将循环区间延长到至少 4 秒，或取消循环分析整曲") : Ui.Tr("分析 BPM 需要至少 4 秒音频"));
            return;
        }
        var source = chart;
        var target = Point;
        var trackId = audioRevision;
        int first = Math.Clamp((int)(start / BpmAnalyzer.FrameMs), 0, frames.Length);
        int count = Math.Min(frames.Length - first, (int)((end - start) / BpmAnalyzer.FrameMs));
        var estimate = BpmAnalyzer.Estimate(frames.Slice(first, count));
        var d = Popup(Ui.Tr("分析 BPM"), 660, 382);
        d.Caption((loop ? Ui.Tr("循环区间") : Ui.Tr("整首音频")) + $"    {Stamp(start)}  –  {Stamp(end)}", 30, 108);
        var label = d.Caption("", 30, 161, 28, cyan, true);
        d.Caption(Ui.F($"目标控制点    {PointStamp(target.Time)}    ·    当前 {Number(target.Bpm)} BPM"), 30, 268, 17, bright);
        if (estimate is not { } bpm)
        {
            label.Text = Ui.Tr("未检测到稳定节拍");
            d.Caption(Ui.Tr("可在 Timing 菜单设置鼓点清晰的循环区间后重试。"), 30, 216);
            d.Button(Ui.Tr("关闭"), 484, 312, 146, 46, d.Close);
            return;
        }
        double selected = bpm;
        void Select(double value)
        {
            selected = value;
            label.Text = Ui.F($"{Number(value)} BPM    ·    每拍 {60000 / value:0.##} ms");
        }
        void Option(int index, string title, double value) =>
            d.Option($"{title}    {Number(value)}", 30 + index * 204, 198, 192, 40, () => Select(value), () => selected == value);
        Option(0, Ui.Tr("半速"), bpm / 2);
        Option(1, Ui.Tr("估算"), bpm);
        Option(2, Ui.Tr("倍速"), bpm * 2);
        Select(bpm);
        d.Status.Text = cfg.Adjust ? Ui.Tr("已有物件随节拍调整") : Ui.Tr("保持已有物件的绝对时间");
        d.Actions(Ui.Tr("应用 BPM"), () =>
        {
            if (source != chart || trackId != audioRevision)
                throw new InvalidOperationException(Ui.Tr("音轨或谱面已更换，请重新分析"));
            if (selected != target.Bpm) SetTempo(selected, 0, target);
            d.Close();
        });
    }
}
