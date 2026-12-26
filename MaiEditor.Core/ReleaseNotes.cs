using System.Globalization;

namespace MaiEditor;

public record ReleaseEntry(string Category, string Text);
public record ReleaseNotes(string Version, DateOnly Date, IReadOnlyList<ReleaseEntry> Entries)
{
    public static readonly Lazy<IReadOnlyList<ReleaseNotes>> All = new(() =>
    {
        using var stream = typeof(ReleaseNotes).Assembly.GetManifestResourceStream("MaiEditor.CHANGELOG.md")
            ?? throw new InvalidOperationException(Ui.Tr("未找到内置更新日志"));
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    });

    public static IReadOnlyList<ReleaseNotes> Parse(string markdown)
    {
        var builds = new List<ReleaseNotes>();
        List<ReleaseEntry>? entries = null;
        string category = "其他";
        using var reader = new StringReader(markdown);
        while (reader.ReadLine() is { } raw)
        {
            var line = raw.Trim();
            if (line.StartsWith("## "))
            {
                entries = null;
                category = "其他";
                var parts = line[3..].Split('·', StringSplitOptions.TrimEntries);
                if (parts.Length != 2 || !System.Version.TryParse(parts[0], out _) ||
                    !DateOnly.TryParseExact(parts[1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                    continue;
                entries = [];
                builds.Add(new(parts[0], date, entries));
            }
            else if (line.StartsWith("### "))
                category = line[4..].Trim();
            else if (line.StartsWith("- ") && line.Length > 2)
                entries?.Add(new(category, line[2..].Trim()));
        }
        return builds.Where(b => b.Entries.Count > 0).ToArray();
    }
}
