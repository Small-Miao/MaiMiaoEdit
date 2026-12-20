namespace MaiEditor;

// 谱面可来自聊天、压缩包或协作房间。资源引用仅解释为当前曲包内的相对文件。
public static class AlphaAssets
{
    public static string? Resolve(string? folder, string? resource, params ReadOnlySpan<string> extensions)
    {
        if (string.IsNullOrWhiteSpace(folder) || string.IsNullOrWhiteSpace(resource) ||
            resource.Length > 1024 || resource.IndexOfAny([':', '\0', '?', '*', '"', '<', '>', '|']) >= 0) return null;
        try
        {
            string name = resource.Replace('\\', '/');
            if (Path.IsPathRooted(name)) return null;
            string type = Path.GetExtension(name);
            bool allowed = false;
            foreach (string extension in extensions)
                if (extension.Equals(type, StringComparison.OrdinalIgnoreCase)) allowed = true;
            if (!allowed) return null;
            string path = Path.GetFullPath(folder);
            foreach (string component in name.Split('/'))
            {
                if (component == ".") continue;
                if (component == "" || component.EndsWith('.') || component.EndsWith(' ') || component.Any(char.IsControl))
                    return null;
                path = Path.Combine(path, component);
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return null;
            }
            return File.Exists(path) ? path : null;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
