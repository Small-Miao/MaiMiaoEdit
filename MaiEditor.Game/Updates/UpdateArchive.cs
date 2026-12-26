#if !ANDROID
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;

namespace MaiEditor.Updates;

internal static class UpdateArchive
{
    const int maxFiles = 16384;
    const long maxBytes = 2L * 1024 * 1024 * 1024;

    internal static bool ValidCache(UpdateAsset asset, string path)
    {
        if (!File.Exists(path)) return false;
        NoLink(path);
        using var file = File.OpenRead(path);
        return Matches(file, asset);
    }

    static bool Matches(Stream data, UpdateAsset asset) =>
        data.Length == asset.Size && Convert.ToHexString(SHA256.HashData(data)) == asset.Sha256;

    internal static void NoLink(string path)
    {
        try
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException(Ui.Tr("更新路径包含符号链接或重解析点"));
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
    }

    static bool UnsafeSegment(string part)
    {
        if (part.Length == 0 || part.Length > 255 || part.EndsWith('.') || part.EndsWith(' ') ||
            part.IndexOfAny(['\\', ':', '<', '>', '"', '|', '?', '*']) >= 0 || part.Any(char.IsControl) ||
            part.StartsWith(".maieditor-update-", StringComparison.OrdinalIgnoreCase)) return true;
        string stem = part.Split('.')[0].TrimEnd().ToUpperInvariant();
        return stem is "AUX" or "CON" or "PRN" or "NUL" or "CONIN$" or "CONOUT$" ||
            stem.Length == 4 && (stem.StartsWith("LPT", StringComparison.Ordinal) ||
            stem.StartsWith("COM", StringComparison.Ordinal)) && "0123456789¹²³".Contains(stem[3]);
    }

    // 只允许常规文件。压缩包中的目录前缀来自发布任务，不能由包内文件名决定安装位置。
    internal static string Under(string root, string name)
    {
        if (name.Equals("Map", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Map/", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(Ui.Tr("更新包不能写入 Map 谱面目录"));
        if (name.Length > 1024 || name.Split('/').Any(UnsafeSegment))
            throw new InvalidDataException(Ui.Tr("更新包包含不安全的文件路径"));
        string absolute = Path.GetFullPath(name, root);
        if (!absolute.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidDataException(Ui.Tr("文件超出安装目录"));
        return absolute;
    }

    internal static void Extract(string archive, string destination, UpdateAsset asset, CancellationToken cancel)
    {
        using var file = File.OpenRead(archive);
        if (!Matches(file, asset)) throw new InvalidDataException(Ui.Tr("本地更新包校验失败，请重新下载"));
        file.Position = 0;
        using var zip = new ZipArchive(file, ZipArchiveMode.Read);
        if (zip.Entries.Count is < 1 or > maxFiles) throw new InvalidDataException(Ui.Tr("更新包文件数量异常"));
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var entries = new List<(ZipArchiveEntry Item, string Path)>();
        string prefix = asset.Platform.ZipPrefix;
        long size = 0;
        foreach (var item in zip.Entries)
        {
            cancel.ThrowIfCancellationRequested();
            bool directory = item.FullName.EndsWith('/');
            int kind = (item.ExternalAttributes >> 16) & 0xf000;
            if (kind != 0 && kind != (directory ? 0x4000 : 0x8000) ||
                (item.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0 ||
                !item.FullName.StartsWith(prefix, StringComparison.Ordinal))
                throw new InvalidDataException(Ui.Tr("更新包内的文件类型或目录结构不符合发布规则"));
            if (directory && item.FullName == prefix) continue;
            string name = item.FullName[prefix.Length..];
            if (directory) name = name[..^1];
            string path = Under(destination, name);
            if (!names.Add(name)) throw new InvalidDataException(Ui.Tr("更新包包含重复路径"));
            if (directory) continue;
            if (item.Length < 0 || item.Length > maxBytes - size) throw new InvalidDataException(Ui.Tr("更新包解压后体积异常"));
            size += item.Length;
            entries.Add((item, path));
        }
        foreach (string required in new[] { asset.Platform.Executable, "MaiEditor.dll", "MaiEditor.Game.dll",
            "MaiEditor.runtimeconfig.json", "MaiEditor.deps.json", prefix == "" ? "coreclr.dll" : "libcoreclr.so" })
            if (!entries.Any(e => e.Path == Under(destination, required) && e.Item.Length > 0))
                throw new InvalidDataException(Ui.F($"更新包不完整，缺少 {required}"));
        if (Directory.Exists(destination)) throw new IOException(Ui.Tr("更新暂存目录已存在"));
        Directory.CreateDirectory(destination);
        byte[] buffer = new byte[128 * 1024];
        foreach (var (item, path) in entries)
        {
            cancel.ThrowIfCancellationRequested();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var input = item.Open();
            using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            long remaining = item.Length;
            while (remaining > 0)
            {
                cancel.ThrowIfCancellationRequested();
                int read = input.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
                if (read == 0) throw new EndOfStreamException(Ui.Tr("压缩包数据不完整"));
                output.Write(buffer, 0, read);
                remaining -= read;
            }
            if (input.ReadByte() != -1) throw new InvalidDataException(Ui.Tr("解压大小与清单不符"));
        }
        if (!OperatingSystem.IsWindows())
        {
            string exe = Path.Combine(destination, asset.Platform.Executable);
            File.SetUnixFileMode(exe, File.GetUnixFileMode(exe) | UnixFileMode.UserExecute |
                UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
        }
    }

    public static Version InstalledVersion(string path) =>
        AssemblyName.GetAssemblyName(Path.Combine(path, "MaiEditor.dll")).Version
            ?? throw new InvalidDataException(Ui.Tr("无法识别桌面版版本号"));

    public static string[] Files(string root)
    {
        var paths = new List<string>();
        void Visit(string parent)
        {
            NoLink(parent);
            foreach (string path in Directory.EnumerateFileSystemEntries(parent))
            {
                NoLink(path);
                if (Directory.Exists(path)) Visit(path);
                else paths.Add(Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/'));
            }
        }
        Visit(root);
        paths.Sort(StringComparer.Ordinal);
        return paths.ToArray();
    }

    // 交接进程会在原程序退出前复核清单，避免待更新目录在下载后被改写。
    public static string Fingerprint(string root, string[] paths, CancellationToken cancel)
    {
        using var data = new MemoryStream();
        using var writer = new BinaryWriter(data);
        foreach (string name in paths)
        {
            cancel.ThrowIfCancellationRequested();
            writer.Write(name);
            using var file = File.OpenRead(Under(root, name));
            writer.Write(SHA256.HashData(file));
        }
        return Convert.ToHexString(SHA256.HashData(data.ToArray()));
    }
}
#endif
