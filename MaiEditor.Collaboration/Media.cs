// 已选媒体的只读快照和有界分块。传输层永远不接受来自远端的文件路径。
using System.Buffers.Binary;
using System.Security.Cryptography;
namespace MaiEditor.Collaboration;

public enum MediaSlot { Music, Background, Video }
public record LocalMedia(MediaSlot Slot, string FileName, bool Shared = true, double Duration = 0);
public record MediaInfo(Guid Id, MediaSlot Slot, string Extension, long Bytes, string Hash,
    string[] Blocks, bool Shared, double Duration, string OriginalHash)
{
    public const int ChunkSize = 1024 * 1024;
    public int SizeOf(int index) => index < 0 || index >= Blocks.Length ? throw new FormatException(Ui.Tr("无效分块"))
        : (int)Math.Min(ChunkSize, Bytes - (long)index * ChunkSize);

    public static long MaxBytes(MediaSlot slot) => slot switch
    {
        MediaSlot.Music => 256L * ChunkSize, MediaSlot.Background => 65L * ChunkSize,
        MediaSlot.Video => 1024L * ChunkSize, _ => throw new FormatException(Ui.Tr("未知素材类型"))
    };

    public void Validate()
    {
        static bool Hex(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
        if (Id == default || !Hex(Hash) || !Hex(OriginalHash) || Bytes < 12 || Bytes > MaxBytes(Slot) ||
            Slot != MediaSlot.Background && OriginalHash != Hash ||
            Blocks == null || Blocks.Length != (Bytes + ChunkSize - 1) / ChunkSize || Blocks.Any(h => !Hex(h)) ||
            !double.IsFinite(Duration) || Duration < 0 || Duration > 86400000 || !(Slot switch
            {
                MediaSlot.Music => Extension is ".mp3" or ".flac" or ".wav" or ".ogg",
                MediaSlot.Background => Extension == ".mbg",
                MediaSlot.Video => Extension is ".mp4" or ".m4v" or ".mov" or ".webm" or ".mkv" or ".avi",
                _ => false
            }))
            throw new FormatException(Ui.Tr("无效的素材清单"));
    }

    public void VerifyHeader(Stream stream)
    {
        Validate();
        CheckHeader(stream, Extension, Bytes);
    }

    internal static void VerifyAudio(Stream stream, string extension)
    {
        if (extension is not (".wav" or ".mp3" or ".flac" or ".ogg") || stream.Length < 12 || stream.Length > MaxBytes(MediaSlot.Music))
            throw new FormatException(Ui.Tr("音轨格式或长度无效"));
        CheckHeader(stream, extension, stream.Length);
    }

    static string? ImageType(ReadOnlySpan<byte> data) =>
        BinaryPrimitives.ReadUInt64BigEndian(data) == 0x89504e470d0a1a0aUL ? ".png" :
        data[0] == 0xff && data[1] == 0xd8 && data[2] == 0xff ? ".jpg" : null;

    internal static string BackgroundExtension(string path)
    {
        using var stream = File.OpenRead(path);
        Span<byte> data = stackalloc byte[12];
        stream.ReadExactly(data);
        return ImageType(data) ?? throw new FormatException(Ui.Tr("背景图片的内容不是 PNG 或 JPEG"));
    }

    internal static void CheckHeader(Stream stream, string extension, long size)
    {
        stream.Position = 0;
        Span<byte> data = stackalloc byte[12];
        stream.ReadExactly(data);
        bool valid = extension switch
        {
            ".wav" => data.StartsWith("RIFF"u8) && data[8..].SequenceEqual("WAVE"u8),
            ".avi" => data.StartsWith("RIFF"u8) && data[8..].SequenceEqual("AVI "u8),
            ".ogg" => data.StartsWith("OggS"u8),
            ".flac" => data.StartsWith("fLaC"u8),
            ".mp3" => Mp3(stream, data),
            ".mp4" or ".m4v" or ".mov" => data[4..8].SequenceEqual("ftyp"u8) || data[4..8].SequenceEqual("moov"u8),
            ".mkv" or ".webm" => BinaryPrimitives.ReadUInt32BigEndian(data) == 0x1a45dfa3,
            ".png" => ImageType(data) == ".png",
            ".jpg" or ".jpeg" => ImageType(data) == ".jpg",
            ".mbg" => MediaPixels.Dimensions(data, size).Width > 0,
            _ => false
        };
        if (!valid || stream.Length != size) throw new FormatException(Ui.Tr("文件头或长度与声明不符"));
        stream.Position = 0;
    }

    static bool Mp3(Stream stream, Span<byte> data)
    {
        if (data.StartsWith("ID3"u8))
        {
            int skip = 0;
            foreach (byte b in data[6..10])
            {
                if (b > 127) return false;
                skip = (skip << 7) | b;
            }
            stream.Position = skip + 10 + ((data[5] & 16) != 0 ? 10 : 0);
            if (stream.Length - stream.Position < 4) return false;
            stream.ReadExactly(data[..4]);
        }
        return data[0] == 255 && (data[1] & 0xe0) == 0xe0 && (data[1] & 6) != 0 && (data[2] & 12) != 12;
    }

    public static string Fingerprint(string file)
    {
        using var stream = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    public bool Matches(string file)
    {
        var info = new FileInfo(file);
        return info.Exists && !info.Attributes.HasFlag(FileAttributes.ReparsePoint) && info.Length <= MaxBytes(Slot)
            && (info.Length == Bytes || Slot == MediaSlot.Background) && Fingerprint(file) == OriginalHash;
    }
}

// BG 由房主按本机方式读为有界像素，接收端不把远程图片送入通用图片解码器。
public static class MediaPixels
{
    public static (int Width, int Height) Dimensions(ReadOnlySpan<byte> header, long size)
    {
        if (header.Length < 12 || !header.StartsWith("MBG1"u8))
            throw new FormatException(Ui.Tr("无效背景"));
        int w = BinaryPrimitives.ReadInt32LittleEndian(header[4..]);
        int h = BinaryPrimitives.ReadInt32LittleEndian(header[8..]);
        if (w is < 1 or > 4096 || h is < 1 or > 4096 || (long)w * h * 4 + 12 != size)
            throw new FormatException(Ui.Tr("背景尺寸或长度错误"));
        return (w, h);
    }

    public static void Write(Stream stream, int width, int height, byte[] rgba)
    {
        Span<byte> header = stackalloc byte[12];
        "MBG1"u8.CopyTo(header);
        BinaryPrimitives.WriteInt32LittleEndian(header[4..], width);
        BinaryPrimitives.WriteInt32LittleEndian(header[8..], height);
        Dimensions(header, rgba.LongLength + 12);
        stream.Write(header);
        stream.Write(rgba);
    }
}

public sealed class MediaBundle : IDisposable
{
    readonly Dictionary<Guid, string> files = [];
    readonly DirectoryInfo root = Directory.CreateTempSubdirectory("MaiEditor-Room-");
    public MediaInfo[] Items { get; private set; } = [];
    public static MediaBundle Prepare(IEnumerable<LocalMedia> selected,
        Action<string, Stream>? makePixels = null, CancellationToken token = default)
    {
        var bundle = new MediaBundle();
        try
        {
            var list = new List<MediaInfo>();
            foreach (var input in selected)
            {
                token.ThrowIfCancellationRequested();
                if (list.Any(a => a.Slot == input.Slot)) throw new FormatException(Ui.Tr("不能重复选择同类素材"));
                list.Add(bundle.Copy(input, makePixels, token));
            }
            bundle.Items = list.ToArray();
            return bundle;
        }
        catch { bundle.Dispose(); throw; }
    }

    MediaInfo Copy(LocalMedia media, Action<string, Stream>? makePixels, CancellationToken token)
    {
        var info = new FileInfo(media.FileName);
        if (!info.Exists || info.Attributes.HasFlag(FileAttributes.ReparsePoint) || info.Length < 12 ||
            info.Length > MediaInfo.MaxBytes(media.Slot)) throw new FormatException(Ui.Tr("素材不存在、是链接或尺寸超限"));
        string ext = info.Extension.ToLowerInvariant();
        Guid id = Guid.NewGuid();
        string target = Path.Combine(root.FullName, id.ToString("N"));
        files[id] = target;
        using var source = info.OpenRead();
        using var file = new FileStream(target, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        bool image = media.Slot == MediaSlot.Background;
        if (image)
        {
            if (ext is not (".png" or ".jpg" or ".jpeg") || makePixels == null)
                throw new FormatException(Ui.Tr("仅支持 JPG 与 PNG 背景"));
            makePixels(media.FileName, file);
            ext = ".mbg";
        }
        else if (media.Shared) source.CopyTo(file);
        var read = !image && !media.Shared ? source : file;
        if (read.Length > MediaInfo.MaxBytes(media.Slot)) throw new FormatException(Ui.Tr("素材过大"));
        read.Position = 0;
        byte[] chunk = new byte[MediaInfo.ChunkSize];
        var blocks = new List<string>();
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        while (read.Position < read.Length)
        {
            token.ThrowIfCancellationRequested();
            var block = chunk.AsSpan(0, (int)Math.Min(chunk.Length, read.Length - read.Position));
            read.ReadExactly(block);
            sha.AppendData(block);
            blocks.Add(Convert.ToHexString(SHA256.HashData(block)));
        }
        string hash = Convert.ToHexString(sha.GetHashAndReset());
        var asset = new MediaInfo(id, media.Slot, ext, read.Length, hash, blocks.ToArray(), media.Shared, media.Duration,
            image ? Convert.ToHexString(SHA256.HashData(source)) : hash);
        asset.VerifyHeader(read);
        return asset;
    }

    public byte[] Chunk(Guid id, int index)
    {
        var asset = Items.FirstOrDefault(i => i.Id == id && i.Shared) ?? throw new FormatException(Ui.Tr("素材未授权"));
        byte[] data = new byte[asset.SizeOf(index)];
        using var file = new FileStream(files[id], FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        file.Position = (long)index * MediaInfo.ChunkSize;
        file.ReadExactly(data);
        return data;
    }

    public void Dispose()
    {
        foreach (string path in files.Values)
            try { File.Delete(path); } catch (IOException) { }
        try { root.Delete(); } catch (IOException) { }
    }
}
