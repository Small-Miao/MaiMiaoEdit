using System.Text;
using System.Text.RegularExpressions;
using MajdataCore;

namespace MaiEditor;

public static class SlideMerge
{
    static readonly Regex comments = new(@"\|\|[^\r\n]*|\|\*[\s\S]*?\*\|", RegexOptions.NonBacktracking);

    static string? Head(string raw)
    {
        if (!raw.Contains(']')) return null;
        try { return Edits.SlideHead(Codec.ParseNote(raw, 0, 0, 500)); }
        catch (FormatException) { return null; }
    }

    public static string Join(IEnumerable<string> raws)
    {
        var parts = new List<StringBuilder>();
        var groups = new Dictionary<string, StringBuilder>();
        foreach (string raw in raws)
        {
            string? head = Head(raw);
            if (head != null && groups.TryGetValue(head, out var group))
                group.Append('*').Append(raw.AsSpan(head.Length));
            else
            {
                var part = new StringBuilder(raw);
                parts.Add(part);
                if (head != null) groups.Add(head, part);
            }
        }
        return string.Join("/", parts);
    }

    internal static string Normalize(string raw) => raw.Contains(']') && raw.Contains('/') && !raw.Contains('`')
        ? Join(NoteSlotParser.SplitTopLevel(raw)) : raw;

    internal static IEnumerable<(Note, string)> Regroup(Chart chart, IEnumerable<(Note Note, string Raw)> edits)
    {
        var changes = edits.ToDictionary(e => e.Note, e => e.Raw);
        var targets = new Dictionary<(int, double, string), List<Note>>();
        foreach (var (n, raw) in changes)
            if (Head(raw) is { } head && head != Edits.SlideHead(n))
                targets.TryAdd((n.Stream, n.Time, head), []);
        if (targets.Count != 0)
        {
            var times = targets.Keys.Select(k => k.Item2).ToHashSet();
            foreach (var n in chart.Notes)
            {
                if (!times.Contains(n.Time) || n.Slides.Count == 0 && !changes.ContainsKey(n)) continue;
                var parts = changes.ContainsKey(n) ? [n] : Edits.VisualNotes(n);
                foreach (var part in parts)
                {
                    string? head = changes.TryGetValue(part, out var raw) ? Head(raw) : Edits.SlideHead(part);
                    if (head != null && targets.TryGetValue((n.Stream, n.Time, head), out var group)) group.Add(part);
                }
            }
            foreach (var group in targets.Values.Where(g => g.Count > 1))
            {
                changes[group[0]] = Join(group.Select(n => changes.GetValueOrDefault(n, n.Raw)));
                foreach (var n in group.Skip(1)) changes[n] = "";
            }
        }
        return changes.Select(p => (p.Key, p.Value));
    }

    static bool Trivia(char c, ref int depth)
    {
        if (c == '[') depth++;
        else if (c == ']') depth--;
        return depth == 0 && char.IsWhiteSpace(c);
    }

    // Only the part before the first stagger belongs to the insertion time. Mask
    // comments for token boundaries, but splice the original text into the result.
    internal static string Place(string raw, string cell)
    {
        if (cell.Length == 0) return raw;
        if (!raw.Contains(']') || !cell.Contains(']') || raw.Contains('`')) return raw + "/" + cell;
        var incoming = NoteSlotParser.SplitTopLevel(raw);
        var indices = new Dictionary<string, int>();
        for (int i = 0; i < incoming.Count; i++)
            if (Head(incoming[i]) is string head) indices.Add(head, i);
        if (indices.Count == 0) return raw + "/" + cell;

        var masked = cell.Contains('|') ? comments.Replace(cell, m => new string(' ', m.Length)) : cell;
        int end = masked.IndexOf('`');
        if (end < 0) end = cell.Length;
        if (!masked.AsSpan(0, end).Contains(']')) return raw + "/" + cell;
        var remaining = new List<string>();
        var existing = new Dictionary<string, StringBuilder>();
        int start = 0;
        foreach (string token in NoteSlotParser.SplitTopLevel(masked[..end]))
        {
            string original = cell.Substring(start, token.Length);
            start += token.Length + 1;
            int depth = 0;
            string clean = token.Any(char.IsWhiteSpace) ? string.Concat(token.Where(c => !Trivia(c, ref depth))) : token;
            if (Head(clean) is not string head || !indices.ContainsKey(head))
                remaining.Add(original);
            else if (!existing.TryGetValue(head, out var group))
                existing.Add(head, new StringBuilder(original));
            else
            {
                group.Append('*');
                int skip = head.Length;
                for (int j = 0; j < token.Length; j++)
                    if (skip == 0 || Trivia(token[j], ref depth)) group.Append(original[j]);
                    else skip--;
            }
        }
        if (existing.Count == 0) return raw + "/" + cell;
        foreach (var (head, group) in existing)
        {
            int i = indices[head];
            incoming[i] = group.Append('*').Append(incoming[i].AsSpan(head.Length)).ToString();
        }
        return string.Join("/", incoming.Concat(remaining)) + cell[end..];
    }
}
