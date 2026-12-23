using MajdataCore;

namespace MaiEditor;

public enum SimaiKind : byte
{
    Plain, Comment, Beat, Duration, Modifier, Touch, Route, DKey, Noise, Attachment,
    Stream, Directive, Command, Display, Filter, Media, Argument, Value, String, Unknown
}

// 与解析器共用指令边界和描述表。按需扫描到视口末端，任意水平偏移都能从同一组分类取色。
public sealed class SimaiSyntax
{
    string text = "";
    SimaiKind[] kinds = [];
    int scanned;

    internal void Reset(string value, int firstChange)
    {
        // 一个字符可能改变整条指令的边界。跨行引号和块注释要回退到其开头所在行。
        int restart = Math.Min(scanned, firstChange);
        while (restart > 0)
        {
            restart = text.LastIndexOf('\n', restart - 1) + 1;
            if (restart == 0 || kinds[restart - 1] is not (SimaiKind.Comment or SimaiKind.String)) break;
            restart--;
        }
        text = value;
        scanned = restart;
        if (kinds.Length < value.Length) Array.Resize(ref kinds, Math.Max(value.Length, kinds.Length + kinds.Length / 2));
    }

    public ReadOnlySpan<SimaiKind> Range(int start, int length)
    {
        int end = start + length;
        if (start < 0 || length < 0 || end > text.Length) throw new ArgumentOutOfRangeException(nameof(start));
        while (scanned < end) Next();
        return kinds.AsSpan(start, length);
    }

    public SimaiKind At(int index) => index >= 0 && index < text.Length ? Range(index, 1)[0] : SimaiKind.Plain;

    static bool Name(char c) => char.IsAsciiLetterOrDigit(c) || c == '_';

    void Mark(int end, SimaiKind kind)
    {
        kinds.AsSpan(scanned, end - scanned).Fill(kind);
        scanned = end;
    }

    int EndOfLine(int from)
    {
        int end = text.IndexOf('\n', from);
        return end < 0 ? text.Length : end;
    }

    bool SlotStart(int at)
    {
        while (--at >= 0)
        {
            if (text[at] is '\n' or ',' or '，' or '\u0060' or '}' or ')' or '>') return true;
            if (!char.IsWhiteSpace(text[at]) && kinds[at] != SimaiKind.Comment) return false;
        }
        return true;
    }

    void Next()
    {
        int i = scanned;
        char ch = text[i], next = i + 1 < text.Length ? text[i + 1] : '\0';
        switch (ch)
        {
            case '|' when next == '|':
                Mark(EndOfLine(i), SimaiKind.Comment);
                return;
            case '|' when next == '*':
                int close = text.IndexOf("*|", i + 2, StringComparison.Ordinal);
                Mark(close < 0 ? text.Length : close + 2, SimaiKind.Comment);
                return;
            case '@' when char.IsAsciiLetter(next):
                int nameEnd = i+2;
                while (nameEnd < text.Length && Name(text[nameEnd])) nameEnd++;
                if (SimaiCompletion.PlusWord(text.AsSpan(i,nameEnd-i)))
                {
                    Mark(nameEnd,SimaiKind.Stream);
                    return;
                }
                if (SlotStart(i) && EditorDirectiveScanner.TryRead(text,i,out var metadata))
                {
                    int note = text.IndexOf("||", i, metadata.length, StringComparison.Ordinal);
                    Mark(note >= 0 ? note : i+metadata.length,SimaiKind.Directive);
                    return;
                }
                break;
            case '"' when i > 0 && text[i-1] is ' ' or '=':
                int quoted = text.IndexOf('"',i+1);
                if (quoted > 0 && quoted <= EndOfLine(i)) { Mark(quoted+1,SimaiKind.String); return; }
                break;
            case '{' when char.IsAsciiLetter(next):
                int brace = text.IndexOf('}',i+1);
                if (brace < 0 || brace-i > 16384 || text.AsSpan(i,brace-i).Contains('\n'))
                { Mark(i+1,SimaiKind.Argument); return; }
                Mark(i+1,SimaiKind.Argument);
                for (int at = i+1; at < brace; at++)
                {
                    if (text[at] == '=') { Mark(at,SimaiKind.Display); Mark(at+1,SimaiKind.Argument); }
                    else if (text[at] == ',') { Mark(at,SimaiKind.Value); Mark(at+1,SimaiKind.Argument); }
                }
                Mark(brace,SimaiKind.Value);
                Mark(brace+1,SimaiKind.Argument);
                return;
            case '{' when char.IsWhiteSpace(next) || next == '@':
                Mark(i+1,SimaiKind.Stream);
                return;
            case '@' when next == '{':
                Mark(i + 1, SimaiKind.Stream);
                return;
            case '@' when next == '*':
            case '*' when next == '@':
                Mark(i + 2, SimaiKind.Stream);
                return;
            case '@' or '&' when SlotStart(i) && EditorDirectiveScanner.TryRead(text, i, out var directive):
                int end = i + directive.length;
                int comment = text.IndexOf("||", i, directive.length, StringComparison.Ordinal);
                Mark(comment >= 0 ? comment : end, SimaiKind.Directive);
                return;
            case '<' when SlotStart(i):
                Command();
                return;
            case '(' or '{':
                char terminator = ch == '(' ? ')' : '}';
                int j = i + 1;
                while (j < text.Length && text[j] != terminator && text[j] is not ('\n' or ',' or '，' or '|')) j++;
                Mark(j < text.Length && text[j] == terminator ? j + 1 : j, SimaiKind.Beat);
                return;
            case '~' when next == '[':
            case '[':
                bool attachment = ch == '~';
                int stop = i + (attachment ? 2 : 1), depth = 1;
                while (stop < text.Length && depth > 0 && text[stop] != '\n')
                {
                    if (text[stop] == '[') depth++;
                    if (text[stop++] == ']') depth--;
                }
                Mark(stop, attachment ? SimaiKind.Attachment : SimaiKind.Duration);
                return;
            case 'X' or 'x' when next is >= 'A' and <= 'E' && (i == 0 || !char.IsAsciiDigit(text[i - 1])):
                Mark(i + 2 < text.Length && char.IsAsciiDigit(text[i + 2]) ? i + 3 : i + 2, SimaiKind.Noise);
                return;
            case >= 'A' and <= 'E' when ch != 'E' || char.IsAsciiDigit(next):
                Mark(char.IsAsciiDigit(next) ? i + 2 : i + 1, SimaiKind.Touch);
                return;
            case >= '1' and <= '8' when next == 'd':
                Mark(i + 2, SimaiKind.DKey);
                return;
        }
        kinds[scanned++] = ch switch
        {
            'b' or 'x' or 'm' or '$' or '!' or '?' or '@' or 'f' or 'h' or 'd' => SimaiKind.Modifier,
            '-' or '>' or '<' or '^' or 'v' or 'V' or 'p' or 'q' or 'P' or 'Q' or 's' or 'z' or 'w' or 'r' or 'K' => SimaiKind.Route,
            _ => SimaiKind.Plain
        };
    }

    public static SimaiKind Category(AlphaCommandDescriptor descriptor) => descriptor.category switch
    {
        AlphaCommandCategory.Display => SimaiKind.Display,
        AlphaCommandCategory.Media => SimaiKind.Media,
        AlphaCommandCategory.Filter => SimaiKind.Filter,
        _ => SimaiKind.Command
    };

    static readonly Dictionary<string, SimaiKind> commandKinds = AlphaCommandGrammar.Commands
        .ToDictionary(item => item.name, Category, StringComparer.OrdinalIgnoreCase);

    void Command()
    {
        int open = scanned, start = open + 1;
        if (start >= text.Length || !char.IsAsciiLetter(text[start]))
        {
            Mark(start, SimaiKind.Unknown);
            return;
        }
        int head = start;
        while (head < text.Length && Name(text[head])) head++;
        int close = AlphaCommandBoundary.FindClose(text, open);
        if (text[start] == 'H' && start + 1 < text.Length && (char.IsAsciiDigit(text[start + 1]) || text[start + 1] == '.') &&
            close >= 0 && !text.AsSpan(start, close - start).Contains('*'))
        {
            Mark(close + 1, SimaiKind.Beat);
            return;
        }
        bool known = commandKinds.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(text.AsSpan(start, head - start), out var kind);
        if (!known) kind = SimaiKind.Unknown;
        Mark(head, kind);
        if (head >= text.Length || text[head] != '*') return;
        Mark(head + 1, kind);
        int end = close < 0 ? EndOfLine(scanned) : close;
        while (scanned < end)
        {
            int i = scanned;
            if (text[i] == '"')
            {
                i++;
                while (i < end)
                {
                    if (text[i] == '\\' && i + 1 < end) { i += 2; continue; }
                    if (text[i++] == '"') break;
                }
                Mark(i, SimaiKind.String);
            }
            else if (Name(text[i]))
            {
                while (i < end && Name(text[i])) i++;
                Mark(i, i < end && text[i] == '=' ? SimaiKind.Argument : SimaiKind.Value);
            }
            else kinds[scanned++] = text[i] is '(' or ')' or ',' or '=' ? SimaiKind.Plain : SimaiKind.Value;
        }
        if (close >= 0) Mark(close + 1, kind);
    }
}
