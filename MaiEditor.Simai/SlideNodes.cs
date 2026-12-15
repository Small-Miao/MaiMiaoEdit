namespace MaiEditor;

public enum NodeKind
{
    Start, Turn, Curve, End
}
public readonly record struct SlideNode(int Branch, int Part, NodeKind Kind);

public sealed partial class Codec
{
    // 只替换指定分支的起点、折返点或轨迹词元，保留其他分支、分段时长和修饰符。
    public static string EditNode(Note original, SlideNode node, int lane, string? shape = null)
    {
        var raw = original.Raw;
        if (node.Kind == NodeKind.Start)
            raw = lane + raw[1..];
        else
        {
            var part = original.Slides[node.Branch].Parts[node.Part];
            var token = part;
            if (node.Kind == NodeKind.End)
                token = part with
                {
                    To = lane
                };
            if (node.Kind == NodeKind.Turn)
                token = part with
                {
                    Via = lane
                };
            if (node.Kind == NodeKind.Curve)
            {
                int to = shape is "s" or "z" or "w" ? (part.From + 3) % 8 + 1 : part.To;
                int via = 0;
                if (shape == "V")
                {
                    int d = (to - part.From + 8) % 8;
                    via = (part.From + (d < 4 ? 5 : 1)) % 8 + 1;
                }
                token = part with
                {
                    Shape = shape!,
                    Via = via,
                    To = to
                };
            }
            int pos = note.Match(raw).Groups["tail"].Index;
            for (int i = 0; i < node.Branch; i++)
                pos = raw.IndexOf('*', pos) + 1;
            for (int i = 0; i < node.Part; i++)
                pos += segment.Match(raw, pos).Length;
            int count = SlideDraft.Token(part).Length;
            raw = raw.Remove(pos, count).Insert(pos, SlideDraft.Token(token));
        }
        ParseNote(raw, original.Position, original.Time, 500);
        return raw;
    }
}
