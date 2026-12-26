// 审阅包只允许一份清单和一条可选音轨。任何成员提供的文件名都不会用作磁盘路径。
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
namespace MaiEditor.Collaboration;

public sealed record ReviewReply(Guid Id, string Author, string Text, long Created);

public sealed record ReviewMark(Guid Id, int Level, double Time, int Lane, string Subject, string Author, string Text,
    bool Resolved = false, bool Old = false, int Occurrence = 0, long Created = 0, ReviewReply[]? Replies = null);

public sealed record ReviewData(string Before, string After, ReviewMark[] Marks, int Level, double Position)
{
    public void Validate() => Validate(room: false);
    public static void ValidateBaseline(string text) => PackageChart.Check(text, baseline: true);

    internal void Validate(bool room)
    {
        static bool Time(double t) => double.IsFinite(t) && Math.Abs(t) <= 86400000;
        static bool SingleLine(string? s, int max) => s != null && s.Length <= max && !s.Any(char.IsControl);
        if (Level is < 1 or > 7 || !Time(Position) || Marks == null || Marks.Length > 2000)
            throw new FormatException(Ui.Tr("审阅难度、播放位置或批注数量异常"));
        static bool Stamp(long at) => at is >= 0 and <= 253402214400000;
        var ids = new HashSet<Guid>();
        foreach (var m in Marks)
        {
            if (m == null || m.Id == default || !ids.Add(m.Id) || m.Level is < 1 or > 7 || m.Lane is < 0 or > 8 ||
                m.Occurrence is < 0 or > 30000 || !Time(m.Time) || !SingleLine(m.Subject, 256) ||
                !SingleLine(m.Author, 24) || string.IsNullOrWhiteSpace(m.Author) || !SingleLine(m.Text, 480) ||
                string.IsNullOrWhiteSpace(m.Text) || !Stamp(m.Created) || m.Replies?.Length > 100)
                throw new FormatException(Ui.Tr("审阅批注超限或包含无效内容"));
            foreach (var reply in m.Replies ?? [])
                if (reply == null || reply.Id == default || !ids.Add(reply.Id) || ids.Count > 4000 ||
                    !SingleLine(reply.Author, 24) || string.IsNullOrWhiteSpace(reply.Author) ||
                    !SingleLine(reply.Text, 480) || string.IsNullOrWhiteSpace(reply.Text) || !Stamp(reply.Created))
                    throw new FormatException(Ui.Tr("审阅回复超限或包含无效内容"));
        }
        if (ids.Count > 4000) throw new FormatException(Ui.Tr("批注和回复总数超过 4000 条"));
        if (room)
        {
            ValidateRoomChart(Before);
            if (After != Before) ValidateRoomChart(After);
        }
        else
        {
            if (Before != After) ValidateBaseline(Before);
            PackageChart.Check(After);
        }
    }

    static void ValidateRoomChart(string text)
    {
        Sheet.GuardSource(text);
        if (Enumerable.Range(1, 7).Sum(i => Sheet.Read(text, i).Notes.Count) > 60000)
            throw new FormatException(Ui.Tr("谱面包含过多物件"));
    }
}

public record ReviewMusic(string Hash, string Extension, long Bytes, bool Included)
{
    public bool Matches(string? file) => !string.IsNullOrEmpty(file) && File.Exists(file) &&
        new FileInfo(file).Length == Bytes && MediaInfo.Fingerprint(file) == Hash;

    public void Validate()
    {
        if (Extension is not (".wav" or ".mp3" or ".flac" or ".ogg") || Hash is not { Length: 64 } ||
            !Hash.All(char.IsAsciiHexDigit) || Bytes < 12 || Bytes > MediaInfo.MaxBytes(MediaSlot.Music))
            throw new FormatException(Ui.Tr("审阅音轨格式或长度无效"));
    }
}

// 版本 1 使用 UTF-8 JSON。摘要用来匹配同一首音乐，不代表文件由可信作者签发。
public sealed record ReviewFile(int Version, ReviewData Data, ReviewMusic? Music)
{
    public const string Extension = ".maireview";
    const int maxManifest = 16 * 1024 * 1024;
    const string manifest = "review.json";

    public static ReviewFile Read(string file) => Read(File.OpenRead(file));

    internal static ReviewFile Read(Stream file)
    {
        using var zip = Open(file);
        var entry = zip.GetEntry(manifest) ?? throw new FormatException(Ui.Tr("审阅清单丢失"));
        var json = PackageArchive.Read(entry, maxManifest);
        var result = JsonSerializer.Deserialize(json, ArchiveJson.Strict.ReviewFile);
        if (result is not { Version: 1, Data: not null }) throw new FormatException(Ui.Tr("无法打开此版本的审阅文件"));
        result.Music?.Validate();
        if (result.Music is { Included: true } music)
        {
            if (zip.Entries.Count != 2 || zip.GetEntry("music" + music.Extension)?.Length != music.Bytes)
                throw new FormatException(Ui.Tr("审阅文件的音轨长度不符"));
        }
        else if (zip.Entries.Count != 1) throw new FormatException(Ui.Tr("审阅包包含未声明的文件"));
        result.Data.Validate();
        return result;
    }

    static ZipArchive Open(Stream stream) =>
        PackageArchive.Open(stream, MediaInfo.MaxBytes(MediaSlot.Music) + maxManifest + 65536, 2);

    internal static byte[] WithoutMusic(ReviewData data)
    {
        data.Validate();
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, true))
            new ReviewFile(1, data, null).WriteManifest(archive);
        return output.ToArray();
    }

    void WriteManifest(ZipArchive archive)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(this, ArchiveJson.Strict.ReviewFile);
        if (bytes.Length > maxManifest) throw new FormatException(Ui.Tr("审阅文件过大，请减少批注"));
        using var entry = archive.CreateEntry(manifest, CompressionLevel.Fastest).Open();
        entry.Write(bytes);
    }

    public static ReviewFile Write(string path, ReviewData data, string? music, bool include, ReviewMusic? reference = null)
    {
        if (!path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
            throw new FormatException(Ui.Tr("请选择 .maireview 审阅文件"));
        data.Validate();
        if (string.IsNullOrEmpty(music) && include) throw new FormatException(Ui.Tr("没有可附带的音轨"));
        ReviewMusic? audio = reference == null ? null : reference with { Included = false };
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            ReviewFile result;
            using (var archive = ZipFile.Open(temporary, ZipArchiveMode.Create))
            {
                if (!string.IsNullOrEmpty(music))
                {
                    using var input = File.OpenRead(music);
                    if (input.Length > MediaInfo.MaxBytes(MediaSlot.Music)) throw new FormatException(Ui.Tr("音乐超过 256 MiB"));
                    var hash = Convert.ToHexString(SHA256.HashData(input));
                    audio = new(hash, Path.GetExtension(music).ToLowerInvariant(), input.Length, include);
                    audio.Validate();
                    if (include)
                    {
                        MediaInfo.VerifyAudio(input, audio.Extension);
                        using var song = archive.CreateEntry("music" + audio.Extension, CompressionLevel.NoCompression).Open();
                        input.CopyTo(song);
                    }
                }
                audio?.Validate();
                result = new(1, data, audio);
                result.WriteManifest(archive);
            }
            PackageArchive.Finish(temporary, path);
            return result;
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    public string LoadMusic(string file, string cache)
    {
        if (Music is not { Included: true } song) throw new FormatException(Ui.Tr("文件中没有音乐"));
        song.Validate();
        string folder = Path.GetFullPath(cache);
        if (Directory.CreateDirectory(folder).Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException(Ui.Tr("审阅缓存不能使用目录链接"));
        string path = Path.Combine(folder, song.Hash + song.Extension);
        if (new FileInfo(path).LinkTarget != null) throw new IOException(Ui.Tr("拒绝访问缓存链接"));
        if (song.Matches(path)) return path;
        string temporary = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".part");
        try
        {
            using var zip = Open(File.OpenRead(file));
            var entry = zip.GetEntry("music" + song.Extension);
            if (entry == null || entry.Length != song.Bytes) throw new FormatException(Ui.Tr("审阅文件已更改"));
            using (var input = entry.Open())
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                var buffer = new byte[65536];
                int read;
                while ((read = input.Read(buffer)) != 0)
                {
                    if (output.Length + read > song.Bytes) throw new FormatException(Ui.Tr("音乐内容过长"));
                    output.Write(buffer, 0, read);
                }
                MediaInfo.VerifyAudio(output, song.Extension);
                if (output.Length != song.Bytes || Convert.ToHexString(SHA256.HashData(output)) != song.Hash)
                    throw new FormatException(Ui.Tr("音轨校验失败"));
            }
            File.Move(temporary, path, true);
            return path;
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
