using System.Globalization;
using System.Text;
using MajdataCore;

namespace MaiEditor;

internal static class PlusSyntax
{
    public static void Spaces(string source, ref int i)
    {
        while (i < source.Length && char.IsWhiteSpace(source[i])) i++;
    }

    public static int Trivia(string s, int i)
    {
        if (s[i] == '"')
        {
            for (int j = i + 1; j < s.Length; j++)
            {
                if (s[j] == '\\') j++;
                else if (s[j] == '"') return j + 1;
            }
            throw new AlphaSourceException(i, "字符串缺少结束引号");
        }
        if (s[i] != '|' || i + 1 == s.Length) return i;
        if (s[i + 1] == '|')
        {
            int end = s.IndexOfAny(['\r', '\n'], i + 2);
            return end < 0 ? s.Length : end;
        }
        if (s[i + 1] == '*')
        {
            int end = s.IndexOf("*|", i + 2, StringComparison.Ordinal);
            if (end < 0) throw new AlphaSourceException(i, "注释缺少 *|");
            return end + 2;
        }
        return i;
    }

    public static int Close(string s, int i)
    {
        char left = s[i], right = left switch { '(' => ')', '[' => ']', '{' => '}', _ => throw new FormatException("无效括号") };
        int depth = 1;
        for (int j = i + 1; j < s.Length; j++)
        {
            int skip = Trivia(s, j);
            if (skip > j) { j = skip - 1; continue; }
            if (s[j] == left) depth++;
            if (s[j] == right && --depth == 0) return j;
        }
        throw new AlphaSourceException(i, $"缺少 {right}");
    }
    public static string Take(string s, ref int i, char c)
    {
        Spaces(s, ref i);
        if (i >= s.Length || s[i] != c) throw new AlphaSourceException(i, $"需要 {c}");
        int end = c == '"' ? Trivia(s, i) - 1 : Close(s, i);
        var result = s[(i + 1)..end];
        i = end + 1;
        return result;
    }
    public static string Id(string s, ref int i)
    {
        Spaces(s, ref i);
        int start = i;
        while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
        if (i == start) throw new AlphaSourceException(start, "缺少标识符");
        return s[start..i];
    }
    public static string[] Split(string args, char by = ',')
    {
        List<string> parts = [];
        if (string.IsNullOrWhiteSpace(args)) return [];
        int start = 0;
        for (int i = 0; i < args.Length; i++)
        {
            int skip = Trivia(args, i);
            if (skip != i) { i = skip - 1; continue; }
            if (args[i] is '(' or '[' or '{') { i = Close(args, i); continue; }
            if (args[i] != by) continue;
            parts.Add(args[start..i].Trim());
            start = i + 1;
        }
        parts.Add(args[start..].Trim());
        return [.. parts];
    }
    public static Dictionary<string, string> Options(string args)
    {
        Dictionary<string, string> result = new(StringComparer.OrdinalIgnoreCase);
        foreach (var arg in Split(args))
        {
            int eq = arg.IndexOf('=');
            string key = (eq < 0 ? arg : arg[..eq]).Trim().ToLowerInvariant();
            string value = eq < 0 ? "True" : arg[(eq + 1)..].Trim().Trim('"');
            if (key.Length == 0 || value.Length == 0 || !result.TryAdd(key, value))
                throw new FormatException($"属性缺失或重复 {key}");
        }
        return result;
    }

    public static string Attribute(string key, string value, string target = "")
    {
        int dot = key.IndexOf('.');
        if (dot > 0)
        {
            target = key[(dot + 1)..];
            key = key[..dot];
        }
        string cmd = key.ToUpperInvariant();
        if (!AlphaCommandGrammar.TryFind(cmd, out var d) || d?.category != AlphaCommandCategory.Note ||
            d.kind == AlphaCommandKind.JudgeLine)
            throw new FormatException("不支持的物件属性 " + key);
        return $"<{cmd}*{(target.Length > 0 ? target + "=" : "")}{value}>";
    }

    public static double Number(string literal)
    {
        if (!double.TryParse(literal, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
            !double.IsFinite(value) || Math.Abs(value) > 1e9) throw new FormatException("无效的数值 " + literal);
        return value;
    }

    // 参数只允许有限的数值算术，不加载脚本、不执行外部代码。
    sealed class Arithmetic(string value, IReadOnlyDictionary<string, double> vars)
    {
        int position;
        bool Match(char c)
        {
            Spaces(value, ref position);
            if (position >= value.Length || value[position] != c) return false;
            position++;
            return true;
        }
        double Atom(int depth)
        {
            if (depth > 24) throw new FormatException("宏表达式嵌套过深");
            if (Match('-')) return -Atom(depth + 1);
            if (Match('+')) return Atom(depth + 1);
            if (Match('('))
            {
                double v = Sum(depth + 1);
                if (!Match(')')) throw new FormatException("宏表达式缺少右括号");
                return v;
            }
            int start = position;
            while (position < value.Length && (char.IsAsciiDigit(value[position]) || value[position] == '.')) position++;
            if (position > start) return Number(value[start..position]);
            var key = Id(value, ref position);
            return vars.TryGetValue(key, out var result) ? result : throw new FormatException("未声明的参数 " + key);
        }
        double Product(int depth)
        {
            double v = Atom(depth);
            while (true)
                if (Match('*')) v *= Atom(depth);
                else if (Match('/')) v /= Atom(depth);
                else return v;
        }
        double Sum(int depth)
        {
            double v = Product(depth);
            while (true)
                if (Match('+')) v += Product(depth);
                else if (Match('-')) v -= Product(depth);
                else return v;
        }
        public double Value()
        {
            double n = Sum(0);
            if (position != value.Length || !double.IsFinite(n) || Math.Abs(n) > 1e9)
                throw new FormatException("宏表达式无效 " + value);
            return n;
        }
    }

    public static double Eval(string expr, IReadOnlyDictionary<string, double> vars) => new Arithmetic(expr, vars).Value();
    public static string Substitute(string token, IReadOnlyDictionary<string, double> vars)
    {
        if (vars.Count == 0) return token;
        int star = token.IndexOf('*');
        if (star < 1) return token;
        string Recurse(string value, int depth)
        {
            if (depth > 24) throw new FormatException("宏参数嵌套过深");
            if (value.StartsWith('"')) return value;
            if (value.StartsWith('(') && Close(value, 0) == value.Length - 1)
                return "(" + string.Join(',', Split(value[1..^1]).Select(v => Recurse(v, depth + 1))) + ")";
            int equals = value.IndexOf('=');
            if (equals > 0) return value[..(equals + 1)] + Recurse(value[(equals + 1)..], depth + 1);
            if (value.Contains(':')) return string.Join(':', value.Split(':').Select(v => Recurse(v, depth + 1)));
            if (vars.ContainsKey(value) || value.IndexOfAny(['*','+','/']) >= 0 || value.LastIndexOf('-') > 0 || value.StartsWith('-') && vars.ContainsKey(value[1..]))
                return Chart.Number(Eval(value, vars));
            return value;
        }
        return token[..(star + 1)] + string.Join(',', Split(token[(star + 1)..^1]).Select(s => Recurse(s, 0))) + ">";
    }
}

// 相同长度的原文片段只保存一段偏移，宏、内联属性和区间指向完整的调用范围。
internal sealed class MappedSource
{
    public readonly StringBuilder Buffer = new();
    readonly List<(int Offset, SourceRange Span, bool Copy)> runs = [];
    public readonly Dictionary<int, (Dictionary<string, string> Values, SourceRange Span)> Attributes = [];
    public void Add(string raw, SourceRange span, bool copy = false)
    {
        if (raw.Length == 0) return;
        if (Buffer.Length + raw.Length > 12_000_000) throw new AlphaSourceException(span.Start, "工程展开长度超限");
        runs.Add((Buffer.Length, span, copy));
        Buffer.Append(raw);
    }
    public void Prepend(MappedSource prefix)
    {
        int offset=prefix.Buffer.Length;
        if (Buffer.Length+offset>12_000_000) throw new FormatException("工程展开长度超限");
        Buffer.Insert(0,prefix.Buffer.ToString());
        for (int i=0;i<runs.Count;i++) runs[i]=(runs[i].Offset+offset,runs[i].Span,runs[i].Copy);
        runs.InsertRange(0,prefix.runs);
        foreach (var (key,value) in Attributes.OrderByDescending(p=>p.Key).ToArray())
        {
            Attributes.Remove(key);
            Attributes.Add(key+offset,value);
        }
    }

    public SourceRange Origin(int offset, int length, int layer = 0)
    {
        if (runs.Count == 0) return new(0, 0, layer);
        int lo = 0, hi = runs.Count;
        while (lo + 1 < hi)
        {
            int mid = (lo + hi) / 2;
            if (runs[mid].Offset <= offset) lo = mid;
            else hi = mid;
        }
        var (position, span, copy) = runs[lo];
        if (!copy) return span with { Layer = layer };
        // 物件本身从逐字复制的片段开始，其中的贴图路径由别名展开。反查时还原源长度。
        int size = length;
        for (int i=lo+1; i<runs.Count && runs[i].Offset < offset+length; i++)
        {
            if (runs[i].Span.Kind != "sprite") continue;
            int end = i+1 < runs.Count ? runs[i+1].Offset : Buffer.Length;
            size += runs[i].Span.Length - (end-runs[i].Offset);
        }
        return new(span.Start + offset - position, size, layer);
    }
}
