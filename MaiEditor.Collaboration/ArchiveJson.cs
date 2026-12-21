using System.Text.Json;
using System.Text.Json.Serialization;

namespace MaiEditor.Collaboration;

// 曲包和审阅文件在所有平台使用相同的字段定义及 Wire 的未知字段与深度限制。
[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(ChartPackage.Manifest))]
[JsonSerializable(typeof(ReviewFile))]
internal sealed partial class ArchiveJson : JsonSerializerContext
{
    public static ArchiveJson Strict { get; } = new(new JsonSerializerOptions(Wire.Json));
}
