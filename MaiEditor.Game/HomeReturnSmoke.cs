// 只使用本次测试目录内的谱面和恢复文件，验证标题栏、保存及放弃行为。
#if !ANDROID
using osuTK.Input;

namespace MaiEditor;

public partial class Studio
{
    void HomeReturnSmoke()
    {
        cfg.Muted = true;
        master.Value = 0;
        cfg.EditorMode = 1;
        var w = new WindowChecks(this, "home");
        string root = Directory.CreateDirectory(Path.GetFullPath("MaiEditor.VisualTests/home/" + Guid.NewGuid().ToString("N"))).FullName;
        string path = Path.Combine(root, "maidata.txt"), draft = Path.Combine(root, "recovery.txt");
        const string original = "&title=上次保存的版本\n&inote_5=\n(120){4}1,2,3,4,E";
        void Header(int x) => w.Do(() => w.Click(new(x, 20)), 405);
        void Choice(int x) => w.Do(() => w.InDialog(x, 218), 380);
        void Prompt() => w.Until("返回前提供保存、不保存、取消", () =>
            welcome == null && modal && dialogs.Peek().Card.Children.OfType<StudioButton>().Count() == 3);
        w.Do(() =>
        {
            File.WriteAllText(path, original);
            Open(path);
            ApplySource(Document.Set(doc.Text, "title", "尚未保存的修改"));
            WriteRecovery(draft);
        });
        Header(21);
        Prompt();
        w.Shot("prompt");
        Choice(326);
        w.Until("取消保留编辑和恢复副本", () => !modal && welcome == null && doc.Dirty &&
            File.ReadAllText(draft) == doc.Text && File.ReadAllText(path) == original);
        Header(78);
        Prompt();
        Choice(476);
        w.Until("不保存移除本次副本并关闭项目", () => welcome?.CanResume == false && !modal && !doc.Dirty &&
            doc.Path == null && !File.Exists(draft) && history.Entries.Count == 1 && File.ReadAllText(path) == original);
        w.Shot("discarded");
        w.Do(() => w.Press(Key.Escape));
        w.Do(() =>
        {
            w.Check(welcome != null, "Esc 不带回已放弃的谱面");
            OpenRecent(history.Entries[0]);
            w.Check(doc.Text == original && doc.Path == path && !doc.Dirty, "从最近项目重开上次保存版本");
            ApplySource(Document.Set(doc.Text, "title", "保留这次保存"));
            WriteRecovery(draft);
            File.WriteAllText(draft, "另一个窗口的副本");
        });
        Header(74);
        Prompt();
        Choice(638);
        w.Until("保存成功可继续编辑，保留其他窗口的恢复副本", () => welcome?.CanResume == true &&
            !doc.Dirty && File.ReadAllText(path) == doc.Text && doc.Text.Contains("保留这次保存") &&
            File.ReadAllText(draft) == "另一个窗口的副本");
        w.Do(() => w.Press(Key.Escape), 410);
        w.Until("继续编辑回到刚保存的文档", () => welcome == null && doc.Path == path);
        Header(17);
        w.Until("未修改时直接返回", () => welcome?.CanResume == true && !modal);
        w.Do(() =>
        {
            EnterEditor();
            cfg.EditorMode = 2;
            StartDocument(Document.Open(path), null, 1);
        }, 420);
        w.Until("进入 Simai 模式", () => simaiPane?.InitialFocus?.HasFocus == true && hiddenFraction == 0);
        w.Do(() =>
        {
            var view = (CodeView)simaiPane!.InitialFocus!;
            view.TestBuffer.Move(body.LastIndexOf('E'));
            view.TestTyping("9,");
            w.Click(new(62, 20));
        }, 400);
        Prompt();
        Choice(634);
        w.Until("语法错误阻止保存且保留输入", () => welcome == null && doc.Dirty && chart.Errors.Count > 0 &&
            modal && dialogs.Peek().Card.Width == 788 && body.Contains("9,") && !File.ReadAllText(path).Contains("9,"));
        w.Do(() => w.Press(Key.Escape), 400);
        Header(28);
        Prompt();
        Choice(477);
        w.Until("放弃 Simai 输入后无法恢复到错误内容", () => welcome?.CanResume == false && !doc.Dirty);
        w.Do(() =>
        {
            cfg.EditorMode = 1;
            StartDocument(new Document(original), null, 1);
            ApplySource(Document.Set(doc.Text, "title", "还没选择文件"));
        }, 405);
        Header(80);
        Prompt();
        Choice(638);
        w.Until("无路径时先选择保存位置", () => modal && dialogs.Peek().Card.Children.OfType<DialogField>().Any());
        w.Do(() => w.Press(Key.Escape), 410);
        w.Until("取消保存位置后保留原编辑", () => welcome == null && !modal && doc.Dirty && doc.Path == null);
        w.Do(() =>
        {
            StartDocument(new Document(original, Path.Combine(root, "missing", "maidata.txt")), null, 1);
            ApplySource(Document.Set(doc.Text, "title", "写入失败保留修改"));
        });
        Header(82);
        Prompt();
        Choice(638);
        w.Until("目标路径不可写时保留编辑，不返回起始页", () => welcome == null && doc.Dirty &&
            doc.Get("title") == "写入失败保留修改" && !File.Exists(doc.Path));
        w.Do(() =>
        {
            if (modal) dialogs.Peek().Close();
            StartDocument(Document.Open(path), null, 1);
            review = new ReviewState(doc.Text, doc.Text) { Draft = "尚未提交的审阅意见" };
        });
        Header(50);
        Prompt();
        Choice(638);
        w.Until("保存不会静默丢掉未提交的审阅草稿", () => welcome == null && !modal &&
            review?.Draft == "尚未提交的审阅意见" && UnsavedWork);
        w.Do(() =>
        {
            StartDocument(new Document(original), null, 0);
            ApplySource(Document.Set(doc.Text, "title", "无路径副本"));
            SelectBackdrop(false, Path.Combine(AssetRoot, "MaiEditor.png"));
            string project = Directory.CreateDirectory(Path.Combine(root, "first-save")).FullName;
            string file = Path.Combine(project, "maidata.txt");
            Save(file);
            Open(file);
            w.Check(imagePath == Path.Combine(project, "bg.png") && File.Exists(imagePath) &&
                backdrop != null && doc.Get("title") == "无路径副本", "首次保存时把无路径副本的 BG 一起写入，重开仍可用");
        });
        w.Run();
    }
}
#endif
