#if !ANDROID
using System.Threading.Tasks;
using MaiEditor.Collaboration;
namespace MaiEditor;

public partial class Studio
{
    // 文件错误在工作线程内捕获，再把结果交给界面线程，避免后台任务以未处理异常结束。
    void RunFileTask<T>(Func<T> work, Action<T, Exception?> complete)
    {
        _ = Task.Run(() =>
        {
            T value = default!;
            Exception? error = null;
            try { value = work(); }
            catch (Exception e) { error = e; }
            Scheduler.Add(() => complete(value, error));
        });
    }

    void DocumentTask<T>(string titleText, Func<T> task, Action<T> ready, string progress = "正在处理审阅文件…")
    {
        var d = Popup(titleText, 662, 216);
        d.Caption(progress, 30, 115, 18, bright);
        d.Status.MaxWidth = 597;
        RunFileTask(task, (value, error) =>
        {
            if (!d.Current) return;
            if (error != null)
            {
                d.Status.Text = error is FormatException or IOException or UnauthorizedAccessException or InvalidOperationException
                    ? error.Message : "文件损坏或版本不兼容";
                return;
            }
            d.Close();
            Safe(() => ready(value));
        });
    }

    void PickBaseline()
    {
        if (!Reviewing) EnterReview();
        if (review is not { } state) return;
        Browse(FileModeChoice.Baseline, path => Scheduler.Add(() =>
        {
            DocumentTask("载入原稿谱面", () =>
            {
                if (new FileInfo(path).Length > ChartPackage.MaxChartBytes) throw new FormatException("原稿谱面超过 8 MiB");
                var input = new Document(File.ReadAllText(path));
                ReviewData.ValidateBaseline(input.Text);
                return input;
            }, baseline =>
            {
                if (review != state) return;
                void Set()
                {
                    state.Baseline = baseline.Text;
                    state.SourceLabel = Path.GetFileName(path);
                    state.Compared = null;
                    state.Changed = true;
                    shapes.Clear();
                    RefreshReview();
                    EnsureReviewLength();
                    Msg($"已载入原稿    ·    {state.Changes.Length} 处变动");
                }
                if (state.Marks.Count == 0) Set();
                else Confirm("更换原稿？", "现有批注将保留原始时间和轨道，请核对对应位置。", "更换", Set, accent: cyan);
            });
        }));
    }

    void EnsureReviewLength()
    {
        if (review == null || audioFile.Length > 0 || !track.IsLoaded) return;
        double length = Math.Max(review.Previous.End, review.Marks.Where(m => m.Level == doc.Level).Select(m => m.Time).DefaultIfEmpty().Max());
        if (length + 500 <= Duration) return;
        double current = Time;
        ChangeTrack(null);
        Seek(current);
    }

    void MatchReviewAudio()
    {
        if (InRoom) { MediaDialog(); return; }
        var state = review;
        if (state == null) return;
        Browse(FileModeChoice.Audio, path => Scheduler.Add(() =>
        {
            DocumentTask("匹配本机音乐", () => state.Music == null || state.Music.Matches(path), matches =>
            {
                if (!matches)
                {
                    Msg("音乐与审阅包记录不符，请重新选择");
                    return;
                }
                double at = Time;
                ChangeTrack(path);
                Seek(at);
            });
        }));
    }

    void BrowseReview()
    {
        RequireOffline();
        Browse(FileModeChoice.Review, path => Scheduler.Add(() => Safe(() => OpenReviewFile(path))));
    }

    void OpenReviewFile(string path)
    {
        RequireOffline();
        if (welcome == null && track != null && doc.Text == Document.Empty && review == null && !smoke)
            ShowHome(false, false);
        var local = audioFile;
        DocumentTask("打开审阅包", () =>
        {
            var package = ReviewFile.Read(path);
            bool match = package.Music?.Matches(local) == true;
            return (package, match);
        }, result =>
        {
            void Open()
            {
                if (result.match) UseReview(result.package, path, local);
                else if (result.package.Music is { Included: true } song)
                {
                    var d = Popup("审阅包包含音乐", 735, 320);
                    d.Caption($"{song.Extension}    ·    {song.Bytes / 1048576d:0.##} MiB    ·    {song.Hash[..12]}", 30, 113, 18, cyan, true);
                    d.Caption("仅载入来自可信来源的音轨，也可以先静音查看，之后匹配本机文件。", 30, 167, 16, bright);
                    d.Button("仅查看谱面", 30, 241, 174, 45, () => { d.Close(); UseReview(result.package, path, null); });
                    d.Actions("同意载入", () =>
                    {
                        d.Close();
                        DocumentTask("校验音乐", () => result.package.LoadMusic(path, reviewAudioCache),
                            audio => UseReview(result.package, path, audio));
                    });
                }
                else UseReview(result.package, path, null);
            }
            if (UnsavedWork)
                Confirm("打开另一份审阅包？", "当前项目有未保存的修改或批注，确认后切换到接收的新版。", "切换项目", () => { }, Open);
            else Open();
        });
    }

    void UseReview(ReviewFile package, string path, string? musicFile)
    {
        var snapshot = package.Data;
        var next = new Document(snapshot.After) { Level = snapshot.Level };
        StartDocument(next, null, reviewPage);
        review = new(snapshot.Before, snapshot.After)
        {
            SourceLabel = "审阅包原稿",
            File = path,
            Music = package.Music,
            Marks = [.. snapshot.Marks]
        };
        RefreshReview();
        if (musicFile != null) Safe(() => ChangeTrack(musicFile));
        EnsureReviewLength();
        Seek(snapshot.Position);
        if (audioFile.Length == 0 && package.Music != null) Msg("已打开审阅包    ·    可从「…」选择「匹配音乐」匹配本机文件");
    }

    ReviewData AuditSnapshot()
    {
        if (review == null) throw new InvalidOperationException("请先创建对照");
        if (review.HasDraft) throw new InvalidOperationException("请先发送或清空审阅草稿");
        if (InRoom && (roomClient?.Online != true || roomClient.Self?.Role == RoomRole.Viewer ||
            roomClient.Current?.Revision != roomSheet?.Revision || sentEdit != default))
            throw new InvalidOperationException("仅在线编辑者可导出已同步的版本");
        return new(review.Baseline, doc.PlayerText, review.Marks.ToArray(), doc.Level, Time);
    }

    void SaveReviewDialog()
    {
        if (review == null) EnterReview();
        if (review is not { } state) return;
        var snapshot = AuditSnapshot();
        var d = Popup("保存审阅包", 803, 452);
        d.Caption("原稿与新版完整谱面    ·    " + state.Marks.Count + " 条批注    ·    " + levels[doc.Level], 30, 117, 19, cyan, true);
        d.Caption("接收方在欢迎页选择「打开审阅」，即可继续对照、修改与回复。", 30, 159, 16, bright);
        bool include = false;
        bool mayInclude = audioFile.Length > 0 && (roomHost != null || !InRoom);
        d.Check("附带音乐", 30, 204, 237, () => include, value => include = value, mayInclude);
        d.Caption("仅在你有权分发音乐时勾选。", 302, 228, 16, muted);
        d.Caption("默认保存匹配用的音乐摘要。房间聊天、邀请、缓存路径和 PV 不会写入。", 30, 295, 16);
        d.Actions("选择位置", () =>
        {
            d.Close();
            Browse(FileModeChoice.ExportReview, path => Scheduler.Add(() => SaveReviewPackage(path, state, snapshot, include)));
        });
    }

    void SaveReviewPackage(string path, ReviewState state, ReviewData snapshot, bool include)
    {
        string audio = audioFile;
        DocumentTask("保存审阅包", () => ReviewFile.Write(path, snapshot, audio, include, state.Music), package =>
        {
            if (review == state)
            {
                state.File = path;
                state.Music = package.Music;
                state.Written = snapshot.After;
                state.Changed = !state.Marks.SequenceEqual(snapshot.Marks) || state.Baseline != snapshot.Before;
            }
            var d = Popup("审阅包已保存", 787, 348);
            var label = d.Caption(path, 30, 119, 16, cyan, true);
            label.MaxWidth = 726;
            ((SpriteText)label).Truncate = true;
            d.Caption("把 .maireview 文件发给对方即可。可从欢迎页打开，原曲包保持不变。", 30, 173, 16, bright);
            d.Button("复制文件路径", 30, 223, 171, 43, () => { roomClipboard.SetText(path); d.Status.Text = "已复制路径"; });
            if (InRoom && roomClient?.CanWrite == true && snapshot.After == doc.Text)
                d.Button("发送到房间", 218, 223, 165, 43, () => { d.Close(); ShareReviewDialog(); });
            d.Button("完成", 596, 223, 160, 43, d.Close, true);
        });
    }
}
#endif
