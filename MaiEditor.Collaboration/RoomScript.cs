using System.Text;
using System.Text.RegularExpressions;

namespace MaiEditor.Collaboration;

public sealed partial class RoomBoard
{
    // 保留用户输入的布局、注释和 Alpha 指令。先验证正文，再从两次解析结果推导实际占用与逆操作。
    Update EditScript(Guid author, RoomEdit edit, long version, RoomRole role)
    {
        var map = Current.Map(edit.Level);
        var doc = new Document(Current.Source) { Level = edit.Level };
        string prior = doc.Get(doc.Key);
        if (map.LastEdit > edit.Basis) throw new FormatException(Ui.Tr("正文已更新，请合并后重试"));
        if (edit.Script is not { Text: not null } patch || patch.Start < 0 || patch.Count < 0 ||
            patch.Start > prior.Length - patch.Count || patch.Text.Length > 768 * 1024 ||
            patch.Start > 0 && char.IsHighSurrogate(prior[patch.Start - 1]) ||
            patch.Start + patch.Count < prior.Length && char.IsLowSurrogate(prior[patch.Start + patch.Count]))
            throw new FormatException(Ui.Tr("正文差异无效"));
        string body = patch.Apply(prior);
        if (prior.Length == 0 || body == prior || string.IsNullOrWhiteSpace(body) || body != body.TrimEnd() ||
            Regex.IsMatch(body, @"(?m)^[ \t]*&"))
            throw new FormatException(Ui.Tr("正文为空、未变化或包含额外字段"));
        string source = Document.Set(doc.Text, doc.Key, body);
        Sheet.GuardSource(source);
        var before = doc.Read();
        var after = Sheet.Read(source, edit.Level);
        bool timing = ScriptChanges.TimingChanged(before, after);
        if (timing && role != RoomRole.Host) throw new FormatException(Ui.Tr("只有房主可以修改 Timing"));

        var old = Edits.Expand(before.Notes);
        var notes = Edits.Expand(after.Notes);
        var levels = Current.Levels.ToArray();
        if (notes.Count > 30000 || levels.Sum(l => l.Keys.Length) - old.Count + notes.Count > 60000)
            throw new FormatException(Ui.Tr("协作物件数已达上限"));
        // 拍格或流结构变化可能使既有时间坐标失效，沿用整难度的版本屏障。
        bool rebuild = timing || ScriptChanges.GridChanged(before, after);
        if (rebuild)
        {
            if (edit.Lease != default) throw new FormatException(Ui.Tr("拍格已改变，请重新同步"));
            CheckOccupied(author, edit.Level, null);
            levels[edit.Level - 1] = Sheet.BuildMap(source, edit.Level, version);
            var undo = new RoomEdit(Guid.Empty, edit.Level, version, version, Music, EditKind.Script,
                Script: ScriptChanges.Between(body, prior));
            return new(Sheet.Pack(version, source, levels), new(undo, null, null), []);
        }

        var used = new bool[old.Count];
        var indices = ScriptChanges.Unchanged(old, notes, used);
        ScriptChanges.Match(old, notes, used, indices, n => (n.Stream, n.Time));

        var keys = new NoteKey[notes.Count];
        var changes = new List<Mutation>();
        var deleted = new HashSet<long>();
        var previous = new Dictionary<long, long>();
        void RememberNote(int index)
        {
            var key = map.Keys[index];
            var note = old[index];
            previous.Add(key.Id, key.Version);
            changes.Add(new(key.Id, version, note.Raw, note.Time, Stream: note.Stream));
        }
        for (int i = 0; i < notes.Count; i++)
        {
            int index = indices[i];
            if (index < 0)
            {
                keys[i] = new(Sheet.Identity(edit.Level, version, i), version);
                changes.Add(new(keys[i].Id, version, "", notes[i].Time));
                continue;
            }
            keys[i] = map.Keys[index];
            if (old[index].Raw == notes[i].Raw) continue;
            RememberNote(index);
            keys[i] = keys[i] with { Version = version };
        }
        for (int i = 0; i < old.Count; i++)
            if (!used[i])
            {
                RememberNote(i);
                deleted.Add(map.Keys[i].Id);
            }
        if (edit.Lease != default && previous.Keys.Except(leases[author].Request.Targets.Select(k => k.Id)).Any())
            throw new FormatException(Ui.Tr("正文包含占用范围之外的修改"));
        CheckOccupied(author, edit.Level, previous.Keys.ToHashSet());
        levels[edit.Level - 1] = new(map.Epoch, version, keys);
        var next = Sheet.Pack(version, source, levels);
        var reverse = new RoomEdit(Guid.Empty, edit.Level, map.Epoch, version, Music, EditKind.Script);
        // 仅改音符时以物件版本撤销，不能把他人随后改写的段落回滚。
        if (changes.Count is > 0 and <= 4096 && Layout(before, prior) == Layout(after, body))
            return new(next, new(reverse with { Kind = EditKind.Notes, Changes = changes.ToArray() }, deleted, previous), []);
        return new(next, new(reverse with { Script = ScriptChanges.Between(body, prior) }, null, null), []);
    }

    static string Layout(Chart chart, string body)
    {
        var result = new StringBuilder(body.Length);
        int at = 0;
        foreach (var note in chart.Notes.OrderBy(n => n.Position))
        {
            if (note.Position < at || !body.AsSpan(note.Position).StartsWith(note.Raw, StringComparison.Ordinal))
                return body;
            int count = note.Position - at;
            if (count == 0 || body[note.Position - 1] != '/') result.Append(body, at, count);
            else result.Append(body, at, count - 1);
            at = note.Position + note.Raw.Length;
        }
        return result.Append(body, at, body.Length - at).ToString();
    }
}
