#if !ANDROID
using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MaiEditor.Updates;

// 交接进程运行在已校验的新版目录里。安装目标由目录结构和原进程的实际路径共同确定，命令行不能指定任意目标。
public static class DesktopUpdate
{
    const string worker = "--maieditor-update";
    const string success = "--maieditor-updated";
    const string failure = "--maieditor-rollback";
    static string Root => Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
    static string Executable(string root) => Path.Combine(root, DesktopPlatform.Current().Executable);
    static string Channel(Guid id) => "maieditor-update-" + id.ToString("N");

    static bool Same(string? a, string b) => string.Equals(a, b,
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    internal static bool CanReplace => (OperatingSystem.IsWindows() || OperatingSystem.IsLinux()) &&
        Same(Environment.ProcessPath, Path.Combine(Root, OperatingSystem.IsWindows() ? "MaiEditor.exe" : "MaiEditor")) &&
        File.Exists(Path.Combine(Root, OperatingSystem.IsWindows() ? "coreclr.dll" : "libcoreclr.so")) &&
        Directory.GetParent(Root)?.Name.StartsWith(UpdateInstaller.Prefix, StringComparison.OrdinalIgnoreCase) != true;

    internal static string Cache(UpdateAsset asset) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MaiEditor", "Updates",
        asset.FileName);

    static Process Launch(string folder, string option, Guid id)
    {
        var start = new ProcessStartInfo(Executable(folder)) { UseShellExecute = false, WorkingDirectory = folder };
        start.ArgumentList.Add(option);
        start.ArgumentList.Add("--id=" + id.ToString("N"));
        start.ArgumentList.Add("--parent=" + Environment.ProcessId);
        if (option == worker)
        {
            start.CreateNoWindow = true;
            start.WindowStyle = ProcessWindowStyle.Hidden;
        }
        return Process.Start(start) ?? throw new IOException(Ui.Tr("无法启动更新进程"));
    }

    internal sealed class Handoff(NamedPipeServerStream pipe, Process helper, Guid id) : IDisposable
    {
        bool accepted;
        public void Accept()
        {
            pipe.WriteByte(1);
            pipe.Flush();
            accepted = true;
        }

        public void Dispose()
        {
            pipe.Dispose();
            if (accepted) helper.Dispose();
            else _ = Task.Run(() =>
            {
                using (helper)
                    if (helper.WaitForExit(30000)) TryClean(id);
            });
        }
    }

    internal static async Task<Handoff> PrepareAsync(UpdateAsset asset, string archive, CancellationToken cancel)
    {
        if (!CanReplace) throw new InvalidOperationException(Ui.Tr("仅独立发布的桌面版可以替换程序文件"));
        Guid id = Guid.NewGuid();
        string work = UpdateInstaller.Workspace(Root, id);
        string next = Path.Combine(work, "next");
        if (Directory.Exists(work)) throw new IOException(Ui.Tr("更新暂存目录已存在"));
        var pipe = new NamedPipeServerStream(Channel(id), PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        Process? process = null;
        try
        {
            UpdateArchive.NoLink(Root);
            UpdateArchive.NoLink(archive);
            UpdateArchive.Extract(archive, next, asset, cancel);
            if (UpdateArchive.InstalledVersion(next).ToString(3) != asset.Version.ToString(3) ||
                UpdateArchive.InstalledVersion(Root) >= asset.Version)
                throw new InvalidDataException(Ui.Tr("更新包中的程序版本不匹配"));
            var files = UpdateArchive.Files(next);
            UpdateInstaller.CheckTargets(Root, files);
            var hash = UpdateArchive.Fingerprint(next, files, cancel);
            cancel.ThrowIfCancellationRequested();
            process = Launch(next, worker, id);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeout.CancelAfter(TimeSpan.FromSeconds(60));
            Task connected = pipe.WaitForConnectionAsync(timeout.Token);
            var exited = process.WaitForExitAsync(timeout.Token);
            if (await Task.WhenAny(connected, exited) == exited && !connected.IsCompletedSuccessfully)
            {
                timeout.Token.ThrowIfCancellationRequested();
                throw new IOException(Ui.Tr("更新进程未能启动，请检查发布包或目录权限"));
            }
            await connected;
            await pipe.WriteAsync(Encoding.ASCII.GetBytes(hash), timeout.Token);
            var reply = new byte[1];
            await pipe.ReadExactlyAsync(reply, timeout.Token);
            if (reply[0] != 1) throw new IOException(Ui.Tr("更新进程未能验证文件"));
            return new Handoff(pipe, process, id);
        }
        catch
        {
            pipe.Dispose();
            using (process)
                if (process == null || process.WaitForExit(18000)) TryClean(id);
            throw;
        }
    }

    static void TryClean(Guid id)
    {
        try { UpdateInstaller.Clean(Root, id); }
        catch (Exception ex) { Trace.WriteLine(ex); }
    }

    static void RunWorker(Guid id, int parentId)
    {
        var current = new DirectoryInfo(Root);
        if (current.Name != "next" || current.Parent?.Name != UpdateInstaller.Prefix + id.ToString("N") ||
            current.Parent.Parent is not { } installation || !Same(Environment.ProcessPath, Executable(Root)))
            throw new InvalidOperationException(Ui.Tr("更新进程必须从已验证的暂存目录运行"));
        string target = installation.FullName;
        UpdateArchive.NoLink(target);
        UpdateArchive.NoLink(current.Parent.FullName);
        using var parent = Process.GetProcessById(parentId);
        if (!Same(parent.MainModule?.FileName, Executable(target)) ||
            UpdateArchive.InstalledVersion(target) >= UpdateArchive.InstalledVersion(Root))
            throw new InvalidOperationException(Ui.Tr("更新源或版本与当前安装不匹配"));
        string[] files = UpdateArchive.Files(Root);
        string fingerprint;
        using (var pipe = new NamedPipeClientStream(".", Channel(id), PipeDirection.InOut, PipeOptions.CurrentUserOnly))
        {
            pipe.Connect(15000);
            var expected = new byte[64];
            pipe.ReadExactly(expected);
            fingerprint = UpdateArchive.Fingerprint(Root, files, CancellationToken.None);
            if (Encoding.ASCII.GetString(expected) != fingerprint) throw new InvalidDataException(Ui.Tr("交接校验失败"));
            pipe.WriteByte(1);
            pipe.Flush();
            if (pipe.ReadByte() != 1) return;
        }
        if (!parent.WaitForExit(120000)) return;
        try
        {
            UpdateInstaller.Install(target, id, files, fingerprint, () =>
            {
                using var restarted = Launch(target, success, id);
                // 新版完成编辑器初始化才确认启动。若仍在运行，绝不替换其占用的文件。
                string ready = Path.Combine(current.Parent.FullName, "started");
                var wait = Stopwatch.StartNew();
                while (wait.Elapsed < TimeSpan.FromMinutes(2) && !File.Exists(ready))
                {
                    if (!restarted.WaitForExit(250)) continue;
                    if (restarted.ExitCode != 0) throw new IOException(Ui.Tr("新版本启动失败"));
                    break;
                }
            });
        }
        catch (Exception ex)
        {
            Trace.WriteLine(ex);
            using var restored = Launch(target, failure, id);
            restored.WaitForExit(4000);
        }
    }

    internal static string? StartupMessage { get; private set; }
    static string? startupMarker;

    internal static void ReportReady()
    {
        if (startupMarker == null) return;
        try
        {
            using var marker = new FileStream(startupMarker, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        }
        catch (Exception ex) { Trace.WriteLine(ex); }
        startupMarker = null;
    }

    public static bool HandleStartup(string[] args)
    {
        if (args.Length == 0 || args[0] is not (worker or success or failure)) return false;
        if (args.Length != 3 || !args[1].StartsWith("--id=", StringComparison.Ordinal) ||
            !Guid.TryParseExact(args[1][5..], "N", out Guid id) ||
            !args[2].StartsWith("--parent=", StringComparison.Ordinal) ||
            !int.TryParse(args[2][9..], out int pid) || pid <= 0) return true;
        if (args[0] == worker)
        {
            RunWorker(id, pid);
            return true;
        }
        string work = UpdateInstaller.Workspace(Root, id);
        Process parent;
        try
        {
            parent = Process.GetProcessById(pid);
            if (!Same(parent.MainModule?.FileName, Executable(Path.Combine(work, "next"))))
            {
                parent.Dispose();
                return false;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
        {
            // 辅助进程已经退出或系统无法查询。继续正常启动，保留现场。
            return false;
        }
        bool installed = args[0] == success;
        if (installed) startupMarker = Path.Combine(work, "started");
        StartupMessage = installed ? Ui.Tr("更新成功，已运行 v") + UpdateArchive.InstalledVersion(Root).ToString(3) :
            File.Exists(Path.Combine(work, "keep-backup")) ? Ui.Tr("自动恢复未完成，请检查更新备份目录") : Ui.Tr("更新失败，已恢复原版本");
        _ = Task.Run(() =>
        {
            using (parent)
                if (parent.WaitForExit(150000)) TryClean(id);
        });
        return false;
    }
}
#endif
