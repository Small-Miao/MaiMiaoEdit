using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MaiEditor;

public sealed record ProjectFiles(string Standard, string? Companion, string Notice = "");
public enum ConflictResolution { Standard, Project }

public static class CompanionStore
{
    public const string FileName = "maidata.mme";
    public const int MaxBytes = 64 * 1024 * 1024;
    static readonly UTF8Encoding encoding = new(false,true);
    public static string PathFor(string chart) => Path.ChangeExtension(chart, ".mme");
    public static string Digest(string source) => Convert.ToHexString(SHA256.HashData(encoding.GetBytes(source)));
    public static string Encode(AlphaProject project)
    {
        string json = JsonSerializer.Serialize(project,ProjectJson.Default.AlphaProject);
        if (encoding.GetByteCount(json) > MaxBytes) throw new FormatException("伴随工程超过 64 MiB");
        return json;
    }

    public static AlphaProject Decode(string json)
    {
        if (json.Length > MaxBytes || encoding.GetByteCount(json) > MaxBytes) throw new FormatException("伴随工程过大");
        try
        {
            using var envelope = JsonDocument.Parse(json, new() { MaxDepth = 32 });
            var root = envelope.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schemaVersion",out var schema) ||
                schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out var v) || v != 1)
                throw new FormatException("不支持此伴随工程版本，标准谱仍可打开");
            var project = JsonSerializer.Deserialize(json,ProjectJson.Default.AlphaProject);
            if (project?.Difficulties == null || project.Difficulties.Count is 0 or > 7 ||
                project.Presets == null || project.CompileOptions == null)
                throw new FormatException("工程缺少曲目、选项或预设");
            ValidatePresets(project.Presets);
            foreach (var (id,level) in project.Difficulties)
            {
                if (id is < 1 or > 7 || level?.Source == null || level.Source.Length > 8_000_000 ||
                    Document.ContainsField(level.Source) || level.CompiledSha256 == null ||
                    level.Layers == null || level.Layers.Length > 60001 ||
                    level.CompiledSha256.Length is not (0 or 64) || !level.CompiledSha256.All(char.IsAsciiHexDigit))
                    throw new FormatException("无效的工程难度或摘要");
                var ids = new HashSet<string>(StringComparer.Ordinal);
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var layer in level.Layers)
                    if (layer?.Name == null || layer.Name.Length is 0 or > 128 || layer.Group == null ||
                        layer.Group.Length > 128 || string.IsNullOrEmpty(layer.Id) || !ids.Add(layer.Id) || !names.Add(layer.Name) ||
                        layer.Color?.Length != 6 || !layer.Color.All(char.IsAsciiHexDigit))
                        throw new FormatException("图层标识、色标或名称无效");
                // 不信任外部文件里的派生物件、轨道和来源坐标。只从源码重新生成。
            }
            return project;
        }
        catch (JsonException e) { throw new FormatException("工程 JSON 损坏，已保护原文件",e); }
    }

    public static void ValidatePresets(EffectPreset[] presets)
    {
        if (presets.Length > 1024) throw new FormatException("预设数量过多");
        var ids = new HashSet<string>();
        foreach (var p in presets)
        {
            if (p?.Id == null || p.Id.Length is 0 or > 80 || !ids.Add(p.Id) || p.Name == null || p.Name.Length is 0 or > 128 ||
                p.Events == null || p.Events.Length is 0 or > 4096 || p.Events.Any(e =>
                    e?.Raw == null || e.LayerId == null || !double.IsFinite(e.Beat) || e.Beat is < 0 or > 10000000 ||
                    e.Raw.Length is < 4 or > 65536 || !e.Raw.StartsWith('<') || !e.Raw.EndsWith('>') || e.Raw.Contains('\n')))
                throw new FormatException("工程宏预设无效");
        }
    }

    internal static Document Open(string path)
    {
        var doc = new Document(File.ReadAllText(path,encoding),path);
        var other = PathFor(path);
        if (File.Exists(other))
        {
            if (new FileInfo(other).Length > MaxBytes)
                doc.ProtectCompanion("伴随工程过大，已保护原文件");
            else
            {
                try { doc.AttachProject(File.ReadAllText(other,encoding)); }
                catch (Exception e) when (e is FormatException or InvalidDataException or DecoderFallbackException)
                { doc.ProtectCompanion(e.Message); }
            }
        }
        return doc;
    }

    // 两个文件都先在目标目录落盘。第二次替换失败时用同目录备份恢复上一版标准文件。
    internal static void Commit(string path,ProjectFiles files,bool retire)
    {
        string chart = Path.GetFullPath(path);
        string companion = PathFor(chart);
        if (string.Equals(chart,companion,StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("标准谱路径不能使用 .mme 后缀");
        string suffix = "." + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff") + "." + Guid.NewGuid().ToString("N");
        string temp = chart + suffix + ".tmp", second = companion + suffix + ".tmp";
        string backup = chart + suffix + ".bak", oldProject = companion + suffix + ".bak";
        bool replaced = false, existed = File.Exists(chart);
        static void Write(string target,string source)
        {
            using var stream = new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            using var writer = new StreamWriter(stream,encoding,16384,true);
            writer.Write(source);
            writer.Flush();
            stream.Flush(true);
        }
        try
        {
            Write(temp,files.Standard);
            if (files.Companion != null) Write(second,files.Companion);
            if (existed) File.Replace(temp,chart,backup);
            else File.Move(temp,chart);
            replaced = true;
            if (files.Companion != null)
            {
                if (File.Exists(companion)) File.Replace(second,companion,oldProject);
                else File.Move(second,companion);
            }
            else if (retire && File.Exists(companion)) File.Move(companion,oldProject);
        }
        catch
        {
            if (replaced)
            {
                if (existed) File.Replace(backup,chart,null);
                else File.Move(chart,backup);
            }
            throw;
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
            if (File.Exists(second)) File.Delete(second);
        }
    }
}
