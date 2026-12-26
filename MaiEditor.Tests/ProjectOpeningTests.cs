using System.Text.Json;
using MaiEditor;

internal static class ProjectOpeningTests
{
    static void Backdrops(Action<bool, string> check)
    {
        var dir = Directory.CreateTempSubdirectory("MaiEditor-Setup-");
        string FileAt(string name) => Path.Combine(dir.FullName, name);
        void Put(string name, string value) => File.WriteAllText(FileAt(name), value);
        string? Find(bool movie) => ProjectBackdrop.Find(dir.FullName, movie);
        try
        {
            Put("bg.jpg", "previous");
            Put("mv.mp4", "legacy");
            Put("壁纸.PNG", "new-picture");
            Put("动画.MKV", "new-movie");
            using (var picture = ProjectBackdrop.Prepare(dir.FullName, false, FileAt("壁纸.PNG")))
            {
                check(Find(false) == FileAt("bg.jpg"), "准备时不影响原项目");
                picture.Publish();
                check(Find(false) == FileAt("bg.png") && File.ReadAllText(picture.Target) == "new-picture", "更换 BG 后使用新扩展名");
            }
            check(File.ReadAllText(Find(false)!) == "previous" && !File.Exists(FileAt("bg.png")) &&
                !dir.GetFiles("*.bak").Any(), "预览失败还原不同后缀的原件，不留多余备份");
            using (var movie = ProjectBackdrop.Prepare(dir.FullName, true, FileAt("动画.MKV")))
            {
                movie.Publish();
                movie.Keep();
            }
            check(Find(true) == FileAt("pv.mkv") && File.ReadAllText(FileAt("mv.mp4")) == "legacy",
                "标准 PV 优先于其他扩展名的旧别名，保留原素材");
            using (var picture = ProjectBackdrop.Prepare(dir.FullName, false, FileAt("壁纸.PNG")))
            {
                picture.Publish();
                picture.Keep();
            }
            check(File.ReadAllText(dir.GetFiles("bg.jpg.*.bak").Single().FullName) == "previous" &&
                File.ReadAllText(FileAt("壁纸.PNG")) == "new-picture" && File.ReadAllText(FileAt("动画.MKV")) == "new-movie",
                "同槽位旧文件有备份，两个输入文件均不改变");
            using (var same = ProjectBackdrop.Prepare(dir.FullName, true, Find(true)!))
            {
                same.Publish();
                same.Keep();
            }
            check(dir.GetFiles("*.bak").Length == 1 && File.ReadAllText(Find(true)!) == "new-movie",
                "重复选择项目 PV 不复制到自身");
            using (var stream = new MemoryStream("second"u8.ToArray()))
            using (var replacement = ProjectBackdrop.Prepare(dir.FullName, true, "clip.mkv", stream))
            {
                replacement.Publish();
                replacement.Keep();
            }
            check(File.ReadAllText(dir.GetFiles("pv.mkv.*.bak").Single().FullName) == "new-movie" &&
                File.ReadAllText(Find(true)!) == "second" && File.ReadAllText(Find(false)!) == "new-picture",
                "同名 PV 替换后 BG 不变");
            using var cancel = new CancellationTokenSource();
            bool canceled = false, rejected = false;
            try { using var copy = ProjectBackdrop.Prepare(dir.FullName, false, FileAt("壁纸.PNG"), cancel.Token, _ => cancel.Cancel()); }
            catch (OperationCanceledException) { canceled = true; }
            try { using var wrong = ProjectBackdrop.Prepare(dir.FullName, false, FileAt("动画.MKV")); }
            catch (FormatException) { rejected = true; }
            check(canceled && rejected && !dir.GetFiles("*.part").Any() && File.ReadAllText(Find(false)!) == "new-picture",
                "取消和不匹配的扩展名不留临时文件及部分副本");
        }
        finally
        {
            foreach (var file in dir.GetFiles()) file.Delete();
            dir.Delete();
        }
    }

    public static void Run(Action<bool, string> check)
    {
        Backdrops(check);
        var dir = Directory.CreateTempSubdirectory("MaiEditor-Audio-");
        var files = new List<string>();
        string Make(string name, string content = "")
        {
            string path = Path.Combine(dir.FullName, name);
            File.WriteAllText(path, content);
            files.Add(path);
            return path;
        }

        try
        {
            var history = new ProjectHistory();
            string music = Make("第一首 曲子.MP3");
            string unrelated = Make("说明.txt");
            check(history.Resolve(music) == new ProjectSource(null, music), "首次打开 MP3 不吸附任意文本");
            string legacy = Make("majdata.txt", Document.Demo);
            check(history.Resolve(music) == new ProjectSource(legacy, music), "兼容 majdata.txt");
            string chart = Make("maidata.txt", Document.Empty);
            string track = Make("track.mp3");
            check(history.Resolve(music) == new ProjectSource(chart, music), "标准谱面优先且不替换明确选择的音乐");
            check(history.Resolve(chart) == new ProjectSource(chart, track), "未关联谱面默认使用 track.mp3");
            foreach (var extension in ProjectSource.AudioExtensions)
            {
                string other = Make("另一个音轨" + extension.ToUpperInvariant());
                check(history.Resolve(other) == new ProjectSource(chart, other), "同目录音乐扩展 " + extension);
            }

            string recent = Make("recent.json");
            history.Visit(chart, "曲目", "谱师", music);
            history.Write(recent);
            var restored = new ProjectHistory();
            restored.Read(recent);
            check(restored.Resolve(chart) == new ProjectSource(chart, music), "重启后保留自定义音轨");
            check(restored.Resolve(track) == new ProjectSource(chart, track), "明确选择另一音轨优先于历史");
            check(restored.Resolve(legacy) == new ProjectSource(legacy, track), "显式打开别名谱面不串联其他记录");
            string custom = Make("单独保存的谱面.txt", Document.Demo);
            restored.Visit(custom, "另一份", "谱师", music);
            check(restored.Resolve(music).ChartFile == chart, "同目录标准谱面优先于另存记录");
            File.Delete(chart);
            check(restored.Resolve(music).ChartFile == legacy, "标准谱面删除后仍可用别名");
            File.Delete(legacy);
            check(restored.Resolve(music).ChartFile == custom, "无同目录标准文件时可通过音频重开自定义保存路径");
            File.Delete(music);
            check(restored.Resolve(custom).AudioFile == track, "关联音乐丢失回退默认文件");
            File.Delete(track);
            check(restored.Resolve(custom).AudioFile == null, "不猜测其他不相关音乐");

            string ogg = Make("track.ogg");
            string wav = Make("track.wav");
            string flac = Make("track.flac");
            File.WriteAllText(recent, JsonSerializer.Serialize(new[] {
                new { FileName = custom, Title = "旧版记录", Artist = "", Opened = DateTimeOffset.Now }
            }));
            restored.Read(recent);
            check(restored.Entries is [{ AudioFile: null }] && restored.Resolve(custom).AudioFile == ogg, "兼容旧版历史与默认音乐顺序");
            File.Delete(ogg);
            check(restored.Resolve(custom).AudioFile == wav, "回退 WAV");
            File.Delete(wav);
            check(restored.Resolve(custom).AudioFile == flac, "回退 FLAC");
            File.WriteAllText(recent, JsonSerializer.Serialize(new[] {
                new RecentProject(custom, "错误关联", "", DateTimeOffset.Now, unrelated),
                new RecentProject(unrelated, "相对路径", "", DateTimeOffset.Now, "另一首.mp3")
            }));
            restored.Read(recent);
            check(restored.Entries.Count == 2 && restored.Entries.All(x => x.AudioFile == null), "历史记录忽略非音频和相对路径");
            check(File.ReadAllText(custom) == Document.Demo, "查找和载入不改写谱面");
        }
        finally
        {
            foreach (string path in files)
                File.Delete(path);
            dir.Delete();
        }
    }
}
