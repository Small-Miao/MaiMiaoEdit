namespace MaiEditor;

// 新建和导入先在独立暂存目录准备完整项目，最后原子改名。同名目录永不覆盖。
public static class ProjectFolder
{
    public static string Name(string title)
    {
        var safe = new string(title.Where(c => !char.IsControl(c) && !"<>:\"/\\|?*".Contains(c)).Take(64).ToArray()).Trim().Trim('.');
        if (safe.Length > 0 && char.IsHighSurrogate(safe[^1])) safe = safe[..^1];
        safe = safe.Trim().TrimEnd('.', ' ');
        if (safe.Length == 0) return "Untitled";
        string stem = safe.Split('.')[0].TrimEnd().ToUpperInvariant();
        if (stem is "AUX" or "CON" or "PRN" or "NUL" or "CONIN$" or "CONOUT$" ||
            stem.Length == 4 && stem[..3] is "LPT" or "COM" && "0123456789¹²³".Contains(stem[3]))
            return "_" + safe;
        return safe;
    }

    public static string Next(string root, string title)
    {
        var name = Name(title);
        string path = Path.Combine(root, name);
        for (int n = 2; Path.Exists(path); n++)
            path = Path.Combine(root, n <= 1000 ? $"{name} ({n})" : $"{name}-{Guid.NewGuid():N}");
        return path;
    }

    public static string Stage(string root)
    {
        if ((Directory.CreateDirectory(root).Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException(Ui.Tr("不能将新项目写入链接目录"));
        string staging = Path.Combine(root, ".new-" + Guid.NewGuid().ToString("N"));
        if ((Directory.CreateDirectory(staging).Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException(Ui.Tr("项目目录无效"));
        return staging;
    }

    public static void Publish(string staging, string folder, CancellationToken token = default)
    {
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
                    throw new IOException(Ui.Tr("导入目录无效"), e);
            }
        }
    }

    public static Document Create(string root, Document draft)
    {
        var output = draft.ExportText();
        var folder = Next(root, draft.Get("title"));
        var staging = Stage(root);
        string path = Path.Combine(staging, "maidata.txt");
        try
        {
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
            using (var writer = new StreamWriter(file)) writer.Write(output);
            Publish(staging, folder);
            return new Document(output, Path.Combine(folder, "maidata.txt")) { Level = draft.Level };
        }
        catch
        {
            if (File.Exists(path)) File.Delete(path);
            Directory.Delete(staging);
            throw;
        }
    }
}
