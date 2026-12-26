#if !ANDROID
using MaiEditor.Collaboration;
using osuTK.Input;

namespace MaiEditor;

public partial class Studio
{
    void PackageSmoke()
    {
        SetMaster(0);
        var w = new WindowChecks(this, "packages");
        var temp = Directory.CreateTempSubdirectory("MaiEditor-PackageTest-");
        string song = DemoTrack.Create(temp.FullName);
        string? movieFile = args.SkipWhile(a => a != "--package-video").Skip(1).FirstOrDefault();
        string? sample = args.SkipWhile(a => a != "--package-demo").Skip(1).FirstOrDefault();
        string picture = Path.Combine(temp.FullName, "sky.png");
#if LINUX
        LinuxRaster.TestImage(picture);
#else
        using (var image = new D.Bitmap(128, 128))
        {
            using var brush = D.Graphics.FromImage(image);
            brush.Clear(D.Color.DarkSlateBlue);
            brush.FillEllipse(D.Brushes.Honeydew, 30, 15, 64, 64);
            image.Save(picture, D.Imaging.ImageFormat.Png);
        }
#endif
        var before = new Document(Document.Set(Document.Demo, "title", "Starlight · 晚星"));
        before.Save(Path.Combine(temp.FullName, "maidata.txt"));
        before.Set("inote_4", "(120){#2.109375}{#0.5},1,2,3h[4:2],E");
        string formatted = Document.Set(before.Text, "inote_4", "(120){4},1,2,3h[4:2],E");
        before.Level = 4;
        var mark = new ReviewMark(Guid.NewGuid(), 4, 500, 1, "1", "薄荷", "从这一拍衔接。", Replies:
            [new(Guid.NewGuid(), "小喵", "收到", 1770000000000)]);
        string file = Path.Combine(temp.FullName, "联合审阅.maiz");
        string plain = Path.Combine(temp.FullName, "仅谱面.maiz");
        string filtered = Path.Combine(temp.FullName, "背景与批注.maiz");
        string unsaved = Path.Combine(temp.FullName, "从未保存的修改建立对照.maiz");
        string broken = Path.Combine(temp.FullName, "坏包.maiz");
        File.WriteAllText(broken, "无效的压缩包");
        string first = "", sidecar = "";
        var created = new List<string>();
        cfg.Master = cfg.Sfx = 0;
        DialogField[] Fields() => dialogs.Peek().Card.Children.OfType<DialogField>().ToArray();
        void Pick(string path)
        {
            Fields().Last().Text = path;
            dialogs.Peek().Submit!();
        }
        bool Confirming() => modal && dialogs.Peek().Submit != null && Fields().Length == 0;
        void Export()
        {
            w.KeyState(Key.ShiftLeft, true);
            w.Press(Key.E, true);
            w.KeyState(Key.ShiftLeft, false);
        }
        void Capture()
        {
            string folder = Path.GetDirectoryName(doc.Path!)!;
            if (!string.Equals(Path.GetDirectoryName(folder), importRoot, StringComparison.OrdinalIgnoreCase))
                throw new Exception("非测试导入目录");
            created.Add(folder);
        }
        w.Do(() =>
        {
            StartDocument(before, song, 1);
            SetBackdrop(false, picture);
            if (movieFile != null) SetBackdrop(true, movieFile);
            EnterReview();
            review!.Marks.Add(mark);
            review.Changed = true;
            review.Compared = null;
            RefreshReview();
            Seek(350);
            Seek(850);
        });
        w.Until("载入合成谱面与素材", () => track.IsLoaded && Duration > 4000 && Reviewing &&
            (movieFile == null ? backdrop != null : video is { Failed: false }));
        w.Until("异步音轨就绪后采用最新定位", () => Math.Abs(Time - 850) < 10);
        FileList? Browser() => dialogs.TryPeek(out var d) ? d.Card.Children.OfType<FileList>().SingleOrDefault() : null;
        w.Do(() =>
        {
            for (int i = 1; i <= 24; i++) File.WriteAllText(Path.Combine(temp.FullName, $"Starlight-{i:00}.txt"), Document.Empty);
            File.WriteAllText(Path.Combine(temp.FullName, ".Starlight-hidden.txt"), Document.Empty);
            OpenDialog();
        });
        w.Until("文件选择器已加载目录", () => Browser()?.CountEntries > 24);
        w.Do(() => w.Press(Key.PageDown));
        w.Until("文件窗口连续滚动", () => Browser()?.Current > 180);
        w.Shot("file-list");
        w.Do(() => w.Press(Key.F, true));
        w.Until("Ctrl+F 聚焦文件筛选", () => Fields()[1].HasFocus);
        w.Do(() => Fields()[1].Text = "starlight-");
        w.Until("忽略大小写，默认隐藏点开头的文件", () => Browser()?.CountEntries == 24 && Browser()?.Current < 1);
        w.Do(() => w.InDialog(790, 35));
        w.Until("开启隐藏项会更新当前筛选结果", () => Browser()?.CountEntries == 25);
        w.Do(() => Fields()[1].Text = "hidden");
        w.Until("只显示文件名匹配的文件", () => Browser()?.CountEntries == 1);
        w.Do(() => w.Press(Key.Escape));
        w.Until("关闭文件窗口不改变谱面", () => !modal && Reviewing && doc.Text == before.Text);
        w.Do(Export);
        w.Until("从 Review 使用 Ctrl+Shift+E 导出", Confirming);
        w.Shot("export");
        w.Do(() => dialogs.Peek().Submit!());
        w.Until("默认建议 .maiz 文件名", () => modal && Fields().LastOrDefault()?.Text.EndsWith(".maiz") == true);
        w.Do(() => Pick(Path.ChangeExtension(file, null)));
        w.Until("补齐扩展名并导出", () => File.Exists(file) && Confirming());
        w.Do(() =>
        {
            var preview = ChartPackage.Inspect(file);
            w.Check(preview is { Comments: 1, HasMedia: true, Level: 4 } && preview.Items.Length == (movieFile == null ? 4 : 5), "只导出已选择的素材和一份讨论");
            w.Check(before == doc && before.Dirty && before.Text != formatted && ReviewDirty && File.ReadAllText(before.Path!) == before.SavedText,
                "导出不替代本机保存");
            dialogs.Peek().Close();
            QueueFileDrop(file);
        });
        w.Until("未保存时拖入先确认", Confirming);
        w.Shot("confirm");
        w.Do(() => w.InDialog(115, 433));
        w.Until("跳过素材也要明确确认放弃未保存内容", () => dialogs.Count == 2 && Confirming());
        w.Do(() => w.Press(Key.Escape));
        w.Until("取消放弃后仍可选择导入方式", () => dialogs.Count == 1 && Confirming());
        w.Do(() => w.Press(Key.Escape));
        w.Until("取消导入保留原项目与讨论", () => !modal && before == doc && review!.Marks.Count == 1);
        w.Do(Export);
        w.Until("选择需要交接的素材", Confirming);
        w.Do(() => w.InDialog(75, 228), 450);
        if (movieFile != null) w.Do(() => w.InDialog(75, 344));
        w.Shot("selective");
        w.Do(() => dialogs.Peek().Submit!());
        w.Do(() => Pick(filtered));
        w.Until("关闭音乐和视频后只包含背景与审阅", () => File.Exists(filtered) && Confirming() &&
            ChartPackage.Inspect(filtered).Items.Select(i => i.Name).Order().SequenceEqual(
                new[] { "bg.png", "maidata.txt", "review.maireview" }));
        w.Do(() => dialogs.Peek().Close());
        w.Do(() =>
        {
            StartDocument(new Document(), null, 1);
            ShowHome(false, false);
            QueueFileDrop(file);
        });
        w.Until("从起始页拖入有素材的谱面包", Confirming);
        w.Shot("import");
        w.Do(() => dialogs.Peek().Submit!());
        w.Until("项目落地后直接打开审阅", () => Reviewing && !modal && track.IsLoaded && audioFile.EndsWith("track.wav") &&
            (movieFile == null ? backdrop?.Width == 128 : video is { Failed: false } && File.Exists(imagePath)));
        w.Until("导入后回到精确的交接时刻", () => Math.Abs(Time - 850) < 10);
        w.Do(() =>
        {
            Capture();
            first = doc.Path!;
            sidecar = review!.File!;
            w.Check(doc.Text == formatted && doc.Level == 4 && !doc.Dirty && !ReviewDirty && review.Marks[0].Replies?.Single().Text == "收到", "恢复标准拍格的新版、跨难度、批注和回复");
            w.Check(Math.Abs(Time - ChartPackage.Inspect(file).Position) < 10 && review.Baseline == before.SavedText, "回到审阅时刻和原稿");
            w.Check(history.Entries[0].FileName == first && first != before.Path, "最近项目指向独立目录");
        });
        if (movieFile != null)
        {
            // Review 隐藏背景，切回编排页再检查解码后的画面。
            w.Do(() => w.Press(Key.F2));
            w.Until("导入的 PV 在编排页回到交接时刻", () => page == 1 && video?.Texture != null && Math.Abs(video.FrameTime - Time) < 90);
            w.Shot("video");
            w.Do(() => w.Check(File.ReadAllBytes(movieFile).SequenceEqual(File.ReadAllBytes(moviePath!)) &&
                File.ReadAllBytes(picture).SequenceEqual(File.ReadAllBytes(imagePath!)), "独立保留 PV 和回退背景图"));
            ChartVideo? original = null;
            string? still = null;
            w.Do(() =>
            {
                original = video;
                still = imagePath;
                w.Press(Key.F1);
            });
            w.Until("打开双素材项目信息", () => page == 0);
            w.Shot("backgrounds");
            w.Do(() => w.Click(new(SetupLeft - 155, 727 + extraY / 2)));
            w.Until("单独关闭 PV 预览并保留两份素材", () => !PreviewMovie && PreviewPicture && moviePath != null && video == original);
            w.Do(() => w.Press(Key.F2));
            w.Until("关闭视频后显示原底图", () => page == 1 && artwork.Alpha == 1 && backgroundArea.Alpha > 0 && video?.Alpha == 0);
            w.Shot("picture");
            w.Do(() => w.Press(Key.F1));
            w.Until("返回双素材项目", () => page == 0);
            w.Do(() => w.Click(new(SetupLeft - 155, 727 + extraY / 2)), 450);
            w.Until("重新启用 PV", () => PreviewMovie && video == original);
            w.Do(() => w.Click(new(SetupLeft - 68, 676 + extraY / 2)));
            w.Until("单独移除 BG 不影响视频或磁盘原件", () =>
                imagePath == null && backdrop == null && video == original && PreviewMovie && File.Exists(still));
            w.Do(() =>
            {
                SetBackdrop(false, still);
                w.Check(video == original && PreviewPicture, "在 PV 之后选择 BG 不重启解码器");
                w.Press(Key.F2);
            });
            w.Until("重新启用后 PV 优先于 BG", () => page == 1 && video?.Alpha == 1 && artwork.Alpha == 0);
            w.Do(() =>
            {
                string bad = Path.Combine(temp.FullName, "broken.mp4");
                File.WriteAllText(bad, "invalid video");
                LoadBackgroundFiles(still, bad);
                SyncBackground();
                w.Check(moviePath == bad && imagePath == still && artwork.Alpha == 1 && backgroundArea.Alpha > 0,
                    "解码失败时回退 BG 并保留 PV 文件引用");
            });
            w.Until("停止使用损坏的视频", () => video == null && artwork.Alpha == 1);
            w.Do(EnterReview);
        }
        w.Shot("opened");
        if (movieFile == null)
        {
            w.Do(ReturnHome);
            w.Until("最近项目显示导入项目封面和两个难度", () => welcome != null &&
                history.Entries[0].Levels == ((1 << 4) | (1 << 5)) && history.Entries[0].Thumbnail?.Length == coverSize * coverSize * 4);
            w.Shot("recent");
            w.Do(EnterEditor);
        }
        w.Do(() =>
        {
            StartDocument(new Document(), null, 1);
            OpenRecent(history.Entries[0]);
        });
        w.Until("最近项目重新载入原稿与讨论", () => !modal && Reviewing && review!.Marks.Count == 1 && doc.Path == first);
        w.Do(() =>
        {
            StartDocument(new Document(), null, 1);
            OpenDialog();
        });
        w.Do(() => Pick(first));
        w.Until("文件选择器重新打开已导入的正文后回到审阅，不残留对话框",
            () => Reviewing && !modal && doc.Path == first && review!.Marks.Count == 1);
        w.Do(() =>
        {
            string alternate = Path.Combine(Path.GetDirectoryName(first)!, "独立草稿.txt");
            File.WriteAllText(alternate, Document.Empty);
            Open(alternate);
        });
        w.Do(() => w.Check(!Reviewing && !modal && review == null && doc.Text == Document.Empty, "同目录的新草稿不会套用已导入的审阅"), 350);
        w.Do(() => OpenDialog());
        w.Do(() => Pick(file));
        w.Until("文件浏览器与窗口拖入共用导入界面", Confirming);
        w.Shot("reopen");
        w.Do(() => w.InDialog(115, 433));
        w.Shot("without-media");
        w.Until("可以跳过素材并保留审阅", () => !modal && Reviewing && doc.Path != first && audioFile == "" && backdrop == null && video == null);
        w.Do(() =>
        {
            Capture();
            w.Check(File.Exists(first) && File.Exists(sidecar) && File.ReadAllText(first) == formatted, "重复导入不会覆盖先前项目");
            QueueFileDrop(broken);
        });
        w.Until("坏包留在错误提示页", () => modal && !string.IsNullOrEmpty(dialogs.Peek().Status.Text.ToString()));
        w.Do(() =>
        {
            dialogs.Peek().Close();
            w.Check(Reviewing && review?.Marks.Count == 1 && doc.Text == formatted, "错误文件不切换当前编辑内容");
            QueueFileDrop(file);
            QueueFileDrop(file);
        });
        w.Until("多文件拖入不会连续替换", () => !modal && message.Contains("一次请只拖入一个"));
        w.Do(Export);
        w.Until("再次导出独立谱面", Confirming);
        w.Do(() => w.InDialog(75, 402), 450);
        w.Do(() => dialogs.Peek().Submit!());
        w.Do(() => Pick(plain));
        w.Until("取消审阅后包内仅含谱面与清单", () => File.Exists(plain) && Confirming() && ChartPackage.Inspect(plain).Items.Length == 1);
        w.Do(() => { dialogs.Peek().Close(); QueueFileDrop(plain); });
        w.Until("纯谱面拖入直接打开 Compose", () => !modal && page == 1 && review == null && doc.Level == 4 && doc.Text == formatted);
        w.Do(() => { Capture(); QueueFileDrop(sidecar); });
        w.Until("旧版 .maireview 也能拖入", () => !modal && Reviewing && review?.File == sidecar && doc.Path == null);
        w.Do(() => StartDocument(before, null, 1));
        w.Do(Export);
        w.Until("未进入 Review 也可以使用上次保存的原稿", Confirming);
        w.Do(() => w.InDialog(75, 402), 450);
        w.Do(() => dialogs.Peek().Submit!());
        w.Do(() => Pick(unsaved));
        w.Until("新建的对照不附加旧项目的批注或素材", () => File.Exists(unsaved) && Confirming() &&
            ChartPackage.Inspect(unsaved) is { Comments: 0, HasMedia: false });
        w.Do(() =>
        {
            dialogs.Peek().Close();
            StartDocument(new Document(), null, 1);
            QueueFileDrop(unsaved);
        });
        w.Until("从 Compose 交接的两版分别对应上次保存和当前正文", () => !modal && Reviewing &&
            review!.Baseline == before.SavedText && doc.Text == formatted && doc.Text != review.Baseline);
        w.Do(Capture);
        if (sample != null)
        {
            w.Do(() => Open(sample));
            w.Until("接收独立示例", Confirming);
            w.Do(() => dialogs.Peek().Submit!());
            w.Until("独立示例打开审阅并恢复两条批注", () => Reviewing && !modal && review?.Marks.Count == 2);
            w.Do(Capture);
            w.Until("独立示例背景可用", () => backdrop != null);
            w.Until("独立示例音频可用", () => track.IsLoaded && Duration > 4000);
            w.Until("独立示例回到 1500 毫秒", () => Math.Abs(Time - 1500) < 10);
            w.Shot("demo");
        }
        const string repairable = "&title=打包测试\n&inote_5=(120){4}@*{8}3，*@1，2，";
        const string invalid = "&title=错误测试\r\n&inote_4=(120){4}1,\r\nZ，\r\n&inote_5=(150){4}1,E";
        string repaired = Path.Combine(temp.FullName, "修正.maiz");
        string refused = Path.Combine(temp.FullName, "拒绝.maiz");
        w.Do(() => StartDocument(new Document(repairable), null, 1));
        w.Do(Export);
        w.Until("缺少末尾 E 的完整拍格可以进入导出", Confirming);
        w.Do(() => dialogs.Peek().Submit!());
        w.Do(() => Pick(repaired));
        w.Until("含全角分格的多流谱面导出成功", () => File.Exists(repaired) && Confirming());
        w.Do(() =>
        {
            var preview = ChartPackage.Inspect(repaired);
            w.Check(preview is { Level: 5, HasMedia: false } && doc.Text == repairable && !doc.Dirty,
                "导出副本可以重新打开，编辑中的原文与保存状态不变");
            dialogs.Peek().Close();
            StartDocument(new Document(invalid), null, 1);
        });
        w.Do(Export);
        w.Until("错误谱面仍能查看导出选项", Confirming);
        w.Do(() => dialogs.Peek().Submit!());
        w.Do(() => Pick(refused));
        w.Until("校验失败时在导出窗口定位错误难度和行列", () => modal && dialogs.Peek().Card.Children.OfType<SpriteText>()
            .Any(t => t.Text.ToString().Contains("inote_4 第 2 行第 1 列")));
        w.Shot("export-error");
        w.Do(() =>
        {
            w.Check(doc.Text == invalid && !File.Exists(refused), "错误谱面不生成残包，不改动原文");
            w.Check(doc.Level == 5, "点击修复前保持原难度");
            dialogs.Peek().Submit!();
        });
        w.Until("跳转到其他难度并选中 CRLF 换行后的错误", () => !modal && doc.Level == 4 &&
            simaiPane?.InitialFocus is CodeView code && code.HasFocus && code.TestBuffer.Selection == "Z" && doc.Text == invalid);
        w.Shot("export-repair");
        w.Do(() => w.Press(Key.S, true));
        w.Until("从正文保存错误时也可以跳转", () => modal && dialogs.Peek().Submit != null);
        w.Do(() => dialogs.Peek().Submit!());
        w.Until("定位保留原文与选区", () => !modal && simaiPane?.InitialFocus is CodeView code &&
            code.TestBuffer.Selection == "Z" && doc.Text == invalid);
        w.Do(() => StartDocument(new Document("&title=尾端检查\n&inote_5=(120){1}1,,,,,,,,2,E"), song, 4));
        w.Until("真实音轨尾端越界提示", () => page == 4 && LoadedAudioLength > 0 && FindingCount == 1);
        w.Do(() => w.Click(new(W - 231, 297 + extraY / 2)));
        w.Until("越界物件显示在时间轴中央，音频不越界", () => page == 1 && focus?.Time == 16000 &&
            Math.Abs(timelineTime - 16000) < 1 && Time <= Duration && timelineHits.Any(h => h.Note == focus));
        w.Do(() => Seek(300));
        w.Until("主动定位后时间轴恢复跟随音频", () => Math.Abs(timelineTime - 300) < 1);
        w.Do(() => StartDocument(new Document(), null, 1));
        w.Run(() =>
        {
            foreach (var folder in created)
            {
                foreach (var item in Directory.GetFiles(folder)) File.Delete(item);
                Directory.Delete(folder);
            }
            foreach (var item in temp.EnumerateFiles()) item.Delete();
            temp.Delete();
        });
    }
}
#endif
