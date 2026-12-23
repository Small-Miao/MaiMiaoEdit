// 文档以文本快照为事务边界。未编辑字段及其他难度按原样保留。
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
namespace MaiEditor;

public record Patch(int Start, int Count, string Text) : IEditCommand
{
    public string Apply(string source) => string.Concat(source.AsSpan(0, Start), Text, source.AsSpan(Start + Count));
}
// 保留源正文的 UTF-16 下标，界面无需从本地化后的行列提示反推光标。
public sealed class ChartSyntaxException : FormatException
{
    public int Level { get; }
    public int Position { get; }

    public ChartSyntaxException(int level, string body, int position, string reason)
        : base(Describe(level, body, position, reason))
    {
        Level = level;
        Position = Math.Clamp(position, 0, body.Length);
    }

    static string Describe(int level, string body, int position, string reason)
    {
        var prefix = body.AsSpan(0, Math.Clamp(position, 0, body.Length));
        int line = prefix.Count('\n') + 1, column = prefix.Length - prefix.LastIndexOf('\n');
        return $"inote_{level} 第 {line} 行第 {column} 列，{(reason.Length > 80 ? reason[..80] + "…" : reason)}";
    }
}

public sealed partial class Document
{
    public const string Empty = "&title=Untitled\n&artist=\n&des=\n&first=0\n&lv_5=12\n&inote_5=\n(120){4},,,,E\n";
    public const string Demo = "&title=Starlight\n&artist=MaiEditor\n&des=Studio\n&first=0\n&lv_5=13+\n&inote_5=\n(150){8}1/5,2,3b,4x,5h[4:1],,7$$,8,\n1p5[4:3]*-6[4:3],,A2/B4,,Cfh[4:1],,E3/D5,,\n2w6[4:2],,7/8,,3V51[4:2],,B3f,,\n(180){4}1-4q7[2:1],2x,3b,4h[2:1],\n5/1,6/2,7/3,8/4,,,,,E\n";
    public static string AlphaDemo
    {
        get
        {
            using var stream = typeof(Document).Assembly.GetManifestResourceStream("MaiEditor.AlphaDemo.txt")!;
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return reader.ReadToEnd();
        }
    }

    public int LevelMask
    {
        get
        {
            int mask = 0;
            for (int i = 1; i <= 7; i++)
                if (Ranges.TryGetValue("inote_" + i, out var span) && !Text.AsSpan(span).Trim().IsEmpty)
                    mask |= 1 << i;
            return mask;
        }
    }

    static readonly Regex fields = new(@"(?m)^[ \t]*&(?<key>[\w-]+)[ \t]*=");
    string text = "";
    Dictionary<string, Range>? ranges;
    // 独立文本模式只写当前难度，完整 maidata 从打开项目入口导入。
    public static bool ContainsField(string body) => body.Contains('&') && fields.IsMatch(body);
    public string Text
    {
        get => text;
        private set { text = value; ranges = null; }
    }
    public int Level = 5;
    public string Key => "inote_" + Level;
    public bool Dirty => Text != saved || Project != savedProject;
    public string SavedText => saved;
    public string? Path
    {
        get; private set;
    }
    string saved;
    readonly List<Revision> undo = [], redo = [];
    public Document(string source = Empty, string? path = null)
    {
        Text = saved = source;
        Path = path;
        if (path != null) diskText = source;
        if (Get(Key) == "")
            Level = Enumerable.Range(1, 7).LastOrDefault(i => Get("inote_" + i) != "", 5);
    }
    // 恢复副本没有可重放的历史。保留上次保存的原文用于脏状态与审阅对比。
    public static Document Recover(string source, string savedText) => new(source) { saved = savedText };
    public static Document Open(string path) => CompanionStore.Open(path);
    static IEnumerable<(string Key, int Start, int Length)> Fields(string source)
    {
        for (var match = fields.Match(source); match.Success;)
        {
            var next = match.NextMatch();
            int a = match.Index + match.Length;
            int b = next.Success ? next.Index : source.Length;
            while (b > a && char.IsWhiteSpace(source[b - 1])) b--;
            yield return (match.Groups["key"].Value, a, b - a);
            match = next;
        }
    }
    static (int start, int len) Span(string src, string key)
    {
        foreach (var field in Fields(src))
            if (field.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
                return (field.Start, field.Length);
        return (-1, 0);
    }

    // 同一文本的多难度读取共用字段边界。沿用首次出现的同名字段，换谱和撤销都经 Text 使索引失效。
    Dictionary<string, Range> Ranges
    {
        get
        {
            if (ranges != null) return ranges;
            var index = new Dictionary<string, Range>(StringComparer.OrdinalIgnoreCase);
            foreach (var (key, start, length) in Fields(Text)) index.TryAdd(key, start..(start + length));
            return ranges = index;
        }
    }
    public string Get(string key, string fallback = "") => Ranges.TryGetValue(key, out var span) ? Text[span] : fallback;

    public bool SameDifficulty(Document other, int level)
    {
        string chart = "inote_" + level, offset = "first_" + level;
        ReadOnlySpan<char> Body(Document doc) => doc.Ranges.TryGetValue(chart, out var span) ? doc.Text.AsSpan(span) : [];
        return Get(offset, Get("first", "0")) == other.Get(offset, other.Get("first", "0")) && Body(this).SequenceEqual(Body(other));
    }

    public static string Set(string src, string key, string value)
    {
        var (a, n) = Span(src, key);
        return a < 0 ? src.TrimEnd('\r', '\n') + "\n&" + key + "=" + value + "\n" : new Patch(a, n, value).Apply(src);
    }
    public static string WithoutField(string source, string key)
    {
        for (var match = fields.Match(source); match.Success; match = match.NextMatch())
        {
            if (!match.Groups["key"].Value.Equals(key, StringComparison.OrdinalIgnoreCase)) continue;
            var next = match.NextMatch();
            return source.Remove(match.Index, (next.Success ? next.Index : source.Length) - match.Index);
        }
        return source;
    }
    public void Change(string next) => ApplyStandard(next);
    public void Set(string key, string value) => Change(Set(Text, key, value));
    public void Undo(bool forward = false)
    {
        CheckEditLock();
        var from = forward ? redo : undo;
        var to = forward ? undo : redo;
        if (from.Count == 0)
            return;
        to.Add(Snapshot);
        Restore(from[^1]);
        from.RemoveAt(from.Count - 1);
    }
    // 整体平移只改起始时间，保持难度间的差值以及未声明覆盖值的继承关系。
    public decimal FirstMilliseconds(int? level = null)
    {
        string key = level.HasValue ? "first_" + level : "first";
        var text = Get(key, level.HasValue ? Get("first", "0") : "0");
        if (!decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
            || Math.Abs(seconds) > 10000000)
            throw new FormatException("&" + key + " 起始偏移无效");
        return seconds * 1000;
    }

    public void ShiftOffset(decimal milliseconds, bool allLevels)
    {
        if (milliseconds == 0)
            return;
        var source = Text;
        void Shift(int? level)
        {
            var start = FirstMilliseconds(level) + milliseconds;
            if (Math.Abs(start) > 10000000000m)
                throw new FormatException("起始偏移超出范围");
            var key = level.HasValue ? "first_" + level : "first";
            source = Set(source, key, (start / 1000m).ToString("0.###########################", CultureInfo.InvariantCulture));
        }
        if (allLevels)
        {
            Shift(null);
            for (int i = 1; i <= 7; i++)
                if (Span(Text, "first_" + i).start >= 0)
                    Shift(i);
        }
        else
            Shift(Level);
        Change(source);
    }

    public Chart Read() => Read(new Codec());
    public Chart Read(Codec codec)
    {
        var offset = Get("first_" + Level, Get("first", "0"));
        var valid = double.TryParse(offset, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) && double.IsFinite(seconds);
        var chart = codec.Parse(Get(Key), valid ? seconds * 1000 : 0);
        if (!valid)
            chart.Errors.Add(new(0, "起始偏移无效"));
        return chart;
    }
    // 文件保存和谱面包共用同一份输出，只有成功保存文件才更新文档和撤销栈。
    public string ExportText() => PrepareSave().Standard;
    string StandardExport()
    {
        if (!Text.Contains("{#", StringComparison.Ordinal)) return Text;
        var output = new StringBuilder(Text.Length);
        int cursor = 0;
        foreach (Match field in fields.Matches(Text))
        {
            if (!field.Groups["key"].Value.StartsWith("inote_", StringComparison.OrdinalIgnoreCase)) continue;
            int start = field.Index + field.Length;
            var next = field.NextMatch();
            int end = next.Success ? next.Index : Text.Length;
            output.Append(Text, cursor, start - cursor);
            output.Append(Codec.StandardizeGaps(Text[start..end]));
            cursor = end;
        }
        return output.Append(Text, cursor, Text.Length - cursor).ToString();
    }
    public void Save(string path)
    {
        var files = PrepareSave();
        bool same = Path != null && string.Equals(System.IO.Path.GetFullPath(path),System.IO.Path.GetFullPath(Path),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        string other = CompanionStore.PathFor(path);
        if (same && (Project != null || diskCompanion != null))
        {
            if (diskText != null && (!File.Exists(path) || File.ReadAllText(path) != diskText) ||
                File.Exists(other) != (diskCompanion != null) || diskCompanion != null && File.ReadAllText(other) != diskCompanion)
                throw new IOException("磁盘上的谱面或工程已更改，请重新打开进行对比或另存");
        }
        else if (File.Exists(other))
            throw new IOException("目标旁已有伴随工程，请另选文件名");
        CompanionStore.Commit(path,files,same && diskCompanion != null);
        AcceptExport(files.Standard);
        Path = path;
    }

    // 浏览器文件提交是异步的。只有已持久化的内容仍等于当前导出文本，才清除修改标记。
    public void AcceptExport(string exported)
    {
        if (Project == null)
        {
            if (exported != Text && exported != ExportText())
                throw new InvalidOperationException("谱面在保存过程中发生了变化");
            Change(exported);
            diskCompanion = null;
        }
        else
        {
            var files = PrepareSave();
            if (exported != files.Standard) throw new InvalidOperationException("工程在保存过程中发生了变化");
            diskCompanion = files.Companion;
            Project = preparedProject!;
            draftJson = null;
            LastNotice = files.Notice;
        }
        diskText = exported;
        savedProject = Project;
        saved = Text;
    }
}
