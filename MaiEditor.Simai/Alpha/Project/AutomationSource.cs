using System.Text;
using System.Text.RegularExpressions;
using MajdataCore;
using static MaiEditor.PlusSyntax;

namespace MaiEditor;

// 源码与曲线面板共用同一个关键帧序列。缓动参数属于左端节点。
public static class AutomationSource
{
    public static readonly string[] Channels = ["SV", "HS", "SPAWN", "DESTROY", "ALPHA", "SIZE", "COLOR", "ANGLE"];
    public static string Write(string layer, string channel, string target, IReadOnlyList<CurveKey> points)
    {
        if (points.Count == 0) throw new FormatException("曲线缺少关键帧");
        var s = new StringBuilder("@curve \"").Append(layer).Append("\" ").Append(channel);
        if (target.Length > 0) s.Append("[target=").Append(target).Append(']');
        s.Append(" {\n    ");
        for (int i = 0; i < points.Count; i++)
        {
            var point = points[i];
            if (i > 0)
            {
                var prev = points[i - 1];
                s.Append(" --(").Append(prev.Easing);
                if (prev.Easing is "easein" or "easeout" or "easeinout") s.Append(',').Append(Chart.Number(prev.Power));
                s.Append(")-->\n    ");
            }
            s.Append("@at ").Append(Chart.Number(point.Beat)).Append("b => ").Append(point.Value);
        }
        return s.Append("\n}").ToString();
    }
    public static float Progress(string easing, double fraction, float power = 2) => easing == "step" ?
        fraction < 1 ? 0 : 1 : new NoteValueTransition { easing = easing, parameter = power, duration = 1 }.Progress(fraction);
    public static string Value(CurveKey from, CurveKey to, string duration)
    {
        if (from.Easing == "step" || from.Value == to.Value) return from.Value;
        string parameter = from.Easing is "easein" or "easeout" or "easeinout" ? "," + Chart.Number(from.Power) : "";
        return $"({from.Value},{to.Value},{duration},{from.Easing}{parameter})";
    }
}

internal sealed partial class AlphaPlus
{
    static readonly Regex node = new(@"\G\s*@at\s+([\d.:b]+)\s*=>\s*(\([^()]*\)|#?[\w.+-]+)\s*(?:--\(([^)]*)\)-->)?\s*",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(300));

    void Curve(Block block)
    {
        var spec = block.Options.Split(':', 2);
        string cmd = spec[0].ToUpperInvariant();
        bool live = cmd is "SIZEV" or "COLORV" or "ALPHAV" or "ANGLEV";
        string channel = live ? cmd[..^1] : cmd;
        if (!AutomationSource.Channels.Contains(channel))
            throw new AlphaSourceException(block.Span.Start, "不支持的自动化通道 " + cmd);
        var args = Options(spec[1]);
        string target = args.GetValueOrDefault("target", "");
        int index = block.Name == "主谱" ? 0 : logical.FindIndex(l => l.Name == block.Name);
        if (index < 0) throw new AlphaSourceException(block.Span.Start, "找不到图层 " + block.Name);
        var layer = logical[index];
        int stream = layer.Streams[0];
        List<CurveKey> keys = [];
        List<SourceRange> origins = [];
        bool arrow = false;
        for (int pos = 0; pos < block.Body.Length;)
        {
            Spaces(block.Body, ref pos);
            if (pos == block.Body.Length) break;
            int skip = Trivia(block.Body, pos);
            if (skip > pos) { pos = skip; continue; }
            var m = node.Match(block.Body, pos);
            if (!m.Success) throw new AlphaSourceException(block.Offset + pos, "曲线需要 @at 位置 => 数值");
            string[] options = Split(m.Groups[3].Value);
            string easing = options.Length > 0 ? options[0].ToLowerInvariant() : "linear";
            float power = options.Length == 2 ? (float)Number(options[1]) : 2;
            if (options.Length > 2 || power is < .1f or > 100 ||
                easing != "step" && !NoteValueTransition.Functions.Contains(easing))
                throw new AlphaSourceException(block.Offset + pos, "无效的缓动或幂次");
            double beat = clock.Beat(clock.Parse(m.Groups[1].Value));
            string value = m.Groups[2].Value;
            if (keys.Count != 0 && beat < keys[^1].Beat - 1e-8) throw new AlphaSourceException(block.Offset + pos, "关键帧必须从早到晚排列");
            if (keys.Count != 0 && Math.Abs(beat - keys[^1].Beat) < 1e-8)
            {
                if (value != keys[^1].Value) throw new AlphaSourceException(block.Offset + pos, "同拍关键帧的值冲突");
                keys.RemoveAt(keys.Count - 1);
                origins.RemoveAt(origins.Count - 1);
            }
            keys.Add(new(beat, value, easing, power));
            origins.Add(new(block.Offset + pos, m.Length, index, "curve"));
            arrow = m.Groups[3].Success;
            pos += m.Length;
        }
        if (keys.Count == 0 || arrow) throw new AlphaSourceException(block.Offset, "曲线缺少末端关键帧");
        for (int i = 0; i < keys.Count; i++)
        {
            double time = clock.Time(keys[i].Beat), bpm = clock.Bpm(time);
            string value = keys[i].Value;
            if (i + 1 < keys.Count)
            {
                string span = AlphaClip.BeatValue(clock.Time(keys[i + 1].Beat) - time, 60000 / bpm, 192);
                value = AutomationSource.Value(keys[i], keys[i + 1], span);
            }
            events.Add(new(time, bpm, stream, Attribute(cmd, value, target), origins[i], cmd));
        }
        automations.Add(new("curve_" + automations.Count, layer.Id, channel, target, live, [.. keys], block.Span.Start, block.Span.Length));
    }
}
