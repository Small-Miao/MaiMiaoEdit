// 缓存只使用本地受管目录。可续传的文件在全部校验通过后才发布给编辑器。
using System.Security.Cryptography;
namespace MaiEditor.Collaboration;

public class MediaCache
{
    readonly string folder;
    public MediaCache(string root, Guid room)
    {
        if (room == Guid.Empty) throw new FormatException(Ui.Tr("缺少房间编号"));
        folder = Path.Combine(Path.GetFullPath(root), room.ToString("N"));
        VerifyDirectory();
    }

    void VerifyDirectory()
    {
        var directory = Directory.CreateDirectory(folder);
        if (directory.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
            directory.Parent!.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException(Ui.Tr("协作缓存不能使用链接"));
    }

    string PathFor(MediaInfo asset)
    {
        asset.Validate();
        VerifyDirectory();
        string path = Path.Combine(folder, asset.Hash + asset.Extension);
        foreach (string name in new[] { path, path + ".part" })
            if (new FileInfo(name).LinkTarget != null)
                throw new IOException(Ui.Tr("拒绝写入缓存文件链接"));
        return path;
    }

    public static void Clean(string root, DateTime before)
    {
        var parent = new DirectoryInfo(root);
        if (!parent.Exists || parent.Attributes.HasFlag(FileAttributes.ReparsePoint)) return;
        foreach (var dir in parent.EnumerateDirectories())
        {
            if (!Guid.TryParseExact(dir.Name, "N", out _) || dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
            foreach (var item in dir.EnumerateFiles())
            {
                if (item.LastWriteTimeUtc >= before || item.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                string name = item.Name.EndsWith(".part", StringComparison.Ordinal) ? item.Name[..^5] : item.Name;
                if (Path.GetFileNameWithoutExtension(name) is not { Length: 64 } hash || !hash.All(char.IsAsciiHexDigit) ||
                    Path.GetExtension(name) is not (".mbg" or ".mp3" or ".flac" or ".ogg" or ".wav" or ".mp4" or ".mov" or ".webm" or ".m4v" or ".avi" or ".mkv"))
                    continue;
                try { item.Delete(); } catch (IOException) { }
            }
            try { dir.Delete(); } catch (IOException) { }
        }
    }

    public string? Existing(MediaInfo asset)
    {
        var path = PathFor(asset);
        if (!File.Exists(path)) return null;
        using var stream = File.OpenRead(path);
        if (stream.Length != asset.Bytes || Convert.ToHexString(SHA256.HashData(stream)) != asset.Hash)
            return null;
        asset.VerifyHeader(stream);
        return path;
    }

    public async Task<string> ReceiveAsync(MediaInfo asset, Func<int, CancellationToken, Task<byte[]>> download,
        Action<long>? progress, CancellationToken token)
    {
        if (!asset.Shared) throw new FormatException(Ui.Tr("房主只允许匹配本地素材"));
        string path = PathFor(asset);
        if (Existing(asset) is { } existing) return existing;
        string part = path + ".part";
        await using (var file = new FileStream(part, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 65536, true))
        {
            var root = Path.GetPathRoot(folder);
            if (root != null && new DriveInfo(root).AvailableFreeSpace < asset.Bytes - Math.Min(file.Length, asset.Bytes) + 8L * 1024 * 1024)
                throw new IOException(Ui.Tr("磁盘空间不足，请清理后继续"));
            byte[] buffer = new byte[MediaInfo.ChunkSize];
            for (int index = 0; index < asset.Blocks.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                int size = asset.SizeOf(index);
                long start = (long)index * MediaInfo.ChunkSize;
                if (file.Length >= start + size)
                {
                    file.Position = start;
                    await file.ReadExactlyAsync(buffer.AsMemory(0, size), token);
                    if (Convert.ToHexString(SHA256.HashData(buffer.AsSpan(0, size))) == asset.Blocks[index])
                    {
                        progress?.Invoke(file.Position);
                        continue;
                    }
                }
                for (int attempt = 0; ; attempt++)
                {
                    var bytes = await download(index, token);
                    if (bytes.Length == size && Convert.ToHexString(SHA256.HashData(bytes)) == asset.Blocks[index])
                    {
                        file.Position = start;
                        await file.WriteAsync(bytes, token);
                        progress?.Invoke(file.Position);
                        break;
                    }
                    if (attempt >= 2) throw new IOException(Ui.Tr("分块校验失败，可重试下载"));
                }
            }
            file.SetLength(asset.Bytes);
            await file.FlushAsync(token);
            asset.VerifyHeader(file);
            if (Convert.ToHexString(await SHA256.HashDataAsync(file, token)) != asset.Hash)
                throw new IOException(Ui.Tr("素材校验失败"));
        }
        token.ThrowIfCancellationRequested();
        File.Move(part, path, true);
        return path;
    }
}
