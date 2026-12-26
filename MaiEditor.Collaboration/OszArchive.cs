// 仅读取 .osu 的元数据、BG 和非继承计时点。包内名称只用于查询，绝不拼接到输出目录。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;

namespace MaiEditor.Collaboration;

public sealed record OszOption(string Name, string Title, string Artist, string Audio, string? Background,
    decimal Offset, decimal Bpm, int Points, bool MissingBackground);

public sealed class OszArchive : IDisposable
{
    public const long MaxBytes = 512L * 1024 * 1024;
    const int maxMapBytes = 8 * 1024 * 1024;
    readonly ZipArchive archive;
    readonly record struct Source(OszOption Option, ZipArchiveEntry Music, ZipArchiveEntry? Image, SongTempo[] Timing);
    readonly List<Source> sources = [];
    public OszOption[] Options => sources.Select(s => s.Option).ToArray();
    public void Dispose() => archive.Dispose();

    public static OszArchive Open(string path, CancellationToken token = default) => Open(File.OpenRead(path), token);

    // 成功后由归档对象持有输入流，选择期间不会重新打开另一份文件。
    public static OszArchive Open(Stream file, CancellationToken token = default)
    {
        try
        {
            if (file.Length > MaxBytes) throw new FormatException(Ui.Tr(".osz 超过 512 MiB"));
            return new(PackageArchive.OpenDirectory(file, MaxBytes, 16384, 4 * 1024 * 1024, true), token);
        }
        catch { file.Dispose(); throw; }
    }

    OszArchive(ZipArchive archive, CancellationToken token)
    {
        this.archive = archive;
        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries)
        {
            token.ThrowIfCancellationRequested();
            string path = Normalize(entry.FullName);
            if ((entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0 ||
                ((entry.ExternalAttributes >> 16) & 0xf000) == 0xa000)
                throw new FormatException(Ui.Tr(".osz 中不能包含文件链接"));
            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\')) continue;
            if (!entries.TryAdd(path, entry)) throw new FormatException(Ui.Tr(".osz 中存在重名文件"));
        }
        var maps = entries.Where(x => x.Key.EndsWith(".osu", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (maps.Length == 0) throw new FormatException(Ui.Tr("压缩包中找不到 .osu 难度文件"));
        if (maps.Length > 128 || maps.Sum(x => x.Value.Length) > 32L * 1024 * 1024)
            throw new FormatException(Ui.Tr(".osz 的难度数量或谱面总大小超限"));
        string? firstError = null;
        foreach (var (name, entry) in maps)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var source = ReadMap(name, PackageArchive.Read(entry, maxMapBytes), entries, token);
                sources.Add(source);
            }
            catch (FormatException e) { firstError ??= e.Message; }
            catch (DecoderFallbackException) { firstError ??= Ui.Tr("请使用 UTF-8 编码的 .osu 文件"); }
        }
        if (sources.Count == 0) throw new FormatException(firstError ?? Ui.Tr("没有可用的难度"));

        // 难度名、物件、音效和继承点的差异不触发选择。不同的红线（包括同速重定位）都保留。
        var first = sources[0];
        if (sources.Count > 1 && sources.All(s => SameFile(first.Music, s.Music) && SameFile(first.Image, s.Image) &&
            first.Option.MissingBackground == s.Option.MissingBackground && first.Timing.AsSpan().SequenceEqual(s.Timing)))
            sources.RemoveRange(1, sources.Count - 1);
    }

    static bool SameFile(ZipArchiveEntry? a, ZipArchiveEntry? b) =>
        a == b || a != null && b != null && a.Length == b.Length && a.Crc32 == b.Crc32;

    static string Normalize(string path)
    {
        path = path.Replace('\\', '/').Normalize(NormalizationForm.FormC);
        if (path.Length is 0 or > 1024 || path[0] == '/' || path.Contains(':') || path.Any(char.IsControl))
            throw new FormatException(Ui.Tr("曲包中的素材路径无效"));
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || parts.Contains("..")) throw new FormatException(Ui.Tr("曲包中的素材路径越界"));
        return string.Join('/', parts.Where(p => p != "."));
    }

    static Source ReadMap(string name, byte[] bytes, Dictionary<string, ZipArchiveEntry> entries, CancellationToken token)
    {
        string folder = name[..(name.LastIndexOf('/') + 1)];
        string section = "", audio = "", background = "", title = "", artist = "", unicodeTitle = "", unicodeArtist = "", difficulty = "";
        var points = new SortedDictionary<decimal, SongTempo>();
        using var reader = new StreamReader(new MemoryStream(bytes, false), new UTF8Encoding(false, true));
        int lines = 0;
        while (reader.ReadLine() is { } raw)
        {
            if ((++lines & 255) == 0) token.ThrowIfCancellationRequested();
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal)) continue;
            if (line[0] == '[' && line[^1] == ']')
            {
                section = line[1..^1].Trim().ToLowerInvariant();
                continue;
            }
            if (section == "events" && background.Length == 0)
            {
                background = BackgroundName(line);
                continue;
            }
            if (section == "timingpoints")
            {
                if (RedLine(line) is { } point) points[point.Time] = point;
                if (points.Count > 10000) throw new FormatException(Ui.Tr("BPM 点超过 10000 个"));
                continue;
            }
            if (section is not ("general" or "metadata")) continue;
            int colon = line.IndexOf(':');
            if (colon < 1) continue;
            string key = line[..colon].Trim().ToLowerInvariant();
            string value = line[(colon + 1)..].Trim();
            if (section == "general")
            {
                if (key == "audiofilename") audio = value.Trim('"');
                continue;
            }
            if (value.Length > 512 || value.Contains('\0')) continue;
            switch (key)
            {
                case "title": title = value; break;
                case "titleunicode": unicodeTitle = value; break;
                case "artist": artist = value; break;
                case "artistunicode": unicodeArtist = value; break;
                case "version": difficulty = value; break;
            }
        }
        if (points.Count == 0) throw new FormatException(Ui.Tr("难度中没有有效的 BPM 红线"));
        if (audio.Length == 0 || !entries.TryGetValue(folder + Normalize(audio), out var music))
            throw new FormatException(Ui.Tr("找不到 AudioFilename 指定的音频"));
        if (!ProjectSource.IsAudio(music.FullName) || music.Length < 12 || music.Length > MediaInfo.MaxBytes(MediaSlot.Music))
            throw new FormatException(Ui.Tr("请选择带有 MP3、OGG、WAV 或 FLAC 的曲包，音频上限为 256 MiB"));
        ZipArchiveEntry? image = null;
        if (background.Length != 0 && entries.TryGetValue(folder + Normalize(background), out var selected) &&
            Path.GetExtension(selected.FullName).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" &&
            selected.Length >= 12 && selected.Length <= MediaInfo.MaxBytes(MediaSlot.Background))
            image = selected;
        if (unicodeTitle.Length != 0) title = unicodeTitle;
        if (unicodeArtist.Length != 0) artist = unicodeArtist;
        if (title.Length == 0) title = Path.GetFileNameWithoutExtension(Normalize(music.FullName));
        if (difficulty.Length == 0) difficulty = Path.GetFileNameWithoutExtension(name);
        var timing = points.Values.ToArray();
        return new(new(difficulty, title, artist, music.FullName, image?.FullName, timing[0].Time, timing[0].Bpm,
            timing.Length, background.Length != 0 && image == null), music, image, timing);
    }

    static string BackgroundName(string line)
    {
        int first = line.IndexOf(',');
        if (first < 0 || line[..first].Trim() is not ("0" or "Background")) return "";
        int second = line.IndexOf(',', first + 1);
        if (second < 0) return "";
        string file = line[(second + 1)..].Trim();
        if (file.StartsWith('"'))
        {
            int end = file.IndexOf('"', 1);
            return end < 0 ? "" : file[1..end];
        }
        int next = file.IndexOf(',');
        return next < 0 ? file : file[..next].Trim();
    }

    static SongTempo? RedLine(string line)
    {
        var f = line.Split(',', 8, StringSplitOptions.TrimEntries);
        if (f.Length > 6 && f[6] == "0") return null;
        const NumberStyles style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;
        if (f.Length < 2 || !decimal.TryParse(f[1], style, CultureInfo.InvariantCulture, out var beat))
            throw new FormatException(Ui.Tr("无法读取 BPM 点的拍长"));
        if (f.Length <= 6 && beat < 0) return null;
        int meter = 4;
        if (beat is < 6 or > 60000 || f.Length > 6 && f[6] != "1" ||
            !decimal.TryParse(f[0], style, CultureInfo.InvariantCulture, out var time) || time is < -86400000 or > 86400000 ||
            f.Length > 2 && (!int.TryParse(f[2], NumberStyles.None, CultureInfo.InvariantCulture, out meter) || meter is < 1 or > 64))
            throw new FormatException(Ui.Tr("BPM 点的偏移、拍长或拍号无效"));
        return new(time, beat, meter);
    }

    public MediaProject Create(string root, int index, CancellationToken token = default, Action<double>? report = null)
    {
        if ((uint)index >= sources.Count) throw new FormatException(Ui.Tr("请选择可用的难度"));
        var (option, audio, picture, timing) = sources[index];
        string text = ProjectTemplate.Create(option.Title, option.Artist, timing);
        long total = audio.Length + (picture?.Length ?? 0);
        void Extract(ZipArchiveEntry entry, string dest, long offset)
        {
            using var input = entry.Open();
            MediaProject.Copy(input, entry.Length, dest, token, p => report?.Invoke((offset + p * entry.Length) / total));
        }
        return MediaProject.Create(root, text, Path.GetExtension(audio.FullName).ToLowerInvariant(),
            Path.GetExtension(picture?.FullName)?.ToLowerInvariant(), null, project =>
        {
            Extract(audio, project.Music, 0);
            if (picture == null) return;
            Extract(picture, project.Background!, audio.Length);
            using var image = File.OpenRead(project.Background!);
            MediaInfo.CheckHeader(image, Path.GetExtension(project.Background!)!, image.Length);
        }, token);
    }
}
