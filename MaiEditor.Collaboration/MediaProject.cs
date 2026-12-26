// 新建项目只写固定文件名。调用方接受结果前，取消、解码失败或切换文档都会清理本次临时副本。
using System;
using System.IO;
using System.Text;
using System.Threading;

namespace MaiEditor.Collaboration;

public sealed class MediaProject : IDisposable
{
    string directory;
    readonly string music;
    readonly string? background, video;
    bool kept;
    public string Chart => Path.Combine(directory, "maidata.txt");
    public string Music => Path.Combine(directory, "track" + music);
    public string? Background => background == null ? null : Path.Combine(directory, "bg" + background);
    public string? Video => video == null ? null : Path.Combine(directory, "pv" + video);

    MediaProject(string root, string music, string? background, string? video)
    {
        directory = ProjectFolder.Stage(root);
        this.music = music;
        this.background = background;
        this.video = video;
    }

    public void Keep() => kept = true;
    public void Dispose()
    {
        if (kept) return;
        foreach (var path in new[] { Music, Background, Video, Chart })
            if (path != null)
                try { File.Delete(path); } catch (IOException) { }
        try { Directory.Delete(directory); } catch (IOException) { }
    }

    internal static MediaProject Create(string root, string text, string music, string? background, string? video,
        Action<MediaProject> populate, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var project = new MediaProject(root, music, background, video);
        try
        {
            populate(project);
            token.ThrowIfCancellationRequested();
            using (var audio = File.OpenRead(project.Music)) MediaInfo.VerifyAudio(audio, music);
            using (var chart = new FileStream(project.Chart, FileMode.CreateNew, FileAccess.Write))
                chart.Write(Encoding.UTF8.GetBytes(text));
            var folder = ProjectFolder.Next(root, new Document(text).Get("title"));
            ProjectFolder.Publish(project.directory, folder, token);
            project.directory = folder;
            return project;
        }
        catch { project.Dispose(); throw; }
    }

    public static MediaProject FromVideo(string root, string name, Stream file,
        Action<string, string, CancellationToken, Action<double>> extract, CancellationToken token, Action<double> report)
    {
        var ext = Path.GetExtension(name).ToLowerInvariant();
        if (ext is not (".mp4" or ".m4v" or ".mov" or ".webm" or ".mkv" or ".avi"))
            throw new FormatException(Ui.Tr("不支持的视频格式"));
        const long max = 1024L * 1024 * 1024;
        long? size = file.CanSeek ? file.Length : null;
        if (size is < 12 or > max) throw new FormatException(Ui.Tr("视频为空或超过 1 GiB"));
        return Create(root, ProjectTemplate.Create(Path.GetFileNameWithoutExtension(name), ""), ".wav", null, ext, project =>
        {
            Copy(file, size, project.Video!, token, fraction => report(.25 * fraction));
            using (var videoFile = File.OpenRead(project.Video!))
                MediaInfo.CheckHeader(videoFile, ext, videoFile.Length);
            extract(project.Video!, project.Music, token, fraction => report(.25 + .75 * fraction));
        }, token);
    }

    internal static void Copy(Stream source, long? length, string target, CancellationToken token, Action<double> report)
    {
        using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write);
        var buffer = new byte[128 * 1024];
        long done = 0;
        long limit = length ?? MediaInfo.MaxBytes(MediaSlot.Video);
        while (done < limit)
        {
            token.ThrowIfCancellationRequested();
            int count = source.Read(buffer, 0, (int)Math.Min(buffer.Length, limit - done));
            if (count == 0)
            {
                if (length != null || done < 12) throw new FormatException(Ui.Tr("素材为空或文件不完整"));
                return;
            }
            output.Write(buffer, 0, count);
            done += count;
            report((double)done / limit);
        }
        if (source.ReadByte() != -1) throw new FormatException(length == null ? Ui.Tr("视频超过 1 GiB") : Ui.Tr("素材实际长度与声明不符"));
    }
}
