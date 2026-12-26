// 离线审计不依赖某次房间的物件编号。重复音符逐项匹配，保留文本序号和两端各自的实际时刻。
namespace MaiEditor;

public enum ChangeKind { Added, Removed, Modified, Moved, Timing, Field }
public sealed record ChartPoint(double Time, int Lane, string Raw, int Index = -1);
public sealed record ChartChange(ChangeKind Kind, ChartPoint? Before, ChartPoint? After)
{
    public double Time => (After ?? Before!).Time;
    public int Lane => (After ?? Before!).Lane;
}

public static class ChartComparison
{
    static long Tick(double value) => (long)Math.Round(value * 1000);

    public static ChartChange[] Compare(Chart before, Chart after)
    {
        var changes = new List<ChartChange>();
        var old = before.Notes;
        var next = after.Notes;
        bool[] usedOld = new bool[old.Count], usedNext = new bool[next.Count];
        ChartPoint Point(Note n, int i) => new(n.Time, NoteTracks.Lane(n), n.Raw, i);
        void Pair(int i, int j)
        {
            var a = old[i];
            var b = next[j];
            usedOld[i] = usedNext[j] = true;
            bool same = a.Raw == b.Raw && Tick(a.Hold) == Tick(b.Hold) &&
                Math.Abs(a.Speed - b.Speed) < .000001 && a.Slides.Count == b.Slides.Count &&
                a.Slides.Zip(b.Slides).All(t => Tick(t.First.Delay) == Tick(t.Second.Delay) &&
                    t.First.Parts.Select(p => Tick(p.Duration)).SequenceEqual(t.Second.Parts.Select(p => Tick(p.Duration))));
            bool moved = Tick(a.Time) != Tick(b.Time);
            if (same && !moved) return;
            var left = Point(a, i);
            var right = Point(b, j);
            if (a.Raw == b.Raw && !same)
            {
                left = left with { Raw = Details(a) };
                right = right with { Raw = Details(b) };
            }
            changes.Add(new(moved && same ? ChangeKind.Moved : ChangeKind.Modified, left, right));
        }
        static string Details(Note n) => $"{n.Raw}   ×{n.Speed:0.###}   {n.End - n.Time:0.##} ms";

        // 同一拍的相同词元按出现顺序抵消。剩余同键物件可识别为修饰符、时长或类型更改。
        void Match<TKey>(Func<Note, TKey> key) where TKey : notnull
        {
            var candidates = new Dictionary<TKey, Queue<int>>();
            for (int i = 0; i < old.Count; i++)
            {
                if (usedOld[i]) continue;
                var k = key(old[i]);
                if (!candidates.TryGetValue(k, out var group)) candidates[k] = group = new();
                group.Enqueue(i);
            }
            for (int j = 0; j < next.Count; j++)
                if (!usedNext[j] && candidates.TryGetValue(key(next[j]), out var group) && group.TryDequeue(out int i)) Pair(i, j);
        }
        Match(n => (Tick(n.Time), n.Raw));
        Match(n => (Tick(n.Time), n.Lane, n.Zone));

        // 同一词元若在附近出现，按时序一一配对。远距离的相同 Tap 不猜测为移动。
        var unmatched = Enumerable.Range(0, old.Count).Where(i => !usedOld[i])
            .GroupBy(i => old[i].Raw).ToDictionary(g => g.Key, g => new Queue<int>(g.OrderBy(i => old[i].Time)));
        foreach (int j in Enumerable.Range(0, next.Count).Where(i => !usedNext[i]).OrderBy(i => next[i].Time))
        {
            var n = next[j];
            if (!unmatched.TryGetValue(n.Raw, out var queue)) continue;
            while (queue.Count > 0 && old[queue.Peek()].Time < n.Time - 2000) queue.Dequeue();
            if (queue.TryPeek(out int i) && Math.Abs(old[i].Time - n.Time) <= 2000) Pair(queue.Dequeue(), j);
        }
        Match(n => (Tick(n.Time), n.Kind));
        for (int i = 0; i < old.Count; i++)
            if (!usedOld[i]) changes.Add(new(ChangeKind.Removed, Point(old[i], i), null));
        for (int j = 0; j < next.Count; j++)
            if (!usedNext[j]) changes.Add(new(ChangeKind.Added, null, Point(next[j], j)));

        var oldBpm = before.Tempos.GroupBy(t => Tick(t.Time)).ToDictionary(g => g.Key, g => g.Last());
        var newBpm = after.Tempos.GroupBy(t => Tick(t.Time)).ToDictionary(g => g.Key, g => g.Last());
        static ChartPoint? TempoPoint(Tempo? t) => t == null ? null : new(t.Time, 0, $"{Chart.Number(t.Bpm)} BPM");
        foreach (long at in oldBpm.Keys.Union(newBpm.Keys))
        {
            var a = oldBpm.GetValueOrDefault(at);
            var b = newBpm.GetValueOrDefault(at);
            if (a?.Bpm != b?.Bpm) changes.Add(new(ChangeKind.Timing, TempoPoint(a), TempoPoint(b)));
        }
        return changes.OrderBy(c => c.Time).ThenBy(c => c.Lane).ThenBy(c => c.Kind).ToArray();
    }

    // 只恢复这一项的物件词元和时刻。显示用 Raw 可能带有速度等说明，不能直接插入谱面。
    public static NoteEdit? Restore(Chart before, Chart after, ChartChange change)
    {
        if (change.Kind is ChangeKind.Timing or ChangeKind.Field) return null;
        static Note? Read(Chart source, ChartPoint? point)
        {
            if (point == null) return null;
            if (point.Index < 0 || point.Index >= source.Notes.Count) throw new InvalidOperationException(Ui.Tr("对照已更新，请重新选择"));
            var note = source.Notes[point.Index];
            if (note.Time != point.Time || NoteTracks.Lane(note) != point.Lane ||
                note.Raw != point.Raw && !point.Raw.StartsWith(note.Raw + "   ×", StringComparison.Ordinal))
                throw new InvalidOperationException(Ui.Tr("物件已变化，请重新选择"));
            return note;
        }
        var prior = Read(before, change.Before);
        var current = Read(after, change.After);
        if (prior?.Raw == current?.Raw && prior?.Time == current?.Time) return null;
        return new NoteEdit(change.After?.Index ?? -1, prior?.Raw ?? "", prior?.Time ?? current!.Time);
    }

    public static IEnumerable<ChartChange> Fields(Document before, Document after, int level)
    {
        foreach (string key in new[] { "title", "artist", "des", "first", "first_" + level, "lv_" + level, "des_" + level })
        {
            var a = before.Get(key);
            var b = after.Get(key);
            if (a != b) yield return new(ChangeKind.Field, new(0, 0, $"&{key}={a}"), new(0, 0, $"&{key}={b}"));
        }
    }
}
