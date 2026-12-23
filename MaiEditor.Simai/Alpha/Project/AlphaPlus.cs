using MajdataCore;
using static MaiEditor.PlusSyntax;

namespace MaiEditor;

internal sealed partial class AlphaPlus(string source, double first, IReadOnlyList<EffectPreset> presets)
{
    sealed record Block(string Name, string Options, string Body, int Offset, SourceRange Span);
    readonly Dictionary<string, Block> macros = new(StringComparer.Ordinal);
    readonly List<Block> layers = [], curves = [];
    readonly Dictionary<int, Block> anchored = [];
    readonly List<(string Name, SourceRange Span)> calls = [];
    readonly Dictionary<int, Dictionary<string,string>> inline = [];
    readonly List<Automation> automations = [];
    readonly List<ProjectLayer> logical = [];
    readonly List<ScoreEvent> events = [];
    readonly Dictionary<int, SourceRange> headers = [];
    readonly HashSet<string> stack = [];
    int budget = 240000, streams;
    ProjectClock clock = null!;

    static bool Keyword(string s, int p, string name)
    {
        int end = p + name.Length;
        return s.AsSpan(p).StartsWith(name, StringComparison.Ordinal) &&
            (end == s.Length || !char.IsLetterOrDigit(s[end]) && s[end] != '_');
    }
    static string Optional(string s, ref int i, char left)
    {
        Spaces(s, ref i);
        return i < s.Length && s[i] == left ? Take(s, ref i, left) : "";
    }
    static (string On, string Off) Pair(string item)
    {
        int p = 0;
        string command = Id(item, ref p).ToUpperInvariant();
        string[] parts = Split(Take(item, ref p, '('));
        if (p != item.Length) throw new FormatException("区间参数包含多余字符");
        string? fadeIn = null, fadeOut = null;
        List<string> values = ["True"];
        foreach (string arg in parts)
        {
            string[] pair = arg.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length == 1) values.Add(arg);
            else if (pair[0] == "in") fadeIn = pair[1];
            else if (pair[0] == "out") fadeOut = pair[1];
            else throw new FormatException("未知区间选项 " + pair[0]);
        }
        if (fadeIn != null) values.Add(fadeIn);
        if (command is "MOVE" or "ROTATE" && fadeIn != null) values.Add("False");
        return ($"<{command}*({string.Join(',', values)})>", $"<{command}*(False{(fadeOut == null ? "" : "," + fadeOut)})>");
    }

    void Expand(string text, int offset, MappedSource output, IReadOnlyDictionary<string,double> vars,
        SourceRange? enclosing = null, int depth = 0, bool root = false)
    {
        if (depth > 20) throw new AlphaSourceException(offset, "Alpha+ 嵌套超过 20 层");
        int p = 0, literal = 0;
        bool ended=false;
        void Flush(int end)
        {
            if (end > literal)
                output.Add(text[literal..end], enclosing ?? new(offset + literal, end - literal), enclosing == null);
        }
        while (p < text.Length)
        {
            int skip = Trivia(text, p);
            if (skip > p) { p = skip; continue; }
            int start = p;
            if (root && text[p]=='E' && (p==0 || char.IsWhiteSpace(text[p-1]) || text[p-1] is ',' or '，' or '@') &&
                (p+1==text.Length || char.IsWhiteSpace(text[p+1]) || text[p+1] is '@' or '|')) ended=true;
            SourceRange Range(string kind) => enclosing ?? new(offset + start, p - start, 0, kind);
            try
            {
                if (text[p] == '<' && p + 1 < text.Length && char.IsLetter(text[p + 1]) &&
                    AlphaCommandBoundary.FindClose(text, p) is int close && close >= p &&
                    text.AsSpan(p, close - p).IndexOf('*') >= 0)
                {
                    p = close + 1;
                    if (vars.Count == 0) continue;
                    Flush(start);
                    output.Add(Substitute(text[start..p], vars), Range("use"));
                }
                else if (text[p] == '~' && SpriteName(text,p,out int aliasEnd))
                {
                    Flush(start);
                    p = aliasEnd + 1;
                    output.Add("~[" + Sprite(text[(start+3)..aliasEnd]) + "]",Range("sprite"));
                }
                else if (text[p] == '[') { p = Close(text, p) + 1; continue; }
                else if (text[p] == '{')
                {
                    int q = p + 1;
                    Spaces(text, ref q);
                    if (q == text.Length || !char.IsLetter(text[q])) { p++; continue; }
                    Flush(start);
                    var properties = Options(Take(text, ref p, '{'));
                    int end = output.Buffer.Length;
                    while (end > 0 && char.IsWhiteSpace(output.Buffer[end - 1])) end--;
                    if (end == 0 || !output.Attributes.TryAdd(end, (properties, Range("inline"))))
                        throw new FormatException("内联属性需要紧跟一个物件");
                }
                else if (text[p] != '@' || p + 1 == text.Length || !char.IsAsciiLetter(text[p + 1]))
                { p++; continue; }
                else if (Keyword(text,p,"@motion") || Keyword(text,p,"@place"))
                {
                    if (!root) throw new FormatException("片段应放在顶层");
                    Flush(start);
                    bool define = Keyword(text,p,"@motion");
                    p += define ? 7 : 6;
                    string id = Id(text,ref p);
                    if (define)
                    {
                        string keys = Take(text,ref p,'{');
                        if (!motifs.TryAdd(id,MotionSource.Read(id,keys,Range("motion"))))
                            throw new FormatException("片段名称重复");
                    }
                    else
                    {
                        string options = Take(text,ref p,'(');
                        placements.Add(MotionInstance.Read(id,options,Range("place")));
                    }
                    output.Add("\n",Range("motion"));
                }
                else if (Keyword(text,p,"@sprite"))
                {
                    if (!root) throw new FormatException("贴图定义须在顶层");
                    Flush(start);
                    p += 7;
                    string name = Id(text,ref p);
                    Spaces(text,ref p);
                    if (p < text.Length && text[p] == '=') p++;
                    string path = Take(text,ref p,'"');
                    if (!AlphaDecompiler.ValidSpritePath(path) || !sprites.TryAdd(name,path))
                        throw new FormatException("贴图路径无效或名称重复");
                    spritePaths.Add(name,new(offset+p-path.Length-1,path.Length));
                }
                else if (Keyword(text,p,"@preset") || Keyword(text,p,"@event"))
                {
                    if (!root) throw new FormatException("独立演出事件与演出宏放在顶层");
                    Flush(start);
                    bool preset = Keyword(text,p,"@preset");
                    p += preset ? 7 : 6;
                    string name = preset ? Id(text,ref p) : Take(text,ref p,'"');
                    string options = Take(text,ref p,'(');
                    string raw = "";
                    if (!preset)
                    {
                        Spaces(text,ref p);
                        if (p >= text.Length || text[p] != '<') throw new FormatException("缺少演出指令");
                        int cursor = AlphaCommandBoundary.FindClose(text,p);
                        if (cursor < 0) throw new FormatException("演出指令未闭合");
                        raw = text[p..(cursor+1)];
                        p = cursor+1;
                    }
                    var span = Range(preset ? "preset" : "event");
                    effects.Add(new(name,options,raw,start,span));
                    if (preset) calls.Add((name,span));
                    output.Add("\n",span);
                }
                else if (Keyword(text,p,"@at"))
                {
                    if (!root) throw new FormatException("绝对定位只能在主谱或具名图层使用");
                    Flush(start);
                    ObjectAt(text,ref p,ended ? trailing : output,offset + start);
                }
                else if (Keyword(text, p, "@layer") || Keyword(text, p, "@curve") || Keyword(text, p, "@macro"))
                {
                    if (!root) throw new FormatException("图层、自动化与宏定义必须放在最外层");
                    Flush(start);
                    p++;
                    string word = Id(text, ref p);
                    string name = word == "macro" ? Id(text, ref p) : Take(text, ref p, '"');
                    if (string.IsNullOrWhiteSpace(name) || name.Length > 128) throw new FormatException("名称为空或过长");
                    string options;
                    if (word == "curve")
                    {
                        string command = Id(text, ref p);
                        options = command + ":" + Optional(text, ref p, '[');
                    }
                    else options = Optional(text, ref p, word == "layer" ? '[' : '(');
                    var body = Take(text, ref p, '{');
                    Block block = new(name, options, body, offset + p - body.Length - 1, Range(word));
                    if (word == "macro")
                    {
                        if (!macros.TryAdd(name, block)) throw new FormatException("宏重复定义 " + name);
                    }
                    else if (word == "layer")
                    {
                        var args = Options(options);
                        if (args.ContainsKey("anchor"))
                        {
                            // 旧谱挂载点有时夹在同拍的两个变速指令之间。就地展开，保留位置、局部时钟和事件顺序。
                            anchored.Add(output.Buffer.Length, block);
                            output.Add("@*", block.Span);
                            Expand(body, block.Offset, output, vars, null, depth + 1);
                            output.Add("\n*@", block.Span);
                        }
                        else layers.Add(block);
                    }
                    else curves.Add(block);
                    output.Add("\n", block.Span);
                }
                else if (Keyword(text, p, "@use"))
                {
                    Flush(start);
                    p += 4;
                    var name = Id(text, ref p);
                    var actual = Split(Optional(text, ref p, '('));
                    if (!macros.TryGetValue(name, out var def)) throw new FormatException("找不到前面定义的宏 " + name);
                    if (!stack.Add(name)) throw new FormatException("宏循环调用 " + name);
                    var parameters = Split(def.Options);
                    if (actual.Length > parameters.Length) throw new FormatException("宏参数过多");
                    Dictionary<string, double> bindings = new(StringComparer.Ordinal);
                    for (int i = 0; i < parameters.Length; i++)
                    {
                        var pair = parameters[i].Split('=', 2, StringSplitOptions.TrimEntries);
                        var value = i < actual.Length ? actual[i] : pair.Length == 2 ? pair[1] :
                            throw new FormatException("缺少宏参数 " + pair[0]);
                        if (!bindings.TryAdd(pair[0], Eval(value, vars))) throw new FormatException("宏参数重复");
                    }
                    var origin = Range("use");
                    if (enclosing == null) calls.Add((name, origin));
                    Expand(def.Body, def.Offset, output, bindings, origin, depth + 1);
                    stack.Remove(name);
                }
                else if (Keyword(text, p, "@span"))
                {
                    Flush(start);
                    p += 5;
                    var commandList = Split(Take(text, ref p, '[')).Select(Pair).ToArray();
                    var body = Take(text, ref p, '{');
                    if (commandList.Length == 0) throw new FormatException("区间至少需要一个效果");
                    var origin = Range("span");
                    foreach (var pair in commandList) output.Add(Substitute(pair.On, vars), origin);
                    Expand(body, offset + p - body.Length - 1, output, vars, enclosing, depth + 1);
                    foreach (var pair in commandList.Reverse()) output.Add(Substitute(pair.Off, vars), origin);
                }
                else if (Keyword(text, p, "@repeat"))
                {
                    Flush(start);
                    var repeat = RepeatPattern.Read(text,ref p);
                    var origin = Range("repeat");
                    if (enclosing == null) calls.Add(("@repeat", origin));
                    foreach (string notes in repeat.Steps())
                    {
                        output.Add(repeat.Grid,origin);
                        Expand(notes,offset + start,output,vars,origin,depth+1);
                        output.Add(",",origin);
                    }
                }
                else { p++; continue; }
            }
            catch (FormatException e) when (e is not AlphaSourceException)
            {
                throw new AlphaSourceException(enclosing?.Start ?? offset + start, e.Message);
            }
            if (--budget < 0) throw new AlphaSourceException(offset + start, "工程展开操作超限");
            literal = p;
        }
        Flush(text.Length);
    }
}
