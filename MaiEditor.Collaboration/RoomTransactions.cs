// 服务器执行语义操作并产生逐人撤销记录。不会用旧全文覆盖其他成员的局部变更。
using System.Text.RegularExpressions;
namespace MaiEditor.Collaboration;

public sealed partial class RoomBoard
{
    sealed record Inverse(RoomEdit Edit, HashSet<long>? Restore, Dictionary<long, long>? Previous)
    {
        public long Music => Edit.Music;
        public int Size => Edit.Text?.Length ?? Edit.Script?.Text.Length ?? Edit.Changes?.Sum(m => m.Raw.Length + 64) ?? 0;
    }
    sealed record Update(Sheet Sheet, Inverse Reverse, long[] Selection);
    sealed class PersonalHistory
    {
        public List<Inverse> Undo { get; } = [];
        public List<Inverse> Redo { get; } = [];
    }
    readonly Dictionary<Guid, PersonalHistory> histories = [];
    PersonalHistory GetHistory(Guid member)
    {
        if (!histories.TryGetValue(member, out var history))
            histories[member] = history = new();
        return history;
    }

    // 连续编辑同一物件时，只重接本人操作的直接前驱版本。
    static void RebaseOwnHistory(List<Inverse> stack, Inverse old, Inverse newer)
    {
        if (old.Previous == null || newer.Edit.Changes == null) return;
        var updated = newer.Edit.Changes.ToDictionary(m => m.Id);
        foreach (var step in stack.AsEnumerable().Reverse())
        {
            if (step.Edit.Level != old.Edit.Level) continue;
            if (step.Edit.Changes is not { } changes || step.Edit.Epoch != old.Edit.Epoch) break;
            for (int i = 0; i < changes.Length; i++)
            {
                var item = changes[i];
                if (updated.Remove(item.Id, out var change) && old.Previous.TryGetValue(item.Id, out long previous) &&
                    previous == item.Version)
                    changes[i] = item with { Version = change.Version };
            }
            if (updated.Count == 0) break;
        }
    }

    Update EditNotes(RoomEdit edit, long version, HashSet<long>? restore)
    {
        if (edit.Changes is not { Length: > 0 and <= 4096 } changes || changes.Any(c => c == null || c.Id < 0 || c.Raw == null))
            throw new FormatException(Ui.Tr("无效的物件操作"));
        var map = Current.Map(edit.Level);
        var doc = new Document(Current.Source) { Level = edit.Level };
        var chart = doc.Read();
        var notes = Edits.Expand(chart.Notes);
        var indices = map.Keys.Select((key, i) => (key.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var operations = new NoteEdit[changes.Length];
        var reverse = new List<Mutation>();
        var deleted = new HashSet<long>();
        var previous = new Dictionary<long, long>();
        var allocated = new long[changes.Length];
        var changed = new HashSet<int>();
        for (int i = 0; i < changes.Length; i++)
        {
            var mutation = changes[i];
            int index = -1;
            bool restoring = restore?.Contains(mutation.Id) == true;
            if (restoring && indices.ContainsKey(mutation.Id))
                throw new FormatException(Ui.Tr("物件已经存在，无法重复恢复"));
            if (!restoring && mutation.Id != 0 &&
                (!indices.TryGetValue(mutation.Id, out index) || map.Keys[index].Version != mutation.Version))
                throw new FormatException(Ui.Tr("物件已被修改或删除，操作未覆盖他人的改动"));
            if (index >= 0 && !mutation.Duplicate)
            {
                var prior = notes[index];
                previous[mutation.Id] = mutation.Version;
                reverse.Add(new(mutation.Id, version, prior.Raw, prior.Time, Stream: prior.Stream));
                if (mutation.Raw.Length == 0) deleted.Add(mutation.Id);
                changed.Add(index);
                allocated[i] = mutation.Id;
            }
            else
            {
                long id = restoring ? mutation.Id : Sheet.Identity(edit.Level, version, i);
                allocated[i] = id;
                reverse.Add(new(id, version, "", mutation.Time));
            }
            operations[i] = new(index, mutation.Raw, mutation.Time, mutation.Duplicate, mutation.Stream);
        }
        var output = SharedEdits.Apply(doc.Get(doc.Key), chart, (double)doc.FirstMilliseconds(edit.Level), operations, notes);
        Sheet.Verify(output.Chart);
        var keys = output.Origins.Select(origin => origin < 0 ? new NoteKey(allocated[~origin], version) :
            changed.Contains(origin) ? map.Keys[origin] with { Version = version } : map.Keys[origin]).ToArray();
        var levels = Current.Levels.ToArray();
        levels[edit.Level - 1] = new(map.Epoch, version, keys);
        var source = Document.Set(Current.Source, doc.Key, output.Body);
        if (Current.Source == source) throw new FormatException(Ui.Tr("物件没有变化"));
        if (keys.Length > 30000 || levels.Sum(l => l.Keys.Length) > 60000) throw new FormatException(Ui.Tr("协作物件数已达上限"));
        var next = Sheet.Pack(version, source, levels);
        var back = new RoomEdit(Guid.Empty, edit.Level, map.Epoch, version, Music, EditKind.Notes, reverse.ToArray());
        return new(next, new(back, deleted, previous), allocated.Where(id => !deleted.Contains(id)).ToArray());
    }

    Update EditText(RoomEdit edit, long version, RoomRole role)
    {
        if (edit.Text == null || edit.Text.Length > 768 * 1024) throw new FormatException(Ui.Tr("文本过长或为空"));
        if (edit.Kind == EditKind.Project)
        {
            if (edit.Basis != Current.Revision || edit.Text == Current.Source)
                throw new FormatException(Ui.Tr("项目有新修改，请刷新后重试"));
            var project = Sheet.Create(edit.Text, version);
            project.Validate();
            var undo = new RoomEdit(Guid.Empty, edit.Level, version, version, Music, EditKind.Project, Text: Current.Source);
            return new(project, new(undo, null, null), []);
        }
        if (edit.Kind != EditKind.Level || Current.Map(edit.Level).LastEdit > edit.Basis ||
            Regex.IsMatch(edit.Text, @"(?m)^[ \t]*&"))
            throw new FormatException(Ui.Tr("难度有新修改，或包含额外字段"));
        var doc = new Document(Current.Source) { Level = edit.Level };
        string original = doc.Get(doc.Key);
        if (original == edit.Text || string.IsNullOrWhiteSpace(edit.Text)) throw new FormatException(Ui.Tr("内容为空或未变化"));
        var source = Document.Set(doc.Text, doc.Key, edit.Text);
        Sheet.GuardSource(source);
        if (role != RoomRole.Host)
        {
            if (original == "") throw new FormatException(Ui.Tr("请由房主创建难度"));
            static IEnumerable<(double, double)> Timing(Chart c) => c.Tempos.Select(t => (t.Time, t.Bpm));
            if (!Timing(doc.Read()).SequenceEqual(Timing(Sheet.Read(source, edit.Level))))
                throw new FormatException(Ui.Tr("只有房主可以修改 Timing"));
        }
        var levels = Current.Levels.ToArray();
        levels[edit.Level - 1] = Sheet.BuildMap(source, edit.Level, version);
        if (levels.Sum(l => l.Keys.Length) > 60000) throw new FormatException(Ui.Tr("协作物件数已达上限"));
        var next = Sheet.Pack(version, source, levels);
        var reverse = new RoomEdit(Guid.Empty, edit.Level, version, version, Music, EditKind.Level, Text: original);
        return new(next, new(reverse, null, null), []);
    }

    public NoteLink Link(int level, long id)
    {
        int i = Array.FindIndex(Current.Map(level).Keys, k => k.Id == id);
        if (i < 0) throw new FormatException(Ui.Tr("要分享的物件已删除或难度已重建"));
        var n = Edits.Expand(Sheet.Read(Current.Source, level).Notes)[i];
        string label = n.Raw.Length <= 44 ? n.Raw : n.Raw[..43] + "…";
        return new(level, id, n.Time, NoteTracks.Lane(n), n.Kind, label);
    }
}
