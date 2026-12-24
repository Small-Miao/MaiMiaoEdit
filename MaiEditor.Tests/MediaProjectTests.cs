// 用隔离的 .osz 验证时间、不同难度的选择和曲包交接，测试音轨是全零的 PCM。
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using MaiEditor;
using MaiEditor.Collaboration;

internal static class MediaProjectTests
{
    public static void Run(Action<bool, string> check)
    {
        var temp = Directory.CreateTempSubdirectory("MaiEditor-Source-");
        string FileAt(string file) => Path.Combine(temp.FullName, file);
        string imports = FileAt("Imports");
        byte[] silence = new byte[2044];
        "RIFF"u8.CopyTo(silence);
        BitConverter.GetBytes(silence.Length - 8).CopyTo(silence, 4);
        "WAVEfmt "u8.CopyTo(silence.AsSpan(8));
        new byte[] { 16, 0, 0, 0, 1, 0, 1, 0, 0x40, 0x1f, 0, 0, 0x80, 0x3e, 0, 0, 2, 0, 16, 0 }.CopyTo(silence, 16);
        "data"u8.CopyTo(silence.AsSpan(36));
        BitConverter.GetBytes(silence.Length - 44).CopyTo(silence, 40);
        byte[] image = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
        const string map = """
            osu file format v14
            [General]
            AudioFilename: "音源\TEST.WAV"
            AudioLeadIn: 1000
            PreviewTime: 9123
            [Metadata]
            Title:Title
            TitleUnicode:节拍: 测试
            Artist:Artist
            ArtistUnicode:艺人
            Version:Normal
            [Events]
            // 视频和故事板图片不作为底图
            Video,0,"pv.mp4"
            Sprite,Background,Centre,"sprite.png",0,0
            0,0,"图,片.PNG",0,0
            [TimingPoints]
            -320,-100,4,2,1,70,0,0
            -125.25,500,4,1,1,55,1,0
            150,250,4,2,1,70,0,0
            1874.75,400,4,2,1,70,1,0
            1874.75,333.333333333333,3,2,1,70,1,0
            2500.123,-10,4,2,1,70,0,0
            2750.17,333.333333333333,3,2,1,70,1,0
            3962,600,4,2,1,70,1,0
            [HitObjects]
            196,100,879,1,0,0:0:0:0:
            """;
        string Pack(string text, string? second = null, string? extra = null, byte[]? audio = null)
        {
            string path = FileAt(Guid.NewGuid().ToString("N") + ".osz");
            using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
            zip.Comment = "测试归档";
            void Add(string name, byte[] content)
            {
                using var output = zip.CreateEntry(name).Open();
                output.Write(content);
            }
            zip.CreateEntry("资料/");
            Add("资料/一.osu", Encoding.UTF8.GetBytes("\ufeff" + text));
            if (second != null) Add("资料/二.OSU", Encoding.UTF8.GetBytes(second));
            Add("资料/音源/test.wav", audio ?? silence);
            Add("资料/图,片.png", image);
            if (extra != null) Add(extra, silence);
            if (second?.Contains("other.wav", StringComparison.Ordinal) == true)
            {
                var other = (byte[])silence.Clone();
                other[24] = 0x80; other[25] = 0x3e;
                other[28] = 0; other[29] = 0x7d;
                Add("资料/音源/other.wav", other);
            }
            return path;
        }
        void Reject(Action action, string why)
        {
            try { action(); }
            catch (Exception e) when (e is FormatException or IOException or InvalidDataException or OperationCanceledException)
            {
                check(true, why);
                return;
            }
            check(false, why);
        }
        void CheckTimes(Document doc)
        {
            var chart = doc.Read();
            check(chart.Errors.Count == 0 && chart.Notes.Count == 0 && chart.Tempos.Count == 4, "只导入红线和节拍，不含 osu! 物件");
            check(doc.FirstMilliseconds() == -125.25m && doc.Get("first") == "-0.12525", "首拍保留小数毫秒和符号");
            double[] times = [-125.25, 1874.75, 2750.17, 3962], speeds = [120, 180, 180, 100];
            for (int i = 0; i < times.Length; i++)
                check(Math.Abs(chart.Tempos[i].Time - times[i]) < .0001 &&
                    Math.Abs(chart.Tempos[i].Bpm - speeds[i]) < .0001, $"变速重定位点 {i}");
            string exported = doc.ExportText();
            check(exported == doc.Text && new Document(exported).ExportText() == exported,
                "拍号之后的非整拍变速连续保存不重复写入秒数指令");
            check(exported.Contains("(180)", StringComparison.Ordinal), "循环小数拍长转换成整 BPM");
            var measures = new MeasureMap(chart, 4);
            check(measures.At(1900).Meter.Numerator == 3 && measures.At(4010).Meter.Numerator == 4, "三拍和回到四拍都保留");
        }

        try
        {
            string same = map.Replace("Normal", "Extra").Replace("150,250,", "212,-50,").Replace("196,100", "100,196");
            var pack = Pack(map, same);
            string original = MediaInfo.Fingerprint(pack);
            using (var archive = OszArchive.Open(pack))
            {
                check(archive.Options is [{ Title: "节拍: 测试", Artist: "艺人", Points: 4, Offset: -125.25m }],
                    "同一音轨、BG 和红线直接使用，保留原文标题");
                double progress = 0;
                using var song = archive.Create(imports, 0, report: v => progress = v);
                check(progress == 1 && File.ReadAllBytes(song.Music).SequenceEqual(silence) &&
                    File.ReadAllBytes(song.Background!).SequenceEqual(image) && song.Video == null, "按相对目录和带逗号的文件名提取原件");
                var doc = Document.Open(song.Chart);
                CheckTimes(doc);
                var working = new Document(doc.Text);
                working.Set(working.Key, Edits.Insert(working.Get(working.Key), working.Read(), 2124.75, "3"));
                var edited = new Document(working.ExportText());
                var after = edited.Read();
                check(after.Errors.Count == 0 && after.Notes.Count == 1 && Math.Abs(after.Notes[0].Time - 2124.75) < .0001 &&
                    after.Tempos.Count == 4 && Math.Abs(after.Tempos[2].Time - 2750.17) < .0001 &&
                    Math.Abs(after.Tempos[3].Time - 3962) < .0001 && edited.ExportText() == edited.Text,
                    "非整拍变速前落键后保存既保留音符也保留后续红线");
                var opened = new ProjectHistory().Resolve(song.Chart);
                check(opened.AudioFile == song.Music && Path.GetFileName(song.Background) == "bg.png", "目录重开自动找到素材");
                doc.Save(FileAt("saved.txt"));
                CheckTimes(Document.Open(doc.Path!));
                string output = FileAt("交接.maiz");
                new ChartPackage(doc.Text, 5, 0, Music: song.Music, Background: song.Background).Write(output);
                var copy = ChartPackage.Import(output, FileAt("Reopened"), ChartPackage.Inspect(output).Digest, true);
                CheckTimes(Document.Open(copy.File));
                check(File.ReadAllBytes(copy.Music!).SequenceEqual(silence) && File.ReadAllBytes(copy.Background!).SequenceEqual(image),
                    ".maiz 重开后保留音频和 BG");
                Reject(() => archive.Create(imports, 3), "难度越界");
                using var cancelled = new CancellationTokenSource();
                Reject(() => archive.Create(imports, 0, cancelled.Token, _ => cancelled.Cancel()), "处理期间取消");
            }
            check(original == MediaInfo.Fingerprint(pack) && !Directory.EnumerateFileSystemEntries(imports).Any(), "原包保持不变且丢弃的副本已清理");

            string alternative = same.Replace("-125.25,500", "31.75,480").Replace("图,片.PNG", "没有.png");
            using (var multiple = OszArchive.Open(Pack(map, alternative)))
            {
                check(multiple.Options is [_, { Name: "Extra", Bpm: 125, MissingBackground: true }], "不同红线或底图触发选择");
                using var selected = multiple.Create(imports, 1);
                check(Document.Open(selected.Chart).FirstMilliseconds() == 31.75m && selected.Background == null, "按指定难度应用正偏移和素材");
            }
            using (var different = OszArchive.Open(Pack(map, same.Replace("3962,600", "3962,500"))))
                check(different.Options.Length == 2, "仅后续 BPM 不同也需要选择");
            using (var different = OszArchive.Open(Pack(map, same.Replace("0,0,\"图,片.PNG\"", "2,0,20"))))
                check(different.Options.Length == 2, "仅 BG 不同需要选择");
            using (var different = OszArchive.Open(Pack(map, same.Replace("TEST.WAV", "other.wav"))))
                check(different.Options.Length == 2, "音频不同即使长度相同也要选择");
            using (var duplicate = OszArchive.Open(Pack(map, same.Replace("TEST.WAV", "copy.wav"), "资料/音源/copy.wav")))
                check(duplicate.Options.Length == 1, "同一素材有多个文件名时免选");
            string old = "[General]\nAudioFilename: 音源/test.wav\n[TimingPoints]\n402,500\n2702,-20\n4402,375";
            using (var simple = OszArchive.Open(Pack(old)))
            using (var project = simple.Create(imports, 0))
                check(project.Background == null && Document.Open(project.Chart).Read() is { Alpha: null, Tempos.Count: 2 },
                    "无背景、旧格式两列和负值继承点");
            Reject(() => OszArchive.Open(Pack(map, extra: "../bad.wav")), "拒绝目录穿越");
            Reject(() => OszArchive.Open(Pack(map, extra: "资料/音源/TEST.wav")), "拒绝重名项目");
            Reject(() => OszArchive.Open(Pack(map.Replace("音源", ".."))), "拒绝引用外层音源");
            Reject(() => OszArchive.Open(Pack(map.Replace("TEST.WAV", "NOT.WAV"))), "缺音轨时终止");
            Reject(() => OszArchive.Open(Pack(old.Replace("402,500", "402,0"))), "坏 BPM 不静默改为 120");
            Reject(() => OszArchive.Open(Pack(old[..old.IndexOf("[TimingPoints]", StringComparison.Ordinal)])), "不能缺少有效 BPM 点");
            using (var broken = OszArchive.Open(Pack(map, audio: new byte[72])))
                Reject(() => broken.Create(imports, 0), "校验音频内容");
            const string annotated = "(120){4},\n@3/4\n|* 保留 {#1} *|(160){#0.801},(180){4},E";
            check(Codec.StandardizeGaps(annotated) == annotated && new Codec().Parse(annotated).Errors.Count == 0,
                "保存不改写拍号和注释，也不在后面重复添加秒数");
            // 两个版本的 MP4 编辑表都指定第一条声音轨晚 500 ms 开始。
            static byte[] Box(string type, params byte[] data)
            {
                byte[] bytes = [0, 0, 0, 0, .. Encoding.ASCII.GetBytes(type), .. data];
                BinaryPrimitives.WriteInt32BigEndian(bytes, bytes.Length);
                return bytes;
            }
            foreach (bool wide in new[] { false, true })
            {
                var clock = new byte[24];
                var list = new byte[wide ? 48 : 32];
                clock[0] = list[0] = (byte)(wide ? 1 : 0);
                list[7] = 2;
                BinaryPrimitives.WriteInt32BigEndian(clock.AsSpan(wide ? 20 : 12), 1000);
                BinaryPrimitives.WriteInt32BigEndian(list.AsSpan(wide ? 12 : 8), 500);
                list.AsSpan(wide ? 16 : 12, wide ? 8 : 4).Fill(255);
                list[wide ? 25 : 17] = list[^3] = 1;
                BinaryPrimitives.WriteInt32BigEndian(list.AsSpan(wide ? 32 : 20), 2000);
                static byte[] Track(string type) => Box("mdia", Box("hdlr", [.. new byte[8], .. Encoding.ASCII.GetBytes(type)]));
                byte[] sound = Box("trak", [.. Track("soun"), .. Box("edts", Box("elst", list))]);
                byte[] header = Box("mvhd", clock);
                using var file = new MemoryStream([.. Box("mdat", 0, 1), .. Box("moov", [.. header, .. sound, .. Box("trak", Track("vide"))])]);
                check(MovieTiming.AudioDelay(file, 2) == .5 && MovieTiming.AudioDelay(file, 2.5) == 0,
                    "保留 MP4 音轨前的空白，已对齐时不重复补偿");
                using var only = new MemoryStream(Box("moov", [.. header, .. sound]));
                Reject(() => MovieTiming.AudioDelay(only, 2), "仅有音频的 MP4 不能充当 PV");
                using var invalid = new MemoryStream([0, 0, 0, 1, 0, 0, 0, 0, .. new byte[8]]);
                check(MovieTiming.AudioDelay(invalid, 2) == 0, "无效的大尺寸容器头不参与时间修正");
            }
            string video = FileAt("画面.MP4");
            File.WriteAllBytes(video, "\0\0\0\u0018ftypisom"u8.ToArray());
            using var sample = File.OpenRead(video);
            Reject(() => MediaProject.FromVideo(imports, video, sample, (_, _, _, _) =>
                throw new FormatException("无音轨"), default, _ => { }), "提取失败保护已有项目");
            check(!Directory.EnumerateFileSystemEntries(imports).Any() && File.Exists(video), "失败时不遗留素材或覆盖原视频");
        }
        finally { temp.Delete(true); }
    }
}
