using System.Text.Json;
using MaiEditor;

internal static class ProjectOpeningTests
{
    public static void Run(Action<bool, string> check)
    {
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
