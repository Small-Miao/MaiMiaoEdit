using osuTK.Input;
using SixLabors.ImageSharp;
namespace MaiEditor;

public partial class Studio
{
    void ChangelogSmoke()
    {
        var root = Path.GetFullPath("MaiEditor.VisualTests/changelog");
        Directory.CreateDirectory(root);
        double homeDeadline = Clock.CurrentTime + 12000;
        void Shot(string name, Action next)
        {
            Scheduler.AddDelayed(async () =>
            {
                using var screen = await Host.TakeScreenshotAsync();
                if (name == "home")
                {
                    // 更新线程的淡入可能已经结束，绘制线程仍在提交之前的空白帧。
                    // 只在屏幕左下区域已经绘制出薄荷色「新建项目」按钮后保存。
                    int ready = 0;
                    for (int y = screen.Height / 2; y < screen.Height * 9 / 10; y += 8)
                    for (int x = 0; x < screen.Width / 2; x += 8)
                        if (screen[x, y] is { R: < 145, G: > 185, B: > 145 }) ready++;
                    if (ready < 20)
                    {
                        Scheduler.Add(() =>
                        {
                            if (Clock.CurrentTime >= homeDeadline) throw new TimeoutException("起始页未显示");
                            Shot(name, next);
                        });
                        return;
                    }
                }
                await screen.SaveAsPngAsync(Path.Combine(root, name + ".png"));
                Scheduler.Add(next);
            }, 640);
        }
        ChangelogView Current() => dialogs.Peek().Card.Children.OfType<ChangelogView>().Single();
        ShowHome(false, false);
        Shot("home", () =>
        {
            if (modal) throw new InvalidOperationException("启动不应自动弹出更新日志");
            ShowChangelog();
            var view = Current();
            Shot("listing", () =>
            {
                view.Navigate(Key.PageDown);
                Shot("scrolled", () =>
                {
                    double at = view.Listing.Current;
                    if (at <= 100)
                        throw new InvalidOperationException("版本列表未滚动");
                    view.Select(0);
                    Shot("release", () =>
                    {
                        view.Navigate(Key.Left);
                        if (view.Index != 1)
                            throw new InvalidOperationException("上一版本错误");
                        view.Navigate(Key.Right);
                        if (view.Index != 0)
                            throw new InvalidOperationException("未返回当前发布版本");
                        dialogs.Peek().Back!();
                        if (view.Index != -1 || Math.Abs(at - view.Listing.Current) > 3)
                            throw new InvalidOperationException("返回时列表位置变动");
                        view.Back();
                        if (modal || welcome == null)
                            throw new InvalidOperationException("未返回起始页");
                        StartDocument(new Document(Document.Demo), null, 1);
                        Commit(body + " ");
                        var source = doc.Text;
                        if (!doc.Dirty)
                            throw new InvalidOperationException("测试谱面缺少修改");
                        Shot("editor", () =>
                        {
                            ShowChangelog();
                            if (modal) throw new InvalidOperationException("编辑器不能打开更新日志");
                            ShowHome(false, true);
                            ShowChangelog();
                            var editor = Current();
                            editor.Select(ReleaseNotes.All.Value.Count - 1);
                            Shot("oldest", () =>
                            {
                                editor.Navigate(Key.End);
                                Shot("end", () =>
                                {
                                    editor.Back();
                                    editor.Back();
                                    if (modal || welcome == null) throw new InvalidOperationException("未回到欢迎页");
                                    EnterEditor();
                                    if (modal || welcome != null || page != 1 || !doc.Dirty || doc.Text != source)
                                        throw new InvalidOperationException("未恢复编辑状态");
                                    File.WriteAllText(Path.Combine(root, "result.txt"),
                                        $"OK versions={ReleaseNotes.All.Value.Count} scroll={at:0} home editor back adjacent dirty latest={ReleaseNotes.All.Value[0].Version}");
                                    Exit();
                                });
                            });
                        });
                    });
                });
            });
        });
    }
}
