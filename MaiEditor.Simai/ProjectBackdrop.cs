// Setup 的 BG 和 PV 属于两个独立槽位。复制在后台完成，切换成功前保留回滚所需的原件。
namespace MaiEditor;

public sealed class ProjectBackdrop : IDisposable
{
    public static readonly string[] Pictures = [".jpg", ".png", ".jpeg"];
    public static readonly string[] Movies = [".mp4", ".m4v", ".webm", ".mkv", ".mov", ".avi"];

    static IEnumerable<string> Candidates(string folder, bool movie)
    {
        foreach (string ext in movie ? Movies : Pictures)
            yield return Path.Combine(folder, (movie ? "pv" : "bg") + ext);
    }

    public static string? Find(string folder, bool movie)
    {
        var standard = Candidates(folder, movie).FirstOrDefault(File.Exists);
        if (standard != null) return standard;
        // 兼容早期文件名，但项目的 pv.* 始终优先于 mv.* 和 bg.* 视频。
        IEnumerable<string> fallback = movie
            ? Movies.SelectMany(ext => new[] { "mv" + ext, "bg" + ext })
            : ["maidata.png", "cover.jpg"];
        return fallback.Select(file => Path.Combine(folder, file)).FirstOrDefault(File.Exists);
    }

    readonly string directory;
    readonly bool movie;
    readonly List<(string Original, string Backup)> backups = [];
    string? staged;
    bool published, accepted;
    public string Target { get; }

    ProjectBackdrop(string directory, bool movie, string name)
    {
        this.directory = Path.GetFullPath(directory);
        this.movie = movie;
        string ext = Path.GetExtension(name).ToLowerInvariant();
        if (!(movie ? Movies : Pictures).Contains(ext))
            throw new FormatException(Ui.Tr("不支持此文件格式"));
        Target = Path.Combine(this.directory, (movie ? "pv" : "bg") + ext);
    }

    public static ProjectBackdrop Prepare(string directory, bool movie, string source,
        CancellationToken token = default, Action<double>? progress = null)
    {
        token.ThrowIfCancellationRequested();
        var copy = new ProjectBackdrop(directory, movie, source);
        using var input = File.OpenRead(source);
        if (!string.Equals(copy.Target, Path.GetFullPath(source),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            copy.Stage(input, token, progress);
        return copy;
    }

    public static ProjectBackdrop Prepare(string directory, bool movie, string name, Stream input)
    {
        var copy = new ProjectBackdrop(directory, movie, name);
        copy.Stage(input, default, null);
        return copy;
    }

    void Stage(Stream input, CancellationToken token, Action<double>? progress)
    {
        string temp = Path.Combine(directory, ".maieditor-" + Guid.NewGuid().ToString("N") + ".part");
        try
        {
            using var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            staged = temp;
            long size = input.CanSeek ? input.Length : 0;
            byte[] buffer = new byte[128 * 1024];
            while (true)
            {
                token.ThrowIfCancellationRequested();
                int n = input.Read(buffer);
                if (n == 0) break;
                output.Write(buffer, 0, n);
                if (size > 0) progress?.Invoke((double)output.Position / size);
            }
            if (output.Position == 0 || size > 0 && output.Position != size)
                throw new IOException(Ui.Tr("素材为空或文件不完整"));
        }
        catch { Dispose(); throw; }
    }

    // 仅备份同槽位里会优先命中或被替换的标准文件，不改动其他命名的用户素材。
    public void Publish()
    {
        if (published || accepted) throw new InvalidOperationException();
        foreach (string path in Candidates(directory, movie))
        {
            if (path == Target && staged == null) break;
            if (File.Exists(path))
            {
                string backup = path + "." + DateTime.Now.ToString("yyyyMMddHHmmssfffffff") + ".bak";
                File.Move(path, backup);
                backups.Add((path, backup));
            }
            if (path == Target) break;
        }
        if (staged != null) File.Move(staged, Target);
        published = true;
    }

    public void Keep() => accepted = true;

    public void Dispose()
    {
        if (accepted) return;
        if (published && staged != null) File.Move(Target, staged);
        while (backups.Count > 0)
        {
            var (path, backup) = backups[^1];
            File.Move(backup, path);
            backups.RemoveAt(backups.Count - 1);
        }
        if (staged != null) File.Delete(staged);
        accepted = true;
    }
}
