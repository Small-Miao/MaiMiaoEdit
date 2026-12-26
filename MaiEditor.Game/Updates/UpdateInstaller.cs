#if !ANDROID
using System.Threading;

namespace MaiEditor.Updates;

internal static class UpdateInstaller
{
    public const string Prefix = ".maieditor-update-";
    public static string Workspace(string installation, Guid id) =>
        Path.Combine(Path.GetFullPath(installation), Prefix + id.ToString("N"));

    public static void Clean(string installation, Guid id)
    {
        var work = Workspace(installation, id);
        if (!Directory.Exists(work)) return;
        UpdateArchive.NoLink(work);
        // 只有本次创建的随机目录才能清理。遇到回滚不完整的备份则留给用户恢复。
        if (File.Exists(Path.Combine(work, "keep-backup"))) return;
        Directory.Delete(work, true);
    }

    static string Target(string root, string name)
    {
        string path = UpdateArchive.Under(root, name);
        UpdateArchive.NoLink(root);
        string part = root;
        foreach (var segment in name.Split('/'))
        {
            part = Path.Combine(part, segment);
            UpdateArchive.NoLink(part);
        }
        if (Directory.Exists(path)) throw new IOException(Ui.Tr("与更新文件同名的目录已存在"));
        return path;
    }

    public static void CheckTargets(string installation, string[] files)
    {
        foreach (string name in files) Target(installation, name);
    }

    // 原进程退出后才替换。所有文件先复制到同一卷，逐项原子替换并记录旧文件。
    // 准备或启动失败时逆序回滚。未列在发行包中的谱面、皮肤和其他本地文件均不改动。
    public static void Install(string installation, Guid id, string[] files, string fingerprint, Action restart)
    {
        string work = Workspace(installation, id);
        string next = Path.Combine(work, "next");
        string incoming = Path.Combine(work, "incoming");
        string backup = Path.Combine(work, "backup");
        UpdateArchive.NoLink(work);
        if (Directory.Exists(incoming) || Directory.Exists(backup))
            throw new IOException(Ui.Tr("更新暂存目录已被占用"));
        foreach (string name in files)
        {
            string path = UpdateArchive.Under(incoming, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Copy(Target(next, name), path);
        }
        if (UpdateArchive.Fingerprint(incoming, files, CancellationToken.None) != fingerprint)
            throw new InvalidDataException(Ui.Tr("暂存文件已发生变化，已停止安装"));
        var committed = new Stack<(string Target, string? Backup)>();
        var created = new Stack<string>();
        // 在改动安装目录之前保护备份。磁盘已满或恢复本身抛错时也不能误删原文件。
        string keep = Path.Combine(work, "keep-backup");
        File.WriteAllText(keep, Ui.Tr("更新尚未完成，请保留 backup 文件夹。"));
        bool finished = false;
        try
        {
            foreach (string name in files)
            {
                string destination = Target(installation, name);
                string origin = UpdateArchive.Under(incoming, name);
                string? prior = null;
                if (File.Exists(destination))
                {
                    prior = UpdateArchive.Under(backup, name);
                    Directory.CreateDirectory(Path.GetDirectoryName(prior)!);
                    File.Replace(origin, destination, prior);
                }
                else
                {
                    var missing = new Stack<string>();
                    for (string? dir = Path.GetDirectoryName(destination); dir != null && !Directory.Exists(dir); dir = Path.GetDirectoryName(dir))
                        missing.Push(dir);
                    while (missing.TryPop(out string? folder))
                    {
                        Directory.CreateDirectory(folder);
                        created.Push(folder);
                    }
                    File.Move(origin, destination);
                }
                committed.Push((destination, prior));
            }
            restart();
            finished = true;
        }
        catch (Exception original)
        {
            var errors = new List<Exception>();
            foreach (var (target, prior) in committed)
            {
                try
                {
                    if (prior == null) File.Delete(target);
                    else File.Move(prior, target, true);
                }
                catch (Exception error) { errors.Add(error); }
            }
            foreach (string folder in created)
            {
                try { Directory.Delete(folder); }
                catch (IOException) { } // 只清理空目录。
            }
            if (errors.Count != 0)
                throw new AggregateException(Ui.F($"回滚不完整，原始文件保留在 {backup}"), [original, .. errors]);
            finished = true;
            throw;
        }
        finally
        {
            if (finished)
            {
                try { File.Delete(keep); }
                catch (Exception ex) { System.Diagnostics.Trace.WriteLine(ex); }
            }
        }
    }
}
#endif
