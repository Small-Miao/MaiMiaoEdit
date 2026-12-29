namespace MaiEditor.Collaboration;

// 传输沿用原始正文的 UTF-16 坐标。界面合并时三份文本都采用 LF。
public static class ScriptChanges
{
    internal static bool TimingChanged(Chart before, Chart after)
    {
        static IEnumerable<(int, double, double)> Timing(Chart c) => c.Tempos.Select(t => (t.Stream, t.Time, t.Bpm));
        return !Timing(before).SequenceEqual(Timing(after));
    }

    internal static bool GridChanged(Chart before, Chart after)
    {
        // 在谱尾继续输入拍格时，保留前面已有的编号和个人撤销历史。
        static bool Different(IReadOnlyList<Cell> a, IReadOnlyList<Cell> b)
        {
            for (int i = 0; i < Math.Min(a.Count, b.Count); i++)
                if ((a[i].Stream, a[i].Time, a[i].Step) != (b[i].Stream, b[i].Time, b[i].Step)) return true;
            return false;
        }
        return Different(before.Cells, after.Cells) || Different(before.Alpha?.OverlayCells ?? [], after.Alpha?.OverlayCells ?? []);
    }

    internal static int[] Unchanged(IReadOnlyList<Note> old, IReadOnlyList<Note> notes, bool[] used)
    {
        var indices = Enumerable.Repeat(-1, notes.Count).ToArray();
        // 1/1 改成 2/1 时第二个 1 的编号不能被移到第一个物件上。
        if (old.Count == notes.Count)
            for (int i = 0; i < notes.Count; i++)
                if ((old[i].Stream, old[i].Time, old[i].Raw) == (notes[i].Stream, notes[i].Time, notes[i].Raw))
                {
                    used[i] = true;
                    indices[i] = i;
                }
        Match(old, notes, used, indices, n => (n.Stream, n.Time, n.Raw));
        return indices;
    }

    // 先保留原样的同拍物件（包括重复键和同头分支），再按出现顺序匹配同拍替换。
    internal static void Match<TKey>(IReadOnlyList<Note> old, IReadOnlyList<Note> notes, bool[] used, int[] indices,
        Func<Note, TKey> key) where TKey : notnull
    {
        var pool = Enumerable.Range(0, old.Count).Where(i => !used[i]).GroupBy(i => key(old[i]))
            .ToDictionary(g => g.Key, g => new Queue<int>(g));
        for (int i = 0; i < notes.Count; i++)
            if (indices[i] < 0 && pool.TryGetValue(key(notes[i]), out var group) && group.TryDequeue(out int index))
            {
                indices[i] = index;
                used[index] = true;
            }
    }

    // 与房主端的首次匹配一致。仅短暂占用将被修改或删除的已有物件，绝不以空列表申请整谱。
    public static NoteKey[] Targets(Chart before, Chart after, LevelMap map)
    {
        if (TimingChanged(before, after) || GridChanged(before, after)) return [];
        var old = Edits.Expand(before.Notes);
        if (old.Count != map.Keys.Length) return [];
        var notes = Edits.Expand(after.Notes);
        var used = new bool[old.Count];
        Unchanged(old, notes, used);
        var targets = map.Keys.Where((_, i) => !used[i]).Take(4097).ToArray();
        return targets.Length > 4096 ? [] : targets;
    }

    public static Patch Between(string before, string after)
    {
        int start = before.AsSpan().CommonPrefixLength(after);
        if (start > 0 && char.IsHighSurrogate(before[start - 1])) start--;
        int end = 0;
        while (end < before.Length - start && end < after.Length - start && before[^(end + 1)] == after[^(end + 1)]) end++;
        if (end > 0 && char.IsLowSurrogate(before[^end])) end--;
        return new(start, before.Length - start - end, after.Substring(start, after.Length - start - end));
    }

    // 只合并有明确分隔边界的改动。不能将同一音符的两个局部修改拼成意外的新音符。
    public static bool TryMerge(string basis, string local, string remote, out string merged)
    {
        merged = local;
        if (local == remote || remote == basis) return true;
        if (local == basis) { merged = remote; return true; }
        var a = Between(basis, local);
        var b = Between(basis, remote);
        var (left, right) = a.Start < b.Start ? (a, b) : (b, a);
        int gap = left.Start + left.Count;
        // 同一条注释或字幕中的逗号不是拍格边界。不要合成双方都没写过的指令。
        if (gap < right.Start && basis.AsSpan(gap, right.Start - gap).Contains(',') &&
            HasBoundary(basis, gap, right.Start) &&
            HasBoundary(left == a ? local : remote, left.Start + left.Text.Length, right.Start + left.Text.Length - left.Count))
        {
            merged = left.Apply(right.Apply(basis));
            return true;
        }
        // 多处改动按同一拍格对齐。遇到注释、路径、字幕或不完整的分隔结构时保守地保留草稿。
        if (basis.AsSpan().Count(',') > 60000 || basis.AsSpan().IndexOfAny('|', '"') >= 0 ||
            local.AsSpan().IndexOfAny('|', '"') >= 0 || remote.AsSpan().IndexOfAny('|', '"') >= 0) return false;
        var original = basis.Split(',');
        var mine = local.Split(',');
        var theirs = remote.Split(',');
        if (original.Length != mine.Length || original.Length != theirs.Length) return false;
        for (int i = 0; i < original.Length; i++)
        {
            if (mine[i] == original[i]) mine[i] = theirs[i];
            else if (theirs[i] != original[i] && mine[i] != theirs[i])
            {
                if (!MergeChord(original[i], mine[i], theirs[i], out string chord)) return false;
                mine[i] = chord;
            }
        }
        merged = string.Join(',', mine);
        return true;
    }

    static bool HasBoundary(string text, int from, int to)
    {
        int start = text.AsSpan(0, from).LastIndexOf('\n') + 1;
        bool quote = false, comment = false;
        for (int i = start; i < to; i++)
        {
            char c = text[i];
            if (c == '\n') comment = quote = false;
            if (comment) continue;
            if (c == '"') quote = !quote;
            if (quote) continue;
            if (c == '|' && i + 1 < text.Length && text[i + 1] == '|') comment = true;
            if (c == ',' && i >= from) return true;
        }
        return false;
    }

    static bool MergeChord(string basis, string local, string remote, out string result)
    {
        result = local;
        if (new[] { basis, local, remote }.Any(s => s.IndexOfAny(['|', '"', '<', '>', '\\']) >= 0)) return false;
        var original = basis.Split('/');
        var mine = local.Split('/');
        var theirs = remote.Split('/');
        if (original.Length != mine.Length || original.Length != theirs.Length) return false;
        for (int i = 0; i < original.Length; i++)
            if (mine[i] == original[i]) mine[i] = theirs[i];
            else if (theirs[i] != original[i] && mine[i] != theirs[i]) return false;
        result = string.Join('/', mine);
        return true;
    }

    public static int Track(string before, string after, int position)
    {
        if (before == after) return position;
        var delta = Between(before, after);
        if (position <= delta.Start) return position;
        if (position >= delta.Start + delta.Count) return position + delta.Text.Length - delta.Count;
        // 多段同时变化时，优先跟随原来的拍格和格内偏移。
        if (before.AsSpan().Count(',') == after.AsSpan().Count(','))
        {
            int cell = before.AsSpan(0, position).Count(',');
            int start = 0;
            for (int i = 0; i < cell; i++) start = after.IndexOf(',', start) + 1;
            int end = after.IndexOf(',', start);
            int column = position - before.AsSpan(0, position).LastIndexOf(',') - 1;
            return Math.Min(start + column, end < 0 ? after.Length : end);
        }
        return delta.Start + delta.Text.Length;
    }
}
