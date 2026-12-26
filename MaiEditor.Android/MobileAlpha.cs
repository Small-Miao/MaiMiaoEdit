using MaiEditor.Collaboration;

namespace MaiEditor;

// Android 的谱面和主媒体有单独的导入流程，这里只接收共享 Alpha 编辑器的四类附加文件。
internal enum FileModeChoice { NoteSkin, AlphaAudio, AlphaOverlay, AlphaFont }

internal static class MobileAlpha
{
    public static string Import(string root, string name, FileModeChoice mode, Stream source)
    {
        string ext = Path.GetExtension(name).ToLowerInvariant();
        bool allowed = mode switch
        {
            FileModeChoice.NoteSkin => ext is ".jpg" or ".jpeg" or ".png",
            FileModeChoice.AlphaOverlay => ext is ".jpg" or ".jpeg" or ".png" or ".mp4",
            FileModeChoice.AlphaAudio => ext is ".mp3" or ".ogg" or ".wav",
            FileModeChoice.AlphaFont => ext is ".ttf" or ".otf" or ".ttc",
            _ => false
        };
        if (!allowed) throw new FormatException(Ui.Tr("所选文件的格式与当前素材类型不符"));
        // 显示名只能是一段文件名。保留名称中的空格和中文标点，避免改变 Simai 语法边界。
        if (name != AlphaPackage.Normalize(name) || string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(name)) ||
            name.IndexOfAny(['/', '\\', '(', ')', '[', ']', ',']) >= 0)
            throw new FormatException(Ui.Tr("请选择文件名有效且不含路径或指令分隔符的素材"));

        string dir = Path.Combine(root, "Alpha");
        if ((Directory.CreateDirectory(dir).Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException(Ui.Tr("素材文件夹不能是链接"));
        string target = Path.Combine(dir, name);
        string temp = Path.Combine(dir, Guid.NewGuid().ToString("N") + ".part");
        var file = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        try
        {
            using (file)
            {
                long limit = AlphaPackage.Limit(ext);
                byte[] buffer = new byte[81920];
                int read;
                while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (file.Length + read > limit) throw new IOException(Ui.Tr("所选素材超过单文件大小限制"));
                    file.Write(buffer, 0, read);
                }
                if (file.Length < 12) throw new FormatException(Ui.Tr("素材文件不完整"));
                AlphaPackage.CheckHeader(file, ext, file.Length);
            }
            if (!File.Exists(target))
                File.Move(temp, target);
            else if (AlphaAssets.Resolve(dir, name, ext) == null || MediaInfo.Fingerprint(target) != MediaInfo.Fingerprint(temp))
                throw new IOException(Ui.Tr("项目中已有不同内容的同名素材，请先改名"));
            return target;
        }
        finally { File.Delete(temp); }
    }
}
