using System.Text.Json;

namespace MaiEditor;

public record RecentProject(string FileName, string Title, string Artist, DateTimeOffset Opened);

public sealed class ProjectHistory
{
    public const int Limit = 8;
    readonly List<RecentProject> entries = [];
    public IReadOnlyList<RecentProject> Entries => entries;

    public void Visit(string path, string title, string artist)
    {
        path = Path.GetFullPath(path);
        entries.RemoveAll(item => string.Equals(item.FileName, path, StringComparison.OrdinalIgnoreCase));
        entries.Insert(0, new(path, string.IsNullOrWhiteSpace(title) ? Path.GetFileName(path) : title.Trim(), artist.Trim(), DateTimeOffset.Now));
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
            entries.Add(item);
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
