using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MaiEditor.Collaboration;

public sealed record PackageItem(string Name, long Bytes, string Sha256);

public sealed record PackagePreview(string Title, int Level, double Position, int? Comments, PackageItem[] Items, string Digest)
{
    public bool HasMedia => Items.Any(i => i.Name is not (ChartPackage.ChartName or ChartPackage.ReviewName));
}

public sealed record ImportedChart(string File, string? Music, int Level, double Position, ReviewData? Review);

// 清单只记录包内的标准文件名，绝不序列化来源路径、聊天、成员或恢复日志。
public sealed record ChartPackage(string Text, int Level, double Position, ReviewData? Review = null,
    string? Music = null, string? Background = null, string? Video = null)
{
    public const string Extension = ".maiz";
    public const string ChartName = "maidata.txt";
    public const string ReviewName = "review.maireview";
    const string manifestName = "manifest.json";
    const int mib = 1024 * 1024;
    const int maxReview = 17 * mib;
    static readonly UTF8Encoding utf8 = new(false, true);
    internal sealed record Manifest(int Version, int Level, double Position, PackageItem[] Items);

    static long Limit(string name) => name switch
    {
        ChartName => mib,
        ReviewName => maxReview,
        "track.ogg" or "track.mp3" or "track.wav" or "track.flac" => MediaInfo.MaxBytes(MediaSlot.Music),
        "bg.png" or "bg.jpg" or "bg.jpeg" => MediaInfo.MaxBytes(MediaSlot.Background),
        "pv.mp4" or "pv.m4v" or "pv.mov" or "pv.avi" or "pv.webm" or "pv.mkv" => MediaInfo.MaxBytes(MediaSlot.Video),
        _ => throw new FormatException("谱面包中有不支持的文件")
    };

    static void CheckPosition(int level, double position)
    {
        if (level is < 1 or > 7 || !double.IsFinite(position) || Math.Abs(position) > 86400000)
            throw new FormatException("谱面包中的难度或播放位置无效");
    }

    static void CheckReview(string text, int level, double position, ReviewData review)
    {
        if (text != review.After || level != review.Level || position != review.Position)
            throw new FormatException("审阅记录与谱面包的新版、难度或位置不一致");
    }

    static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    static string Copy(Stream input, Stream output, long bytes, CancellationToken token, Action<int> advance)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[128 * 1024];
        while (bytes > 0)
        {
            token.ThrowIfCancellationRequested();
            int count = input.Read(buffer, 0, (int)Math.Min(bytes, buffer.Length));
            if (count == 0) throw new FormatException("包内文件不完整");
            output.Write(buffer, 0, count);
            hash.AppendData(buffer, 0, count);
            bytes -= count;
            advance(count);
        }
        if (input.ReadByte() != -1) throw new FormatException("包内文件超出声明长度");
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    public void Write(string file, CancellationToken token = default, Action<double>? progress = null)
    {
        if (!file.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
            throw new FormatException("请选择 .maiz 谱面包文件");
        token.ThrowIfCancellationRequested();
        CheckPosition(Level, Position);
        if (Review != null) CheckReview(Text, Level, Position, Review);
        string exported = Text;
        if (Text.Contains("{#", StringComparison.Ordinal))
        {
            ReviewData.ValidateChart(Text);
            string candidate = new Document(Text).ExportText();
            if (candidate != Text)
            {
                // 细分展开后若超出谱面包对格数或时长的限制，仍可分享已校验的原谱。
                try
                {
                    ReviewData.ValidateChart(candidate);
                    exported = candidate;
                }
                catch (FormatException) { exported = Text; }
            }
        }
        else if (Review == null) ReviewData.ValidateChart(Text);
        byte[] chart = utf8.GetBytes(exported);
        byte[]? review = Review == null ? null : ReviewFile.WithoutMusic(Review with { After = exported });
        var assets = new List<(string Name, string Source, long Bytes)>();
        void Include(string key, string? source)
        {
            if (string.IsNullOrEmpty(source)) return;
            var input = new FileInfo(source);
            var name = key + input.Extension.ToLowerInvariant();
            if (!input.Exists || input.Length < 12 || input.Length > Limit(name))
                throw new FormatException("所选素材不可读或大小超限，请重新选择");
            assets.Add((name, source, input.Length));
        }
        Include("track", Music);
        Include("bg", Background);
        Include("pv", Video);
        long total = assets.Sum(a => a.Bytes), done = 0;
        void Advance(int n) => progress?.Invoke((double)(done += n) / total);

        string temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var zip = ZipFile.Open(temporary, ZipArchiveMode.Create))
            {
                var items = new List<PackageItem>();
                void Put(string name, byte[] bytes, CompressionLevel compression)
                {
                    using var output = zip.CreateEntry(name, compression).Open();
                    output.Write(bytes);
                    items.Add(new(name, bytes.Length, Hash(bytes)));
                }
                Put(ChartName, chart, CompressionLevel.Optimal);
                if (review != null) Put(ReviewName, review, CompressionLevel.NoCompression);
                foreach (var asset in assets)
                {
                    using var input = File.OpenRead(asset.Source);
                    MediaInfo.CheckHeader(input, Path.GetExtension(asset.Name), asset.Bytes);
                    using var output = zip.CreateEntry(asset.Name, CompressionLevel.NoCompression).Open();
                    string digest = Copy(input, output, asset.Bytes, token, Advance);
                    items.Add(new(asset.Name, asset.Bytes, digest));
                }
                var metadata = new Manifest(1, Level, Position, [.. items]);
                using var manifest = zip.CreateEntry(manifestName, CompressionLevel.Fastest).Open();
                JsonSerializer.Serialize(manifest, metadata, ArchiveJson.Strict.Manifest);
            }
            token.ThrowIfCancellationRequested();
            PackageArchive.Finish(temporary, file);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    static ZipArchive Open(string path) => PackageArchive.Open(File.OpenRead(path), 1364L * mib, 6);

    sealed record Contents(PackagePreview Preview, byte[] Chart, byte[]? Sidecar, ReviewData? Review);

    static Contents Read(ZipArchive zip)
    {
        var entry = zip.GetEntry(manifestName) ?? throw new FormatException("缺少谱面包清单");
        var bytes = PackageArchive.Read(entry, 32768);
        var meta = JsonSerializer.Deserialize(bytes, ArchiveJson.Strict.Manifest);
        if (meta is not { Version: 1, Items.Length: >= 1 and <= 5 } || zip.Entries.Count != meta.Items.Length + 1)
            throw new FormatException("谱面包版本或条目数量错误");
        CheckPosition(meta.Level, meta.Position);
        var parts = new HashSet<string>();
        foreach (var i in meta.Items)
        {
            if (i == null || string.IsNullOrEmpty(i.Name) || i.Bytes < 1 || i.Bytes > Limit(i.Name)
                || i.Sha256 is not { Length: 64 } || !i.Sha256.All(char.IsAsciiHexDigit)
                || !parts.Add(Path.GetFileNameWithoutExtension(i.Name)) || zip.GetEntry(i.Name)?.Length != i.Bytes)
                throw new FormatException("谱面包项目缺失、重复或超出大小限制");
        }
        byte[] Verified(string name)
        {
            var item = meta.Items.FirstOrDefault(i => i.Name == name) ?? throw new FormatException("缺少 " + name);
            var data = PackageArchive.Read(zip.GetEntry(name)!, (int)item.Bytes);
            if (Hash(data) != item.Sha256) throw new FormatException(name + " 内容校验失败");
            return data;
        }
        var chart = Verified(ChartName);
        string text = utf8.GetString(chart);
        byte[]? sidecar = null;
        ReviewData? review = null;
        if (parts.Contains("review"))
        {
            sidecar = Verified(ReviewName);
            var record = ReviewFile.Read(new MemoryStream(sidecar, false));
            if (record.Music != null) throw new FormatException("谱面包的审阅记录不能再附带音乐");
            review = record.Data;
            CheckReview(text, meta.Level, meta.Position, review);
        }
        else ReviewData.ValidateChart(text);
        var title = new Document(text).Get("title", "Untitled");
        var preview = new PackagePreview(title, meta.Level, meta.Position, review?.Marks.Length, meta.Items, Hash(bytes));
        return new(preview, chart, sidecar, review);
    }

    public static PackagePreview Inspect(string path)
    {
        using var zip = Open(path);
        return Read(zip).Preview;
    }

    // 重新读取并核对用户见过的清单。所有写入都在独立目录，完成前不替换当前项目。
    public static ImportedChart Import(string path, string root, string expectedDigest, bool withMedia,
        CancellationToken token = default, Action<double>? progress = null)
    {
        token.ThrowIfCancellationRequested();
        using var zip = Open(path);
        var contents = Read(zip);
        var preview = contents.Preview;
        if (preview.Digest != expectedDigest) throw new FormatException("谱面包已变化，请重新打开");
        root = Path.GetFullPath(root);
        if (Directory.CreateDirectory(root).Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("导入位置不能使用目录链接");
        string id = Guid.NewGuid().ToString("N");
        string staging = Path.Combine(root, ".import-" + id);
        string folder = Path.Combine(root, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + id);
        var written = new List<string>();
        string? music = null;
        var assets = preview.Items.Where(i => i.Name is not (ChartName or ReviewName)).ToArray();
        long total = assets.Sum(i => i.Bytes), done = 0;
        void Advance(int n) => progress?.Invoke((double)(done += n) / total);
        if (Directory.CreateDirectory(staging).Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("导入目录无效");
        FileStream Create(string name)
        {
            var local = Path.Combine(staging, name);
            var stream = new FileStream(local, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            written.Add(local);
            return stream;
        }
        try
        {
            using (var file = Create(ChartName)) file.Write(contents.Chart);
            if (contents.Sidecar != null)
                using (var file = Create(ReviewName)) file.Write(contents.Sidecar);

            if (withMedia)
                foreach (var item in assets)
                {
                    using var output = Create(item.Name);
                    using var input = zip.GetEntry(item.Name)!.Open();
                    if (Copy(input, output, item.Bytes, token, Advance) != item.Sha256)
                        throw new FormatException(item.Name + " 素材校验失败");
                    MediaInfo.CheckHeader(output, Path.GetExtension(item.Name), item.Bytes);
                    if (item.Name.StartsWith("track.", StringComparison.Ordinal))
                        music = Path.Combine(folder, item.Name);
                }
            token.ThrowIfCancellationRequested();
            Directory.Move(staging, folder);
            return new(Path.Combine(folder, ChartName), music, preview.Level, preview.Position, contents.Review);
        }
        catch
        {
            foreach (string file in written) File.Delete(file);
            Directory.Delete(staging);
            throw;
        }
    }
}
