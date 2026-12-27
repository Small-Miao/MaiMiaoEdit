using MaiEditor;

internal static class MergeTests
{
    public static void Run(Action<bool, string> check)
    {
        var codec = new Codec();
        string Put(string source, string raw, int stream = 0) => Edits.Insert(source, codec.Parse(source), 0, raw, stream: stream);
        const string first = "(120){16}1-3[8:1],,E";
        var merged = Put(Put(first, "2"), "1-5[8:1]");
        check(merged == "(120){16}1-3[8:1]*-5[8:1]/2,,E", "Merge across an intervening tap: " + merged);
        foreach (string head in new[] { "1", "1b", "1x", "B3" })
        {
            string source = $"(120){{16}}{head}-5[8:1],E";
            string result = Put(source, head + "-7[4:1]");
            var chart = codec.Parse(result);
            check(result == $"(120){{16}}{head}-5[8:1]*-7[4:1],E" && chart.Errors.Count == 0 && chart.Notes.Single().Slides.Count == 2,
                "Preserve the full head and both durations: " + result);
        }
        foreach ((string head, string other) in new[] { ("1?", "1?"), ("1!", "1!"), ("1", "1?"), ("1", "1@"), ("1b", "1"), ("1", "2") })
        {
            string result = Put($"(120){{16}}{head}-5[8:1],E", other + "-7[4:1]");
            check(result == $"(120){{16}}{other}-7[4:1]/{head}-5[8:1],E", "Keep separate: " + result);
        }
        foreach (var (head, a, b) in new[]
        {
            ("1", "-3[8:1]", "rp5[8:1]"),
            ("1", "Q85[8:1]", "A3B5K7[8:1]"),
            ("1", "-3[8:1]*-5[8:1]", "-7[8:1]b")
        })
        {
            string source = $"(120){{16}}{head}{a},E";
            string result = Put(source, head + b);
            var chart = codec.Parse(result);
            check(result == $"(120){{16}}{head}{a}*{b},E" && chart.Errors.Count == 0 && chart.Notes.Single().Slides.Count == 2 + a.Count(c => c == '*'),
                "Alpha grouping: " + result);
        }
        check(Put("(120){16}1~[x.png]-3[8:1],E", "1~[y.png]-5[8:1]").Contains("/1~[x.png]"), "Do not discard a different head skin");
        check(Put("(120){16}1~[x y.png]-3[8:1],E", "1~[xy.png]-5[8:1]").Contains("/1~[x y.png]"), "Whitespace in skin names is significant");
        check(Put("(120){16}A1~[2.8],E", "A1-E5[8:1]").Contains("/A1~[2.8]"), "A touch with radius is not a slide");
        const string overlay = "(120){16}@*{16}1-3[8:1],*@1-7[8:1],E";
        check(Put(overlay, "1-5[8:1]", 1) == "(120){16}@*{16}1-3[8:1]*-5[8:1],*@1-7[8:1],E", "Merge only inside the chosen stream");
        check(Put("(120){16}2`1-3[8:1],E", "1-5[8:1]") == "(120){16}1-5[8:1]/2`1-3[8:1],E", "Do not merge across backticks");
        var commented = Put("(120){16}2/1|* / ` *|-3[8:1],E", "1-5[8:1]");
        check(commented.Contains("|* / ` *|") && codec.Parse(commented).Notes.First().Raw == "1-3[8:1]*-5[8:1]", "Preserve inline comments: " + commented);
        var clip = codec.Parse("(120){32}1-5[8:1]/2/1-7[4:1],1-3[4:1]/1-7[8:1],E");
        var pasted = Edits.InsertGroup(first, codec.Parse(first), 0, clip.Notes);
        var notes = codec.Parse(pasted).Notes;
        check(notes.Select(n => n.Raw).SequenceEqual(new[] { "1-3[8:1]*-5[8:1]*-7[4:1]", "2", "1-3[4:1]*-7[8:1]" }) && notes.Last().Time == 62.5,
            "Group both existing and off-grid paste destinations: " + pasted);
        var legacy = Edits.InsertGroup(first, codec.Parse(first), 0, clip.Notes, mergeSlides: false);
        check(codec.Parse(legacy).Notes.Count == 6 && !legacy.Contains('*'), "Token-based review edits preserve separate slots");
    }
}
