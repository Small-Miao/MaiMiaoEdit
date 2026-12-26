using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Audio.Track;

namespace MaiEditor;

public partial class Studio
{
    void AnalyzeBpm()
    {
        if (wave is not { } source)
        {
            Msg(Ui.Tr("请先载入音乐，再分析 BPM"));
            return;
        }
        if (!Ready || track.Length <= 0)
        {
            Msg(Ui.Tr("音轨尚未就绪，请稍后重试"));
            return;
        }

        double length = Duration;
        bool loop = loopA >= 0 && loopB > loopA;
        double start = loop ? loopA : 0, end = loop ? Math.Min(loopB, length) : length;
        if (end - start < BpmAnalyzer.MinimumMs)
        {
            Msg(loop ? Ui.Tr("请将循环区间延长到至少 4 秒，或取消循环分析整曲") : Ui.Tr("分析 BPM 需要至少 4 秒音频"));
            return;
        }

        var original = chart;
        var target = Point;
        var d = Popup(Ui.Tr("分析 BPM"), 660, 382);
        d.Caption((loop ? Ui.Tr("循环区间") : Ui.Tr("整首音频")) + $"    {Stamp(start)}  –  {Stamp(end)}", 30, 108);
        var result = d.Caption(Ui.Tr("正在分析节拍…"), 30, 161, 28, cyan, true);
        d.Caption(Ui.F($"目标控制点    {PointStamp(target.Time)}    ·    当前 {Number(target.Bpm)} BPM"), 30, 268, 17, bright);
        d.Button(Ui.Tr("关闭"), 344, 312, 128, 46, d.Close);
        var cancellation = new CancellationTokenSource();
        d.Closed = () =>
        {
            cancellation.Cancel();
            cancellation.Dispose();
        };
        RunAnalysis(cancellation.Token);

        async void RunAnalysis(CancellationToken token)
        {
            try
            {
                var points = await source.GetPointsAsync().WaitAsync(token).ConfigureAwait(false);
                var bpm = await Task.Run(() => EstimateBpm(points, length, start, end, token), token).ConfigureAwait(false);
                Scheduler.Add(() => d.Run(() => ShowResult(bpm)));
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception)
            {
                Scheduler.Add(() => d.Run(() => result.Text = Ui.Tr("无法读取波形，请重新载入音乐")));
            }
        }

        void ShowResult(double? estimate)
        {
            if (estimate is not double bpm)
            {
                result.Text = Ui.Tr("未检测到稳定节拍");
                d.Caption(Ui.Tr("可在 Timing 菜单设置鼓点清晰的循环区间后重试。"), 30, 216);
                return;
            }
            double selected = bpm;
            var options = new List<(StudioButton Button, string Text, double Value)>();
            void Option(string label, double value)
            {
                string text = $"{label}    {Number(value)}";
                var button = d.Button(text, 30 + options.Count * 204, 198, 192, 40, () => Select(value));
                options.Add((button, text, value));
            }
            void Select(double value)
            {
                selected = value;
                result.Text = Ui.F($"{Number(value)} BPM    ·    每拍 {60000 / value:0.##} ms");
                foreach (var option in options)
                {
                    bool active = option.Value == selected;
                    option.Button.BackgroundColour = Col(active ? cyan : EditorTheme.Button);
                    option.Button.Set(option.Text, 16, 192, active);
                }
            }
            Option(Ui.Tr("半速"), bpm / 2);
            Option(Ui.Tr("估算"), bpm);
            Option(Ui.Tr("倍速"), bpm * 2);
            Select(bpm);
            d.Status.Text = cfg.Adjust ? Ui.Tr("已有物件随节拍调整") : Ui.Tr("保持已有物件的绝对时间");
            d.Button(Ui.Tr("应用 BPM"), 484, 312, 146, 46, Apply, true);
            d.Submit = Apply;

            void Apply()
            {
                if (wave != source || chart != original)
                    throw new InvalidOperationException(Ui.Tr("音轨或谱面已更换，请重新分析"));
                if (selected != target.Bpm)
                    SetTempo(selected, 0, target);
                d.Close();
            }
        }
    }

    static double? EstimateBpm(Waveform.Point[] points, double length, double start, double end, CancellationToken token)
    {
        // 44.1 kHz 等采样率下，波形每点并非恰好 1 ms。按音轨实际时长对齐区间。
        double scale = points.Length / length;
        var frames = new BpmAnalyzer.Frame[(int)((end - start) / BpmAnalyzer.FrameMs)];
        int index = (int)(start * scale);
        for (int i = 0; i < frames.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            int next = (int)((start + (i + 1) * BpmAnalyzer.FrameMs) * scale);
            float peak = 0, bass = 0, treble = 0;
            for (; index < next; index++)
            {
                var p = points[index];
                peak = Math.Max(peak, Math.Max(p.AmplitudeLeft, p.AmplitudeRight));
                bass = Math.Max(bass, p.LowIntensity);
                treble = Math.Max(treble, p.HighIntensity);
            }
            frames[i] = new(peak, bass, treble);
        }
        return BpmAnalyzer.Estimate(frames, token);
    }
}
