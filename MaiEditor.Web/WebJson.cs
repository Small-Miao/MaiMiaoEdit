using System.Text.Json.Serialization;
using MaiEditor.Collaboration;

namespace MaiEditor;

// JS 边界的字段名和大小写属于接口。显式声明类型，避免发布裁剪删掉仅用于存档或 UI 的属性。
internal sealed record BrowserFile(string name, long size);
internal sealed record PackageResult(string text, int level, double position, ReviewData? review, ReviewMusic? reference,
    Dictionary<string, BrowserFile> media, string[]? references);
internal sealed record BrowserRecent(string id, string title, string artist, string opened, string folder, int levels, bool cover);
internal sealed record BrowserSnapshot(int project, string title, string artist, string text, int level, double position,
    bool dirty, ReviewData? review, bool reviewing, bool reviewDirty, bool chartDirty, string? baseline,
    bool home, bool hasProject, int page, bool full, int tool, string message, int levels);
internal sealed record TextRequest(string body, int offset, int level, string title, string source, string difficulty, bool selectError = false);
internal sealed record BrowserRequest(int id, TextRequest? data);
internal sealed record FieldValue(string text, int x, int y, int width, string hint, bool profile = false);
internal sealed record DialogState(int id, float x, float y, int focus, FieldValue[] fields);
internal sealed record ShortcutItem(string id, string label, string key, string group);
internal sealed record SyntaxError(string message, int offset);
internal sealed record FormatResult(string text, int start, int end);
internal sealed record CheckResult(int count, SyntaxError[] errors);
internal sealed record PlaybackCues(List<Cue> events, double duration, int offset);
internal sealed record SampleRequest(string name, double until);

[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(Settings))]
[JsonSerializable(typeof(BrowserSnapshot))]
[JsonSerializable(typeof(BrowserRecent[]))]
[JsonSerializable(typeof(PackagePreview))]
[JsonSerializable(typeof(PackageResult))]
[JsonSerializable(typeof(OszOption[]))]
[JsonSerializable(typeof(BrowserRequest))]
[JsonSerializable(typeof(DialogState))]
[JsonSerializable(typeof(ShortcutItem[]))]
[JsonSerializable(typeof(SimaiCompletion))]
[JsonSerializable(typeof(CheckResult))]
[JsonSerializable(typeof(FormatResult))]
[JsonSerializable(typeof(PlaybackCues))]
[JsonSerializable(typeof(SampleRequest))]
[JsonSerializable(typeof(IReadOnlyList<ReleaseNotes>), TypeInfoPropertyName = "Releases")]
[JsonSerializable(typeof(List<object[]>), TypeInfoPropertyName = "DrawOperations")]
[JsonSerializable(typeof(D.PointF[]))]
[JsonSerializable(typeof(float[]))]
internal sealed partial class WebJson : JsonSerializerContext;
