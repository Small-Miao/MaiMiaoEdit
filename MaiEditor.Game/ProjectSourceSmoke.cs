// 窗口回归只使用测试目录，在无输出音量下检查两种新建入口、取消、最近项目和跨格式交接。
#if !ANDROID
using System.IO.Compression;
using MaiEditor.Collaboration;
using osuTK.Input;

namespace MaiEditor;

public partial class Studio
{
    void SourceSmoke()
    {
        SetMaster(0);
        var w = new WindowChecks(this, "sources");
        string movie = Path.GetFullPath(args.SkipWhile(a => a != "--source-audit").Skip(1).First());
        string? noAudio = args.SkipWhile(a => a != "--no-audio-video").Skip(1).Select(Path.GetFullPath).FirstOrDefault();
        string digest = MediaInfo.Fingerprint(movie);
        var temp = Directory.CreateTempSubdirectory("MaiEditor-Source-");
        string wav = Path.Combine(temp.FullName, "blank.wav");
        using (var pcm = new PcmTrack(wav, 24000, 1))
        {
            pcm.Write(new byte[480000]);
            pcm.Complete();
        }
        string Pack(string file, int maps, bool shared, bool broken = false, string? music = null)
        {
            string path = Path.Combine(temp.FullName, file);
            using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
            music ??= wav;
            string entry = "song" + Path.GetExtension(music);
            if (broken)
            {
                using var header = zip.CreateEntry("song.wav").Open();
                header.Write("RIFF\0\0\0\0WAVE"u8);
            }
            else zip.CreateEntryFromFile(music, entry);
            zip.CreateEntryFromFile(Path.Combine(AssetRoot, "MaiEditor.png"), "sky,01.png");
            for (int i = 0; i < maps; i++)
            {
                using var output = new StreamWriter(zip.CreateEntry(i + ".osu").Open());
                output.Write($"osu file format v14\n[General]\nAudioFilename:{entry}\n[Metadata]\nTitle:晴空航线\n" +
                    $"Artist:MaiEditor\nVersion:难度 {i + 1}\n[Events]\n0,0,\"sky,01.png\",0,0\n[TimingPoints]\n" +
                    (shared ? "-125.25" : (i * 32).ToString()) + ",500,4,1,0,100,1,0\n500,-50,4,1,0,100,0,0\n" +
                    "1874.75,400,3,1,0,100,1,0\n2750.17,333.333333333333,4,1,0,100,1,0\n[HitObjects]\n100,100,0,1,0,0:0:0:0:");
            }
            return path;
        }

        string same = Pack("same.osz", 2, true), choice = Pack("many.osz", 8, false);
        string oszProject = "", videoProject = "";
        DialogField[] Fields() => dialogs.Peek().Card.Children.OfType<DialogField>().ToArray();
        bool Choosing() => modal && dialogs.Peek().Scroll != null && Fields().Length == 0;
        void Pick(string path)
        {
            Fields().Last().Text = path;
            dialogs.Peek().Submit!();
        }
        void SourcePicker(bool video)
        {
            w.Do(NewDoc);
            w.Until("新建窗口包含空谱字段", () => modal && Fields().Length == 3);
            if (!video) w.Shot("new");
            w.Do(() => w.InDialog(video ? 500 : 180, 157), 400);
            w.Until("进入对应的素材选择器", () => modal && dialogs.Peek().Card.Width == 1000 && Fields().Length == 3);
        }

        w.Do(() => ShowHome(false, false));
        SourcePicker(false);
        w.Do(() => Pick(same));
        w.Until("相同素材与节拍直接新建，波形、BG 和封面均可用", () =>
            !modal && welcome == null && title == "晴空航线" && track.IsLoaded && Duration > 9000 &&
            wave != null && backdrop != null && PreviewPicture && history.Entries.Count == 1 && history.Entries[0].Thumbnail != null);
        w.Do(() =>
        {
            oszProject = doc.Path!;
            w.Check(Path.GetDirectoryName(Path.GetDirectoryName(oszProject)) == importRoot, "从 .osz 新建到 Map");
            w.Check(chart.Tempos.Count == 3 && chart.Notes.Count == 0 && doc.FirstMilliseconds() == -125.25m &&
                Math.Abs(chart.Tempos[2].Time - 2750.17) < .0001, "保留首拍和非整拍变速");
            w.Check(PointStamp(chart.Tempos[0].Time) == "-00:00.12525" &&
                PointStamp(chart.Tempos[2].Time) == "00:02.75017", "对拍列表保留负偏移和小数毫秒");
            w.Press(Key.F4);
        });
        w.Shot("osz");
        w.Do(() => Open(Pack("broken.osz", 1, true, true)));
        w.Until("仅有 WAV 文件头的曲包不能替换当前项目", () => modal &&
            dialogs.Peek().Status.Text.ToString().Contains("未更改") && doc.Path == oszProject &&
            history.Entries.Count == 1 && track.IsLoaded && backdrop != null);
        w.Do(() => dialogs.Peek().Close());
        w.Do(() => QueueFileDrop(choice));
        w.Until("拖入多难度曲包显示选择器", Choosing);
        w.Shot("choice");
        w.Do(() => w.Press(Key.Escape));
        w.Until("取消选择保留当前项目", () => !modal && doc.Path == oszProject && history.Entries.Count == 1);
        w.Do(() => Open(choice));
        w.Until("重新打开多难度曲包", Choosing);
        w.Do(() => w.InDialog(650, 600), 400);
        w.Until("下一页从第七个难度开始", () => dialogs.Peek().Status.Text.ToString().StartsWith("7 – 8"));
        w.Do(() => w.InDialog(798, 238));
        w.Until("翻页选择第八个难度", () => !modal && doc.Path != oszProject && doc.FirstMilliseconds() == 224);
        w.Do(() =>
        {
            doc.Set("title", "保留我的修改");
            Open(movie);
        });
        w.Until("未保存时先确认", () => modal && dialogs.Peek().Submit != null && doc.Dirty);
        w.Do(() => { dialogs.Peek().Close(); w.Check(doc.Get("title") == "保留我的修改", "取消不丢失修改"); doc.Undo(); });
        SourcePicker(true);
        w.Do(() => Pick(movie));
        w.Until("从视频创建带主音轨的项目", () => !modal && !Playing && video != null && PreviewMovie &&
            audioFile.EndsWith("track.wav") && track.IsLoaded && Duration > 500 && wave != null);
        w.Do(() =>
        {
            videoProject = doc.Path!;
            w.Check(Path.GetDirectoryName(Path.GetDirectoryName(videoProject)) == importRoot, "从视频新建到 Map");
            w.Check(imagePath == null && MediaInfo.Fingerprint(moviePath!) == digest &&
                MediaInfo.Fingerprint(movie) == digest && Path.GetDirectoryName(audioFile) == Path.GetDirectoryName(videoProject),
                "PV 字节保持一致，音轨独立，未混入上一份 BG");
            w.Press(Key.F2);
            Seek(400);
        });
        w.Until("定位后 PV 与主音轨对齐", () => video?.Texture != null && Math.Abs(video.FrameTime - 400) < 100 && Math.Abs(Time - 400) < 10);
        w.Shot("video");
        w.Do(() =>
        {
            string file = Path.Combine(temp.FullName, "video.maiz");
            new ChartPackage(doc.Text, doc.Level, 0, Music: audioFile, Video: moviePath).Write(file);
            var imported = ChartPackage.Import(file, temp.FullName, ChartPackage.Inspect(file).Digest, true);
            w.Check(MediaInfo.Fingerprint(imported.Video!) == digest &&
                MediaInfo.Fingerprint(imported.Music!) == MediaInfo.Fingerprint(audioFile), "视频曲包导出回读保留两种素材");
            Open(oszProject);
        });
        w.Until("重开曲包项目恢复底图与红线", () => doc.Path == oszProject && backdrop != null && moviePath == null && chart.Tempos.Count == 3);
        w.Do(() => OpenRecent(history.Entries.Single(e => e.FileName == videoProject)));
        w.Until("最近项目恢复视频和独立音轨", () => doc.Path == videoProject && video != null && wave != null && track.IsLoaded);
        if (noAudio != null)
        {
            w.Do(() => Open(noAudio));
            w.Until("无音轨时明确报错且保留当前谱面", () => modal && dialogs.Peek().Status.Text.ToString().Contains("未更改") &&
                doc.Path == videoProject && moviePath != null && track.IsLoaded);
            w.Shot("no-audio");
            w.Do(() => dialogs.Peek().Close());
            if (!File.Exists(Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg")))
            {
                string? systemPath = Environment.GetEnvironmentVariable("PATH");
                w.Do(() =>
                {
                    Environment.SetEnvironmentVariable("PATH", temp.FullName);
                    Open(noAudio);
                });
                w.Until("新建遇到缺少 FFmpeg 时显示下载地址，保留当前项目", () => modal &&
                    dialogs.Peek().Card.Children.OfType<osu.Game.Graphics.Sprites.OsuSpriteText>().Any(t => t.Text.ToString() == FFmpegWebsite) &&
                    doc.Path == videoProject && track.IsLoaded);
                w.Do(() =>
                {
                    Environment.SetEnvironmentVariable("PATH", systemPath);
                    dialogs.Peek().Close();
                });
            }
        }
        foreach (var (_, fixture) in args.Zip(args.Skip(1)).Where(pair => pair.First == "--osz-audio"))
        {
            string ext = Path.GetExtension(fixture);
            string path = Pack("sample-" + Guid.NewGuid().ToString("N") + ".osz", 1, true, music: fixture);
            string expected = MediaInfo.Fingerprint(fixture);
            w.Do(() => Open(path));
            w.Until(ext + " 保留原始音源并显示波形", () => !modal && audioFile.EndsWith("track" + ext) &&
                track.IsLoaded && Duration > 0 && wave != null && MediaInfo.Fingerprint(audioFile) == expected);
            w.Do(() => OpenRecent(history.Entries.Single(e => e.FileName == videoProject)));
            w.Until("切回视频项目", () => !modal && doc.Path == videoProject && video != null && track.IsLoaded);
            w.Do(() => OpenRecent(history.Entries.First(e => e.AudioFile?.EndsWith("track" + ext) == true)));
            w.Until(ext + " 从最近项目重开", () => !modal && track.IsLoaded && backdrop != null &&
                audioFile.EndsWith("track" + ext) && MediaInfo.Fingerprint(audioFile) == expected);
        }
        w.Do(NewDoc);
        w.Until("空白项目入口仍可用", () => modal && Fields().Length == 3);
        w.Do(() =>
        {
            var fields = Fields();
            fields[0].Text = "空白测试";
            fields[1].Text = "谱师";
            fields[2].Text = "145";
            dialogs.Peek().Submit!();
        });
        w.Until("空白项目不继承素材和变速", () => !modal && doc.Get("title") == "空白测试" &&
            doc.Get("artist") == "谱师" && chart.Tempos is [{ Bpm: 145 }] && audioFile == "" && moviePath == null && imagePath == null);
        w.Do(() => w.Check(Path.GetDirectoryName(Path.GetDirectoryName(doc.Path)) == importRoot && File.ReadAllText(doc.Path!) == doc.Text
            && history.Entries.First().FileName == doc.Path, "空白项目已创建在 Map 下并进入最近项目"));
        // 用真正的 Setup 选择器复制画面，之后移走两个原件再从磁盘读取。
        string chartPath = "", picture = Path.Combine(temp.FullName, "远方 云层.PNG");
        string clip = Path.Combine(temp.FullName, "外部 视频" + Path.GetExtension(movie).ToUpperInvariant());
        string coverHash = MediaInfo.Fingerprint(Path.Combine(AssetRoot, "MaiEditor.png"));
        void Choose(bool isVideo, Func<string> path)
        {
            w.Do(() => OpenDialog(isVideo ? MovieFile : PictureFile));
            w.Until("Setup 打开独立媒体选择器", () => modal && Fields().Length == 3);
            w.Do(() => Pick(path()));
        }
        w.Do(() =>
        {
            chartPath = doc.Path!;
            File.Copy(Path.Combine(AssetRoot, "MaiEditor.png"), picture);
            File.Copy(movie, clip);
        });
        Choose(false, () => picture);
        w.Until("Setup 将外部 BG 复制为项目内 bg.png", () => !modal && PreviewPicture &&
            imagePath == Path.Combine(Path.GetDirectoryName(chartPath)!, "bg.png") && backdrop != null);
        Choose(true, () => clip);
        w.Until("Setup 将 PV 复制为项目固定名称并保留 BG", () => !modal && PreviewMovie && PreviewPicture &&
            moviePath == Path.Combine(Path.GetDirectoryName(chartPath)!, "pv" + Path.GetExtension(clip).ToLowerInvariant()));
        w.Do(() =>
        {
            w.Check(MediaInfo.Fingerprint(clip) == digest && MediaInfo.Fingerprint(moviePath!) == digest &&
                MediaInfo.Fingerprint(picture) == coverHash && MediaInfo.Fingerprint(imagePath!) == coverHash,
                "两份原件和项目副本逐字节一致");
            File.Move(picture, picture + ".old");
            File.Move(clip, clip + ".old");
            Open(oszProject);
            Open(chartPath);
        });
        w.Until("移走原文件后项目仍可预览两份素材", () => !modal && PreviewPicture && PreviewMovie &&
            backdrop != null && video != null && MediaInfo.Fingerprint(moviePath!) == digest);
        Choose(false, () => imagePath!);
        w.Until("选择项目自身的 BG 不重复备份", () => !modal && imagePath != null &&
            !Directory.EnumerateFiles(Path.GetDirectoryName(chartPath)!, "bg.*.bak").Any());
        if (noAudio != null && string.Equals(Path.GetExtension(noAudio), Path.GetExtension(clip), StringComparison.OrdinalIgnoreCase))
        {
            string newHash = MediaInfo.Fingerprint(noAudio);
            Choose(true, () => noAudio);
            w.Until("替换解码器正在读取的同名 PV，旧片有备份", () => !modal && PreviewMovie && video != null &&
                MediaInfo.Fingerprint(moviePath!) == newHash && Directory.EnumerateFiles(Path.GetDirectoryName(chartPath)!, "pv.*.bak")
                    .Any(old => MediaInfo.Fingerprint(old) == digest));
            w.Do(() =>
            {
                string output = Path.Combine(temp.FullName, "setup.maiz");
                new ChartPackage(doc.Text, doc.Level, 0, Background: imagePath, Video: moviePath).Write(output);
                var imported = ChartPackage.Import(output, temp.FullName, ChartPackage.Inspect(output).Digest, true);
                w.Check(MediaInfo.Fingerprint(imported.Video!) == newHash && MediaInfo.Fingerprint(imported.Background!) == coverHash,
                    "Setup 替换后曲包保留本项目的 BG 和最新 PV");
            });
        }
        w.Do(() =>
        {
            File.WriteAllText(picture, "broken");
            string previous = imagePath!;
            var old = backdrop;
            try { InstallBackdrop(false, ProjectBackdrop.Prepare(Path.GetDirectoryName(chartPath)!, false, picture)); }
            catch (Exception) when (backdrop == old) { }
            w.Check(imagePath == previous && backdrop == old && MediaInfo.Fingerprint(previous) == coverHash &&
                !Directory.EnumerateFiles(Path.GetDirectoryName(chartPath)!, "*.part").Any(),
                "新 BG 损坏时恢复项目原件和旧预览，清理暂存副本");
        });
        w.Do(() => w.Check(!Playing && Audio.AggregateVolume.Value == 0, "新建和校验全程保持静音"));
        w.Run(() => temp.Delete(true));
    }
}
#endif
