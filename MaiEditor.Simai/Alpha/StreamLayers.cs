// 谱面里的流号按源码顺序生成。图层的显示、锁定和写入目标只属于本地视图。
namespace MaiEditor;

public sealed class StreamLayers
{
    readonly HashSet<int> hidden = [], locked = [];
    int previous;
    public int Count { get; private set; } = 1;
    public int Target { get; private set; }
    public int? Solo { get; private set; }
    public bool Filtered => Solo != null || hidden.Count != 0;
    public bool HasLocks => locked.Count != 0;
    public bool Visible(int id) => Solo is int solo ? id == solo : !hidden.Contains(id);
    public bool Locked(int id) => locked.Contains(id);
    public bool Editable(int id) => Visible(id) && !Locked(id);

    public void Reset(int overlays)
    {
        Count = 1 + overlays;
        Target = previous = 0;
        locked.Clear();
        ShowAll();
    }

    public void ShowAll()
    {
        Solo = null;
        hidden.Clear();
    }

    void Validate(int id)
    {
        if ((uint)id >= Count) throw new FormatException(Ui.Tr("叠加流已变化，请重新选择"));
    }

    public void Select(int id)
    {
        Validate(id);
        if (Solo != null) Solo = id;
        else hidden.Remove(id);
        Target = id;
    }

    public void ToggleLock(int id)
    {
        Validate(id);
        if (!locked.Add(id)) locked.Remove(id);
    }

    public void ToggleVisible(int id)
    {
        Validate(id);
        if (Solo is int only)
        {
            // 从独显开始逐层打开时，以当前所见为准。
            Solo = null;
            hidden.Clear();
            for (int i = 0; i < Count; i++)
                if (i != only) hidden.Add(i);
        }
        if (!hidden.Add(id)) hidden.Remove(id);
    }

    public void ToggleSolo(int id)
    {
        Validate(id);
        if (Solo == id)
        {
            Solo = null;
            Target = previous;
            return;
        }
        if (Solo == null) previous = Target;
        Solo = Target = id;
    }

    // 结构增删会改变后续流号。优先按未变的前后缀匹配，再迁移唯一可识别的流。
    public void Rebind(AlphaToken[] before, AlphaToken[] after, int? changed = null)
    {
        Count = after.Length + 1;
        if (before.Length == after.Length && before.Zip(after).All(pair =>
            pair.First.Time == pair.Second.Time || pair.First.Raw == pair.Second.Raw)) return;
        var ids = new Dictionary<int, int> { [0] = 0 };
        int head = 0, a = before.Length, b = after.Length;
        int shared = Math.Min(a, b);
        // 图层控件知道增删位置。即使复制或删除的两层内容完全相同，也不会串用锁定状态。
        if (changed is > 0 && Math.Abs(a - b) == 1) shared = Math.Min(shared, changed.Value - 1);
        while (head < shared && before[head].Raw == after[head].Raw)
        {
            head++;
            ids[head] = head;
        }
        while (a > head && b > head && before[a - 1].Raw == after[b - 1].Raw)
            ids[a--] = b--;
        var remaining = after[head..b].ToLookup(t => t.Raw);
        foreach (var group in before[head..a].GroupBy(t => t.Raw))
        {
            if (group.Count() == 1 && remaining[group.Key].Count() == 1)
                ids[group.First().Stream] = remaining[group.Key].Single().Stream;
        }
        Remap(hidden);
        Remap(locked);
        previous = ids.GetValueOrDefault(previous);
        if (Solo is int only && !ids.ContainsKey(only))
        {
            Solo = null;
            Target = previous;
        }
        else
        {
            Target = ids.GetValueOrDefault(Target);
            if (Solo != null) Solo = Target;
        }

        void Remap(HashSet<int> set)
        {
            int[] mapped = set.Where(ids.ContainsKey).Select(i => ids[i]).ToArray();
            set.Clear();
            set.UnionWith(mapped);
        }
    }
}

// 名称放在主谱开头或叠加流第一个分拍之后。直接使用现有块注释，单行流无需转换。
public static class LayerText
{
    const string prefix = "|*MaiEditor.Layer=";
    static (int Start, int Length) Label(string source, AlphaToken? stream)
    {
        int start = 0, end = source.Length;
        if (stream != null)
        {
            if (stream.Name != "叠加流" || stream.Position < 0 || stream.End > source.Length ||
                !source.AsSpan(stream.Position, stream.Raw.Length).SequenceEqual(stream.Raw))
                throw new FormatException(Ui.Tr("叠加流已变化，请重新选择"));
            end = stream.End;
            int division = stream.Position + stream.DivisionOffset;
            start = source.IndexOf('}', division, end - division) + 1;
            if (start == 0) throw new FormatException(Ui.Tr("请先在 Simai 文本中修复错误"));
        }
        while (start < end && char.IsWhiteSpace(source[start])) start++;
        if (!source.AsSpan(start, end - start).StartsWith(prefix, StringComparison.Ordinal)) return (start, 0);
        int stop = source.IndexOf("*|", start, end - start, StringComparison.Ordinal);
        return (start, stop < 0 ? 0 : stop + 2 - start);
    }

    public static string Name(string source, AlphaToken? stream)
    {
        var (start, length) = Label(source, stream);
        return length == 0 ? "" : source.Substring(start + prefix.Length, length - prefix.Length - 2);
    }

    public static string Rename(string source, AlphaToken? stream, string name)
    {
        var (start, length) = Label(source, stream);
        name = name.Trim();
        if (name.Length > 32 || name.Any(char.IsControl) || name.Contains("*|") || name.Contains("|*") || name.Contains("*@"))
            throw new FormatException(Ui.Tr("名称限 32 个字符，不能包含换行或注释分隔符"));
        return new Patch(start, length, name.Length == 0 ? "" : prefix + name + "*|").Apply(source);
    }

    public static string Duplicate(string source, AlphaToken stream)
    {
        var (start, length) = Label(source, stream);
        string copy = stream.Raw.Remove(start - stream.Position, length);
        string newline = source.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        return new Patch(stream.End, 0, newline + copy).Apply(source);
    }

    public static string Delete(string source, AlphaToken stream)
    {
        Label(source, stream);
        return new Patch(stream.Position, stream.Raw.Length, "").Apply(source);
    }
}
