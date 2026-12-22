// 桌面与浏览器共用编辑器颜色。音符皮肤、谱面标色和用户自定义调色板独立于界面主题。
namespace MaiEditor;

internal static class EditorTheme
{
    // osu!lazer 制谱页的 Aquamarine（160°）。依次为 Background6 到 Background1，
    // 同步 Web 原生控件的 studio.css，颜色来源与许可见 Osu/OverlayColourProvider.cs。
    public const string Canvas = "171C1A", Input = "222A28", Base = "2E3835";
    public const string Elevated = "394642", Button = "45544F", Hover = "5C7069";
    public const string Menu = Button, Heading = Button, Border = Hover, Selected = "334D44";
    public const string Accent = "66FFCC", Secondary = "B8E0D3", Code = "DBF0E9", Disabled = "B1BCB9";
    public const string Simai = "CBB7FF", Collab = "88D9FF";
    public const string Success = "88EF9F", Warning = "FFD966", Danger = "FF929B";
    public const string PlayRow = "293D36", PlayCell = "4D3F24";
    public readonly record struct Tone(string Fill, string Edge, string Text, string Hover, string OverText = "FFFFFF");
    public static readonly Tone Delete = new("522F38", "B85462", Danger, "C13B4B");
    public static readonly Tone Caution = new("4A3F2B", "B88A32", Warning, "805B24");
    public static readonly Tone Current = new(Selected, Accent, "FFFFFF", "476B5F");
    public static readonly Tone Subtle = new(Base, Border, Code, Hover);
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
        Label(text, x + width / 2, y + height / 2, size, action == null ? EditorTheme.Disabled : over ? tone.OverText : tone.Text, true, true, width - 8);
        if (action != null) Hit(x, y, width, height, action);
    }

    static readonly string[] colours = ["", "4AA3FF", "5AC95A", "F5B82E", "FF5E6B", "B06BFF", "E5D4FF", "FF66CC"];
}
