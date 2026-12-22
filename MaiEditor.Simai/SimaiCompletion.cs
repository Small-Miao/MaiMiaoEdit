using MajdataCore;

namespace MaiEditor;

public sealed record SimaiChoice(string Label, string Example, SimaiKind Kind);

public sealed record SimaiCompletion(int Start, int End, SimaiChoice[] Choices)
{
    static readonly SimaiChoice[] notes =
    [
        new("D Tap", "1d", SimaiKind.DKey),
        new("D Hold", "7dh[4:1]", SimaiKind.DKey),
        new("D Slide", "1d-5d[4:1]", SimaiKind.DKey),
        new("Touch Slide", "B3-E5-A1[4:1]", SimaiKind.Touch),
        new("SlideCode", "1B3A5K7[4:1]", SimaiKind.Route),
        new("绕圆", "1Q37[4:1]", SimaiKind.Route),
        new("反向", "1rq5[4:1]", SimaiKind.Route),
        new("多圈", "A1>>E5[4:1]", SimaiKind.Route),
        new("噪域", "XE5[4:1]", SimaiKind.Noise),
        new("轨迹继承", "1~[5-7[4:1]]", SimaiKind.Attachment),
        new("触点半径", "E5~[3.6]", SimaiKind.Attachment),
        new("自定义贴图", "1~[skin/head.png]", SimaiKind.Attachment),
        new("叠加流", "@{4}1,2,3,4,\n", SimaiKind.Stream),
        new("多行叠加流", "@* {4}1,2,3,4, *@", SimaiKind.Stream)
    ];
    static readonly Dictionary<string, SimaiChoice[]> examples = AlphaCommandGrammar.Commands.ToDictionary(
        d => d.name, d => AlphaCommandExamples.Examples(d.name)
            .Split(" / ", StringSplitOptions.RemoveEmptyEntries)
            .Select(s => new SimaiChoice(d.name, s, SimaiSyntax.Category(d))).ToArray(), StringComparer.OrdinalIgnoreCase);
    static readonly SimaiChoice[] commands = examples.Values.Select(e => e[0]).ToArray();
    static readonly SimaiChoice[] project =
    [
        new("@layer", "@layer \"噪域\" [type=blockarea,hs=999,syncBpm] {\n@at 1:1 {16} XC[16:1],\n}", SimaiKind.Stream),
        new("@at", "@at 1:1 1{fake}", SimaiKind.Beat),
        new("@sprite", "@sprite star = \"image/star.png\"", SimaiKind.Attachment),
        new("@span", "@span [ZOOM(1.1,in=8:1,out=8:1)] {1,2,}", SimaiKind.Filter),
        new("@curve", "@curve \"主谱\" SV {\n@at 1:1 => 1 --(sineinout)--> @at 2:1 => 0.5\n}", SimaiKind.Display),
        new("@repeat", "@repeat(8,step=16:1,rotate=+1) { XD1[16:1] }", SimaiKind.Stream),
        new("@macro", "@macro hit(amp=1) { <BLOOM*(Instant,0.8*amp,8:1)> }", SimaiKind.Command),
        new("@use", "@use hit(1)", SimaiKind.Command),
        new("@preset", "@preset impact(at=1:1,scale=1)", SimaiKind.Filter),
        new("@event", "@event \"主谱\"(at=0b) <ZOOM*(Instant,1.1,8:1)>", SimaiKind.Filter)
    ];
    static readonly SimaiChoice[] attributes = new[] { "fake", "color=FF4466", "hs=0.5", "alpha=0.8", "angle=45",
        "spawn=-4.8", "destroy=4.8", "size=1", "alphav=[0,1@1b,0@2b]", "alpha.tapline=0" }
        .Select(v => new SimaiChoice(v.Split('=')[0],v,SimaiKind.Argument)).ToArray();
    static readonly SimaiChoice[] all = [.. notes, .. commands];

    static readonly SimaiChoice[] plusAll = [.. project, .. all];
    internal static bool PlusWord(ReadOnlySpan<char> word)
    {
        foreach (var item in project)
            if (word.Equals(item.Label,StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    public void Apply(SimaiBuffer buffer, int index)
    {
        buffer.Move(Start);
        buffer.Move(End, true);
        buffer.Insert(Choices[index].Example);
    }

    static bool Name(char c) => char.IsAsciiLetterOrDigit(c) || c == '_';
    static bool Header(SimaiKind kind) => kind is SimaiKind.Command or SimaiKind.Filter
        or SimaiKind.Media or SimaiKind.Display or SimaiKind.Unknown;

    // 输入指令头时提示名称。已有参数时只替换名字；星号后给出来自同一描述表的可执行示例。
    public static SimaiCompletion? At(SimaiBuffer buffer, bool manual = false, bool plus = false)
    {
        int cursor = buffer.Caret;
        string text = buffer.Text;
        if (buffer.Start != buffer.End)
            return manual ? new(buffer.Start, buffer.End, plus ? plusAll : all) : null;
        if (cursor > 0 && buffer.Syntax.At(cursor - 1) is SimaiKind.String or SimaiKind.Comment) return null;
        int start = cursor;
        while (start > 0 && Name(text[start - 1])) start--;
        int end = cursor;
        while (end < text.Length && Name(text[end])) end++;
        if (plus && start > 0 && text[start-1] == '@')
        {
            string before = text[(start-1)..cursor];
            var matches = project.Where(c => c.Label.StartsWith(before,StringComparison.OrdinalIgnoreCase)).ToArray();
            if (end < text.Length && text[end] is '(' or ' ' or '"')
                matches = matches.Select(c => c with { Example = c.Label }).ToArray();
            return matches.Length == 0 ? null : new(start-1,end,matches);
        }
        if (plus && start > 0 && text[start-1] is '{' or ',' && (manual || start != cursor))
        {
            int open = start-1;
            while (open > 0 && start-open < 2048 && text[open] is not ('{' or '}' or '\n' or '<' or '>')) open--;
            if (open > 0 && text[open] == '{' && !char.IsWhiteSpace(text[open-1]) && open+1 <= start &&
                (open+1 == start || char.IsAsciiLetter(text[open+1])))
            {
                string before = text[start..cursor];
                var matches = attributes.Where(c => c.Label.StartsWith(before,StringComparison.OrdinalIgnoreCase)).ToArray();
                if (end < text.Length && text[end] == '=') matches = matches.Select(c => c with { Example = c.Label }).ToArray();
                if (matches.Length != 0) return new(start,end,matches);
            }
        }
        if (start > 0 && text[start - 1] == '<' && Header(buffer.Syntax.At(start - 1)))
        {
            string prefix = text[start..cursor];
            if (prefix.Length == 0 && !manual) return null;
            var matches = commands.Where(c => c.Label.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(c => c.Label.Length == prefix.Length).ToArray();
            if (matches.Length == 0) return null;
            // 光标右侧可能紧接 1>5、2* 等真实物件。只有当前命令名内的后缀才允许替换。
            if (end > cursor && (char.IsAsciiDigit(text[cursor]) || !examples.ContainsKey(text[start..end]))) end = cursor;
            bool keepBody = end < text.Length && text[end] == '*';
            if (keepBody)
                return new(start, end, matches.Select(c => c with { Example = c.Label }).ToArray());
            end = end < text.Length && text[end] == '>' ? end + 1 : cursor;
            return new(start - 1, end, matches);
        }

        if (start > 0 && text[start - 1] is '*' or ',')
        {
            int star = start - 1;
            if (text[star] == ',' && (cursor > start || manual))
            {
                int depth = 0;
                while (star >= 0 && text[star] is not ('*' or '>' or '<' or '\n'))
                {
                    if (text[star] == ')') depth++;
                    if (text[star] == '(' && --depth < 0) break;
                    star--;
                }
            }
            if (star >= 0 && text[star] == '*' && Header(buffer.Syntax.At(star)))
            {
                int open = star;
                while (open > 0 && Name(text[open - 1])) open--;
                if (open == 0 || text[open - 1] != '<') return null;
                string name = text[open..star];
                if (!examples.TryGetValue(name, out var list)) return null;
                if (start == cursor && star + 1 == start && (cursor == text.Length || text[cursor] is '>' or ',' or '\n' or '\r' ||
                    AlphaCommandBoundary.FindClose(text, open - 1) < 0))
                    return new(open - 1, cursor < text.Length && text[cursor] == '>' ? cursor + 1 : cursor, list);
                if (AlphaCommandGrammar.TryFind(name, out var cmd) && cmd!.SupportsTargets)
                {
                    string prefix = text[start..cursor];
                    bool equals = end < text.Length && text[end] == '=';
                    var choices = cmd.targets.Where(t => t.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        .Select(t => new SimaiChoice("目标", equals ? t : t + "=", SimaiKind.Argument)).ToArray();
                    if (choices.Length > 0) return new(start, equals ? end : cursor, choices);
                }
                return null;
            }
        }
        return manual ? new(cursor, cursor, plus ? plusAll : all) : null;
    }
}
