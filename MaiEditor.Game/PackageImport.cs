#if !ANDROID
using System.Threading;
using MaiEditor.Collaboration;
using osu.Framework.Platform;

namespace MaiEditor;

public partial class Studio
{
    IWindow? dropWindow;
    string? queuedDrop;
    bool multipleDrops;
    string importRoot => Path.Combine(smoke ? Path.GetFullPath("MaiEditor.VisualTests/packages") : AppContext.BaseDirectory, "Map");

    protected override void Dispose(bool isDisposing)
    {
        if (isDisposing && dropWindow != null)
        {
            dropWindow.DragDrop -= QueueFileDrop;
            dropWindow = null;
        }
        if (isDisposing)
        {
            movieExport?.Cancel.Cancel();
            updateCancellation?.Cancel();
            ReleaseAlphaAudio();
            ClearAlphaImages();
            comboNumber.Glyphs?.Dispose();
            summaryTicks?.Dispose();
        }
        base.Dispose(isDisposing);
    }

    static bool IsPackage(string file) => file.EndsWith(ChartPackage.Extension, StringComparison.OrdinalIgnoreCase) ||
        file.EndsWith(ReviewFile.Extension, StringComparison.OrdinalIgnoreCase);

    // 系统窗口按文件发送事件。回到更新线程合并同一次拖入，不让后一个文件替换前一个。
    void QueueFileDrop(string path) => Scheduler.Add(() =>
    {
        if (queuedDrop != null) { multipleDrops = true; return; }
        queuedDrop = path;
        Scheduler.AddDelayed(() =>
        {
            queuedDrop = null;
            if (multipleDrops) { multipleDrops = false; Msg(Ui.Tr("一次请只拖入一个文件")); return; }
            if (modal || settings != null || full || EditingGesture || InRoom)
            {
                Msg(InRoom ? Ui.Tr("请先离开协作房间，再打开文件") : Ui.Tr("请先结束当前操作，再拖入文件"));
                return;
            }
            if (!IsPackage(path) && !ProjectInput(path)) { Msg(Ui.Tr("请拖入 .maiz、.maireview、.osz 或视频文件")); return; }
            Safe(() => Open(path));
        }, 100);
    });

    void PackageJob<T>(string caption, Func<CancellationToken, Action<double>, T> work, Action<T> finish, string? exportSource = null)
    {
        var d = Popup(caption, 686, 240, FontAwesome.Solid.Archive);
        var info = d.Caption(Ui.Tr("正在校验谱面与审阅…"), 30, 120, 18, bright);
        d.Status.MaxWidth = 624;
        var cancel = new CancellationTokenSource();
        int percent = -1;
        d.Closed += cancel.Cancel;
        d.RefreshPanel = () =>
        {
            int value = Volatile.Read(ref percent);
            if (value >= 0) info.Text = Ui.F($"正在处理素材    ·    {value}%");
        };
        d.Status.Text = Ui.Tr("按 Esc 取消");
        RunFileTask(() => work(cancel.Token, p => Volatile.Write(ref percent, (int)(p * 100))), (value, error) =>
        {
            d.Closed -= cancel.Cancel;
            cancel.Dispose();
            if (!d.Current) return;
            d.RefreshPanel = null;
            if (error is ChartSyntaxException fault && exportSource == doc.Text)
            {
                d.Close();
                ShowSyntaxProblem(fault);
                return;
            }
            if (error != null)
            {
                d.Status.Text = "";
                info.Text = error is FormatException or IOException or UnauthorizedAccessException
                    ? error.Message : Ui.Tr("无法处理谱面包，请确认文件完整且版本兼容");
                info.MaxWidth = 624;
                return;
            }
            d.Close();
            Safe(() => finish(value));
        });
    }

    void OpenChartPackage(string path)
    {
        RequireFreeEditor();
        if (welcome == null && doc.Path == null && !UnsavedWork && doc.Text == Document.Empty && !smoke)
            ShowHome(false, false);
        DocumentTask(Ui.Tr("打开谱面包"), () => ChartPackage.Inspect(path), preview =>
        {
            void Import(bool media) => PackageJob(Ui.Tr("导入谱面包"),
                (token, progress) => ChartPackage.Import(path, importRoot, preview.Digest, media, token, progress, preview),
                LoadImport);

            if (!preview.HasMedia && !UnsavedWork)
            {
                Import(false);
                return;
            }
            var d = Popup(Ui.Tr("导入谱面包"), 834, 480, FontAwesome.Solid.Archive);
            d.Caption(preview.Title, 30, 112, 23, bright, true).MaxWidth = 760;
            d.Caption(levels[preview.Level] + "    ·    " + Stamp(preview.Position) + "    ·    " +
                (preview.Comments is int n ? Ui.F($"含原稿与 {n} 条批注") : Ui.Tr("无审阅记录")), 30, 153, 17, cyan, true);
            var media = preview.Items.Where(i => i.RelativePath == null && i.Name is not (ChartPackage.ChartName or ChartPackage.ReviewName))
                .Select(i => i.Name + "   " + PackageSize(i.Bytes)).ToList();
            var alpha = preview.Items.Where(i => i.RelativePath != null).ToArray();
            if (alpha.Length > 0)
            {
                media.Add(Ui.F($"Alpha   {alpha.Length} 个   ") + PackageSize(alpha.Sum(i => i.Bytes)));
                d.Button(Ui.Tr("素材清单"), 672, 310, 130, 40, () => PackageAssetList(alpha.Select(i =>
                    PackageSize(i.Bytes) + "    ·    " + i.RelativePath).ToArray()));
            }
            d.Caption(media.Count > 0 ? string.Join("    ·    ", media) : Ui.Tr("未附带素材"), 30, 210, 16, bright).MaxWidth = 766;
            d.Caption(Ui.Tr("将导入程序目录下的 Map 文件夹，可从「最近项目」打开。原包保持不变。"), 30, 255, 16);
            if (preview.HasMedia) d.Caption(Ui.Tr("只载入可信来源的素材。也可以跳过全部素材，保留谱面和审阅。"), 30, 293, 16);
            if (UnsavedWork)
                d.Caption(Ui.Tr("打开后会放弃当前未保存的改动和批注。需要保留时请先取消并保存。"), 30, 352, 17, gold, true);
            if (preview.HasMedia)
                d.Button(preview.Comments != null ? Ui.Tr("仅谱面与审阅") : Ui.Tr("仅导入谱面"), 30, 410, 184, 46, () =>
                {
                    void WithoutMedia() { d.Close(); Import(false); }
                    if (UnsavedWork)
                        Confirm(Ui.Tr("放弃未保存的更改？"), Ui.Tr("跳过素材仍会切换项目。请先保存需要保留的谱面和批注。"),
                            Ui.Tr("放弃并打开"), () => { }, WithoutMedia);
                    else WithoutMedia();
                });
            d.Actions(UnsavedWork ? Ui.Tr("放弃并打开") : Ui.Tr("导入并打开"), () => { d.Close(); Import(true); }, UnsavedWork ? EditorTheme.Danger : cyan);
        }, Ui.Tr("正在读取 .maiz 清单与谱面…"));
    }

    void LoadImport(ImportedChart project)
    {
        var next = Document.Open(project.File);
        next.Level = project.Level;
        StartDocument(next, null, 1);
        if (project.Music != null) Safe(() => ChangeTrack(project.Music));
        string folder = Path.GetDirectoryName(project.File)!;
        LoadBackgroundFiles(project.Background, project.Video);
        Remember();
        if (project.Review != null) AttachImportedReview(project.Review, folder);
        else Seek(project.Position);
        Msg(project.Review == null ? Ui.Tr("已导入谱面包") : Ui.Tr("已导入谱面、原稿与讨论"));
    }

    // 仅自动接入本程序创建的项目目录，不读取普通曲包中恰好同名的文件。
    void CheckImportedReview(string folder)
    {
        if (!string.Equals(Path.GetFileName(doc.Path), ChartPackage.ChartName, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Path.GetDirectoryName(folder), importRoot, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(Path.GetDirectoryName(folder), Path.Combine(data, "Imports"), StringComparison.OrdinalIgnoreCase)) return;
        var path = Path.Combine(folder, ChartPackage.ReviewName);
        if (!File.Exists(path) || new FileInfo(path).LinkTarget != null) return;
        // 文件选择与未保存确认会在当前回调结束时退栈，避免把它们留在读取对话框之下。
        var opened = doc;
        Scheduler.Add(() =>
        {
            if (doc != opened || modal || InRoom) return;
            DocumentTask(Ui.Tr("恢复审阅"), () => ReviewFile.Read(path), package => AttachImportedReview(package.Data, folder));
        });
    }

    void AttachImportedReview(ReviewData snapshot, string folder)
    {
        // 重开时新版取磁盘上最新的 maidata.txt，审阅文件只提供原稿和讨论。
        if (doc.Level != snapshot.Level) { doc.Level = snapshot.Level; Reload(); }
        review = new(snapshot.Before, snapshot.After)
        {
            SourceLabel = Ui.Tr("谱面包原稿"),
            File = Path.Combine(folder, ChartPackage.ReviewName),
            Marks = [.. snapshot.Marks]
        };
        EnterReview();
        Seek(snapshot.Position);
    }
}
#endif
