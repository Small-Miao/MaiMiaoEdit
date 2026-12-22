#if !ANDROID && !WEB
using osuTK.Input;

namespace MaiEditor;

public partial class Studio
{
    void ModeSmoke()
    {
        var w = new WindowChecks(this, "editor-modes");
        ShowHome(false, false);
        ShowFirstRun();
        w.Until("新用户选择编辑方式", () => modal && dialogs.Peek().IsLoaded && dialogs.Peek().Alpha > .95f && cfg.EditorMode == 0);
        w.Do(() => w.Press(Key.Escape));
        w.Until("需完成首次模式选择", () => modal && cfg.EditorMode == 0 && dialogs.Peek().Status.Text.ToString().Contains("请选择"));
        w.Shot("01-wizard");
        w.Do(() => w.InDialog(694, 455));
        w.Shot("02-simai");
        w.Do(() => w.InDialog(100, 556));
        w.Do(() => w.InDialog(207, 454), 350);
        w.Shot("03-vm");
        w.Do(() => w.Press(Key.Escape));
        w.Do(() => w.InDialog(700, 460), 350);
        w.Do(() => w.InDialog(655, 444), 350);
        w.Do(() => w.InDialog(819, 561), 350);
        w.Until("向导选用 Simai 并关闭自动下载", () => !modal && cfg.EditorMode == 2 && !cfg.AutoUpdate);
        string text = "&title=Simai\n&lv_5=13\n&inote_5=\n(120){8}\n1,2,3,4,\n5,6,7,8,\n1,2,3,4,\nE";
        w.Do(() => { StartDocument(new Document(text), null, 1); Seek(500); });
        w.Until("文本区在左，圆盘在右", () => simaiPane != null && page == simaiPage && centre.X > scriptWidth && PreviewIndicatorsVisible && !modal);
        w.Shot("04-split");
        CodeView View() => (CodeView)simaiPane!.InitialFocus!;
        w.Do(() =>
        {
            var view = View();
            w.Click(view.ToSpaceOfOtherDrawable(view.TestCell(2, 0), stage));
            var buffer = view.TestBuffer;
            buffer.Move(buffer.Text.IndexOf("5,6", StringComparison.Ordinal));
            view.TestTyping("2/");
        });
        w.Until("输入后实时重建预览", () => body.Contains("2/5,6") && chart.Notes.Count == 13);
        w.Shot("05-text-change");
        w.Do(() => View().TestTyping("\n&inote_2=1,2,3,E"));
        w.Until("拦截整份谱面字段且不改其他难度", () => !doc.Text.Contains("inote_2") && View().TestBuffer.Text == body && simaiPane!.Status.Text.ToString().Contains("只能"));
        w.Do(() => w.Press(Key.Z, true));
        w.Until("文本撤销", () => doc.Text == text);
        w.Do(() => w.Press(Key.Y, true));
        w.Until("文本重做", () => body.Contains("2/5,6"));
        w.Do(() => w.Press(Key.Enter, true));
        w.Until("从光标试听", () => Playing);
        w.Do(() => w.Press(Key.Enter, true));
        w.Until("再次按下暂停", () => !Playing);
        w.Do(() => w.Press(Key.F5));
        w.Until("全屏预览收起正文", () => full && simaiPane == null);
        w.Do(() => w.Press(Key.Escape));
        w.Until("退出预览恢复分屏和输入焦点", () => !full && simaiPane != null && View().HasFocus);
        w.Do(() => w.Press(Key.F6));
        w.Until("F6 切换保留正文", () => cfg.EditorMode == 1 && page == 1 && simaiPane == null && body.Contains("2/5,6"));
        w.Shot("06-visual");
        w.Do(() => w.Press(Key.Z, true));
        w.Until("可视化撤销文本操作", () => doc.Text == text && chart.Notes.Count == 12);
        w.Do(() => w.Click(new(W - 460, 19)));
        w.Until("顶部切换 Simai", () => page == simaiPage && simaiPane != null && cfg.EditorMode == 2);
        w.Until("切换后直接输入正文", () => View().HasFocus);
        w.Do(() =>
        {
            View().TestBuffer.Move(body.LastIndexOf('E'));
            View().TestTyping(new string(' ', 33000) + "3,");
        });
        w.Do(() => w.Press(Key.F2), 45);
        w.Until("大谱校验尚未结束时返回编排仍写入最新文本", () => cfg.EditorMode == 1 && page == 1 && body.Length > 33000 && chart.Notes.Count == 13);
        w.Do(() => w.Press(Key.Z, true));
        w.Until("大谱切换只写一条撤销记录", () => doc.Text == text && chart.Notes.Count == 12);
        w.Do(() => w.Press(Key.F6));
        w.Until("可再次进入分屏", () => simaiPane != null && page == simaiPage);
        w.Do(() => w.Click(new(W - 540, 19)));
        w.Until("顶部返回 VM", () => page == 1 && simaiPane == null && cfg.EditorMode == 1);
        w.Do(() => { ReturnHome(); updatePhase = UpdatePhase.Latest; });
        w.Do(() => w.Click(new(1061, H - 38)), 550);
        w.Until("起始页可查看 GitHub 更新", () => modal && updatePhase == UpdatePhase.Latest);
        w.Shot("07-current");
        w.Do(() =>
        {
            updateAsset = new(new Version(1, 2, 3), Updates.DesktopPlatform.Current(), 210_000_000, new string('A', 64));
            updatePhase = UpdatePhase.Downloading;
            downloaded = .48;
        });
        w.Shot("08-download");
        w.Do(() => w.InDialog(475, 386));
        w.Until("收起更新面板后保留下载状态", () => !modal && updatePhase == UpdatePhase.Downloading);
        w.Do(() =>
        {
            EnterEditor();
            updatePhase = UpdatePhase.Ready;
            OpenUpdates();
            w.Check(RestartBlocker() == null, "已保存的谱面可重启");
            doc.Change(text.Replace("2,3,4", "4,3,2"));
            w.Check(RestartBlocker()?.Contains("保存当前谱面") == true, "拦截尚未保存的谱面");
        });
        w.Shot("09-ready");
        w.Do(() => w.Press(Key.Escape));
        w.Until("稍后更新保留文档", () => !modal && doc.Dirty);
        w.Run();
    }
}
#endif
