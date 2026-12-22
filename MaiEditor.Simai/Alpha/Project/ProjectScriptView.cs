namespace MaiEditor;

// 标准编辑图、合流结果、增强源码三套坐标均为 UTF-16。只在换稿时建行索引。
public sealed class ProjectScriptView
{
    public AlphaBuild Reference { get; }
    public AlphaBuild? Output { get; }
    public string Text => Output?.Text ?? Reference.Difficulty.Source;
    public string Summary => Output == null ? $"{Reference.Difficulty.Layers.Length} 个逻辑图层" :
        $"{Reference.Difficulty.Layers.Length} 个逻辑图层 → {Output.PhysicalStreams} 条叠加流" +
        (Output.Verified ? " · 等价校验通过" : " · 保留原流");
    readonly SimaiPlayhead playhead;
    readonly int[] lines, standardLines;
    SourceLink? last;

    public ProjectScriptView(AlphaBuild reference, AlphaBuild? output = null)
    {
        Reference = reference;
        Output = output;
        playhead = new((output ?? reference).Chart);
        lines = Lines(Text);
        standardLines = output != null ? lines : Lines(reference.Text);
    }

    static int[] Lines(string text)
    {
        int[] result = new int[text.AsSpan().Count('\n') + 1];
        for (int i = 0, line = 1; i < text.Length; i++)
            if (text[i] == '\n') result[line++] = i + 1;
        return result;
    }

    public static int NativeOffset(string text, int lf)
    {
        int end = Math.Clamp(lf,0,text.Length);
        for (int i = 0; i < end && end < text.Length; i++)
            if (text[i] == '\r' && text[i+1] == '\n') end++;
        return end;
    }

    public int Position(SourceLink link)
    {
        last = link;
        if (Output == null) return link.Source.Start;
        string raw = Reference.Text.Substring(link.Start,link.Length);
        return Output.Map.Match(link,raw,Output.Text)?.Start ?? 0;
    }

    public int FromReference(int index) => Reference.Map.ToSource(index) is { } link ? Position(link) : 0;

    public SourceLink? Locate(int position)
    {
        SourceLink? match;
        if (Output == null)
        {
            match = last is { } prior && prior.Source.Start == position ? prior : Reference.Map.ToStandard(position);
            if (match != null) playhead.Locate(match.Value.Start);
        }
        else
        {
            playhead.Locate(position);
            var entry = Output.Map.ToSource(position);
            if (entry == null) return null;
            var link = entry.Value;
            match = Reference.Map.Match(link,Text.Substring(link.Start,link.Length),Reference.Text);
        }
        return last = match;
    }

    public SimaiHighlight At(double time)
    {
        var cell = playhead.At(time,(Output ?? Reference).Text,standardLines);
        if (Output != null || cell.Length == 0) return cell;
        int offset = standardLines[cell.Row] + cell.Column;
        var source = Reference.Map.ToSource(offset)?.Source;
        if (source == null || source.Value.Kind == "layer")
        {
            // 拍号和分拍有时位于音符之前，搜索仅限当前格。
            for (int i = 1; i < Math.Min(96,cell.Length); i++)
            {
                source = Reference.Map.ToSource(offset+i)?.Source;
                if (source is { Kind: not "layer" }) break;
            }
        }
        if (source is not { Kind: not "layer" } range || range.Start < 0 || range.Start >= Text.Length) return default;
        int row = Array.BinarySearch(lines,range.Start);
        if (row < 0) row = ~row - 1;
        int end = Math.Min(range.End,row+1 == lines.Length ? Text.Length : lines[row+1]-1);
        if (end > range.Start && Text[end-1] == '\r') end--;
        return end <= range.Start ? default : new(row,range.Start-lines[row],end-range.Start);
    }
}
