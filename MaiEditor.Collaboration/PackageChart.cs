using System.Text;

namespace MaiEditor.Collaboration;

// 离线交接只计算实际格数。Alpha 叠加流中的空拍不占用主流的编辑格或房间的传输额度。
internal sealed record PackageChart(string Text, string[] References, Chart? Selected)
{
    static readonly ParseLimits limits = new(30000, 60000, 1000000, 100000);

    public static PackageChart Prepare(string text, PackageChart? imported = null, int meter = 4)
    {
        // 原文通过严格校验后，普通谱与秒数分拍共用按小节排版的输出。
        var valid = imported != null && imported.Text == text && !text.Contains('，')
            ? imported : Check(text, exporting: true);
        var candidate = new Document(valid.Text).ExportText(meter);
        if (candidate == valid.Text) return valid;
        // 能在旧版中打开的原谱，不因自动展开秒数分拍而变成只能由新版打开的大谱。
        if (Sheet.FitsSource(valid.Text) && !Sheet.FitsSource(candidate)) return valid;
        try { return Check(candidate); }
        catch (FormatException) { return valid; }
    }

    public static PackageChart Check(string text, bool exporting = false, bool baseline = false, int selectedLevel = 0)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new FormatException(Ui.Tr("谱面内容为空"));
        if (text.Contains('\0')) throw new FormatException(Ui.Tr("谱面含空字符，请检查文本编码"));
        if (Encoding.UTF8.GetByteCount(text) > ChartPackage.MaxChartBytes)
            throw new FormatException(Ui.Tr("谱面正文超过 8 MiB，请减少谱面内容"));
        var document = new Document(text);
        var codec = new Codec { Limits = limits };
        var references = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Chart? selected = null;
        int notes = 0;
        bool found = false;
        for (int level = 1; level <= 7; level++)
        {
            document.Level = level;
            string body = document.Get(document.Key);
            if (string.IsNullOrWhiteSpace(body)) continue;
            found = true;
            Chart chart;
            try { chart = document.Read(codec); }
            catch (InvalidDataException e) { throw new FormatException(Ui.F($"难度 {level} 的{e.Message}"), e); }
            // 只补最后一格已经完整结束的主流。原稿由审阅保留，不改动其内容。
            bool complete = (exporting || baseline) && chart.Errors is [{ Message: Codec.MissingEnd }] &&
                chart.Cells.LastOrDefault()?.Comma == body.Length - 1 && body[^1] is ',' or '，';
            if (!complete && chart.Errors.FirstOrDefault() is { } issue)
                throw new ChartSyntaxException(level, body, issue.Position, issue.DisplayMessage);
            if (!Sheet.InRange(chart)) throw new FormatException(Ui.F($"难度 {level} 的物件或时间超出允许范围"));
            if (level == selectedLevel) selected = chart;
            if (chart.Alpha != null) AlphaPackage.Collect(chart, references);
            notes += chart.Notes.Count;
            if (notes > 60000) throw new FormatException(Ui.Tr("全部难度的音符合计超过 60000 个"));
            if (!exporting || !complete && !body.Contains('，')) continue;
            var normalized = NormalizeCommas(body, chart);
            if (complete) normalized += "E";
            if (normalized != body) text = Document.Set(text, document.Key, normalized);
        }
        if (!found) throw new FormatException(Ui.Tr("谱面中没有可用的难度"));
        if (exporting && Encoding.UTF8.GetByteCount(text) > ChartPackage.MaxChartBytes)
            throw new FormatException(Ui.Tr("补全后的谱面正文超过 8 MiB"));
        return new(text, [.. references], selected);
    }

    static string NormalizeCommas(string body, Chart chart)
    {
        if (!body.Contains('，')) return body;
        char[]? result = null;
        // 解析器已排除字幕、文件名和注释里的标点，不能直接对整份谱做字符串替换。
        void Replace(List<Cell> cells)
        {
            foreach (var cell in cells)
                if (cell.Comma < body.Length && body[cell.Comma] == '，')
                    (result ??= body.ToCharArray())[cell.Comma] = ',';
        }
        Replace(chart.Cells);
        if (chart.Alpha != null) Replace(chart.Alpha.OverlayCells);
        return result == null ? body : new string(result);
    }
}
