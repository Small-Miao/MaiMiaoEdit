using SixLabors.ImageSharp;

namespace MaiEditor;

public partial class Studio
{
    void BpmAudit()
    {
        var root = Path.GetFullPath("MaiEditor.VisualTests/bpm");
        Directory.CreateDirectory(root);
        SetMaster(0);
        page = 2;
        var text = doc.Text;
        Scheduler.AddDelayed(async () =>
        {
            using var screen = await Host.TakeScreenshotAsync();
            await screen.SaveAsPngAsync(Path.Combine(root, "timing.png"));
            Scheduler.Add(() =>
            {
                AnalyzeBpm();
                dialogs.Peek().Close();
                loopA = 4800;
                loopB = 11000;
                timingIndex = 0;
                AnalyzeBpm();
                timingIndex = 1;
                CheckResult(0);
            });
        }, 1000);

        void CheckResult(int attempts)
        {
            var d = dialogs.Peek();
            if (d.Submit == null)
            {
                if (attempts > 100)
                    throw new InvalidOperationException("分析未返回 BPM");
                Scheduler.AddDelayed(() => CheckResult(attempts + 1), 100);
                return;
            }
            Scheduler.AddDelayed(async () =>
            {
                using var screen = await Host.TakeScreenshotAsync();
                await screen.SaveAsPngAsync(Path.Combine(root, "result.png"));
                Scheduler.Add(() =>
                {
                    if (doc.Text != text)
                        throw new InvalidOperationException("确认前修改了谱面");
                    d.Submit();
                    double actual = chart.Tempos[0].Bpm;
                    if (modal || Math.Abs(actual - 180) > .5 || chart.Tempos[1].Bpm != 180)
                        throw new InvalidOperationException($"示例曲循环区间 BPM 错误 {actual}");
                    doc.Undo();
                    Reload();
                    if (doc.Text != text)
                        throw new InvalidOperationException("BPM 撤销失败");
                    File.WriteAllText(Path.Combine(root, "result.txt"), $"OK cancel, loop {actual} BPM, target, undo");
                    Exit();
                });
            }, 550);
        }
    }
}
