using SixLabors.ImageSharp;
namespace MaiEditor;

public partial class Studio
{
    void OffsetAudit()
    {
        var root = Path.GetFullPath("MaiEditor.VisualTests/offset");
        Directory.CreateDirectory(root);
        void Shot(string name, Action next)
        {
            Scheduler.AddDelayed(async () =>
            {
                using var screen = await Host.TakeScreenshotAsync();
                await screen.SaveAsPngAsync(Path.Combine(root, name + ".png"));
                Scheduler.Add(next);
            }, 540);
        }
        var source = doc.Text;
        var start = doc.FirstMilliseconds(doc.Level);
        var head = chart.Notes[0].Time;
        var timing = chart.Tempos[0].Time;
        SetMaster(0);
        page = 2;
        Seek(7600);
        Shot("timing", () =>
        {
            OffsetDialog(false);
            var d = dialogs.Peek();
            ((DialogField)d.InitialFocus!).Text = "1.27s";
            Shot("song-offset", () =>
            {
                d.Submit!();
                if (modal || doc.FirstMilliseconds(doc.Level) != start + 1270 ||
                    Math.Abs(chart.Notes[0].Time - head - 1270) > .001 || Math.Abs(chart.Tempos[0].Time - timing - 1270) > .001)
                    throw new InvalidOperationException("谱面平移错误");
                doc.Undo();
                Reload();
                if (doc.Text != source)
                    throw new InvalidOperationException("偏移撤销失败");
                OpenSettings();
                Shot("preferences", () =>
                {
                    OffsetDialog(true);
                    var local = dialogs.Peek();
                    var entry = (DialogField)local.InitialFocus!;
                    entry.Text = "1001";
                    local.Run(local.Submit!);
                    if (!modal || cfg.GlobalOffset != 0)
                        throw new InvalidOperationException("未拦截越界值");
                    entry.Text = "-75";
                    Shot("global-offset", () =>
                    {
                        local.Submit!();
                        Seek(3500);
                        Scheduler.AddDelayed(() =>
                        {
                            if (doc.Text != source || cfg.GlobalOffset != -75 ||
                                Math.Abs(PlaybackTime - Time - 75) > .01 ||
                                Math.Abs(VisualTime - timelineTime - 75) > .01 ||
                                Math.Abs(prevTime - 3575) > .01)
                                throw new InvalidOperationException("本机偏移校准错误");
                            File.WriteAllText(Path.Combine(root, "result.txt"), "OK 1.27s, all difficulties, undo, -75ms, seek, preview, invalid input");
                            Exit();
                        }, 450);
                    });
                });
            });
        });
    }
}
