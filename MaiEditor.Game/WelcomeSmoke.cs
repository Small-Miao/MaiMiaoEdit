using SixLabors.ImageSharp;
namespace MaiEditor;

public partial class Studio
{
    void OpenSmokeExample(bool alpha = false)
    {
        StartDocument(new Document(alpha ? Document.AlphaDemo : Document.Demo), DemoTrack.Create(data), alpha ? 3 : 1);
        Seek(1120);
    }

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
            SetMaster(.36f);
            ToggleMute();
            if (Audio.AggregateVolume.Value != 0)
                throw new InvalidOperationException("静音未应用");
            ToggleMute();
            if (Math.Abs(Audio.AggregateVolume.Value - .36) > .001)
                throw new InvalidOperationException("总音量未恢复");
            if (song != null)
                Open(song);
            else
                OpenSmokeExample();
            if (welcome != null || (song != null && history.Entries.Count != 1))
                throw new InvalidOperationException("项目打开失败");
            ReturnHome();
            Shot("recent", 600, () =>
            {
                NewDoc();
                Shot("new-project", 490, () =>
                {
                    dialogs.Peek().Submit!();
                    if (welcome != null || modal || doc.Path == null || doc.Dirty || page != 0 || chart.Errors.Count != 0)
                        throw new InvalidOperationException("新建谱面异常");
                    doc.Change(Document.Set(doc.Text, "title", "取消后保留"));
                    var original = doc.Text;
                    ReturnHome();
                    if (!modal) throw new InvalidOperationException("缺少返回确认");
                    dialogs.Peek().Close();
                    if (welcome != null || doc.Text != original || !doc.Dirty)
                        throw new InvalidOperationException("取消后项目丢失");
                    doc.Undo();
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
