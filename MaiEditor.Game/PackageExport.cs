#if !ANDROID
using MaiEditor.Collaboration;
namespace MaiEditor;

public partial class Studio
{
    static string PackageSize(long bytes) => bytes < 1048576 ? $"{Math.Max(1, bytes / 1024)} KiB" : $"{bytes / 1048576d:0.#} MiB";

    string PackageName()
    {
        var invalid = Path.GetInvalidFileNameChars();
        string safe = new string(title.Where(c => !invalid.Contains(c)).Take(72).ToArray()).Trim(' ', '.');
        if (safe.Length > 0 && char.IsHighSurrogate(safe[^1])) safe = safe[..^1];
        // 歌名可能是 Windows 保留的设备名，连带扩展名也无法保存。
        string stem = safe.Split('.')[0].TrimEnd().ToUpperInvariant();
        if (stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
            stem.Length == 4 && stem[..3] is "COM" or "LPT" && "123456789¹²³".Contains(stem[3]))
            safe = "_" + safe;
        return (safe.Length == 0 ? "MaiEditor" : safe) + ChartPackage.Extension;
    }

    void RequirePackageWriter()
    {
        if (EditingGesture || full) throw new InvalidOperationException("请先结束当前操作");
        if (!InRoom) return;
        if (roomClient is not { Online: true, Busy: false } client || client.Current == null ||
            sentEdit != default || roomSheet?.Revision != client.Current.Revision || doc.Text != client.Current.Source)
            throw new InvalidOperationException("请等待房间同步完成后再导出");
        if (client.Self is not { Role: not RoomRole.Viewer }) throw new InvalidOperationException("旁观者不能导出房间谱面");
    }

    void PackageAssetList(IReadOnlyList<string> paths)
    {
        var d = Popup("Alpha 素材清单", 810, 604);
        const int rows = 10;
        int offset = 0;
        var entries = Enumerable.Range(0, rows).Select(i => d.Caption("", 30, 112 + i * 40, 16, bright)).ToArray();
        foreach (var entry in entries)
        {
            entry.MaxWidth = 750;
            ((SpriteText)entry).Truncate = true;
        }
        void Show(int delta)
        {
            offset = Math.Clamp(offset + delta, 0, (paths.Count - 1) / rows * rows);
            for (int i = 0; i < rows; i++)
                entries[i].Text = i + offset < paths.Count ? paths[i + offset] : "";
            d.Status.Text = $"{offset + 1} – {Math.Min(paths.Count, offset + rows)}    /    {paths.Count}";
        }
        d.Button("上一页", 356, 534, 126, 46, () => Show(-rows));
        d.Button("下一页", 494, 534, 126, 46, () => Show(rows));
        d.Button("关闭", 632, 534, 148, 46, d.Close, true);
        d.Scroll = direction => Show(direction * rows);
        Show(0);
    }

    void ExportPackageDialog()
    {
        scriptFlush?.Invoke();
        RequirePackageWriter();
        if (doc.HasConflict || doc.ProjectWarning!=null) { ShowCompanionChoice(); return; }
        if (doc.Project == null || InRoom) { PreparedExport(null); return; }
        if (!ReadyToSave()) return;
        var copy = doc.WorkCopy();
        RunJob("准备工程包", job =>
        {
            var files = copy.PrepareSave(job.Progress,job.Token);
            return () => PreparedExport(files);
        });
    }

    void PreparedExport(ProjectFiles? files)
    {
        bool local = !InRoom || roomHost != null;
        bool canReview = review != null ? !review.HasDraft : doc.Dirty && doc.Path != null;
        bool includeReview = canReview && review != null;
        var sourceText = doc.Text;
        var attached = new List<PackageAsset>();
        var details = new List<string>();
        long attachedBytes = 0;
        int missing = 0;
        if (local)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in AlphaPackage.References(sourceText, doc.Level, chart))
            {
                var relative = AlphaPackage.Normalize(raw);
                if (relative != null && !seen.Add(relative)) continue;
                var path = relative == null ? null : AlphaAssets.Resolve(alphaFolder, relative, Path.GetExtension(relative));
                if (path == null)
                {
                    // 两种内置字体允许使用系统回退，不要求曲目额外提供字体文件。
                    if (raw is "Allerta-Regular.ttf" or "NotoSansSC-VF.ttf") continue;
                    missing++;
                    details.Add("未附带    ·    " + (relative ?? "不支持的路径"));
                    continue;
                }
                var bytes = new FileInfo(path).Length;
                if (bytes < 12 || bytes > AlphaPackage.Limit(Path.GetExtension(path)) || attached.Count >= AlphaPackage.MaxFiles)
                {
                    missing++;
                    details.Add("超限或为空    ·    " + relative);
                    continue;
                }
                attached.Add(new(relative!, path) { SourceRoot = alphaFolder });
                attachedBytes += bytes;
                details.Add(PackageSize(bytes) + "    ·    " + relative);
            }
        }
        bool includeAlpha = !InRoom && attached.Count > 0;
        bool canProject = files != null, includeProject = false;
        int extra = (details.Count > 0 ? 58 : 0) + (canProject ? 58 : 0);
        var d = Popup("导出谱面包", 842, 616 + extra, FontAwesome.Solid.Archive);
        d.Caption(title, 30, 110, 23, bright, true).MaxWidth = 780;
        d.Caption("完整 maidata.txt    ·    全部难度    ·    包含当前已确认的修改", 30, 150, 16, cyan, true);
        d.Card.Add(Block(30, 183, 782, 1, line));

        Func<string?> Option(string label, int y, string? path)
        {
            var file = local && !string.IsNullOrEmpty(path) && File.Exists(path) ? new FileInfo(path) : null;
            bool selected = file != null;
            d.Check(label, 30, y, 226, () => selected, value => selected = value, file != null);
            var info = d.Caption(file == null ? local ? "未载入" : "房间成员仅导出谱面与审阅"
                : $"{PackageSize(file.Length)}    ·    {file.Name}", 294, y + 21, 16, file == null ? muted : bright);
            info.MaxWidth = 506;
            ((SpriteText)info).Truncate = true;
            return () => selected ? file?.FullName : null;
        }

        var musicFile = Option("音乐   BGM", 207, audioFile);
        var picture = Option("背景   BG", 265, imagePath);
        var movie = Option("视频   PV", 323, moviePath);
        d.Check("审阅记录", 30, 381, 226, () => includeReview, value => includeReview = value, canReview);
        d.Caption(review == null ? canReview ? "以上次保存为原稿，与当前版本对照" : "尚无对照，可从 Review 创建"
            : review.HasDraft ? "有未发送的草稿，请先发送或清空" : $"含原稿、{review.Marks.Count} 条批注和全部回复",
            294, 402, 16, canReview ? bright : muted);
        if (details.Count > 0)
        {
            d.Check("Alpha 素材", 30, 439, 226, () => includeAlpha, value => includeAlpha = value, attached.Count > 0);
            string summary = $"{attached.Count} 个    ·    " + (attachedBytes > 0 ? PackageSize(attachedBytes) : "0 KiB");
            if (missing != 0) summary += $"    ·    {missing} 个未附带";
            d.Caption(summary, 294, 460, 16, missing > 0 ? gold : bright).MaxWidth = 384;
            d.Button("查看清单", 688, 439, 124, 42, () => PackageAssetList(details));
        }
        if (canProject)
        {
            d.Check("附带工程源 .mme", 30, 381 + extra, 240, () => includeProject, value => includeProject = value, true);
            d.Caption("供谱师继续编辑，关闭时导出玩家包", 294, 402 + extra, 16, cyan);
        }
        d.Card.Add(Block(30, 448 + extra, 782, 1, line));
        d.Caption("收件人可将 .maiz 文件拖入 MaiEditor。请只分享有权分发的谱面和素材。", 30, 483 + extra, 16);
        d.Caption("大型谱面或附带 Alpha 素材的谱面包需用新版打开。包内不含聊天或房间邀请。", 30, 513 + extra, 16);
        d.Actions("选择位置", () =>
        {
            RequirePackageWriter();
            if (sourceText != doc.Text) throw new InvalidOperationException("谱面已更新，请重新确认素材清单");
            if (includeAlpha && attachedBytes > AlphaPackage.MaxBytes)
                throw new InvalidOperationException("Alpha 素材合计超过 768 MiB，请减少素材或取消勾选");
            double position = Time;
            var snapshot = includeReview ? review != null ? AuditSnapshot() :
                new ReviewData(doc.SavedStandard, files?.Standard ?? doc.Text, [], doc.Level, position) : null;
            string exported = files?.Standard ?? doc.Text;
            if (snapshot != null) snapshot = snapshot with { After = exported };
            var package = new ChartPackage(exported, doc.Level, snapshot?.Position ?? position, snapshot,
                musicFile(), picture(), movie(), includeAlpha ? attached : null)
                { Companion = includeProject ? files?.Companion : null, CompiledProject = canProject };
            d.Close();
            Browse(FileModeChoice.ExportPackage, path => Scheduler.Add(() => Safe(() => WritePackage(path, package))));
        });
    }

    void WritePackage(string path, ChartPackage package)
    {
        RequirePackageWriter();
        if (InRoom && doc.Text != package.Text) throw new InvalidOperationException("房间已更新，请重新导出");
        PackageJob("导出谱面包", (token, progress) =>
        {
            package.Write(path, token, progress);
            return new FileInfo(path).Length;
        }, bytes =>
        {
            var d = Popup("谱面包已导出", 804, 331, FontAwesome.Solid.Check);
            var label = d.Caption(path, 30, 116, 17, cyan, true);
            label.MaxWidth = 742;
            ((SpriteText)label).Truncate = true;
            d.Caption(PackageSize(bytes) + "    ·    " + (package.Review == null ? "不含审阅" :
                $"含原稿及 {package.Review.Marks.Length} 条批注") + "    ·    拖入 MaiEditor 即可打开", 30, 169, 16, bright);
            d.Button("复制文件路径", 30, 218, 180, 46, () => { roomClipboard.SetText(path); d.Status.Text = "已复制路径"; });
            d.Button("完成", 625, 218, 149, 46, d.Close, true);
            d.Submit = d.Close;
        }, package.Text);
    }
}
#endif
