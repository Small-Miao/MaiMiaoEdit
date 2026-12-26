using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using MaiEditor.Collaboration;

namespace MaiEditor;

// 在浏览器的内存文件系统中复用桌面端的完整校验与归档流程。
// 每次交接使用单独目录。JS 只持有不透明编号和素材类别，不能传入任意路径。
public static partial class WebEditor
{
    sealed class Transfer : IDisposable
    {
        public readonly DirectoryInfo Root = Directory.CreateTempSubdirectory("MaiEditor-");
        public PackagePreview? Preview;
        public OszArchive? Source;
        public ChartSyntaxException? Problem;
        public readonly Dictionary<string, string> Files = [];
        public readonly Dictionary<string, PackageAsset> Alpha = [];
        public long AlphaBytes;
        public string PathFor(string name) => Path.Combine(Root.FullName, name);
        public void Dispose()
        {
            Source?.Dispose();
            Root.Delete(true);
        }
    }
    static readonly Dictionary<int, Transfer> transfers = [];
    static int nextTransfer;

    [JSExport]
    public static int BeginTransfer()
    {
        var id = ++nextTransfer;
        transfers.Add(id, new Transfer());
        return id;
    }

    [JSExport]
    public static void EndTransfer(int id)
    {
        if (transfers.Remove(id, out var transfer)) transfer.Dispose();
    }

    [JSExport]
    public static string RegisterAlpha(int id, string name)
    {
        var transfer = transfers[id];
        var path = AlphaPackage.Normalize(name) ?? throw new FormatException(Ui.Tr("Alpha 素材路径无效"));
        if (transfer.Alpha.Count >= AlphaPackage.MaxFiles ||
            transfer.Alpha.Values.Any(x => x.RelativePath.Equals(path, StringComparison.OrdinalIgnoreCase)))
            throw new FormatException(Ui.Tr("Alpha 素材过多或存在重名"));
        string slot = "alpha" + transfer.Alpha.Count;
        transfer.Alpha.Add(slot, new(path, transfer.PathFor(slot + Path.GetExtension(path).ToLowerInvariant())));
        return slot;
    }

    [JSExport]
    public static void Append(int id, string slot, string extension, byte[] bytes)
    {
        var transfer = transfers[id];
        if (bytes.Length is 0 or > 1048576) throw new FormatException(Ui.Tr("文件分块大小无效"));
        transfer.Alpha.TryGetValue(slot, out var asset);
        long max = slot switch
        {
            "archive" when extension == ".maiz" => ChartPackage.MaxArchiveBytes,
            "osz" when extension == ".osz" && transfer.Source == null => OszArchive.MaxBytes,
            "archive" when extension == ReviewFile.Extension && !Studio.PackageOnly => ChartPackage.MaxArchiveBytes,
            "music" when extension is ".wav" or ".flac" or ".mp3" or ".ogg" => MediaInfo.MaxBytes(MediaSlot.Music),
            "background" when extension is ".jpg" or ".jpeg" or ".png" => MediaInfo.MaxBytes(MediaSlot.Background),
            "video" when extension is ".mp4" or ".webm" or ".avi" or ".m4v" or ".mkv" or ".mov" => MediaInfo.MaxBytes(MediaSlot.Video),
            _ when asset != null && extension == Path.GetExtension(asset.Source) => AlphaPackage.Limit(extension),
            _ => throw new FormatException(Ui.Tr("曲包不支持此文件类型 ") + extension)
        };
        if (asset != null && transfer.AlphaBytes + bytes.Length > AlphaPackage.MaxBytes)
            throw new FormatException(Ui.Tr("Alpha 素材合计超过 768 MiB"));
        string path = asset?.Source ?? transfer.PathFor(slot + extension);
        if (transfer.Files.TryGetValue(slot, out var old) && old != path)
            throw new FormatException(Ui.Tr("同一素材不能混合不同格式"));
        using var output = new FileStream(path, FileMode.Append, FileAccess.Write);
        if (output.Length + bytes.Length > max) throw new FormatException(Ui.Tr("文件过大"));
        output.Write(bytes);
        if (asset != null) transfer.AlphaBytes += bytes.Length;
        transfer.Files[slot] = path;
    }

    [JSExport]
    public static byte[] Chunk(int id, string slot, int offset)
    {
        using var input = File.OpenRead(transfers[id].Files[slot]);
        input.Position = offset;
        var chunk = new byte[Math.Min(1024 * 1024, input.Length - offset)];
        input.ReadExactly(chunk);
        return chunk;
    }

    // 选择时即校验容器，避免浏览器能播放、保存 .maiz 时才发现扩展名错误。
    [JSExport]
    public static void CheckVideoHeader(string extension, byte[] bytes)
    {
        if (bytes.Length != 12) throw new FormatException(Ui.Tr("视频文件头不完整"));
        using var input = new MemoryStream(bytes, false);
        MediaInfo.CheckHeader(input, extension, bytes.Length);
    }

    [JSExport]
    public static double MovieAudioDelay(byte[] movie, double decodedSeconds)
    {
        using var input = new MemoryStream(movie, false);
        return MovieTiming.AudioDelay(input, decodedSeconds);
    }

    [JSExport]
    public static string OszChoices(int id)
    {
        var transfer = transfers[id];
        transfer.Source ??= OszArchive.Open(transfer.Files["osz"]);
        return JsonSerializer.Serialize(transfer.Source.Options, WebJson.Default.OszOptionArray);
    }

    [JSExport]
    public static string CreateFromOsz(int id, int index)
    {
        var transfer = transfers[id];
        var source = transfer.Source ?? throw new FormatException(Ui.Tr("请先读取 .osz 难度"));
        using var project = source.Create(transfer.Root.FullName, index);
        transfer.Files["music"] = project.Music;
        if (project.Background != null) transfer.Files["background"] = project.Background;
        var media = transfer.Files.Where(x => x.Key is "music" or "background").ToDictionary(x => x.Key,
            x => new BrowserFile(Path.GetFileName(x.Value), new FileInfo(x.Value).Length));
        project.Keep();
        return JsonSerializer.Serialize(new PackageResult(File.ReadAllText(project.Chart), 5, 0, null, null, media, null),
            WebJson.Default.PackageResult);
    }

    [JSExport]
    public static string Inspect(int id)
    {
        var transfer = transfers[id];
        transfer.Preview = ChartPackage.Inspect(transfer.Files["archive"]);
        return JsonSerializer.Serialize(transfer.Preview, WebJson.Default.PackagePreview);
    }

    [JSExport]
    public static string Unpack(int id, string digest, bool includeMedia)
    {
        var transfer = transfers[id];
        var files = transfer.Files;
        string archive = files["archive"];
        string text;
        ReviewData? review;
        ReviewMusic? reference = null;
        int level;
        double position;
        if (archive.EndsWith(ReviewFile.Extension, StringComparison.Ordinal))
        {
            if (Studio.PackageOnly) throw new FormatException(Ui.Tr("Toy 仅支持打开 .maiz 谱面包"));
            var record = ReviewFile.Read(archive);
            reference = record.Music;
            review = record.Data;
            text = review.After;
            level = review.Level;
            position = review.Position;
            if (includeMedia && reference is { Included: true })
                files["music"] = record.LoadMusic(archive, transfer.PathFor("audio"));
        }
        else
        {
            var song = ChartPackage.Import(archive, transfer.PathFor("projects"), digest, includeMedia, inspected: transfer.Preview);
            text = File.ReadAllText(song.File);
            level = song.Level;
            position = song.Position;
            review = song.Review;
            if (song.Music != null) files["music"] = song.Music;
            if (song.Background != null) files["background"] = song.Background;
            if (song.Video != null) files["video"] = song.Video;
            foreach (var asset in song.Alpha)
                files["alpha/" + asset.RelativePath] = asset.Source;
        }
        var media = files.Where(x => x.Key != "archive").ToDictionary(x => x.Key,
            x => new BrowserFile(Path.GetFileName(x.Value), new FileInfo(x.Value).Length));
        var validated = transfer.Preview?.Validation;
        if (validated?.Text == text && validated.Selected != null && transfer.Preview?.Level == level)
            Studio.StageImport(level, validated);
        return JsonSerializer.Serialize(new PackageResult(text, level, position, review, reference, media,
            validated?.Text == text ? validated.References : null), WebJson.Default.PackageResult);
    }

    [JSExport]
    public static bool OfferPackRepair(int id, int project, string text) =>
        transfers[id].Problem is { } issue && Studio.OfferRepair(project, text, issue);

    [JSExport]
    public static int Pack(int id, string text, int level, double position, string reviewJson, string musicJson, bool reviewOnly)
    {
        var transfer = transfers[id];
        var files = transfer.Files;
        var review = reviewJson == "" ? null : JsonSerializer.Deserialize(reviewJson, ArchiveJson.Strict.ReviewData);
        var music = files.GetValueOrDefault("music");
        var output = transfer.PathFor(reviewOnly ? "project.maireview" : "project.maiz");
        if (reviewOnly)
        {
            if (Studio.PackageOnly) throw new FormatException(Ui.Tr("Toy 仅支持导出 .maiz 谱面包"));
            if (review == null) throw new FormatException(Ui.Tr("当前没有审阅记录"));
            var reference = musicJson == "" ? null : JsonSerializer.Deserialize(musicJson, ArchiveJson.Strict.ReviewMusic);
            ReviewFile.Write(output, review, music, music != null, reference);
        }
        else
        {
            try
            {
                new ChartPackage(text, level, position, review, music, files.GetValueOrDefault("background"),
                    files.GetValueOrDefault("video"), [.. transfer.Alpha.Values])
                    { ImportedSource = Studio.ImportedSource, FallbackMeter = Studio.FallbackMeter }.Write(output);
            }
            catch (ChartSyntaxException error)
            {
                transfer.Problem = error;
                throw;
            }
        }
        files["archive"] = output;
        return checked((int)new FileInfo(output).Length);
    }
}
