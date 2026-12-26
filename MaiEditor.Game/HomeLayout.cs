namespace MaiEditor;

// 桌面控件和浏览器画布使用同一套逻辑坐标。右侧的空态、历史与滚动条共用一块区域。
static class HomeLayout
{
    public const int Width = 1264, Height = 592, CenterX = 208, CenterY = 150, Mark = 196;
    public const int PanelX = 480, PanelWidth = Width - PanelX, Inset = 26, ContentWidth = PanelWidth - 2 * Inset;
    public const int ActionsX = 14, ActionsWidth = (CenterX - ActionsX) * 2, NewY = 420, OpenY = 498;
    public const int ListTop = 92, Rows = 5, Stride = 96, RowHeight = 86, ListHeight = Stride * (Rows - 1) + RowHeight;
    public const int Rail = PanelWidth - 21;
    public const string Light = "384D47", Shade = "2C3E39", Link = "DCEAE4", Drop = "354641";
    public static int Offset(int value, int count) => Math.Clamp(value, 0, Math.Max(0, count - Rows));
    public static string Count(int first, int count) => count <= Rows ? Ui.F($"共 {count} 项") : $"{first + 1} – {first + Rows}   /   {count}";

    // 空态的节奏装饰只在初始化时计算，避免读取音频或在浏览器逐帧生成波形。
    public static readonly (float X, float Height, float Opacity)[] Wave = MakeWave();
    static (float, float, float)[] MakeWave()
    {
        var bars = new List<(float, float, float)>();
        for (int i = 0; i < 27; i++)
        {
            float x = 86 + i * 8;
            float gain = 1 - i / 27f;
            float height = 4 + 84 * gain * (.26f + .74f * Math.Abs(MathF.Sin(i * 1.71f))) *
                (.35f + .65f * Math.Abs(MathF.Sin(i * .38f + .8f)));
            bars.Add((-x, height, .14f + .45f * gain));
            bars.Add((x, height, .14f + .45f * gain));
        }
        return bars.ToArray();
    }
}
