using System.Runtime.CompilerServices;

namespace MaiEditor;

public static partial class Edits
{
    sealed record Branch(Note Parent, int Index, string Text, int Offset)
        : Note(Parent.Time, Text, Offset, Parent.Zone, Parent.Lane, Parent.Flags, 0, [Parent.Slides[Index]]);

    static readonly ConditionalWeakTable<Note, Note[]> visual = new();

    public static Note Source(Note n) => n is Branch b ? b.Parent : n;
    public static int BranchIndex(Note n) => n is Branch b ? b.Index : -1;

    static string Prefix(Note n)
    {
        var path = AlphaNodes.Read(n.Raw).FirstOrDefault(p => p.Kind is AlphaPart.Shape or AlphaPart.CodeShape or AlphaPart.CodePoint);
        return n.Raw[..path.Start];
    }

    public static string? SlideHead(Note n) => n.Slides.Count != 0 && !n.Hidden && !n.Carrier &&
        Prefix(n) is { Length: > 0 } head ? head : null;

    public static IReadOnlyList<Note> VisualNotes(Note n) => n.Slides.Count < 2 ? [n] : visual.GetValue(n, Split);

    public static List<Note> Expand(IEnumerable<Note> notes)
    {
        var result = new List<Note>();
        foreach (var note in notes)
            if (note.Slides.Count < 2) result.Add(note);
            else result.AddRange(VisualNotes(note));
        return result;
    }

    static Note[] Split(Note n)
    {
        string head = Prefix(n);
        var paths = n.Raw[head.Length..].Split('*');
        if (head.Length == 0 || paths.Length != n.Slides.Count) return [n];
        var notes = new Note[paths.Length];
        int offset = n.Position;
        for (int i = 0; i < paths.Length; i++)
        {
            notes[i] = new Branch(n, i, head + paths[i], offset)
            {
                Stream = n.Stream, Speed = n.Speed, Each = n.Each, StreamEach = n.StreamEach, Alpha = n.Alpha
            };
            offset += paths[i].Length + 1 + (i == 0 ? head.Length : 0);
        }
        return notes;
    }

    static (Note Note, string Raw) EditBranches(Note parent, IEnumerable<(Note Note, string Raw)> edits)
    {
        var paths = VisualNotes(parent).Select(n => n.Raw).ToArray();
        foreach (var (note, raw) in edits) paths[BranchIndex(note)] = raw;
        return (parent, SlideMerge.Join(paths.Where(raw => raw.Length != 0)));
    }
}
