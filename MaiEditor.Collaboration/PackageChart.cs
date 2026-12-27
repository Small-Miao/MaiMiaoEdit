using System.Text;

namespace MaiEditor.Collaboration;

// 离线交接只计算实际格数。Alpha 叠加流中的空拍不占用主流的编辑格或房间的传输额度。
internal sealed record PackageChart(string Text, string[] References, Chart? Selected)
{
    static readonly ParseLimits limits = new(30000, 60000, 1000000, 100000);

    public static PackageChart Prepare(string text, PackageChart? imported = null, int meter = 4)
    {
        // 先校验导出副本，普通谱与秒数分拍共用按小节排版的输出。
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
            if (exporting && chart.Alpha != null && chart.Cells.Any(c => c.Step < Cell.MinimumStepMs) &&
                JoinCurveGaps(body, chart) is { } joined)
            {
                var repaired = codec.Parse(joined, chart.Cells[0].Time);
                if ((repaired.Errors.Count == 0 || complete && repaired.Errors is [{ Message: Codec.MissingEnd }]) &&
                    SameTiming(chart, repaired))
                {
                    chart = repaired;
                    body = joined;
                    text = Document.Set(text, document.Key, joined);
                }
            }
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

    // 旧版曲线在格线两侧留下极短秒数格。只合并控制点旁的空格，时长归还相邻格，
    // 不删除命令。用解析器给出的逗号位置，避开字幕和注释中的逗号及其他流。
    static string? JoinCurveGaps(string body, Chart chart)
    {
        var events = chart.Alpha!.Tokens.Where(t => t.Stream == 0 && AlphaClip.IsDesignEvent(t))
            .Select(t => t.Time).ToHashSet();
        var cells = chart.Cells;
        var result = new StringBuilder(body.Length);
        int cursor = 0;
        for (int i = 0; i < cells.Count; i++)
        {
            var tiny = cells[i];
            if (tiny.Step >= Cell.MinimumStepMs) continue;
            if (!tiny.Division.StartsWith('#') || tiny.Comma >= body.Length) return null;
            var next = i + 1 < cells.Count ? cells[i + 1] : null;
            bool follows = next != null && events.Contains(next.Time);
            bool early = events.Contains(tiny.Time);
            if (!early && !follows) return null;
            if (early && tiny.Length == 0 && i > 0 && cells[i - 1].Position >= cursor)
            {
                // 采样略早，命令留在下一拍的前缀，前一格补足尾差。
                var prev = cells[i - 1];
                result.Append(body, cursor, prev.Position - cursor).Append(Gap(prev.Step + tiny.Step))
                    .Append(body, prev.Position, tiny.Comma - prev.Position);
                cursor = tiny.Comma + 1;
            }
            else if (follows && next is { Length: 0 } && next.Step >= Cell.MinimumStepMs && next.Comma < body.Length &&
                tiny.Position >= cursor && tiny.Position + tiny.Length == tiny.Comma)
            {
                // 采样略晚，前半格可能带音符。保留该音符原文，仍在同一拍触发。
                result.Append(body, cursor, tiny.Position - cursor)
                    .Append(body, tiny.Comma + 1, next.Position - tiny.Comma - 1)
                    .Append(Gap(tiny.Step + next.Step)).Append(body, tiny.Position, tiny.Length)
                    .Append(body[next.Comma]).Append('{').Append(next.Division).Append('}');
                cursor = next.Comma + 1;
                i++;
            }
            else return null;
        }
        return result.Append(body, cursor, body.Length - cursor).ToString();

        static string Gap(double ms) => "{#" + Chart.Number(ms / 1000) + "}";
    }

    static bool SameTiming(Chart before, Chart after)
    {
        static bool Same(double a, double b) => Math.Abs(a - b) < .000001;
        static double End(Cell c) => c.Time + c.Step;
        if (after.Alpha == null || after.Cells.Count == 0 || !Same(End(before.Cells[^1]), End(after.Cells[^1])) ||
            before.Notes.Count != after.Notes.Count || before.Tempos.Count != after.Tempos.Count ||
            before.Alpha!.Tokens.Count != after.Alpha.Tokens.Count) return false;
        return before.Notes.OrderBy(n => n.Position).Zip(after.Notes.OrderBy(n => n.Position)).All(p =>
                p.First.Raw == p.Second.Raw && p.First.Stream == p.Second.Stream && p.First.Speed == p.Second.Speed &&
                p.First.VisualOnly == p.Second.VisualOnly && Same(p.First.Time, p.Second.Time) && Same(p.First.End, p.Second.End)) &&
            before.Tempos.Zip(after.Tempos).All(p => p.First.Bpm == p.Second.Bpm && Same(p.First.Time, p.Second.Time)) &&
            before.Alpha.Tokens.Zip(after.Alpha.Tokens).All(p => p.First.Raw == p.Second.Raw &&
                p.First.Stream == p.Second.Stream && (p.First.Stream == 0 && AlphaClip.IsDesignEvent(p.First)
                    ? Math.Abs(p.First.Time - p.Second.Time) < Cell.MinimumStepMs : Same(p.First.Time, p.Second.Time)));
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
