using System.Text.Json;

namespace MaiEditor;

public record RecentProject(string FileName, string Title, string Artist, DateTimeOffset Opened, string? AudioFile = null,
    int Levels = 0, byte[]? Thumbnail = null);

public record ProjectSource(string? ChartFile, string? AudioFile)
{
    public static IReadOnlyList<string> AudioExtensions { get; } = [".mp3", ".ogg", ".wav", ".flac"];
    public static bool IsAudio(string path) => AudioExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
}

public sealed class ProjectHistory
{
    public const int Limit = 8;
    readonly List<RecentProject> entries = [];
    public IReadOnlyList<RecentProject> Entries => entries;

    // 打开前一次确定要替换的文档，让未保存确认与实际载入指向同一份谱面。
    public ProjectSource Resolve(string path)
    {
        path = Path.GetFullPath(path);
        if (!File.Exists(path))
            throw new FileNotFoundException(Ui.Tr("找不到所选文件"), path);
        string folder = Path.GetDirectoryName(path)!;
        string? Nearby(string name)
        {
            string file = Path.Combine(folder, name);
            return File.Exists(file) ? file : null;
        }
        if (ProjectSource.IsAudio(path))
        {
            string? chart = Nearby("maidata.txt") ?? Nearby("majdata.txt")
                ?? entries.FirstOrDefault(item => string.Equals(item.AudioFile, path, StringComparison.OrdinalIgnoreCase)
                    && File.Exists(item.FileName))?.FileName;
            return new(chart, path);
        }
        if (!path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            throw new FormatException(Ui.Tr("不支持此文件格式"));
        var audio = entries.FirstOrDefault(item => string.Equals(item.FileName, path, StringComparison.OrdinalIgnoreCase))?.AudioFile;
        if (audio == null || !File.Exists(audio))
            audio = ProjectSource.AudioExtensions.Select(ext => Nearby("track" + ext)).FirstOrDefault(file => file != null);
        return new(path, audio);
    }

    public void Visit(string path, string title, string artist, string? audioFile = null, int levels = 0, byte[]? thumbnail = null)
    {
        path = Path.GetFullPath(path);
        entries.RemoveAll(item => string.Equals(item.FileName, path, StringComparison.OrdinalIgnoreCase));
        string? audio = !string.IsNullOrWhiteSpace(audioFile) && ProjectSource.IsAudio(audioFile) ? Path.GetFullPath(audioFile) : null;
        entries.Insert(0, new(path, string.IsNullOrWhiteSpace(title) ? Path.GetFileName(path) : title.Trim(), artist.Trim(), DateTimeOffset.Now, audio, levels, thumbnail));
        if (entries.Count > Limit)
            entries.RemoveAt(Limit);
    }
    public void Remove(RecentProject item) => entries.Remove(item);

    public void Read(string path)
    {
        if (!File.Exists(path))
            return;
        var stored = JsonSerializer.Deserialize<List<RecentProject?>>(File.ReadAllText(path)) ?? [];
        entries.Clear();
        foreach (var item in stored)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.FileName) || !Path.IsPathFullyQualified(item.FileName) ||
               !item.FileName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) || item.Title == null || item.Artist == null)
                continue;
            if (entries.Any(p => string.Equals(p.FileName, item.FileName, StringComparison.OrdinalIgnoreCase)))
                continue;
            entries.Add(item.AudioFile != null && (!Path.IsPathFullyQualified(item.AudioFile) || !ProjectSource.IsAudio(item.AudioFile))
                ? item with { AudioFile = null } : item);
            if (entries.Count == Limit)
                break;
        }
    }
    public void Write(string path)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(entries));
        File.Move(temp, path, true);
    }
}
