// 桌面与浏览器共用编辑器颜色。音符皮肤、谱面标色和用户自定义调色板独立于界面主题。
namespace MaiEditor;

internal static class EditorTheme
{
    public const string Canvas = "0B1110", Base = "131D1B", Elevated = "1B2825", Button = "2B403A";
    public const string Input = "0F1715", Border = "2A3D38", Hover = "3D5952";
    public const string Accent = "58E7BB", Simai = "B9A2FF", Collab = "F08CAE";
    public const string Success = "4ADE80", Warning = "FBBF24", Danger = "F87171";
    public const string Secondary = "A4C1B8";
    public const string Heading = "263732", Code = "A9C9C0";
    public readonly record struct Tone(string Fill, string Edge, string Text, string Hover, string OverText = "FFFFFF");
    public static readonly Tone Delete = new("2C1D20", "9A3F49", "F799A2", "BD3647");
    public static readonly Tone Caution = new("32291F", "87612F", "FFD28A", "745225");
    public static readonly Tone Current = new("1E4D42", Accent, "FFFFFF", "2B6657");
    public static readonly Tone Subtle = new("20312D", "39534B", "C0D7CF", Hover);
    public static readonly Tone Filled = new(Button, Button, "FFFFFF", Hover);
    public static readonly Tone Source = new(Input, Border, Code, Button);
}

public partial class Studio
{
    const string ink = EditorTheme.Base, panel = EditorTheme.Elevated, muted = EditorTheme.Secondary, bright = "FFFFFF";
    const string pink = EditorTheme.Accent, cyan = EditorTheme.Accent, gold = EditorTheme.Warning;
    const string line = EditorTheme.Border, violet = EditorTheme.Simai;
    void OutlineButton(string text, float x, float y, float width, float height, Action? action, EditorTheme.Tone tone, int size = 15)
    {
        bool over = action != null && !modal && popup == null && Over(x + shiftX, y + shiftY, width, height);
        Box(x, y, width, height, action == null ? line : tone.Edge, 1, 6);
        Box(x + 1, y + 1, width - 2, height - 2, action == null ? panel : over ? tone.Hover : tone.Fill, 1, 5);
        Label(text, x + width / 2, y + height / 2, size, action == null ? "839C94" : over ? tone.OverText : tone.Text, true, true, width - 8);
        if (action != null) Hit(x, y, width, height, action);
    }

    static readonly string[] colours = ["", "4AA3FF", "5AC95A", "F5B82E", "FF5E6B", "B06BFF", "E5D4FF", "FF66CC"];
}
