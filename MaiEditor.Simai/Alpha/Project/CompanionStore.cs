using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MaiEditor;

public enum CompanionSyncState
{
    NotEnabled,
    Synced,
    ExternalModified
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AlphaProject))]
internal partial class AlphaProjectJsonContext : JsonSerializerContext;

// 伴随工程文件（maidata.mme）的读写、哈希防失步守卫与原子持久化。
public static class CompanionStore
{
    public static string CompanionPathFor(string chartPath)
    {
        if (string.IsNullOrWhiteSpace(chartPath))
            throw new ArgumentException("谱面路径不能为空", nameof(chartPath));
        string dir = Path.GetDirectoryName(chartPath) ?? "";
        string file = Path.GetFileName(chartPath);
        if (file.Equals("maidata.txt", StringComparison.OrdinalIgnoreCase) ||
            file.Equals("majdata.txt", StringComparison.OrdinalIgnoreCase))
            return Path.Combine(dir, "maidata" + AlphaProject.Extension);
        return Path.ChangeExtension(chartPath, AlphaProject.Extension);
    }

    public static string ComputeSha256(string standardBody)
    {
        string normalized = (standardBody ?? "").Replace("\r\n", "\n").Trim();
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static CompanionSyncState CheckSync(AlphaProject? project, int level, string standardBody)
    {
        var diff = project?.ForLevel(level);
        if (diff == null) return CompanionSyncState.NotEnabled;
        if (string.IsNullOrEmpty(diff.CompiledSha256)) return CompanionSyncState.Synced;
        return string.Equals(diff.CompiledSha256, ComputeSha256(standardBody), StringComparison.OrdinalIgnoreCase)
            ? CompanionSyncState.Synced
            : CompanionSyncState.ExternalModified;
    }

    public static string Serialize(AlphaProject project) =>
        JsonSerializer.Serialize(project, AlphaProjectJsonContext.Default.AlphaProject);

    public static AlphaProject Deserialize(string json)
    {
        var loaded = JsonSerializer.Deserialize(json, AlphaProjectJsonContext.Default.AlphaProject)
            ?? throw new FormatException("伴随工程文件为空或格式无效");
        if (loaded.SchemaVersion > AlphaProject.CurrentSchemaVersion)
            throw new FormatException($"伴随工程版本 v{loaded.SchemaVersion} 高于当前编辑器支持版本 v{AlphaProject.CurrentSchemaVersion}");
        loaded.CompileOptions ??= new();
        loaded.Presets ??= [];
        loaded.Difficulties ??= [];
        return loaded;
    }

    public static AlphaProject? TryLoadForChart(string? chartPath, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(chartPath)) return null;
        string path = CompanionPathFor(chartPath);
        if (!File.Exists(path)) return null;
        try
        {
            return Deserialize(File.ReadAllText(path, new UTF8Encoding(false, true)));
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return null;
        }
    }

    public static void SaveAtomic(string path, AlphaProject project)
    {
        string dir = Path.GetDirectoryName(path) ?? "";
        if (dir.Length > 0) Directory.CreateDirectory(dir);
        string temp = path + ".tmp." + Guid.NewGuid().ToString("N")[..8];
        string payload = Serialize(project);
        try
        {
            File.WriteAllText(temp, payload, new UTF8Encoding(false));
            if (File.Exists(path))
                File.Replace(temp, path, null);
            else
                File.Move(temp, path);
        }
        finally
        {
            if (File.Exists(temp))
                try { File.Delete(temp); } catch { }
        }
    }

    public static void SaveAtomicForChart(string chartPath, AlphaProject project) =>
        SaveAtomic(CompanionPathFor(chartPath), project);
}
