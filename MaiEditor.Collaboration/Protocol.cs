// 房间协议只携带谱面内容、服务端物件编号和受限的临时状态。
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
namespace MaiEditor.Collaboration;

public enum RoomRole { Viewer, Editor, Host }
public enum EditKind { Notes, Level, Project, Undo, Redo, Script }
public enum CursorSurface { Hidden, Disc, Timeline, Script }
public readonly record struct NoteKey(long Id, long Version);
public record LevelMap(long Epoch, long LastEdit, NoteKey[] Keys);
public record Mutation(long Id, long Version, string Raw, double Time, bool Duplicate = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Stream = 0);
public record RoomEdit(Guid Id, int Level, long Epoch, long Basis, long Music, EditKind Kind,
    Mutation[]? Changes = null, string? Text = null, Guid Lease = default, Patch? Script = null);
public record Reservation(Guid Id, int Level, long Epoch, long Basis, NoteKey[] Targets);
public record Occupancy(Guid Member, int Level, long[] Targets);
public record Pointer(int Level, double Playback, CursorSurface Surface = CursorSurface.Hidden,
    double X = 0, double Y = 0, long Selected = 0, bool Playing = false)
{
    internal bool Valid => Level is >= 1 and <= 7 && Enum.IsDefined(Surface) && double.IsFinite(X) && double.IsFinite(Y) &&
        double.IsFinite(Playback) && Math.Abs(Playback) <= 86400000 &&
        (Surface != CursorSurface.Disc || Math.Abs(X) <= 1.25 && Math.Abs(Y) <= 1.25) &&
        (Surface != CursorSurface.Timeline || Math.Abs(X) <= 86400000 && Y is >= 0 and <= 8) &&
        (Surface != CursorSurface.Script || Math.Abs(X) <= 86400000 && Y is >= 0 and <= 786432 && Y == Math.Truncate(Y));
}
public record Participant(Guid Id, string Name, RoomRole Role, bool Ready, Pointer? Cursor);
public record NoteLink(int Level, long Id, double Time, int Lane, string Kind, string Raw);
public sealed record ReviewLink(Guid Id, long Revision, int Level, int Count);
public record ChatLine(long Serial, Guid Member, string Name, long Sent, string Text, NoteLink? Link, ReviewLink? Review = null);
public record Receipt(Guid Member, Guid Id, bool Ok, long Revision, string Error = "");
public record MapEdit(int Level, long Epoch, int At, int Count, NoteKey[] Keys);
public record ChangeSet(long Parent, long Revision, Guid Member, Guid Operation, Patch Text, MapEdit[] Maps,
    string Digest, long[] Selection);

public sealed record Sheet(long Revision, string Source, LevelMap[] Levels, string Digest)
{
    public LevelMap Map(int level) => level is >= 1 and <= 7 ? Levels[level - 1] : throw new FormatException(Ui.Tr("难度无效"));

    public static Sheet Create(string source, long revision = 0)
    {
        GuardSource(source);
        var levels = Enumerable.Range(1, 7).Select(i => BuildMap(source, i, revision)).ToArray();
        return Pack(revision, source, levels);
    }

    internal static bool FitsSource(string source) =>
        source.Length <= 768 * 1024 && Encoding.UTF8.GetByteCount(source) <= 1024 * 1024 &&
        source.AsSpan().Count(',') + source.AsSpan().Count('，') <= 100000;

    internal static void GuardSource(string source)
    {
        if (string.IsNullOrWhiteSpace(source) || source.Contains('\0') || !FitsSource(source))
            throw new FormatException(Ui.Tr("谱面为空、过大或包含无效字符"));
    }

    internal static Chart Read(string source, int level)
    {
        var doc = new Document(source) { Level = level };
        var chart = doc.Read();
        Verify(chart);
        return chart;
    }

    internal static void Verify(Chart chart)
    {
        if (chart.Errors.Count > 0)
            throw new FormatException(Ui.Tr("谱面有语法错误，请先在本地修复"));
        if (!InRange(chart))
            throw new FormatException(Ui.Tr("谱面超出协作模式的容量或时间范围"));
    }

    static int KeyCount(Chart chart)
    {
        int count = chart.Notes.Sum(n => n.Slides.Count < 2 ? 1 : Edits.VisualNotes(n).Count);
        if (count > 30000) throw new FormatException(Ui.Tr("协作物件数已达上限"));
        return count;
    }

    internal static bool InRange(Chart chart) =>
        chart.Notes.Count <= 30000 && chart.Cells.Count <= 60000 &&
        !chart.Cells.Any(c => !double.IsFinite(c.Time) || !double.IsFinite(c.Step) || Math.Abs(c.Time) > 86400000 || c.Step < Cell.MinimumStepMs || c.Step > 86400000) &&
        !chart.Tempos.Any(t => !double.IsFinite(t.Bpm) || !double.IsFinite(t.Time) || Math.Abs(t.Time) > 86400000) &&
        !chart.Notes.Any(n => n.Raw.Length > 2048 || !double.IsFinite(n.Time) || !double.IsFinite(n.Speed) || !double.IsFinite(n.End) || n.End > 86400000 || n.Speed > 1000 ||
            n.Slides.Count > 64 || n.Slides.Any(s => s.Parts.Count > 256));

    internal static long Identity(int level, long revision, int index) => checked((revision * 8 + level) * 1000000 + index + 1);

    internal static LevelMap BuildMap(string source, int level, long revision)
    {
        int count = KeyCount(Read(source, level));
        return new(revision, revision, Enumerable.Range(0, count).Select(index => new NoteKey(Identity(level, revision, index), revision)).ToArray());
    }

    internal static Sheet Pack(long revision, string source, LevelMap[] levels)
    {
        GuardSource(source);
        using var bytes = new MemoryStream();
        using var writer = new BinaryWriter(bytes, Encoding.UTF8, true);
        writer.Write(revision);
        writer.Write(source);
        foreach (var map in levels)
        {
            writer.Write(map.Epoch);
            writer.Write(map.LastEdit);
            writer.Write(map.Keys.Length);
            foreach (var k in map.Keys)
            {
                writer.Write(k.Id);
                writer.Write(k.Version);
            }
        }
        return new(revision, source, levels, Convert.ToHexString(SHA256.HashData(bytes.GetBuffer().AsSpan(0, (int)bytes.Length))));
    }

    public void Validate() => Validate(false);

    internal void Validate(bool legacy)
    {
        if (Revision < 0 || Levels is not { Length: 7 } || Levels.Any(m => m?.Keys is not { Length: <= 30000 }) ||
            Levels.Sum(l => l.Keys.Length) > 60000 || Pack(Revision, Source, Levels).Digest != Digest)
            throw new FormatException(Ui.Tr("谱面版本或摘要无效"));
        ValidateContents(null, legacy);
    }

    void ValidateContents(Sheet? prior, bool legacy)
    {
        var current = new Document(Source);
        var previous = prior == null ? null : new Document(prior.Source);
        var ids = new HashSet<long>();
        for (int i = 1; i <= 7; i++)
        {
            var map = Map(i);
            if (map.Epoch < 0 || map.LastEdit < map.Epoch || map.LastEdit > Revision ||
                map.Keys.Any(k => k.Id <= 0 || k.Version > Revision || k.Version < map.Epoch || !ids.Add(k.Id)))
                throw new FormatException(Ui.Tr("物件索引无效"));
            // 同时核验文本和 Offset。不允许增量漏报其他难度的变化。
            if (previous != null && ReferenceEquals(map, prior!.Map(i)))
            {
                if (!current.SameDifficulty(previous, i)) throw new FormatException(Ui.Tr("缺少难度索引更新"));
                continue;
            }
            current.Level = i;
            var chart = current.Read();
            Verify(chart);
            if (map.Keys.Length != (legacy ? chart.Notes.Count : KeyCount(chart))) throw new FormatException(Ui.Tr("物件数量与谱面不一致"));
        }
    }

    // 同步最小的连续差异，不反复发送未变的七份难度。
    internal ChangeSet Difference(Sheet newer, Guid author, Guid operation, long[] selection)
    {
        static (int start, int count, int size) Range<T>(ReadOnlySpan<T> before, ReadOnlySpan<T> after) where T : IEquatable<T>
        {
            int start = before.CommonPrefixLength(after);
            int end = 0;
            while (end < before.Length - start && end < after.Length - start && before[^(end + 1)].Equals(after[^(end + 1)]))
                end++;
            return (start, before.Length - end - start, after.Length - end - start);
        }
        var (from, length, size) = Range<char>(Source, newer.Source);
        // UTF-16 代理对不可在 JSON 差异边界拆开。
        if (from > 0 && char.IsHighSurrogate(Source[from - 1])) { from--; length++; size++; }
        if (from + length < Source.Length && char.IsLowSurrogate(Source[from + length])) { length++; size++; }
        var patch = new Patch(from, length, newer.Source.Substring(from, size));
        List<MapEdit> changed = [];
        for (int i = 1; i <= 7; i++)
        {
            var old = Map(i);
            var next = newer.Map(i);
            if (ReferenceEquals(old, next)) continue;
            var (start, count, amount) = Range<NoteKey>(old.Keys, next.Keys);
            changed.Add(new(i, next.Epoch, start, count, next.Keys[start..(start + amount)]));
        }
        return new(Revision, newer.Revision, author, operation, patch, changed.ToArray(), newer.Digest, selection);
    }

    public Sheet Apply(ChangeSet change) => Apply(change, false);

    internal Sheet Apply(ChangeSet change, bool legacy)
    {
        if (change == null || change.Maps is not { Length: <= 7 } || change.Selection is not { Length: <= 4096 } ||
            change.Text?.Text == null || change.Text.Start < 0 || change.Text.Count < 0 ||
            change.Text.Start > Source.Length - change.Text.Count ||
            change.Parent != Revision || change.Revision != Revision + 1)
            throw new FormatException(Ui.Tr("谱面版本不连续"));
        var levels = Levels.ToArray();
        int updated = 0;
        foreach (var patch in change.Maps)
        {
            if (patch == null || patch.Level is < 1 or > 7 || (updated & (1 << patch.Level)) != 0)
                throw new FormatException(Ui.Tr("难度索引重复或无效"));
            updated |= 1 << patch.Level;
            var keys = Map(patch.Level).Keys;
            if (patch.Keys is not { Length: <= 30000 } || patch.At < 0 || patch.Count < 0 || patch.At > keys.Length - patch.Count ||
                keys.Length - patch.Count + patch.Keys.Length > 30000)
                throw new FormatException(Ui.Tr("物件索引差异无效"));
            levels[patch.Level - 1] = new(patch.Epoch, change.Revision,
                [.. keys.AsSpan(0, patch.At), .. patch.Keys, .. keys.AsSpan(patch.At + patch.Count)]);
        }
        if (levels.Sum(l => l.Keys.Length) > 60000) throw new FormatException(Ui.Tr("物件总数超限"));
        var result = Pack(change.Revision, change.Text.Apply(Source), levels);
        if (result.Digest != change.Digest) throw new FormatException(Ui.Tr("谱面摘要不匹配"));
        result.ValidateContents(this, legacy);
        return result;
    }
}

internal static class Wire
{
    public const int Version = 4;
    public static readonly JsonSerializerOptions Json = new()
    {
        MaxDepth = 16, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
}
