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
            if (!file.CanSeek || file.Length < 22 || file.Length > maxBytes)
                throw new FormatException("压缩包大小无效");
            Span<byte> end = stackalloc byte[22];
            file.Position = file.Length - end.Length;
            file.ReadExactly(end);
            uint count = BinaryPrimitives.ReadUInt16LittleEndian(end[10..]);
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(end[12..]);
            uint start = BinaryPrimitives.ReadUInt32LittleEndian(end[16..]);
            if (BinaryPrimitives.ReadUInt32LittleEndian(end) != 0x06054b50 ||
                BinaryPrimitives.ReadUInt32LittleEndian(end[4..]) != 0 ||
                BinaryPrimitives.ReadUInt16LittleEndian(end[8..]) != count || count < 1 || count > maxEntries ||
                size > maxDirectoryBytes || (long)start + size != file.Length - 22 || end[20] != 0 || end[21] != 0)
                throw new FormatException("压缩包目录错误或格式不受支持");
            file.Position = 0;
            var archive = new ZipArchive(file, ZipArchiveMode.Read);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (archive.Entries.Count != count || archive.Entries.Any(e =>
                e.Name.Length == 0 || e.FullName != e.Name || e.FullName.IndexOfAny(['/', '\\', ':', '\0']) >= 0 ||
                !names.Add(e.FullName) || (e.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0 ||
                ((e.ExternalAttributes >> 16) & 0xf000) == 0xa000))
                throw new FormatException("压缩包中存在重复名称、路径或链接");
            return archive;
        }
        catch { file.Dispose(); throw; }
    }

    public static byte[] Read(ZipArchiveEntry entry, int maxBytes)
    {
        if (entry.Length < 1 || entry.Length > maxBytes) throw new FormatException("包内文件大小异常");
        using var stream = entry.Open();
        var bytes = new byte[entry.Length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new FormatException("包内文件长度异常");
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
