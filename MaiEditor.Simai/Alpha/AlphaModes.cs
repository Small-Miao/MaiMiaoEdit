using MajdataCore;

namespace MaiEditor;

// 状态、关闭与瞬时三种形式的长度不同，按语法槽位重组，而不是单独替换开头的关键字。
public static class AlphaModes
{
    public static string[] Options(AlphaCommandDescriptor cmd)
    {
        var choices = new List<string>();
        if (cmd.forms.Any(f => f.kind == AlphaArgumentFormKind.StateOn)) choices.Add("True");
        if (cmd.forms.Any(f => f.kind == AlphaArgumentFormKind.StateOff)) choices.Add("False");
        if (cmd.forms.Any(f => f.kind == AlphaArgumentFormKind.Instant)) choices.Add("Instant");
        if (cmd.SupportsDefaultReset) choices.Add("Default");
        return choices.ToArray();
    }

    public static string Switch(string raw, string mode, string? remembered = null)
    {
        int star = raw.IndexOf('*');
        if (star < 2 || !AlphaCommandGrammar.TryFind(raw[1..star].Trim(), out var cmd) || cmd == null ||
            !Options(cmd).Contains(mode))
            throw new FormatException(Ui.Tr("此事件不支持该模式"));
        var args = AlphaArgument.Parse(raw);
        if (args.Count == 0) throw new FormatException(Ui.Tr("缺少事件参数"));
        if (args[0].Value.Equals(mode, StringComparison.OrdinalIgnoreCase)) return raw;
        if (remembered != null && remembered.StartsWith(raw[..(star + 1)], StringComparison.OrdinalIgnoreCase) &&
            AlphaArgument.Parse(remembered).FirstOrDefault()?.Value.Equals(mode, StringComparison.OrdinalIgnoreCase) == true &&
            AlphaCommandGrammar.TryValidate(remembered[1..^1], 120, out _))
            return remembered;

        string Make(IEnumerable<string> values) => raw[..(star + 1)] + "(" + string.Join(",", values) + ")>";
        if (mode == "Default")
        {
            var transition = args.FirstOrDefault(a => a.Kind == AlphaValueKind.Duration);
            return Make(transition == null ? [mode] : [mode, transition.Value]);
        }
        var target = AlphaCommandGrammar.ClassifyForm(mode);
        var values = args.Skip(1).Where(a => !string.IsNullOrWhiteSpace(a.Value)).ToArray();
        // 先保留能沿用的参数，再按默认值补齐缺少的必填字段。布尔尾项和过渡有多种合法组合。
        string? best = null;
        int score = int.MinValue;
        foreach (var form in cmd.forms.Where(f => f.kind == target))
        {
            for (int count = form.MinimumCount; count <= form.MaximumCount; count++)
            {
                var pool = values.ToList();
                var parts = new List<string> { mode };
                int kept = 0;
                for (int i = 1; i < count; i++)
                {
                    var slot = form.slots[i];
                    int found = pool.FindIndex(a => a.Kind == slot.kind && slot.Matches(a.Value, 120));
                    if (found >= 0)
                    {
                        parts.Add(pool[found].Value);
                        pool.RemoveAt(found);
                        kept++;
                    }
                    else parts.Add(slot.defaultText);
                }
                string candidate = Make(parts);
                int rank = kept * 20 - count;
                if (rank <= score || !AlphaCommandGrammar.TryValidate(candidate[1..^1], 120, out _)) continue;
                best = candidate;
                score = rank;
            }
        }
        return best ?? throw new FormatException(Ui.Tr("无法切换此事件的模式"));
    }
}
