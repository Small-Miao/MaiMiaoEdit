namespace MaiEditor;

// 以 LF 为编辑坐标，回写时恢复原谱面的换行符。
public sealed class SimaiBuffer
{
    public string Text { get; private set; } = "";
    public SimaiSyntax Syntax { get; } = new();
    public int Caret
    {
        get; private set;
    }
    public int Anchor
    {
        get; private set;
    }
    public int Start => Math.Min(Anchor, Caret);
    public int End => Math.Max(Anchor, Caret);
    public string Selection => Text[Start..End];
    public string[] Lines { get; private set; } = [];
    public int LongestLine { get; private set; }
    public int[] Offsets { get; private set; } = [];
    public int Row => Array.BinarySearch(Offsets, Caret) is var i && i >= 0 ? i : ~i - 1;
    public int Column => Caret - Offsets[Row];
    public SimaiBuffer(string text, int position = 0) => Reset(text, position);
    public void Reset(string text, int position) => SetText(text.ReplaceLineEndings("\n"), position, 0);

    // 历史记录保存整份谱面。用共同前后缀把光标放回本次实际编辑的位置。
    public void Restore(string raw)
    {
        string next = raw.ReplaceLineEndings("\n");
        int first = Text.AsSpan().CommonPrefixLength(next);
        if (first == Text.Length && first == next.Length) return;
        int tail = 0;
        while (Text.Length - tail > first && next.Length - tail > first && Text[^(tail + 1)] == next[^(tail + 1)]) tail++;
        SetText(next, next.Length - tail, first);
    }

    void SetText(string text, int position, int changedAt)
    {
        Syntax.Reset(text, changedAt);
        Text = text;
        Lines = Text.Split('\n');
        Offsets = new int[Lines.Length];
        LongestLine = Lines[0].Length;
        for (int i = 1; i < Lines.Length; i++)
        {
            Offsets[i] = Offsets[i - 1] + Lines[i - 1].Length + 1;
            LongestLine = Math.Max(LongestLine, Lines[i].Length);
        }
        Move(position);
    }
    public int At(int row, int column)
    {
        row = Math.Clamp(row, 0, Lines.Length - 1);
        return Offsets[row] + Math.Clamp(column, 0, Lines[row].Length);
    }
    public void Move(int position, bool extend = false)
    {
        Caret = Math.Clamp(position, 0, Text.Length);
        if (!extend)
            Anchor = Caret;
    }
    public void Insert(string value)
    {
        value = value.ReplaceLineEndings("\n");
        int start = Start;
        SetText(string.Concat(Text.AsSpan(0, start), value.AsSpan(), Text.AsSpan(End)), start + value.Length, start);
    }
    public void Delete(bool back)
    {
        if (Start == End)
            Move(Caret + (back ? -1 : 1), true);
        Insert("");
    }
    public bool FormatMeasures(int meter = 4)
    {
        var next = SimaiFormatter.ByMeasure(Text, meter);
        if (next == Text) return false;
        int caret = SimaiFormatter.Position(Text, next, Caret, Caret > Anchor);
        int anchor = SimaiFormatter.Position(Text, next, Anchor, Anchor > Caret);
        SetText(next, anchor, 0);
        Move(caret, true);
        return true;
    }
    public bool Find(string query)
    {
        if (query.Length == 0)
            return false;
        int index = Text.IndexOf(query, End, StringComparison.Ordinal);
        if (index < 0)
            index = Text.IndexOf(query, StringComparison.Ordinal);
        if (index < 0)
            return false;
        Move(index);
        Move(index + query.Length, true);
        return true;
    }
    public int ReplaceAll(string query, string replacement)
    {
        if (query == "")
            return 0;
        var next = Text.Replace(query, replacement, StringComparison.Ordinal);
        int count = 0;
        for (int i = 0; (i = Text.IndexOf(query, i, StringComparison.Ordinal)) >= 0; i += query.Length)
            count++;
        if (count > 0)
            Reset(next, Caret);
        return count;
    }
}
