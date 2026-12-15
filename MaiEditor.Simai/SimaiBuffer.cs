namespace MaiEditor;

// 以 LF 为编辑坐标，回写时恢复原谱面的换行符。
public sealed class SimaiBuffer
{
    public string Text { get; private set; } = "";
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
    public int[] Offsets { get; private set; } = [];
    public int Row => Array.BinarySearch(Offsets, Caret) is var i && i >= 0 ? i : ~i - 1;
    public int Column => Caret - Offsets[Row];
    public SimaiBuffer(string text, int position = 0) => Reset(text, position);
    public void Reset(string text, int position)
    {
        Text = text.ReplaceLineEndings("\n");
        Lines = Text.Split('\n');
        Offsets = new int[Lines.Length];
        for (int i = 1; i < Lines.Length; i++)
            Offsets[i] = Offsets[i - 1] + Lines[i - 1].Length + 1;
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
        Reset(Text[..Start] + value + Text[End..], Start + value.Length);
    }
    public void Delete(bool back)
    {
        if (Start == End)
            Move(Caret + (back ? -1 : 1), true);
        Insert("");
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
