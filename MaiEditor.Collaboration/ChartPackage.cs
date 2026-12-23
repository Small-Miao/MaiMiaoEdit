using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MaiEditor.Collaboration;

public sealed record PackageItem(string Name, long Bytes, string Sha256, string? RelativePath = null);

public sealed record PackagePreview(string Title, int Level, double Position, int? Comments, PackageItem[] Items, string Digest)
{
    internal PackageChart? Validation { get; init; }
    public bool HasMedia => Items.Any(i => i.Name is not (ChartPackage.ChartName or ChartPackage.ReviewName or CompanionStore.FileName));
}

public sealed record ImportedChart(string File, string? Music, int Level, double Position, ReviewData? Review)
{
    public string? Background { get; init; }
    public string? Video { get; init; }
    public PackageAsset[] Alpha { get; init; } = [];
}

// 版本 1 仅含标准文件。版本 2 把 Alpha 的相对路径放在清单里，ZIP 内仍然只有平面文件名。
public sealed record ChartPackage(string Text, int Level, double Position, ReviewData? Review = null,
    string? Music = null, string? Background = null, string? Video = null, IReadOnlyList<PackageAsset>? Alpha = null)
{
    public const string Extension = ".maiz";
    // 版本 3 仅用于携带工程源码。普通玩家包沿用版本 1/2。
    public string? Companion { get; init; }
    public bool CompiledProject { get; init; }
    public const string ChartName = "maidata.txt";
    public const string ReviewName = "review.maireview";
    const string manifestName = "manifest.json";
    const int mib = 1024 * 1024;
    const int maxReview = 17 * mib;
    internal PackageChart? ImportedSource { get; init; }
    public const int MaxChartBytes = 8 * mib;
    const int maxManifest = 2 * mib;
    public const long MaxArchiveBytes = 1364L * mib;
    static readonly UTF8Encoding utf8 = new(false, true);
    internal sealed record Manifest(int Version, int Level, double Position, PackageItem[] Items);

    static long Limit(string name) => name switch
    {
        ChartName => MaxChartBytes,
        ReviewName => maxReview,
        CompanionStore.FileName => CompanionStore.MaxBytes,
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
        var validated = Companion == null && !CompiledProject ? PackageChart.Prepare(Text, ImportedSource) : PackageChart.Check(Text);
        if (Companion != null)
        {
            var project = CompanionStore.Decode(Companion);
            var document = new Document(Text);
            if (project.Difficulties.Any(pair => CompanionStore.Digest(document.Get("inote_" + pair.Key)) != pair.Value.CompiledSha256))
                throw new FormatException("伴随工程与导出谱面不匹配，请重新编译");
        }
        byte[]? companion = Companion == null ? null : utf8.GetBytes(Companion);
        string exported = validated.Text;
        byte[] chart = utf8.GetBytes(exported);
        byte[]? review = Review == null ? null : ReviewFile.WithoutMusic(Review with { After = exported });
        var assets = new List<(string Name, string Source, long Bytes, string? RelativePath)>();
        void Include(string key, string? source)
        {
            if (string.IsNullOrEmpty(source)) return;
            var input = new FileInfo(source);
            var name = key + input.Extension.ToLowerInvariant();
            if (!input.Exists || input.Length < 12 || input.Length > Limit(name))
                throw new FormatException("所选素材不可读或大小超限，请重新选择");
            if (key == "bg")
            {
                // 有些曲包把 PNG 命名为 bg.jpg。只修正包内主背景名，不改变字节和原文件。
                string type = MediaInfo.BackgroundExtension(source);
                if (type == ".png" || name == "bg.png") name = key + type;
            }
            assets.Add((name, source, input.Length, null));
        }
        Include("track", Music);
        Include("bg", Background);
        Include("pv", Video);
        int alphaCount = 0;
        if (Alpha is { Count: > 0 })
        {
            if (Alpha.Count > AlphaPackage.MaxFiles) throw new FormatException("Alpha 素材数量超过 256 个");
            var references = AlphaPackage.Paths(validated.References);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long bytes = 0;
            foreach (var asset in Alpha)
            {
                token.ThrowIfCancellationRequested();
                var path = AlphaPackage.Normalize(asset.RelativePath);
                if (path == null || !references.Contains(path) || !names.Add(path))
                    throw new FormatException("Alpha 素材未被谱面引用、重名或路径无效");
                if (asset.SourceRoot != null && AlphaAssets.Resolve(asset.SourceRoot, path, Path.GetExtension(path)) != asset.Source)
                    throw new FormatException("Alpha 素材位置已变更，请重新确认清单");
                var input = new FileInfo(asset.Source);
                if (!input.Exists || input.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
                    input.Length < 12 || input.Length > AlphaPackage.Limit(Path.GetExtension(path)))
                    throw new FormatException("Alpha 素材不可读或大小超限：" + path);
                bytes += input.Length;
                if (bytes > AlphaPackage.MaxBytes) throw new FormatException("Alpha 素材合计超过 768 MiB");

                // 同一个文件既是主素材又被事件引用时只写一次，不允许用另一份同名文件覆盖它。
                var shared = assets.FindIndex(a => a.RelativePath == null && a.Name.Equals(path, StringComparison.OrdinalIgnoreCase));
                if (shared >= 0)
                {
                    var main = assets[shared];
                    if (main.Source != input.FullName && (main.Bytes != input.Length ||
                        MediaInfo.Fingerprint(main.Source) != MediaInfo.Fingerprint(input.FullName)))
                        throw new FormatException("Alpha 素材与主素材同名，请修改其中一项的路径：" + path);
                    continue;
                }
                assets.Add((AlphaPackage.Entry(alphaCount++, path), input.FullName, input.Length, path));
            }
            CheckDestinations(assets.Select(a => a.RelativePath ?? a.Name).Append(ChartName).Append(ReviewName));
        }
        long total = assets.Sum(a => a.Bytes), done = 0;
        if (total + chart.Length + (review?.Length ?? 0) + (companion?.Length ?? 0) > MaxArchiveBytes)
            throw new FormatException("谱面包合计超过 1364 MiB，请减少素材");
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
                if (companion != null) Put(CompanionStore.FileName, companion, CompressionLevel.Optimal);
                if (review != null) Put(ReviewName, review, CompressionLevel.NoCompression);
                foreach (var asset in assets)
                {
                    using var input = File.OpenRead(asset.Source);
                    try { AlphaPackage.CheckHeader(input, Path.GetExtension(asset.Name), asset.Bytes); }
                    catch (FormatException e) { throw new FormatException($"{asset.RelativePath ?? asset.Name} 的{e.Message}", e); }
                    using var output = zip.CreateEntry(asset.Name, CompressionLevel.NoCompression).Open();
                    string digest = Copy(input, output, asset.Bytes, token, Advance);
                    items.Add(new(asset.Name, asset.Bytes, digest, asset.RelativePath));
                }
                var metadata = new Manifest(companion != null ? 3 : alphaCount > 0 ? 2 : 1, Level, Position, [.. items]);
                using var manifest = zip.CreateEntry(manifestName, CompressionLevel.Fastest).Open();
                JsonSerializer.Serialize(manifest, metadata, ArchiveJson.Strict.Manifest);
            }
            token.ThrowIfCancellationRequested();
            if (new FileInfo(temporary).Length > MaxArchiveBytes)
                throw new FormatException("谱面包合计超过 1364 MiB，请减少素材");
            PackageArchive.Finish(temporary, file);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    static ZipArchive Open(string path) =>
        PackageArchive.Open(File.OpenRead(path), MaxArchiveBytes, 7 + AlphaPackage.MaxFiles, 64 * 1024);

    static void CheckDestinations(IEnumerable<string> paths)
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in paths)
        {
            if (!files.Add(path) || folders.Contains(path)) throw new FormatException("谱面包文件目标重复");
            for (int i = path.IndexOf('/'); i >= 0; i = path.IndexOf('/', i + 1))
            {
                var folder = path[..i];
                if (files.Contains(folder)) throw new FormatException("谱面包内目录与文件重名");
                folders.Add(folder);
            }
        }
    }

    sealed record Contents(PackagePreview Preview, byte[] Chart, byte[]? Sidecar, ReviewData? Review, byte[]? Companion);

    static Contents Read(ZipArchive zip, PackagePreview? inspected = null)
    {
        var entry = zip.GetEntry(manifestName) ?? throw new FormatException("缺少谱面包清单");
        var bytes = PackageArchive.Read(entry, maxManifest);
        var meta = JsonSerializer.Deserialize(bytes, ArchiveJson.Strict.Manifest);
        if (meta is not { Version: 1 or 2 or 3, Items.Length: >= 1 } || zip.Entries.Count != meta.Items.Length + 1 ||
            meta.Version == 1 && (meta.Items.Length > 5 || bytes.Length > 32768))
            throw new FormatException("谱面包版本或条目数量错误");
        CheckPosition(meta.Level, meta.Position);
        var parts = new HashSet<string>();
        int alphaCount = 0;
        long alphaBytes = 0, total = 0;
        foreach (var i in meta.Items)
        {
            if (i == null || string.IsNullOrEmpty(i.Name) || i.Bytes < 1 || i.Bytes > MaxArchiveBytes ||
                i.Sha256 is not { Length: 64 } || !i.Sha256.All(char.IsAsciiHexDigit) ||
                !parts.Add(i.Name == CompanionStore.FileName ? CompanionStore.FileName : Path.GetFileNameWithoutExtension(i.Name)) || zip.GetEntry(i.Name)?.Length != i.Bytes)
                throw new FormatException("谱面包项目缺失、重复或超出大小限制");
            total += i.Bytes;
            if (total > MaxArchiveBytes) throw new FormatException("谱面包解压大小超限");
            if (i.RelativePath is { } path)
            {
                if (meta.Version < 2 || path != AlphaPackage.Normalize(path) || alphaCount >= AlphaPackage.MaxFiles ||
                    i.Name != AlphaPackage.Entry(alphaCount++, path) || i.Bytes < 12 ||
                    i.Bytes > AlphaPackage.Limit(Path.GetExtension(path)) || (alphaBytes += i.Bytes) > AlphaPackage.MaxBytes)
                    throw new FormatException("Alpha 素材名称、路径或大小不正确");
            }
            else if (i.Bytes > Limit(i.Name))
                throw new FormatException(i.Name == ChartName ? "谱面正文超过 8 MiB" : "谱面包项目大小超限");
        }
        if ((meta.Version == 3) != parts.Contains(CompanionStore.FileName)) throw new FormatException("工程包清单与伴随工程不匹配");
        if (meta.Version == 2 && alphaCount == 0) throw new FormatException("扩展谱面包缺少 Alpha 素材");
        CheckDestinations(meta.Items.Select(i => i.RelativePath ?? i.Name));
        byte[] Verified(string name)
        {
            var item = meta.Items.FirstOrDefault(i => i.Name == name) ?? throw new FormatException("缺少 " + name);
            var data = PackageArchive.Read(zip.GetEntry(name)!, (int)item.Bytes);
            if (Hash(data) != item.Sha256) throw new FormatException(name + " 内容校验失败");
            return data;
        }
        byte[]? companion = meta.Version == 3 ? Verified(CompanionStore.FileName) : null;
        if (companion != null) CompanionStore.Decode(utf8.GetString(companion));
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
        // 仍逐次核验清单和文件摘要。仅在校验后的全文完全相等时复用解析结果。
        var validated = inspected?.Validation;
        if (validated?.Text != text)
            validated = review == null ? PackageChart.Check(text, selectedLevel: OperatingSystem.IsBrowser() ? meta.Level : 0) : null;
        if (alphaCount > 0)
        {
            var references = AlphaPackage.Paths(validated?.References ?? AlphaPackage.References(text));
            if (meta.Items.Any(i => i.RelativePath != null && !references.Contains(i.RelativePath)))
                throw new FormatException("谱面包包含未被谱面引用的 Alpha 素材");
        }
        var title = new Document(text).Get("title", "Untitled");
        var preview = new PackagePreview(title, meta.Level, meta.Position, review?.Marks.Length, meta.Items, Hash(bytes))
            { Validation = validated };
        return new(preview, chart, sidecar, review, companion);
    }

    public static PackagePreview Inspect(string path)
    {
        using var zip = Open(path);
        return Read(zip).Preview;
    }

    // 重新读取并核对用户见过的清单。所有写入都在独立目录，完成前不替换当前项目。
    public static ImportedChart Import(string path, string root, string expectedDigest, bool withMedia,
        CancellationToken token = default, Action<double>? progress = null, PackagePreview? inspected = null)
    {
        token.ThrowIfCancellationRequested();
        using var zip = Open(path);
        var contents = Read(zip, inspected);
        var preview = contents.Preview;
        if (preview.Digest != expectedDigest) throw new FormatException("谱面包已变化，请重新打开");
        root = Path.GetFullPath(root);
        if (Directory.CreateDirectory(root).Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("导入位置不能使用目录链接");
        string id = Guid.NewGuid().ToString("N");
        string staging = Path.Combine(root, ".import-" + id);
        string folder = Path.Combine(root, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + id);
        var written = new List<string>();
        var directories = new HashSet<string>();
        var alpha = new List<PackageAsset>();
        string? music = null, background = null, video = null;
        var assets = preview.Items.Where(i => i.Name is not (ChartName or ReviewName or CompanionStore.FileName)).ToArray();
        long total = assets.Sum(i => i.Bytes), done = 0;
        void Advance(int n) => progress?.Invoke((double)(done += n) / total);
        if (Directory.CreateDirectory(staging).Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("导入目录无效");
        FileStream Create(string name)
        {
            var parent = staging;
            var parts = name.Split('/');
            foreach (var segment in parts.AsSpan(0, parts.Length - 1))
            {
                parent = Path.Combine(parent, segment);
                if (Directory.CreateDirectory(parent).Attributes.HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException("素材目录不能使用链接");
                directories.Add(parent);
            }
            var local = Path.Combine(parent, parts[^1]);
            var stream = new FileStream(local, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            written.Add(local);
            return stream;
        }
        try
        {
            using (var file = Create(ChartName)) file.Write(contents.Chart);
            if (contents.Companion != null)
                using (var file = Create(CompanionStore.FileName)) file.Write(contents.Companion);
            if (contents.Sidecar != null)
                using (var file = Create(ReviewName)) file.Write(contents.Sidecar);

            if (withMedia)
                foreach (var item in assets)
                {
                    token.ThrowIfCancellationRequested();
                    var target = item.RelativePath ?? item.Name;
                    using var output = Create(target);
                    using var input = zip.GetEntry(item.Name)!.Open();
                    if (Copy(input, output, item.Bytes, token, Advance) != item.Sha256)
                        throw new FormatException(target + " 素材校验失败");
                    AlphaPackage.CheckHeader(output, Path.GetExtension(item.Name), item.Bytes);
                    var final = Path.Combine(folder, target);
                    if (item.RelativePath != null) alpha.Add(new(target, final));
                    else if (item.Name.StartsWith("track.", StringComparison.Ordinal)) music = final;
                    else if (item.Name.StartsWith("bg.", StringComparison.Ordinal)) background = final;
                    else if (item.Name.StartsWith("pv.", StringComparison.Ordinal)) video = final;
                }
            // Windows 索引服务可能在文件关闭后短暂持有句柄。只重试同一目录的原子改名，
            // 子文件尚未允许删除共享时，Directory.Move 也会抛出错误码为 5 的 IOException。
            // 目标已存在、源为链接或用户取消时绝不改为覆盖或逐个复制。
            for (int delay = 16; ; delay *= 2)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    Directory.Move(staging, folder);
                    break;
                }
                catch (Exception e) when (OperatingSystem.IsWindows() && delay <= 256 &&
                    (e is UnauthorizedAccessException || e is IOException && (e.HResult & 0xffff) is 5 or 32) &&
                    !Directory.Exists(folder) && !File.Exists(folder))
                {
                    token.WaitHandle.WaitOne(delay);
                    if (File.GetAttributes(staging).HasFlag(FileAttributes.ReparsePoint))
                        throw new IOException("导入目录无效", e);
                }
            }
            return new(Path.Combine(folder, ChartName), music, preview.Level, preview.Position, contents.Review)
            {
                Background = background, Video = video, Alpha = [.. alpha]
            };
        }
        catch
        {
            foreach (string file in written) File.Delete(file);
            foreach (string directory in directories.OrderByDescending(s => s.Length)) Directory.Delete(directory);
            Directory.Delete(staging);
            throw;
        }
    }
}
