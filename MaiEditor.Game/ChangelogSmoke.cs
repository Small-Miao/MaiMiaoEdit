using osuTK.Input;
using SixLabors.ImageSharp;
namespace MaiEditor;

public partial class Studio
{
    void ChangelogSmoke()
    {
        var root = Path.GetFullPath("MaiEditor.VisualTests/changelog");
        Directory.CreateDirectory(root);
        void Shot(string name, Action next)
        {
            Scheduler.AddDelayed(async () =>
            {
                using var screen = await Host.TakeScreenshotAsync();
                await screen.SaveAsPngAsync(Path.Combine(root, name + ".png"));
                Scheduler.Add(next);
            }, 640);
        }
        ChangelogView Current() => dialogs.Peek().Card.Children.OfType<ChangelogView>().Single();
        ShowHome(false, false);
        Shot("home", () =>
        {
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
                    view.Select(1);
                    Shot("release", () =>
                    {
                        view.Navigate(Key.Left);
                        if (view.Index != 2)
                            throw new InvalidOperationException("上一版本错误");
                        view.Navigate(Key.Right);
                        if (view.Index != 1)
                            throw new InvalidOperationException("下一版本错误");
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
                            var editor = Current();
                            editor.Select(ReleaseNotes.All.Value.Count - 1);
                            Shot("oldest", () =>
                            {
                                editor.Navigate(Key.End);
                                Shot("end", () =>
                                {
                                    editor.Back();
                                    editor.Back();
                                    if (modal || welcome != null || page != 1 || !doc.Dirty || doc.Text != source)
                                        throw new InvalidOperationException("未恢复编辑状态");
                                    File.WriteAllText(Path.Combine(root, "result.txt"),
                                        $"OK versions={ReleaseNotes.All.Value.Count} scroll={at:0} home editor back adjacent dirty");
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
