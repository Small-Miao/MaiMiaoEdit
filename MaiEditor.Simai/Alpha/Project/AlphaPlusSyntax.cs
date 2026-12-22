using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MaiEditor;

// Alpha+ 编辑态增强文本语法的双向格式化与解析器（供 F6 分屏编辑，保存时编译为标准 Simai Alpha）。
public static class AlphaPlusSyntax
{
    static readonly Regex layerHead = new(@"^@layer\s+""(?<name>[^""]+)""(?:\s+\[(?<opts>[^\]]+)\])?\s*\{", RegexOptions.CultureInvariant);
    static readonly Regex spanLine = new(@"^@span\s+(?<cmd>[A-Za-z_]+)\s+\[(?<mode>\w+)\]\s+@(?<start>\d+(?:\.\d+)?)(?:\.\.(?<end>\d+(?:\.\d+)?))?\s*=>\s*(?<on><[^>]+>)(?:\s*\|\|\s*(?<off><[^>]+>))?", RegexOptions.CultureInvariant);
    static readonly Regex curveHead = new(@"^@curve\s+""(?<layer>[^""]+)""\s+(?<cmd>[A-Za-z_]+)(?:\[(?<target>[^\]]*)\])?\s*\{", RegexOptions.CultureInvariant);
    static readonly Regex curvePt = new(@"^@(?<ms>[\d.]+)\s*=>\s*(?<val>\S+)(?:\s+--\((?<ease>[a-zA-Z]+)(?:,(?<pow>[\d.]+))?\)-->)?", RegexOptions.CultureInvariant);
    static readonly Regex repeatLine = new(@"^@repeat\s+""(?<layer>[^""]+)""\s+@(?<ms>[\d.]+)\s+count=(?<cnt>\d+)\s+step=(?<step>\S+)\s+rotate=(?<rot>-?\d+)\s*=>\s*(?<tpl>.+)$", RegexOptions.CultureInvariant);
    static readonly Regex atLine = new(@"^@(?<ms>[\d.]+)\s*:\s*(?<body>.+)$", RegexOptions.CultureInvariant);
    static readonly Regex tempoLine = new(@"^@bpm\s+@(?<ms>[\d.]+)\s*=\s*(?<bpm>[\d.]+)$", RegexOptions.CultureInvariant);

    public static string Format(AlphaDifficultyProject diff, AlphaProject? project = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine("|| MaiEditor Alpha+ 编辑语法（保存时自动编译为 100% 标准 Simai Alpha）");
        foreach (var t in diff.BaseTempos.OrderBy(x => x.TimeMs))
            sb.AppendLine($"@bpm @{Chart.Number(Math.Round(t.TimeMs, 3))} = {Chart.Number(t.Bpm)}");

        if (diff.Clips.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("|| === 演出状态区间 ===");
            foreach (var c in diff.Clips.OrderBy(x => x.StartMs))
            {
                string range = c.EndMs.HasValue
                    ? $"{Chart.Number(Math.Round(c.StartMs, 3))}..{Chart.Number(Math.Round(c.EndMs.Value, 3))}"
                    : Chart.Number(Math.Round(c.StartMs, 3));
                string off = string.IsNullOrWhiteSpace(c.OffRaw) ? "" : " || " + c.OffRaw;
                sb.AppendLine($"@span {c.Command} [{c.Mode}] @{range} => {c.OnRaw}{off}");
            }
        }

        if (diff.Automations.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("|| === 自动化曲线 ===");
            foreach (var curve in diff.Automations)
            {
                string layerName = diff.Layers.FirstOrDefault(l => l.Id == curve.LayerId)?.Name ?? "主谱";
                string cmd = curve.Live ? curve.Command + "V" : curve.Command;
                string tgt = string.IsNullOrEmpty(curve.Target) ? "" : $"[{curve.Target}]";
                sb.AppendLine($"@curve \"{layerName}\" {cmd}{tgt} {{");
                foreach (var p in curve.Points.OrderBy(x => x.TimeMs))
                {
                    string ease = p.Easing.Equals("step", StringComparison.OrdinalIgnoreCase)
                        ? ""
                        : MathF.Abs(p.Power - 2f) > .001f ? $" --({p.Easing},{Chart.Number(p.Power)})-->" : $" --({p.Easing})-->";
                    sb.AppendLine($"  @{Chart.Number(Math.Round(p.TimeMs, 3))} => {p.Value}{ease}");
                }
                sb.AppendLine("}");
            }
        }

        if (diff.Patterns.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("|| === 图案生成器 ===");
            foreach (var p in diff.Patterns)
            {
                string layerName = diff.Layers.FirstOrDefault(l => l.Id == p.LayerId)?.Name ?? "主谱";
                sb.AppendLine($"@repeat \"{layerName}\" @{Chart.Number(Math.Round(p.StartMs, 3))} count={p.Count} step={p.StepBeat} rotate={p.RotateStep} => {p.TemplateRaw}");
            }
        }

        foreach (var layer in diff.Layers)
        {
            sb.AppendLine();
            var opts = new List<string> { $"role={layer.Role}", $"color={layer.Color}" };
            if (!string.IsNullOrEmpty(layer.Group)) opts.Add($"group={layer.Group}");
            if (!string.IsNullOrEmpty(layer.TypeHint)) opts.Add($"type={layer.TypeHint}");
            if (layer.SyncBpm) opts.Add("syncBpm=true");
            sb.AppendLine($"@layer \"{layer.Name}\" [{string.Join(", ", opts)}] {{");

            var grouped = new SortedDictionary<long, (double Ms, List<string> Items)>();
            void Push(double ms, string item)
            {
                long k = (long)Math.Round(ms * 1000);
                if (!grouped.TryGetValue(k, out var e)) grouped[k] = e = (ms, []);
                e.Items.Add(item);
            }
            foreach (var cmd in layer.Commands) Push(cmd.TimeMs, cmd.Raw);
            foreach (var note in layer.Notes) Push(note.TimeMs, FormatNote(note));
            foreach (var entry in grouped.Values)
                sb.AppendLine($"  @{Chart.Number(Math.Round(entry.Ms, 3))}: {string.Join(" / ", entry.Items)}");
            sb.AppendLine("}");
        }
        return sb.ToString();
    }

    public static AlphaDifficultyProject Parse(string text, AlphaDifficultyProject? basis = null)
    {
        var diff = new AlphaDifficultyProject { FirstMs = basis?.FirstMs ?? 0 };
        var lines = text.Replace("\r\n", "\n").Split('\n');
        AlphaLayer? currentLayer = null;
        AlphaAutomationCurve? currentCurve = null;
        int layerSeq = 0, clipSeq = 0, noteSeq = 0, curveSeq = 0, patSeq = 0;

        double BpmAt(double ms)
        {
            double bpm = diff.BaseTempos.FirstOrDefault()?.Bpm ?? 120;
            foreach (var t in diff.BaseTempos) if (t.TimeMs <= ms + .001) bpm = t.Bpm;
            return bpm;
        }

        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.Length == 0 || line.StartsWith("||", StringComparison.Ordinal)) continue;
            if (line == "}")
            {
                currentLayer = null;
                currentCurve = null;
                continue;
            }

            if (currentCurve != null)
            {
                var m = curvePt.Match(line);
                if (!m.Success) throw new FormatException($"Alpha+ 第 {i + 1} 行曲线节点格式错误：{line}");
                double ms = double.Parse(m.Groups["ms"].Value, CultureInfo.InvariantCulture);
                string val = m.Groups["val"].Value;
                string ease = m.Groups["ease"].Success ? m.Groups["ease"].Value : "step";
                float pow = m.Groups["pow"].Success ? float.Parse(m.Groups["pow"].Value, CultureInfo.InvariantCulture) : 2f;
                currentCurve.Points.Add(new() { TimeMs = ms, Bpm = BpmAt(ms), Value = val, Easing = ease, Power = pow });
                continue;
            }

            if (currentLayer != null)
            {
                var m = atLine.Match(line);
                if (!m.Success) throw new FormatException($"Alpha+ 第 {i + 1} 行图层内容格式错误：{line}");
                double ms = double.Parse(m.Groups["ms"].Value, CultureInfo.InvariantCulture);
                double bpm = BpmAt(ms);
                foreach (var token in SplitItems(m.Groups["body"].Value))
                {
                    if (token.StartsWith('<') && token.EndsWith('>'))
                        currentLayer.Commands.Add(new() { TimeMs = ms, Bpm = bpm, Raw = token });
                    else
                    {
                        var (raw, ov) = ParseNote(token);
                        currentLayer.Notes.Add(new() { Id = "n_" + (++noteSeq), TimeMs = ms, Bpm = bpm, Raw = raw, Overrides = ov });
                    }
                }
                continue;
            }

            if (tempoLine.Match(line) is { Success: true } tm)
            {
                diff.BaseTempos.Add(new()
                {
                    TimeMs = double.Parse(tm.Groups["ms"].Value, CultureInfo.InvariantCulture),
                    Bpm = double.Parse(tm.Groups["bpm"].Value, CultureInfo.InvariantCulture)
                });
                continue;
            }

            if (spanLine.Match(line) is { Success: true } sm)
            {
                double start = double.Parse(sm.Groups["start"].Value, CultureInfo.InvariantCulture);
                double? end = sm.Groups["end"].Success ? double.Parse(sm.Groups["end"].Value, CultureInfo.InvariantCulture) : null;
                diff.Clips.Add(new()
                {
                    Id = "c_" + (++clipSeq),
                    Command = sm.Groups["cmd"].Value,
                    Mode = sm.Groups["mode"].Value,
                    StartMs = start,
                    EndMs = end,
                    StartBpm = BpmAt(start),
                    EndBpm = end.HasValue ? BpmAt(end.Value) : BpmAt(start),
                    OnRaw = sm.Groups["on"].Value,
                    OffRaw = sm.Groups["off"].Success ? sm.Groups["off"].Value : null
                });
                continue;
            }

            if (curveHead.Match(line) is { Success: true } cm)
            {
                string rawCmd = cm.Groups["cmd"].Value.ToUpperInvariant();
                bool live = rawCmd.EndsWith('V') && rawCmd != "SV";
                currentCurve = new()
                {
                    Id = "a_" + (++curveSeq),
                    LayerId = cm.Groups["layer"].Value,
                    Command = live ? rawCmd[..^1] : rawCmd,
                    Target = cm.Groups["target"].Success ? cm.Groups["target"].Value : "",
                    Live = live
                };
                diff.Automations.Add(currentCurve);
                continue;
            }

            if (repeatLine.Match(line) is { Success: true } rm)
            {
                double ms = double.Parse(rm.Groups["ms"].Value, CultureInfo.InvariantCulture);
                diff.Patterns.Add(new()
                {
                    Id = "p_" + (++patSeq),
                    LayerId = rm.Groups["layer"].Value,
                    StartMs = ms,
                    Bpm = BpmAt(ms),
                    Count = int.Parse(rm.Groups["cnt"].Value, CultureInfo.InvariantCulture),
                    StepBeat = rm.Groups["step"].Value,
                    RotateStep = int.Parse(rm.Groups["rot"].Value, CultureInfo.InvariantCulture),
                    TemplateRaw = rm.Groups["tpl"].Value.Trim()
                });
                continue;
            }

            if (layerHead.Match(line) is { Success: true } lm)
            {
                var layer = new AlphaLayer
                {
                    Id = layerSeq == 0 ? "layer_main" : "layer_" + layerSeq,
                    Name = lm.Groups["name"].Value,
                    Role = layerSeq == 0 ? "main" : "overlay"
                };
                layerSeq++;
                if (lm.Groups["opts"].Success)
                {
                    foreach (var kv in lm.Groups["opts"].Value.Split(',', StringSplitOptions.TrimEntries))
                    {
                        var pair = kv.Split('=', 2, StringSplitOptions.TrimEntries);
                        if (pair.Length != 2) continue;
                        switch (pair[0].ToLowerInvariant())
                        {
                            case "role": layer.Role = pair[1]; if (layer.IsMain) layer.Id = "layer_main"; break;
                            case "color": layer.Color = pair[1]; break;
                            case "group": layer.Group = pair[1]; break;
                            case "type": layer.TypeHint = pair[1]; break;
                            case "syncbpm": layer.SyncBpm = pair[1].Equals("true", StringComparison.OrdinalIgnoreCase); break;
                        }
                    }
                }
                diff.Layers.Add(layer);
                currentLayer = layer;
                continue;
            }

            throw new FormatException($"Alpha+ 第 {i + 1} 行无法识别：{line}");
        }

        // 将曲线和图案里按名称引用的图层解析为真实 LayerId。
        foreach (var c in diff.Automations)
            c.LayerId = diff.Layers.FirstOrDefault(l => l.Name == c.LayerId || l.Id == c.LayerId)?.Id ?? "layer_main";
        foreach (var p in diff.Patterns)
            p.LayerId = diff.Layers.FirstOrDefault(l => l.Name == p.LayerId || l.Id == p.LayerId)?.Id ?? "layer_main";
        if (diff.BaseTempos.Count == 0) diff.BaseTempos.Add(new() { TimeMs = diff.FirstMs, Bpm = 120 });
        if (diff.Layers.Count == 0) diff.Layers.Add(new() { Id = "layer_main", Name = "主谱", Role = "main" });
        return diff;
    }

    static string FormatNote(AlphaLayerNote note)
    {
        if (note.Overrides is not { HasAny: true } ov) return note.Raw;
        var props = new List<string>();
        if (!string.IsNullOrWhiteSpace(ov.Color)) props.Add("color=" + ov.Color);
        if (ov.Alpha is { } a) props.Add("alpha=" + Chart.Number(a));
        if (!string.IsNullOrWhiteSpace(ov.Size)) props.Add("size=" + ov.Size);
        if (ov.Angle is { } ang) props.Add("angle=" + Chart.Number(ang));
        if (ov.Hs is { } hs) props.Add("hs=" + Chart.Number(hs));
        if (ov.Sv is { } sv) props.Add("sv=" + Chart.Number(sv));
        if (ov.Spawn is { } sp) props.Add("spawn=" + Chart.Number(sp));
        if (ov.Destroy is { } ds) props.Add("destroy=" + Chart.Number(ds));
        if (!string.IsNullOrWhiteSpace(ov.Bounce)) props.Add("bounce=" + ov.Bounce);
        if (ov.Fake is { } fk) props.Add(fk ? "fake" : "fake=false");
        if (ov.Live) props.Add("live");
        return $"{note.Raw}{{{string.Join(", ", props)}}}";
    }

    static (string Raw, AlphaNoteOverrides? Overrides) ParseNote(string token)
    {
        int open = token.IndexOf('{');
        if (open <= 0 || !token.EndsWith('}')) return (token, null);
        string raw = token[..open].Trim();
        string inside = token[(open + 1)..^1];
        var ov = new AlphaNoteOverrides();
        foreach (var part in SplitTopLevel(inside))
        {
            if (part.Equals("fake", StringComparison.OrdinalIgnoreCase)) { ov.Fake = true; continue; }
            if (part.Equals("live", StringComparison.OrdinalIgnoreCase)) { ov.Live = true; continue; }
            int eq = part.IndexOf('=');
            if (eq <= 0) continue;
            string k = part[..eq].Trim().ToLowerInvariant();
            string v = part[(eq + 1)..].Trim();
            switch (k)
            {
                case "color": ov.Color = v; break;
                case "alpha": ov.Alpha = float.Parse(v, CultureInfo.InvariantCulture); break;
                case "size": ov.Size = v; break;
                case "angle": ov.Angle = float.Parse(v, CultureInfo.InvariantCulture); break;
                case "hs": ov.Hs = float.Parse(v, CultureInfo.InvariantCulture); break;
                case "sv": ov.Sv = float.Parse(v, CultureInfo.InvariantCulture); break;
                case "spawn": ov.Spawn = float.Parse(v, CultureInfo.InvariantCulture); break;
                case "destroy": ov.Destroy = float.Parse(v, CultureInfo.InvariantCulture); break;
                case "bounce": ov.Bounce = v; break;
                case "fake": ov.Fake = bool.Parse(v); break;
                case "live": ov.Live = bool.Parse(v); break;
            }
        }
        return (raw, ov.HasAny ? ov : null);
    }

    static IEnumerable<string> SplitItems(string text)
    {
        int depth = 0, start = 0;
        bool quote = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '"') quote = !quote;
            if (quote) continue;
            if (c is '<' or '(' or '{' or '[') depth++;
            else if (c is '>' or ')' or '}' or ']') depth = Math.Max(0, depth - 1);
            else if (c == '/' && depth == 0)
            {
                string item = text[start..i].Trim();
                if (item.Length > 0) yield return item;
                start = i + 1;
            }
        }
        string tail = text[start..].Trim();
        if (tail.Length > 0) yield return tail;
    }

    static IEnumerable<string> SplitTopLevel(string text)
    {
        int depth = 0, start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '(') depth++;
            else if (text[i] == ')') depth--;
            else if (text[i] == ',' && depth == 0)
            {
                yield return text[start..i].Trim();
                start = i + 1;
            }
        }
        if (start < text.Length) yield return text[start..].Trim();
    }
}
