// 在后台校验并准备独立副本。工作完成且对话框仍有效时才切换当前文档。
using System.Threading;
using System.Threading.Tasks;
using MaiEditor.Collaboration;
using ManagedBass;

namespace MaiEditor;

public partial class Studio
{
#if ANDROID
    static string SourceRoot => Projects;
#else
    string SourceRoot => importRoot;

    void PickProjectSource(bool video) => Browse(video ? FileModeChoice.VideoProject : FileModeChoice.Osz,
        path => Scheduler.Add(() => Safe(() => Open(path))));
#endif

    static bool ProjectInput(string name) => name.EndsWith(".osz", StringComparison.OrdinalIgnoreCase) || IsVideo(name);

    void FromSource(string name, Func<CancellationToken, Stream> read)
    {
#if ANDROID
        RequireOffline();
#else
        RequireFreeEditor();
#endif
        if (welcome == null && doc.Path == null && doc.Text == Document.Empty && !UnsavedWork && !smoke)
            ShowHome(false, false);
        if (UnsavedWork)
            Confirm(Ui.Tr("放弃未保存的更改？"), Ui.Tr("成功新建后将替换当前谱面。需要保留时请先取消并保存。"), Ui.Tr("放弃并新建"), () => { }, Begin);
        else Begin();

        void Begin()
        {
            if (IsVideo(name))
            {
                SourceJob(Ui.Tr("从视频新建"), Ui.Tr("正在复制 PV 并提取音轨…"), (token, report) =>
                {
                    using var file = read(token);
                    return MediaProject.FromVideo(SourceRoot, name, file, VideoAudio.Extract, token, report);
                }, p => AcceptProject(p, Ui.Tr("已载入 PV 并提取音轨，可在 Timing 调整 BPM 和偏移")));
            }
            else
                SourceJob(Ui.Tr("从 .osz 新建"), Ui.Tr("正在读取难度和节拍…"),
                    (token, _) => OszArchive.Open(read(token), token), ChooseDifficulty);
        }
    }

    void SourceJob<T>(string caption, string work, Func<CancellationToken, Action<double>, T> run, Action<T> finish)
        where T : class, IDisposable
    {
        var original = doc;
        string before = doc.Text;
        string? originalPath = doc.Path;
        var d = Popup(caption, 744, 254);
        var info = d.Caption(work, 30, 119, 18, bright);
        info.MaxWidth = 684;
        ((SpriteText)info).Truncate = true;
        var stop = d.Button(Ui.Tr("取消"), 562, 184, 152, 46, d.Close);
        int percent = -1;
        var cancel = new CancellationTokenSource();
        d.Closed += cancel.Cancel;
        d.RefreshPanel = () =>
        {
            int value = Volatile.Read(ref percent);
            if (value >= 0) d.Status.Text = Ui.F($"处理素材    ·    {value}%");
        };
        _ = Task.Run(() =>
        {
            T? result = null;
            Exception? error = null;
            try { result = run(cancel.Token, p => Volatile.Write(ref percent, (int)(p * 100))); }
            catch (Exception e) { error = e; }
            Scheduler.Add(() =>
            {
                d.Closed -= cancel.Cancel;
                cancel.Dispose();
                if (!d.Current)
                {
                    result?.Dispose();
                    return;
                }
                d.RefreshPanel = null;
                if (error != null) { Fail(error); return; }
                if (original != doc || before != doc.Text || originalPath != doc.Path || InRoom)
                {
                    Fail(new InvalidOperationException(Ui.Tr("当前项目已变化，请重新选择文件")));
                    return;
                }
                d.Close();
                try { finish(result!); }
                catch (Exception e) { Fail(e); }

                void Fail(Exception e)
                {
                    result?.Dispose();
#if !ANDROID
                    if (e is FFmpegUnavailable && d.Current)
                    {
                        d.Close();
                        ShowFFmpegHelp(e.Message);
                        return;
                    }
#endif
                    string message = e switch
                    {
                        InvalidDataException => Ui.Tr("无法读取压缩包，请检查文件是否完整且未加密"),
                        FormatException or IOException or UnauthorizedAccessException or InvalidOperationException => e.Message,
                        _ => Ui.Tr("无法读取所选素材，请检查文件和编码")
                    };
                    if (!d.Current) { Msg(message); return; }
                    info.Text = message;
                    d.Status.Text = Ui.Tr("未更改当前项目");
                    stop.Set(Ui.Tr("关闭"), 16, 152, false);
                }
            });
        });
    }

    void ChooseDifficulty(OszArchive source)
    {
        var maps = source.Options;
        void Import(int i)
        {
            SourceJob(Ui.Tr("从 .osz 新建"), Ui.Tr("正在提取音频和背景…"), (token, report) =>
            {
                using (source)
                {
                    var project = source.Create(SourceRoot, i, token, report);
                    try
                    {
                        // 文件头正确也可能是截断的音频。只解码一小段，不播放，不替换当前音轨。
                        int handle = Bass.CreateStream(project.Music, 0, 0, BassFlags.Decode);
                        if (handle == 0) throw new FormatException(Ui.Tr("无法解码此难度的音频，请检查文件或选择其他难度"));
                        try
                        {
                            if (Bass.ChannelGetData(handle, new byte[4096], 4096) <= 0)
                                throw new FormatException(Ui.Tr("曲包音频缺少可解码的内容"));
                        }
                        finally { Bass.StreamFree(handle); }
                        return project;
                    }
                    catch { project.Dispose(); throw; }
                }
            }, project => AcceptProject(project, maps[i].MissingBackground ? Ui.Tr("已载入音频和节拍，未找到可用的 BG") :
                Ui.F($"已从 .osz 新建    ·    {maps[i].Points} 个 BPM 点    ·    首拍 {maps[i].Offset:0.###} ms")));
        }
        if (maps.Length == 1) { Import(0); return; }

        const int rows = 6;
        int top = 0;
        var d = Popup(Ui.Tr("选择 .osz 难度"), 896, 648);
        d.Closed += source.Dispose;
        d.Caption(Ui.Tr("各难度的素材或节拍不同。请选择一份作为新谱的起点，原谱音符不会导入。"), 30, 111, 17, bright);
        var buttons = new List<StudioButton>();
        var names = new List<SpriteText>();
        var details = new List<SpriteText>();
        for (int r = 0; r < rows; r++)
        {
            int row = r, y = 143 + r * 68;
            var name = d.Caption("", 32, y + 15, 18, bright, true);
            var detail = d.Caption("", 32, y + 42, 15);
            ((SpriteText)name).Truncate = ((SpriteText)detail).Truncate = true;
            name.MaxWidth = detail.MaxWidth = 690;
            names.Add(name);
            details.Add(detail);
            buttons.Add(d.Button(Ui.Tr("选用"), 742, y + 5, 122, 46, () =>
            {
                if (top + row >= maps.Length) return;
                d.Closed -= source.Dispose;
                d.Close();
                Import(top + row);
            }));
        }
        void Page(int delta)
        {
            top = Math.Clamp(top + delta, 0, (maps.Length - 1) / rows * rows);
            for (int r = 0; r < rows; r++)
            {
                var map = top + r < maps.Length ? maps[top + r] : null;
                buttons[r].Alpha = map == null ? 0 : 1;
                names[r].Text = map == null ? "" : $"{map.Name}    ·    {map.Title}";
                details[r].Text = map == null ? "" :
                    Ui.F($"{map.Bpm:0.###} BPM    ·    {map.Points} 个点    ·    {map.Offset:0.###} ms    ·    {map.Audio}    ·    {map.Background ?? Ui.Tr("无 BG")}");
            }
            d.Status.Text = $"{top + 1} – {Math.Min(top + rows, maps.Length)}    /    {maps.Length}";
        }
        d.Scroll = direction => Page(direction * rows);
        d.Button(Ui.Tr("上一页"), 438, 577, 134, 46, () => Page(-rows));
        d.Button(Ui.Tr("下一页"), 584, 577, 134, 46, () => Page(rows));
        d.Button(Ui.Tr("取消"), 730, 577, 134, 46, d.Close);
        Page(0);
    }

    void InstallBackdrop(bool movie, ProjectBackdrop copy)
    {
        using (copy)
        {
            copy.Publish();
            SetBackdrop(movie, copy.Target);
            copy.Keep();
        }
        SetPreview(movie, true);
        Remember();
        Msg(Ui.Tr("已载入  ") + Path.GetFileName(copy.Target));
    }

    void AcceptProject(MediaProject project, string description)
    {
        var next = Document.Open(project.Chart);
        StartDocument(next, project.Music, 0);
        project.Keep();
        Msg(description);
        LoadBackgroundFiles(project.Background, project.Video);
        if (project.Video != null) SetPreview(true, true);
        if (project.Background != null) SetPreview(false, true);
        Remember();
    }
}
