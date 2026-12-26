using System.Globalization;

namespace MaiEditor;

// 字幕坐标以左上角或中心为原点，Y 向下。MOVE 用向上的正 Y 表示位移。
public sealed record AlphaCoordinate(string Raw, bool Move, bool Center, double X, double Y,
    AlphaArgument? FieldX, AlphaArgument? FieldY, bool Named)
{
    public static AlphaCoordinate? Read(AlphaToken token)
    {
        if (token.Name is not ("TEXT" or "MOVE")) return null;
        var args = AlphaArgument.Parse(token.Raw);
        static double Number(AlphaArgument? part) =>
            double.TryParse(part?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) ? v : 0;
        bool move = token.Name == "MOVE";
        bool center = move || args.Any(a => a.Label == "原点" && a.Value.Equals("Center", StringComparison.OrdinalIgnoreCase));
        var x = args.FirstOrDefault(a => a.Label == (move ? "水平偏移" : "横坐标"));
        var y = args.FirstOrDefault(a => a.Label == (move ? "垂直偏移" : "纵坐标"));
        if (move && (x == null || y == null)) return null;
        bool named = args.Skip(1).Any(a => token.Raw[..a.Start].TrimEnd().EndsWith('='));
        return new(token.Raw, move, center, Number(x), Number(y), x, y, named);
    }

    public string At(double x, double y)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y)) throw new FormatException(Ui.Tr("坐标无效"));
        string result = Raw;
        string dx = Chart.Number(Math.Round(x, 5));
        string dy = Chart.Number(Math.Round(y, 5));
        var fields = new[] { (Field: FieldX, Text: dx), (Field: FieldY, Text: dy) };
        foreach (var pair in fields.OrderByDescending(a => a.Field?.Start))
            if (pair.Field is { } field) result = field.Replace(result, pair.Text);
        if (FieldX == null || FieldY == null)
        {
            int end = result.LastIndexOf(')');
            if (end < 0) throw new FormatException(Ui.Tr("缺少字幕参数"));
            // 位置参数仅写了 x 时继续补 y。其他省略项使用命名形式，保留原有命名参数和引号。
            string extra;
            if (!Named && FieldX != null) extra = "," + dy;
            else if (!Named && AlphaArgument.Parse(result).ElementAtOrDefault(1)?.Value == "") extra = "," + dx + "," + dy;
            else extra = (FieldX == null ? ",x=" + dx : "") + (FieldY == null ? ",y=" + dy : "");
            result = result.Insert(end, extra);
        }
        return result;
    }
}
