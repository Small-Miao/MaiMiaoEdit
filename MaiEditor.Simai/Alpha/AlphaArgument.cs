using MajdataCore;
using System.Globalization;

namespace MaiEditor;

// 坐标全部指向原始指令。只替换被编辑的值，保留转义、括号、大小写和其他命名参数。
public sealed record AlphaArgument(int Start, int Count, string Value, string Label,
    AlphaValueKind Kind, string[] Options, double Step = .1)
{
    public static IReadOnlyList<(string Key, string Label)> ComboChoices { get; } =
    [
        ("None", "关"), ("Combo", "连击"),
        ("Score", "经典分数"), ("DxScore", "DX 分数"),
        ("Achievement", "经典达成率"), ("AccDown", "经典倒扣"),
        ("DxAcc", "DX 达成率"), ("DxAccDown", "DX 倒扣"),
        ("CScore", "换算分数"), ("CScoreDownDeDeluxe", "换算倒扣")
    ];

    static readonly string[] comboValues = [.. ComboChoices.Select(choice => choice.Key), "Default"];

    // 仅属性检查器会绑定未显式书写的字段。解析和时间轴仍只读取原文中的实际参数。
    internal Func<string, string>? WriteValue { get; init; }
    internal Func<string>? ClearValue { get; init; }
    internal string? Source { get; init; }
    public bool Implicit { get; init; }
    public bool Resettable => ClearValue != null && !Implicit;
    public string Reset(string raw) => Source == raw && ClearValue != null ? ClearValue() :
        throw new FormatException(Ui.Tr("参数已变化，请重新选择"));

    public string Replace(string raw, string value)
    {
        if (Source != null && Source != raw) throw new FormatException(Ui.Tr("参数已变化，请重新选择"));
        if (WriteValue != null) return WriteValue(value);
        if (raw.Substring(Start, Count) != Value) throw new FormatException(Ui.Tr("参数已变化，请重新选择"));
        return raw.Remove(Start, Count).Insert(Start, value);
    }

    public string StepValue(int sign)
    {
        if (Label == "暗度")
        {
            double v0 = double.TryParse(Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? number : .5;
            return Chart.Number(Math.Clamp(Math.Round(v0 + Step * sign, 2), 0, 1));
        }
        if (Options.Length > 0)
        {
            int index = Array.FindIndex(Options, o => o.Equals(Value, StringComparison.OrdinalIgnoreCase));
            return Options[(Math.Max(0, index) + sign + Options.Length) % Options.Length];
        }
        if (Kind == AlphaValueKind.Duration && Value.Split(':') is [string grid, string count] && int.TryParse(count, out int n))
            return grid + ":" + Math.Max(1, n + sign);
        if (double.TryParse(Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
            return Chart.Number(Math.Round(v + Step * sign, 8));
        return Value;
    }

    public static List<AlphaArgument> Parse(string raw)
    {
        List<AlphaArgument> rows = [];
        int star = raw.IndexOf('*');
        if (star < 2 || !raw.StartsWith('<') || !raw.EndsWith('>') ||
            !AlphaCommandGrammar.TryFind(raw[1..star].Trim(), out var cmd) || cmd == null) return rows;
        string name = cmd.name;
        var body = Trim(star + 1, raw.Length - 1);
        if (cmd.scalar != null)
        {
            foreach (var item in Split(body))
            {
                var (key, value) = Named(item);
                if (key.Length > 0)
                    Add(item.Start, item.Start + key.Length, "作用对象", AlphaValueKind.Keyword, cmd.targets);
                Scalar(value, "", key.Length == 0 ? cmd.scalar : cmd.TypedValueSpec ?? cmd.scalar);
            }
        }
        else
        {
            var fields = Split(Inside(body)).ToArray();
            if (fields.Length == 0) return rows;
            string first = Text(fields[0]).ToLowerInvariant();
            var mode = first switch
            {
                "instant" => AlphaArgumentFormKind.Instant,
                "true" => AlphaArgumentFormKind.StateOn,
                "false" => AlphaArgumentFormKind.StateOff,
                _ => AlphaArgumentFormKind.Plain
            };
            var form = cmd.FormFor(mode, fields.Length) ?? cmd.FormFor(AlphaArgumentFormKind.Plain, fields.Length);
            if (cmd.Canonical is "Rotate" or "Move" or "Flip" or "Vignette" && bool.TryParse(Text(fields[^1]), out _))
                form = cmd.forms.FirstOrDefault(f => f.kind == mode && f.slots.Length == fields.Length &&
                    f.slots[^1].kind == AlphaValueKind.Boolean) ?? form;
            bool namedCaption = name == "TEXT" && fields.Skip(1).Any(x => Named(x).Key.Length > 0);
            for (int i = 0; i < fields.Length; i++)
            {
                var (key, val) = Named(fields[i]);
                var spec = form?.slots.ElementAtOrDefault(i);
                var kind = spec?.kind ?? AlphaValueKind.Number;
                string[] choices = spec?.keywords ?? [];
                string title;
                if (name == "TEXT")
                {
                    string[] names = ["内容", "持续", "横坐标", "纵坐标", "字号", "字体", "图层", "出现方式", "过渡", "文字颜色", "原点"];
                    string[] keys = ["text", "duration", "x", "y", "size", "font", "index", "style", "transition", "color", "origin"];
                    int pos = key == "" ? namedCaption && i > 0 ? 1 : i : Array.IndexOf(keys, key.ToLowerInvariant());
                    title = pos >= 0 && pos < names.Length ? names[pos] : key;
                    kind = pos switch
                    {
                        0 or 5 => AlphaValueKind.Text, 1 or 8 => AlphaValueKind.Duration,
                        7 or 10 => AlphaValueKind.Keyword, 9 => AlphaValueKind.Color, _ => AlphaValueKind.Number
                    };
                    choices = pos == 7 ? ["Fade", "Typewriter"] : pos == 10 ? ["TopLeft", "Center"] : [];
                }
                else
                {
                    if (cmd.SupportsDefaultReset && i == 1 && first == "default") kind = AlphaValueKind.Duration;
                    title = kind switch
                    {
                        AlphaValueKind.Boolean or AlphaValueKind.Keyword when i == 0 => "模式",
                        AlphaValueKind.Duration when cmd.category == AlphaCommandCategory.Filter && mode == AlphaArgumentFormKind.Plain =>
                            fields.Length < 4 ? "持续" : i == 0 ? "渐入" : i == 1 ? "停留" : "渐出",
                        AlphaValueKind.Duration => mode == AlphaArgumentFormKind.Instant ? "持续" : "过渡",
                        AlphaValueKind.Color => "颜色",
                        AlphaValueKind.MediaPath => "资源路径",
                        AlphaValueKind.Boolean => name switch { "FLIP" => "仅音符", "MOVE" => "移动 PV", "ROTATE" => "旋转 PV", _ => "渐变" },
                        _ => name switch
                        {
                            "MOVE" => i == (mode == AlphaArgumentFormKind.Plain && fields.Length >= 4 ? 3 : 1) ? "水平偏移" : "垂直偏移",
                            "JUDGELINE" => "判定线样式", "JUDGELINEEXPAND" => "展开方向",
                            "INNERBRIGHTNESS" or "OUTERBRIGHTNESS" => "暗度",
                            "SHAKE" when mode == AlphaArgumentFormKind.Plain && fields.Length >= 4 => i == 3 ? "强度" : "频率",
                            "SHAKE" when i > 1 => i == 2 ? "频率" : "方向",
                            "ROTATE" or "FLIP" or "HUE" or "KALEIDOSCOPE" => "角度",
                            "ZOOM" => "倍率", _ => "强度"
                        }
                    };
                    if (kind == AlphaValueKind.Boolean && i != 0) choices = ["True", "False"];
                    if (i == 0 && (mode != AlphaArgumentFormKind.Plain || first == "default") && cmd.forms.Any(f => f.kind == AlphaArgumentFormKind.StateOn))
                    {
                        title = "模式";
                        kind = AlphaValueKind.Keyword;
                        choices = AlphaModes.Options(cmd);
                    }
                    if (i == 0 && name is "INNERBRIGHTNESS" or "OUTERBRIGHTNESS")
                    {
                        title = "暗度";
                        choices = [];
                        kind = AlphaValueKind.Number;
                    }
                    if (name == "COMBODISPLAY" && i == 0)
                    {
                        title = "圆心显示";
                        kind = AlphaValueKind.ComboMode;
                        choices = comboValues;
                    }
                    if (name == "JUDGELINE" && i == 0) choices = ["0", "1", "2", "3", "4", "Default"];
                    if (name == "JUDGELINEEXPAND" && i == (mode == AlphaArgumentFormKind.Plain ? 1 : 2)) choices = ["1", "-1", "CW", "CCW"];
                }
                Add(val.Start, val.End, title, kind, choices);
            }
        }
        return rows;

        void Scalar((int Start, int End) value, string label, AlphaValueSpec spec)
        {
            var nested = Inside(value);
            if (nested != value)
            {
                var parts = Split(nested).ToArray();
                if (parts.Length >= 4)
                {
                    Scalar(parts[0], "起始", spec);
                    Scalar(parts[1], "结束", spec);
                    Add(parts[2].Start, parts[2].End, "持续", AlphaValueKind.Duration, []);
                    Add(parts[3].Start, parts[3].End, "缓动", AlphaValueKind.Keyword,
                        parts.Length == 5 ? ["easein", "easeout", "easeinout"] : NoteValueTransition.Functions);
                    if (parts.Length == 5) Add(parts[4].Start, parts[4].End, "幂次", AlphaValueKind.Number, []);
                    return;
                }
                if (parts.Length == 2)
                {
                    Add(parts[0].Start, parts[0].End, label + " X 倍率", AlphaValueKind.Number, []);
                    Add(parts[1].Start, parts[1].End, label + " Y 倍率", AlphaValueKind.Number, []);
                    return;
                }
                value = nested;
            }
            string title = name switch
            {
                "COLOR" or "COLORV" => "颜色", "SIZE" or "SIZEV" => "缩放", "ANGLE" or "ANGLEV" => "角度",
                "ALPHA" or "ALPHAV" => "不透明度", "SPAWN" => "出生半径", "DESTROY" => "终点半径",
                "SPAWNMODE" => "出生模式", "BOUNCE" => "往返时间", "FAKE" => "无判定", _ => "倍率"
            };
            string[] options = name == "FAKE" ? ["True", "False"] :
                name == "SPAWNMODE" ? ["Rewind", "Once", "NULL"] : spec.keywords;
            Add(value.Start, value.End, label + title, spec.kind, options);
        }

        void Add(int a, int b, string title, AlphaValueKind kind, string[] choices)
        {
            double step = title == "暗度" ? .05 : title.Contains("角度") ? 5 : title is "字号" or "图层" or "频率" ? 1 :
                title is "横坐标" or "纵坐标" or "水平偏移" or "垂直偏移" ? .025 : .1;
            rows.Add(new(a, b - a, raw[a..b], title, kind, choices, step));
        }

        string Text((int Start, int End) v) => raw[v.Start..v.End];
        (int Start, int End) Trim(int a, int b)
        {
            while (a < b && char.IsWhiteSpace(raw[a])) a++;
            while (a < b && char.IsWhiteSpace(raw[b - 1])) b--;
            return (a, b);
        }
        (int Start, int End) Inside((int Start, int End) v) =>
            v.End - v.Start >= 2 && raw[v.Start] == '(' && raw[v.End - 1] == ')' ? Trim(v.Start + 1, v.End - 1) : v;
        (string Key, (int Start, int End) Val) Named((int Start, int End) v)
        {
            int equal = raw.IndexOf('=', v.Start, v.End - v.Start);
            if (equal < 0 || raw[v.Start] == '"') return ("", v);
            return (raw[v.Start..equal].Trim(), Trim(equal + 1, v.End));
        }
        IEnumerable<(int Start, int End)> Split((int Start, int End) v)
        {
            int level = 0, start = v.Start;
            bool quote = false;
            for (int i = start; i < v.End; i++)
            {
                char ch = raw[i];
                if (quote && ch == '\\') { i++; continue; }
                if (ch == '"') quote = !quote;
                if (quote) continue;
                if (ch == '(') level++;
                if (ch == ')') level--;
                if (ch != ',' || level != 0) continue;
                yield return Trim(start, i);
                start = i + 1;
            }
            yield return Trim(start, v.End);
        }
    }
}
