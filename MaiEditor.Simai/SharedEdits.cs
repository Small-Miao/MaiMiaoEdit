// 以原始物件序号构造事务，在重新解析后验证每个物件的身份与时间。
using MajdataCore;
namespace MaiEditor;

public readonly record struct NoteEdit(int Index, string Raw, double Time, bool Duplicate = false, int Stream = 0);
public sealed record EditedChart(string Body, Chart Chart, int[] Origins);

public static class SharedEdits
{
    // 只允许贴图属性内的空格和目录分隔符，不能通过一次修改注入第二个音符。
    static bool SingleNote(string raw)
    {
        bool checkSkin = false;
        foreach (char c in raw)
        {
            if (char.IsControl(c) || c is ',' or '\u0060' or '&' or '|' or '{' or '}') return false;
            checkSkin |= c == '/' || char.IsWhiteSpace(c);
        }
        if (!checkSkin) return true;
        if (NoteSlotParser.SplitTopLevel(raw).Count != 1) return false;
        var skins = AlphaNodes.Read(raw).Where(p => p.Kind == AlphaPart.Skin &&
            SlidePathParser.IsSkinPathUsable(p.Value, out _)).ToArray();
        for (int i = 0; i < raw.Length; i++)
            if ((raw[i] == '/' || char.IsWhiteSpace(raw[i])) && !skins.Any(p => i >= p.Start && i < p.End)) return false;
        return true;
    }

    // Origins 非负值指向原物件，负值用按位取反的操作序号指向新增或移动的物件。
    public static EditedChart Apply(string body, Chart chart, double first, IReadOnlyList<NoteEdit> edits)
    {
        if (chart.Errors.Count != 0 || edits.Count is < 1 or > 4096)
            throw new FormatException(Ui.Tr("无效的编辑批次"));
        var changedGrids = new Dictionary<int, Chart> { [0] = chart };
        var changes = new Dictionary<int, int>(edits.Count);
        var additions = new List<(int Origin, Note Note)>();
        for (int i = 0; i < edits.Count; i++)
        {
            var e = edits[i];
            if (e.Index < -1 || e.Index >= chart.Notes.Count || (e.Index >= 0 && !changes.TryAdd(e.Index, i)))
                throw new FormatException(Ui.Tr("物件编号重复或无效"));
            if (e.Raw == null || e.Raw.Length > 2048 || !double.IsFinite(e.Time) || Math.Abs(e.Time) > 86400000 ||
                !SingleNote(e.Raw))
                throw new FormatException(Ui.Tr("无效的物件内容或时间"));
            if (e.Raw.Length == 0)
            {
                if (e.Index < 0 || e.Duplicate)
                    throw new FormatException(Ui.Tr("缺少物件内容"));
                continue;
            }
            // 已有物件按服务端编号确定归属。只有新增物件或撤销删除才使用请求里的流号。
            int stream = e.Index >= 0 ? chart.Notes[e.Index].Stream : e.Stream;
            if (!changedGrids.TryGetValue(stream, out var local))
                changedGrids[stream] = local = AlphaEditing.Stream(chart, stream);
            var parsed = Codec.ParseNote(e.Raw, 0, e.Time, local.At(e.Time).Beat);
            if (e.Duplicate && (e.Index < 0 || chart.Notes[e.Index].Raw != e.Raw || chart.Notes[e.Index].Time != e.Time))
                throw new FormatException(Ui.Tr("原位复制目标已改变"));
            if (e.Index == -1 || Math.Abs(chart.Notes[e.Index].Time - e.Time) > .00001)
                additions.Add((~i, stream == parsed.Stream ? parsed : parsed with { Stream = stream }));
        }
        var kept = new List<(int Origin, Note Note)>(chart.Notes.Count + edits.Count);
        var remove = new HashSet<int>(additions.Select(a => ~a.Origin));
        for (int i = 0; i < chart.Notes.Count; i++)
        {
            var old = chart.Notes[i];
            if (!changes.TryGetValue(i, out int edit))
                kept.Add((i, old));
            else if (edits[edit].Duplicate)
            {
                kept.Add((i, old));
                kept.Add((~edit, old));
            }
            else if (!remove.Contains(edit) && edits[edit].Raw.Length > 0)
                kept.Add((i, old with { Raw = edits[edit].Raw }));
        }

        string next = Edits.ReplaceGroup(body, changes.Select(pair =>
        {
            var note = chart.Notes[pair.Key];
            var edit = edits[pair.Value];
            string raw = remove.Contains(pair.Value) ? "" : edit.Raw;
            return (note, edit.Duplicate ? raw + "/" + raw : raw);
        }));

        var codec = new Codec();
        if (additions.Count > 0)
        {
            int pending = 0;
            foreach (var batch in additions.GroupBy(a => a.Note.Stream))
            {
                var grid = next == body ? chart : codec.Parse(next, first);
                var incoming = batch.Select(a => a.Note).OrderBy(n => n.Time).ToArray();
                var slots = AlphaEditing.Stream(grid, batch.Key).Cells.Select(c => Math.Round(c.Time, 5)).ToHashSet();
                pending += incoming.Select(n => Math.Round(n.Time, 5)).Distinct().Count(t => !slots.Contains(t));
                if (pending > 128)
                    throw new FormatException(Ui.Tr("本次新增的非拍格过多，请分批粘贴"));
                next = Edits.InsertGroup(next, grid, incoming[0].Time, incoming, batch.Key, mergeSlides: false);
            }
        }

        var result = codec.Parse(next, first);
        if (result.Errors.Count > 0)
            throw new FormatException(result.Errors[0].DisplayMessage);
        // 同拍新增写在原词元之前。不能根据内容猜测重复音符的身份。
        var expected = additions.Count == 0 ? kept :
            additions.Concat(kept).OrderBy(x => Math.Round(x.Note.Time, 5)).ToList();
        if (result.Notes.Count != expected.Count)
            throw new FormatException(Ui.Tr("物件数量不一致，请改用 Simai 文本编辑"));
        // 同拍的流在原文中可以交错。流内新增物件排最前，流间顺序以回读位置为准。
        var byStream = chart.Alpha?.Streams.Length is not > 0 ? null :
            expected.GroupBy(x => x.Note.Stream).ToDictionary(g => g.Key, g => new Queue<(int Origin, Note Note)>(g));
        var origins = new int[expected.Count];
        for (int i = 0; i < expected.Count; i++)
        {
            var n = result.Notes[i];
            var item = expected[i];
            if (byStream != null && (!byStream.TryGetValue(n.Stream, out var queue) || !queue.TryDequeue(out item)) ||
                n.Stream != item.Note.Stream || n.Raw != item.Note.Raw || Math.Abs(n.Time - item.Note.Time) > .0001)
                throw new FormatException(Ui.Tr("这次操作会影响相邻物件，请改用 Simai 文本编辑"));
            origins[i] = item.Origin;
        }
        return new(next, result, origins);
    }
}
