using MajdataCore;

namespace MaiEditor;

// 属性视图与词法解析分开。读取不会补全或重排原文，只有修改的字段才会产生补丁。
public sealed partial class AlphaProperties
{
    public string Raw { get; }
    public AlphaCommandDescriptor? Command { get; }
    public List<AlphaArgument> Fields { get; } = [];
    public string[] Targets { get; } = [];
    public string Target { get; } = "";
    public string TargetValue { get; } = "";
    public bool Transition => Fields.Any(a => a.Label == "缓动");
    public bool SeparateScale => Fields.Any(a => a.Label.EndsWith("X 倍率", StringComparison.Ordinal));
    public AlphaValueSpec? ValueSpec => Target == "" ? Command?.scalar : Command?.TypedValueSpec;
    readonly string prefix = "";
    readonly List<string> pairs = [];
    readonly int selected;

    static bool Same(string x, string y) => string.Equals(x, y, StringComparison.OrdinalIgnoreCase);

    public AlphaProperties(string raw, string? target = null)
    {
        Raw = raw;
        int star = raw.IndexOf('*');
        if (star < 0 && raw.StartsWith("<H", StringComparison.Ordinal) && raw.EndsWith('>'))
        {
            raw = "<HS*" + raw[2..];
            star = 3;
        }
        if (star < 2 || !raw.StartsWith('<') || !raw.EndsWith('>') ||
            !AlphaCommandGrammar.TryFind(raw[1..star].Trim(), out var cmd) || cmd == null) return;
        Command = cmd;
        prefix = raw[..(star + 1)];
        var parsed = AlphaArgument.Parse(raw);
        if (cmd.scalar != null)
        {
            string body = raw[(star + 1)..^1].Trim();
            if (!AlphaCommandGrammar.TrySplitValues(body, out pairs) || pairs.Count == 0) return;
            Targets = pairs.Select(p => p.IndexOf('=') is int eq && eq > 0 ?
                AlphaCommandGrammar.NormalizeTarget(p[..eq]) : "").ToArray();
            selected = Math.Max(0, Array.FindIndex(Targets, x => Same(x, target ?? "")));
            Target = Targets[selected];
            string item = pairs[selected];
            TargetValue = item[(item.IndexOf('=') + 1)..].Trim();
            int index = -1;
            foreach (var arg in parsed)
            {
                if (arg.Label == "作用对象") { index++; continue; }
                if (Math.Max(0, index) != selected) continue;
                Fields.Add(raw == Raw ? arg : arg with { Source = Raw, WriteValue = v => arg.Replace(raw, v) });
            }
            AddPower();
        }
        else if (cmd.name == "TEXT") CaptionFields(parsed);
        else PositionalFields(parsed, cmd);
    }

    string Validate(string raw)
    {
        if (AlphaCommandGrammar.TryValidate(raw[1..^1], 120, out var error)) return raw;
        throw new FormatException(error);
    }

    public string CurrentForm => Fields.FirstOrDefault()?.Label == "模式" ? Fields[0].Value switch
    {
        var v when Same(v, "True") => "True",
        var v when Same(v, "False") => "False",
        var v when Same(v, "Instant") => "Instant",
        _ => "Default"
    } : Fields.Any(f => f.Label == "渐入") ? "Envelope" : "Timed";

    public string Live(bool enabled)
    {
        var name = Command?.name.TrimEnd('V');
        if (name is not ("COLOR" or "ALPHA" or "SIZE" or "ANGLE")) throw new FormatException(Ui.Tr("此事件不支持实时模式"));
        return Validate("<" + name + (enabled ? "V" : "") + Raw[Raw.IndexOf('*')..]);
    }

    public string OnlyTarget(string name)
    {
        if (Command?.SupportsTargets != true || name.Length > 0 && !Command.HasTarget(name))
            throw new FormatException(Ui.Tr("不支持此作用对象"));
        string value = name.Length == 0 && Command.scalar is { allowsNull: false } scalar &&
            ValueSpec?.IsReset(TargetValue) == true ? scalar.defaultText : TargetValue;
        return Validate(prefix + (name.Length == 0 ? "" : name + "=") + value + ">");
    }

    public string AddTarget(string name)
    {
        if (Command?.SupportsTargets != true || !Command.HasTarget(name)) throw new FormatException(Ui.Tr("不支持此作用对象"));
        if (Targets.Contains(AlphaCommandGrammar.NormalizeTarget(name))) return Raw;
        if (Target.Length == 0) return OnlyTarget(name);
        return Validate(Raw[..^1] + "," + name + "=" + TargetValue + ">");
    }

    public string RemoveTarget()
    {
        if (pairs.Count <= 1) return OnlyTarget("");
        return Validate(prefix + string.Join(",", pairs.Where((_, i) => i != selected)) + ">");
    }

    public string SetTargetValue(string value)
    {
        var values = pairs.ToArray();
        string item = values[selected];
        values[selected] = item[..(item.IndexOf('=') + 1)] + value;
        return Validate(prefix + string.Join(",", values) + ">");
    }

    public string SetTransition(bool enabled)
    {
        if (Transition == enabled) return Raw;
        if (ValueSpec?.allowsTransition != true) throw new FormatException(Ui.Tr("此事件不支持过渡"));
        if (enabled)
        {
            string start = ValueSpec.IsReset(TargetValue) ? Command!.scalar!.defaultText : TargetValue;
            return SetTargetValue($"({start},{start},8:1,linear)");
        }
        var values = SplitTuple(TargetValue);
        return SetTargetValue(values[1]);
    }

    public string SetSeparateScale(bool enabled)
    {
        if (ValueSpec?.kind != AlphaValueKind.Scale) throw new FormatException(Ui.Tr("此事件不支持分轴缩放"));
        string ConvertScale(string value)
        {
            if (value.Equals("NULL", StringComparison.OrdinalIgnoreCase)) value = "1";
            var pair = SplitTuple(value);
            return enabled ? pair.Count == 2 ? value : $"({value},{value})" : pair[0];
        }
        if (!Transition) return SetTargetValue(ConvertScale(TargetValue));
        var args = SplitTuple(TargetValue);
        args[0] = ConvertScale(args[0]);
        args[1] = ConvertScale(args[1]);
        return SetTargetValue("(" + string.Join(",", args) + ")");
    }

    static List<string> SplitTuple(string value)
    {
        if (value.StartsWith('(') && value.EndsWith(')') &&
            AlphaCommandGrammar.TrySplitValues(value[1..^1], out var result)) return result;
        return [value];
    }

    void AddPower()
    {
        int index = Fields.FindIndex(a => a.Label == "缓动");
        if (index < 0) return;
        var ease = Fields[index];
        var args = SplitTuple(TargetValue);
        static bool Power(string fn) => fn.ToLowerInvariant() is "easein" or "easeout" or "easeinout";
        string Update(string fn, string? power)
        {
            var values = args.Take(3).Append(fn);
            if (Power(fn) && !string.IsNullOrEmpty(power)) values = values.Append(power);
            return SetTargetValue("(" + string.Join(",", values) + ")");
        }
        Fields[index] = ease with
        {
            Options = NoteValueTransition.Functions, Source = Raw,
            WriteValue = fn => Update(fn, args.ElementAtOrDefault(4))
        };
        if (!Power(ease.Value)) return;
        if (Fields.Count == index + 1)
            Fields.Add(new(-1, 0, "2", "幂次", AlphaValueKind.Number, [])
                { Source = Raw, Implicit = true, WriteValue = value => Update(ease.Value, value) });
        else
            Fields[^1] = Fields[^1] with { Source = Raw, ClearValue = () => Update(ease.Value, null) };
    }

    static readonly string[] captionKeys =
        ["", "", "x", "y", "size", "font", "index", "style", "transition", "color", "origin"];
    static readonly AlphaArgument[] captionDefaults =
        AlphaArgument.Parse("<TEXT*(\"\",2,0,0,32,Default,0,Fade,0,FFFFFF,TopLeft)>").ToArray();

    void CaptionFields(List<AlphaArgument> parsed)
    {
        if (parsed.Count == 0) return;
        Fields.Add(parsed[0]);
        bool named = Raw[(parsed[0].Start + parsed[0].Count)..].Contains('=');
        var actual = captionDefaults.Select(d => parsed.FirstOrDefault(a => a.Label == d.Label)).ToArray();
        string Write(int index, string? value)
        {
            var values = actual.Select(a => a?.Value ?? "").ToArray();
            values[index] = value ?? "";
            var output = new List<string> { values[0] };
            if (named)
            {
                if (values[1] != "") output.Add(values[1]);
                for (int j = 2; j < values.Length; j++)
                    if (values[j] != "") output.Add(captionKeys[j] + "=" + values[j]);
            }
            else
            {
                // 位置式字幕允许跳过任意可选项，不用显式写入后续字段的默认值。
                int end = Array.FindLastIndex(values, v => v != "");
                for (int j = 1; j <= end; j++) output.Add(values[j]);
            }
            return Validate(prefix + "(" + string.Join(",", output) + ")>");
        }
        for (int i = 1; i < actual.Length; i++)
        {
            int index = i;
            bool implicitValue = string.IsNullOrEmpty(actual[i]?.Value);
            var field = implicitValue ? captionDefaults[i] : actual[i]!;
            Fields.Add(field with
            {
                Source = Raw, Implicit = implicitValue,
                WriteValue = implicitValue ? v => Write(index, v) : null,
                ClearValue = () => Write(index, null)
            });
        }
    }

    void PositionalFields(List<AlphaArgument> parsed, AlphaCommandDescriptor cmd)
    {
        if (parsed.Count == 0) return;
        bool reset = Same(parsed[0].Value, "Default") && cmd.SupportsDefaultReset;
        var mode = reset ? AlphaArgumentFormKind.StateOn : AlphaCommandGrammar.ClassifyForm(parsed[0].Value);
        var forms = cmd.forms.Where(f => f.kind == mode);
        // 短时效果与渐入/停留/渐出是两种形态，互相切换需用户明确选择。
        if (mode == AlphaArgumentFormKind.Plain && cmd.category == AlphaCommandCategory.Filter)
            forms = forms.Where(f => (f.MaximumCount >= 4) == (parsed.Count >= 4));
        var form = forms.MaxBy(f => f.MaximumCount) ?? cmd.FormFor(AlphaArgumentFormKind.Plain, parsed.Count);
        if (form == null) { Fields.AddRange(parsed); return; }
        string[] defaults = reset ? ["Default", "0"] : form.slots.Select((slot, i) =>
            i == 0 ? parsed[0].Value : slot.kind == AlphaValueKind.Duration && mode != AlphaArgumentFormKind.Instant ? "0" :
            slot.defaultText == "" ? "0" : slot.defaultText).ToArray();
        var shape = AlphaArgument.Parse(prefix + "(" + string.Join(",", defaults) + ")>");
        if (shape.Count < parsed.Count || shape.Count != defaults.Length)
        {
            Fields.AddRange(parsed);
            return;
        }
        var actual = new AlphaArgument?[shape.Count];
        int at = 0;
        for (int i = 0; i < actual.Length && at < parsed.Count; i++)
        {
            if (shape[i].Label == parsed[at].Label)
                actual[i] = parsed[at++];
        }
        if (at != parsed.Count)
        {
            // 对允许的历史写法保留原字段和原有下标。
            Fields.AddRange(parsed);
            return;
        }

        string? Build(int index, string? value)
        {
            var values = actual.Select(a => a?.Value).ToArray();
            values[index] = value;
            int last = Array.FindLastIndex(values, x => !string.IsNullOrEmpty(x));
            if (last < 0) return null;
            // 例如 MOVE 的最后一个选项可直接跟在坐标后面，SHAKE 则要留出方向的空位。
            for (int pass = 0; pass < 3; pass++)
            {
                var parts = new List<string>();
                for (int j = 0; j <= last; j++)
                {
                    if (!string.IsNullOrEmpty(values[j])) parts.Add(values[j]!);
                    else if (pass != 0) parts.Add(pass == 1 ? "" : defaults[j]);
                }
                var result = prefix + "(" + string.Join(",", parts) + ")>";
                if (!AlphaCommandGrammar.TryValidate(result[1..^1], 120, out _)) continue;
                var read = AlphaArgument.Parse(result);
                if (values.Where((v, i) => !string.IsNullOrEmpty(v) &&
                        !read.Any(a => a.Label == shape[i].Label && a.Value == v)).Any()) continue;
                if (value == null && read.Any(a => a.Label == shape[index].Label && a.Value.Length != 0)) continue;
                return result;
            }
            return null;
        }

        for (int i = 0; i < shape.Count; i++)
        {
            int index = i;
            bool missing = string.IsNullOrEmpty(actual[i]?.Value);
            var arg = missing ? shape[i] : actual[i]!;
            if (missing && Build(i, arg.Value) == null) continue;
            // 重置的候选必须能独立移除，禁止改变剩余位置参数的含义。
            string? clear = !missing && i > 0 && (reset || i < form.slots.Length && form.slots[i].optional ||
                arg.Label is "旋转 PV" or "移动 PV" or "渐变" or "仅音符" or "方向") ? Build(i, null) : null;
            Fields.Add(arg with
            {
                Source = Raw, Implicit = missing,
                WriteValue = missing ? v => Build(index, v) ?? throw new FormatException(Ui.Tr("该参数值不适用于当前模式")) : null,
                ClearValue = clear == null ? null : () => clear
            });
        }
    }

    public bool CanUseEnvelope => Command?.category == AlphaCommandCategory.Filter &&
        Command.forms.Any(f => f.kind == AlphaArgumentFormKind.Plain && f.MaximumCount >= 4);

    // 旧式持续和包络没有开关槽位。只在用户主动切换形态时进行转换。
    public string SwitchForm(string form)
    {
        if (Command == null) throw new FormatException(Ui.Tr("未找到事件"));
        bool envelope = form == "Envelope", timed = form == "Timed";
        if (!envelope && !timed && Fields.FirstOrDefault()?.Label == "模式") return AlphaModes.Switch(Raw, form);
        if (form == CurrentForm) return Raw;
        var kind = envelope || timed ? AlphaArgumentFormKind.Plain : AlphaCommandGrammar.ClassifyForm(form);
        var forms = Command.forms.Where(f => f.kind == kind && (kind != AlphaArgumentFormKind.Plain || (f.MaximumCount >= 4) == envelope));
        foreach (var option in forms.OrderByDescending(f => f.MaximumCount))
        {
            var parts = option.slots.Select((slot, i) => i == 0 && kind != AlphaArgumentFormKind.Plain ? form :
                slot.defaultText != "" ? slot.defaultText : "1").ToArray();
            var shape = AlphaArgument.Parse(prefix + "(" + string.Join(",", parts) + ")>");
            if (shape.Count != parts.Length) continue;
            for (int i = kind == AlphaArgumentFormKind.Plain ? 0 : 1; i < parts.Length; i++)
            {
                var old = Fields.FirstOrDefault(a => a.Label == shape[i].Label && !a.Implicit);
                if (old != null && option.slots[i].Matches(old.Value, 120)) parts[i] = old.Value;
            }
            string raw = prefix + "(" + string.Join(",", parts) + ")>";
            if (AlphaCommandGrammar.TryValidate(raw[1..^1], 120, out _)) return raw;
        }
        throw new FormatException(Ui.Tr("无法切换此事件的模式"));
    }
}
