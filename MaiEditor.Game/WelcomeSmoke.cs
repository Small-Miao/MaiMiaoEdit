using SixLabors.ImageSharp;
namespace MaiEditor;

public partial class Studio
{
    void WelcomeSmoke()
    {
        string root = Path.GetFullPath(args.Contains("--window") ? "MaiEditor.VisualTests/window" : "MaiEditor.VisualTests");
        Directory.CreateDirectory(root);
        string? song = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
        ShowHome(true, false);
        void Shot(string name, int after, Action next)
        {
            Scheduler.AddDelayed(async () =>
            {
                using var shot = await Host.TakeScreenshotAsync();
                await shot.SaveAsPngAsync(Path.Combine(root, name + ".png"));
                Scheduler.Add(next);
            }, after);
        }
        Shot("intro", 820, () => Shot("home", 1400, () =>
        {
            if (welcome == null || !welcome.IsPresent || modal)
                throw new InvalidOperationException("起始页缺失");
            var originalVolume = (cfg.Master, cfg.Muted);
            if (Audio.AggregateVolume.Value != 0)
                throw new InvalidOperationException("调试启动未静音");
            SetMaster(.36f);
            ToggleMute();
            if (Audio.AggregateVolume.Value != 0 || (cfg.Master, cfg.Muted) != originalVolume)
                throw new InvalidOperationException("调试期间不能解除静音或覆盖正式偏好");
            if (song != null)
                Open(song);
            else
                OpenExample();
            if (welcome != null || (song != null && history.Entries.Count != 1))
                throw new InvalidOperationException("项目打开失败");
            ReturnHome();
            Shot("recent", 600, () =>
            {
                NewDoc();
                Shot("new-project", 490, () =>
                {
                    dialogs.Peek().Submit!();
                    if (welcome != null || modal || doc.Path != null || !doc.Dirty || page != 0 || chart.Errors.Count != 0)
                        throw new InvalidOperationException("新建谱面异常");
                    ReturnHome();
                    var original = doc.Text;
                    OpenExample();
                    if (!modal)
                        throw new InvalidOperationException("缺少替换确认");
                    dialogs.Peek().Close();
                    if (doc.Text != original || !doc.Dirty)
                        throw new InvalidOperationException("取消后项目丢失");
                    EnterEditor();
                    ShowHome(true, true);
                    welcome!.Skip();
                    EnterEditor();
                    if (song != null)
                        Open(song);
                    OpenSettings();
                    Shot("master", 680, () =>
                    {
                        File.WriteAllText(Path.Combine(root, "welcome.txt"), $"OK  master={master.Value}  history={history.Entries.Count}  notes={chart.Notes.Count}");
                        Exit();
                    });
                });
            });
        }));
    }
}
