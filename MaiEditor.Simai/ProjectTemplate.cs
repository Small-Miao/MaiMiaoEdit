// 将已有的绝对节拍时间写成可继续编辑的空谱。首拍使用秒，外部计时点和内部校验使用毫秒。
using System.Globalization;
using System.Text;

namespace MaiEditor;

public readonly record struct SongTempo(decimal Time, decimal Beat, int Meter)
{
    public decimal Bpm => decimal.Round(60000m / Beat, 12);
}

public static class ProjectTemplate
{
    public static string Create(string title, string artist, IReadOnlyList<SongTempo>? tempos = null)
    {
        static string Field(string value) => value.ReplaceLineEndings(" ").Trim();
        string text = Document.Set(Document.Empty, "title", string.IsNullOrWhiteSpace(title) ? "未命名谱面" : Field(title));
        text = Document.Set(text, "artist", Field(artist));
        if (tempos == null) return text;
        if (tempos.Count is < 1 or > 10000) throw new FormatException(Ui.Tr("BPM 点数量无效"));

        static string Number(decimal value) => value.ToString("0.##################", CultureInfo.InvariantCulture);
        var body = new StringBuilder("\n");
        int meter = 4, remaining = 60000;
        for (int i = 0; i < tempos.Count; i++)
        {
            var point = tempos[i];
            if (point.Beat is < 6 or > 60000 || point.Meter is < 1 or > 64 || point.Time is < -86400000 or > 86400000)
                throw new FormatException(Ui.Tr("BPM、拍号或偏移超出谱面范围"));
            if (point.Meter != meter)
            {
                meter = point.Meter;
                body.Append('@').Append(meter).Append("/4\n");
            }
            body.Append('(').Append(Number(point.Bpm)).Append(')');
            if (i == tempos.Count - 1)
            {
                body.Append("{4}").Append(',', meter).Append('E');
                break;
            }
            decimal span = tempos[i + 1].Time - point.Time;
            if (span is < .01m or > 86400000m) throw new FormatException(Ui.Tr("相邻 BPM 点的间隔超出谱面范围"));
            // 可整分的间隔优先写普通拍格。红线可以落在任意毫秒，不能吸附到最近的整拍。
            string seconds = "#" + Number(span / 1000);
            var gap = Codec.BeatGap((double)span, (double)point.Bpm, seconds);
            if (gap.Count + gap.TailCount > remaining - (tempos.Count - i - 2) - 64)
                gap = new(seconds, 1);
            body.Append(gap.Grid).Append(gap.Commas).Append('\n');
            remaining -= gap.Count + gap.TailCount;
        }
        text = Document.Set(text, "first", Number(tempos[0].Time / 1000));
        text = Document.Set(text, "inote_5", SimaiFormatter.ByMeasure(body.ToString()));
        var parsed = new Document(text).Read();
        if (parsed.Errors.Count != 0 || parsed.Tempos.Count != tempos.Count || parsed.Notes.Count != 0 ||
            parsed.Cells.Any(c => Math.Abs(c.Time) > 86400000) ||
            parsed.Tempos.Where((t, i) => Math.Abs(t.Time - (double)tempos[i].Time) > .001 ||
                Math.Abs(t.Bpm - (double)tempos[i].Bpm) > .000001).Any())
            throw new FormatException(Ui.Tr("无法准确保留节拍时间，请检查 BPM 列表"));
        return text;
    }
}
