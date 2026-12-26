using System.Buffers.Binary;
using System.Text;

namespace MaiEditor.Collaboration;

// 仅 RelativePath 进入清单，Source 永远是本机或浏览器临时目录里的文件。
public sealed record PackageAsset(string RelativePath, string Source)
{
    // 桌面文件选择和实际写包之间可能间隔很久，写入时再次确认目录和文件。
    public string? SourceRoot { get; init; }
}

public static class AlphaPackage
{
    public const int MaxFiles = 256;
    public const long MaxBytes = 768L * 1024 * 1024;

    // 从各难度的解析结果取引用，注释和普通字幕中的文件名不触发目录读取。
    public static string[] References(string text) => References(text, 0, null);

    public static string[] References(string text, int activeLevel, Chart? current)
    {
        var document = new Document(text);
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i <= 7; i++)
        {
            var body = document.Get("inote_" + i);
            if (!body.Contains('<') && !body.Contains('~'))
                continue;
            document.Level = i;
            Collect(i == activeLevel && current != null ? current : document.Read(), names);
        }
        return [.. names];
    }

    internal static void Collect(Chart map, HashSet<string> names)
    {
        void Include(string? path, params ReadOnlySpan<string> extensions)
        {
            if (string.IsNullOrEmpty(path) || path.Length > 1024 || names.Count > MaxFiles)
                return;
            string type = Path.GetExtension(path);
            foreach (var extension in extensions)
                if (type.Equals(extension, StringComparison.OrdinalIgnoreCase))
                {
                    names.Add(path);
                    return;
                }
        }
        if (map.Alpha is { } timeline)
        {
            foreach (var item in timeline.Media.Where(m => m.enabled))
                if (item.kind == "audio")
                    Include(item.path, ".wav", ".mp3", ".ogg");
                else
                    Include(item.path, ".mp4", ".png", ".jpg", ".jpeg");
            foreach (var caption in timeline.Captions)
                Include(caption.font switch
                {
                    "Allerta" => "Allerta-Regular.ttf",
                    "NotoSansSC" => "NotoSansSC-VF.ttf",
                    _ => caption.font
                }, ".ttf", ".otf", ".ttc");
        }
        foreach (var note in map.Notes)
        {
            Include(note.Alpha?.noteSkin, ".png", ".jpg", ".jpeg");
            foreach (var slide in note.Slides)
                foreach (var part in slide.Parts)
                    Include(part.Alpha?.end.skin, ".png", ".jpg", ".jpeg");
        }
    }

    public static long Limit(string extension) => extension.ToLowerInvariant() switch
    {
        ".mp4" => 512L * 1024 * 1024,
        ".wav" or ".mp3" or ".ogg" => 128L * 1024 * 1024,
        ".ttf" or ".otf" or ".ttc" => 64L * 1024 * 1024,
        ".jpg" or ".jpeg" or ".png" => 32L * 1024 * 1024,
        _ => 0
    };

    // Windows、Linux、WASM 统一按可移植的相对路径交接，拒绝设备名和尾随点、空格。
    public static string? Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 1024 || path.Any(char.IsControl) ||
            path.IndexOfAny([':', '?', '*', '"', '<', '>', '|']) >= 0) return null;
        var parts = path.Replace('\\', '/').Split('/').Where(s => s != ".").ToArray();
        if (parts.Length is 0 or > 32 || Limit(Path.GetExtension(parts[^1])) == 0) return null;
        foreach (var part in parts)
        {
            if (part.Length == 0 || part.EndsWith('.') || part.EndsWith(' ') || Encoding.UTF8.GetByteCount(part) > 255)
                return null;
            var stem = part.Split('.')[0].TrimEnd().ToUpperInvariant();
            if (stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
                stem.Length == 4 && stem[..3] is "COM" or "LPT" && "0123456789¹²³".Contains(stem[3]))
                return null;
        }
        return string.Join('/', parts);
    }

    internal static HashSet<string> Paths(IEnumerable<string> names) =>
        names.Select(Normalize).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);

    internal static string Entry(int index, string path) =>
        "alpha-" + index.ToString("D3", System.Globalization.CultureInfo.InvariantCulture) + Path.GetExtension(path).ToLowerInvariant();

    internal static void CheckHeader(Stream input, string extension, long size)
    {
        if (extension is not (".ttf" or ".otf" or ".ttc"))
        {
            MediaInfo.CheckHeader(input, extension, size);
            return;
        }
        input.Position = 0;
        Span<byte> head = stackalloc byte[12];
        input.ReadExactly(head);
        int tables = BinaryPrimitives.ReadUInt16BigEndian(head[4..]);
        uint faces = BinaryPrimitives.ReadUInt32BigEndian(head[8..]);
        bool valid = extension == ".ttc"
            ? head.StartsWith("ttcf"u8) && faces is > 0 and <= 4096 && 12L + 4L * faces <= size
            : (BinaryPrimitives.ReadUInt32BigEndian(head) == 0x00010000 || head.StartsWith("true"u8) ||
               head.StartsWith("OTTO"u8)) && tables > 0 && 12L + 16L * tables <= size;
        if (!valid || input.Length != size) throw new FormatException(Ui.Tr("字体头或长度不正确"));
        input.Position = 0;
    }
}
