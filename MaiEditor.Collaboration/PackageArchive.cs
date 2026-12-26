using System.Buffers.Binary;
using System.IO.Compression;

namespace MaiEditor.Collaboration;

// 仅接受本程序生成的小目录 ZIP。先检查尾记录，再允许框架分配条目对象。
internal static class PackageArchive
{
    public static ZipArchive Open(Stream file, long maxBytes, int maxEntries, int maxDirectoryBytes = 4096)
    {
        try
        {
            var archive = OpenDirectory(file, maxBytes, maxEntries, maxDirectoryBytes, false);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (archive.Entries.Any(e =>
                e.Name.Length == 0 || e.FullName != e.Name || e.FullName.IndexOfAny(['/', '\\', ':', '\0']) >= 0 ||
                !names.Add(e.FullName) || (e.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0 ||
                ((e.ExternalAttributes >> 16) & 0xf000) == 0xa000))
                throw new FormatException(Ui.Tr("压缩包中存在重复名称、路径或链接"));
            return archive;
        }
        catch { file.Dispose(); throw; }
    }

    // .osz 可以带目录和 ZIP 注释。只共用目录的容量检查，.maiz 和审阅包仍只接受无注释的平面目录。
    internal static ZipArchive OpenDirectory(Stream file, long maxBytes, int maxEntries, int maxDirectoryBytes, bool allowComment)
    {
        if (!file.CanSeek || file.Length < 22 || file.Length > maxBytes)
            throw new FormatException(Ui.Tr("压缩包大小无效"));
        int length = allowComment ? (int)Math.Min(file.Length, 22 + ushort.MaxValue) : 22;
        Span<byte> tail = length == 22 ? stackalloc byte[22] : new byte[length];
        file.Position = file.Length - length;
        file.ReadExactly(tail);
        for (int i = length - 22; i >= 0; i--)
        {
            var end = tail[i..];
            if (BinaryPrimitives.ReadUInt32LittleEndian(end) != 0x06054b50 ||
                BinaryPrimitives.ReadUInt16LittleEndian(end[20..]) != end.Length - 22) continue;
            uint count = BinaryPrimitives.ReadUInt16LittleEndian(end[10..]);
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(end[12..]);
            uint start = BinaryPrimitives.ReadUInt32LittleEndian(end[16..]);
            if (BinaryPrimitives.ReadUInt32LittleEndian(end[4..]) != 0 ||
                BinaryPrimitives.ReadUInt16LittleEndian(end[8..]) != count || count < 1 || count > maxEntries ||
                size > maxDirectoryBytes || (long)start + size != file.Length - end.Length)
                break;
            file.Position = 0;
            var archive = new ZipArchive(file, ZipArchiveMode.Read);
            if (archive.Entries.Count == count) return archive;
            archive.Dispose();
            break;
        }
        throw new FormatException(Ui.Tr("压缩包目录错误或格式不受支持"));
    }

    public static byte[] Read(ZipArchiveEntry entry, int maxBytes)
    {
        if (entry.Length < 1 || entry.Length > maxBytes) throw new FormatException(Ui.Tr("包内文件大小异常"));
        using var stream = entry.Open();
        var bytes = new byte[entry.Length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new FormatException(Ui.Tr("包内文件长度异常"));
        return bytes;
    }

    public static void Finish(string temporary, string destination)
    {
        if (File.Exists(destination))
            File.Replace(temporary, destination, destination + "." + DateTime.Now.ToString("yyyyMMddHHmmssfff") + ".bak");
        else
            File.Move(temporary, destination);
    }
}
