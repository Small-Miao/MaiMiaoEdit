using osuTK.Input;
using System.Text.Json;

namespace MaiEditor;

public partial class Studio
{
    sealed class ToolButton
    {
        public string Text = "";
        public readonly Selection Selected = new();
        public sealed class Selection { public bool Value; }
    }
    readonly ToolButton[] toolsUI = Enumerable.Range(0, 6).Select(_ => new ToolButton()).ToArray();
    static readonly Texture logo = new("MaiEditor.png", 1254, 1254);
    static readonly string version = "v" + WebEditor.Version();
    void Icon(int glyph, float x, float y, float size, string colour = bright)
        => Add(Primitive.Icon, x, y, size, size, colour, 1).Value = glyph;
    void DrawHome()
    {
        Add(Primitive.Gradient, 0, 0, W, H, "334D44", 1);
        int content = used;
        float left = (W - 1216) / 2f, top = (H - 622) / 2f;
        var c = new Vector2(left + 225, top + 170);
        foreach (var radius in new int[] { 395, 500, 610, 730, 880, 1040 }) Arc(c, radius, 1.6f, cyan, .06f, 0, 1);
        Box(0, 0, W, 86, EditorTheme.Menu);
        Draw(logo, 60, 43, 45, 45);
        Label("MaiEditor", 94, 42, 25, bright, true);
        Label(version, 228, 45, 14, muted);
        void Link(string label, int x, int width, int icon, Action action, float y = 21)
        {
            float hover = Hover(x, y, width, 44, 100, 150);
            if (hover > 0) Box(x, y, width, 44, bright, .08f * hover, 6);
            Icon(icon, x + 22, y + 22, 18, muted);
            MixLast(bright, hover);
            Label(label, x + 41, y + 22, 15, muted, true);
            if (label.Length > 0) MixLast(bright, hover);
            Hit(x, y, width, 44, action);
        }
        Link("更新日志", 305, 119, 0xf1da, () => Signal("changelog", JsonSerializer.Serialize(ReleaseNotes.All.Value, WebJson.Default.Releases)));
        Link("快捷键", 428, 108, 0xf11c, ShortcutDialog);
        Link(toy ? "云存档" : "项目目录", 540, 119, toy ? 0xf0c2 : 0xf07c,
            () => { if (toy) Signal("cloud", ""); else Discard(() => Signal("open", "directory")); });
        if (toy) Link("谱面包", 663, 119, 0xf07c, () => OpenDialog());
        else Link("打开审阅", 663, 119, 0xf086, BrowseReview);
        Link("设置", 785, 90, 0xf013, OpenSettings);
        int audioX = W - 439;
        Icon(cfg.Muted ? 0xf6a9 : 0xf028, audioX + 18, 43, 19, muted);
        Hit(audioX - 2, 18, 41, 50, ToggleMute);
        Box(audioX + 43, 40, 138, 6, EditorTheme.Hover, 1, 3);
        Box(audioX + 43, 40, 138 * cfg.Master, 6, cyan, 1, 3);
        Dot(audioX + 43 + 138 * cfg.Master, 43, 7, bright);
        Label($"{cfg.Master:0%}", audioX + 193, 43, 13, muted);
        Hit(audioX + 42, 18, 141, 50, () => { cfg.Master = Math.Clamp((mouse.X - audioX - 43) / 138, 0, 1); cfg.Muted = false; Store(); });
        Link("全屏", W - 208, 98, 0xf065, WindowModeToggle);
        Link("退出", W - 110, 94, 0xf2f5, () => Signal("exit", ""));
        if (hasProject) Btn("继续编辑", W - 562, 22, 114, () => welcome = null, true, 42);
        Arc(c, 138, 2, cyan, .34f, 0, 1);
        Arc(c, 161, 1, cyan, .22f, 0, 1);
        for (int i = 0; i < 64; i++)
        {
            var v = Geometry.Polar((i + 4) * Math.Tau / 64);
            var d = new Vector2(v.X, v.Y);
            bool major = i % 8 == 0;
            Line(c + d * (major ? 142 : 147), c + d * (major ? 159 : 153),
                major ? 4 : 2, major ? cyan : muted, major ? .95f : .4f);
        }
        Draw(logo, c.X, c.Y, 238, 238);
        Label("MaiEditor", c.X, top + 361, 64, bright, true, true);
        Label("S I M A I    /    谱 面 编 辑 器", c.X, top + 414, 15, muted, false, true);
        void MainButton(int y, string label, int icon, Cmd cmd, bool active)
        {
            float x = left + 21, py = top + y;
            int first = used;
            Box(x, py, 408, 66, active ? cyan : EditorTheme.Button, 1, 9);
            Icon(icon, x + 36, py + 33, 23, active ? EditorTheme.Canvas : bright);
            Label(label, x + 70, py + 33, 21, active ? EditorTheme.Canvas : bright, true);
            Label(Shortcut(cmd), x + 353, py + 33, 15, active ? EditorTheme.Canvas : muted, true, true, 94);
            ButtonFeedback(first, x, py, 408, 66, 9, Hover(x, py, 408, 66, 40, 800) * .13f);
            Hit(x, py, 408, 66, () => RunCommand(cmd));
        }
        MainButton(462, "新建项目", 0xf067, Cmd.New, true);
        MainButton(541, toy ? "打开 .maiz 谱面包" : "打开项目", 0xf07c, Cmd.Open, false);
        float rx = left + 541 + 51 * (1 - OutQuint(Progress(pageStarted, 420)));
        Box(rx, top, 675, 622, EditorTheme.Base, 1, 19);
        Icon(0xf1da, rx + 46, top + 49, 23, cyan);
        Label("最近项目", rx + 76, top + 49, 25, bright, true);
        Box(rx + 34, top + 91, 607, 1, EditorTheme.Border);
        if (recent.Length == 0)
        {
            Label("从示例开始，打开或保存的项目会出现在这里", rx + 34, top + 126, 15, muted);
            ExampleCard(false, rx + 29, top + 160);
            ExampleCard(true, rx + 347, top + 160);
        }
        else
        {
            Label($"{recentOffset + 1} – {Math.Min(recentOffset + 4, recent.Length)}    /    {recent.Length}", rx + 530, top + 50, 16, muted, true);
            for (int i = 0; i < Math.Min(4, recent.Length - recentOffset); i++)
            {
                var r = recent[recentOffset + i];
                float y = top + 109 + i * 102;
                Box(rx + 26, y, 623, 92, EditorTheme.Elevated, 1, 10);
                MixLast(EditorTheme.Hover, Hover(rx + 26, y, 623, 92, 110, 150));
                if (r.cover) Draw(new Texture("recent:" + (recentOffset + i), 72, 72), rx + 73, y + 46, 62, 62);
                else
                {
                    Box(rx + 42, y + 15, 62, 62, ink, 1, 9);
                    Icon(0xf001, rx + 73, y + 46, 24, cyan);
                }
                for (int k = 1; k <= 7; k++)
                    if ((r.levels & (1 << k)) != 0)
                        Dot(rx + 477 + (k - 1) * 16, y + 62, 5.5f, colours[k]);
                Label(r.title, rx + 121, y + 29, 20, bright, true, false, 346);
                Label((r.artist.Length > 0 ? r.artist + "   ·   " : "") + r.folder, rx + 121, y + 62, 14, muted, false, false, 330);
                Label(r.opened, rx + 475, y + 29, 13, muted);
                Hit(rx + 26, y, 623, 92, () => Discard(() => Signal("openRecent", r.id)));
                Btn("×", rx + 597, y + 25, 40, () => Signal("forget", r.id), false, 40);
            }
            Btn("标准示例", rx + 29, top + 549, 182, OpenExample, false, 46);
            Btn("Alpha 示例", rx + 223, top + 549, 160, () => OpenExample(true), false, 46);
        }
        if (recent.Length > 4) Btn(recentOffset + 4 < recent.Length ? "下一页" : "第一页", rx + 498, top + 549, 143,
            () => recentOffset = recentOffset + 4 < recent.Length ? recentOffset + 4 : 0, false, 46);
        Box(0, H - 75, W, 1, EditorTheme.Border);
        Icon(0xf07c, 45, H - 38, 19, muted);
        Icon(0xf6a9, 383, H - 38, 18, muted);
        Icon(0xf065, 591, H - 38, 18, muted);
        Label(Caption(toy ? "打开或拖入单个 .maiz" : "打开项目或拖入 .maiz", Cmd.Open), 68, H - 38, 15, muted);
        Label(Caption("静音", Cmd.Mute), 405, H - 38, 15, muted);
        Label(Caption("切换全屏", Cmd.Window), 614, H - 38, 15, muted);
        Link("第三方致谢", 846, 162, 0xf004, () => Signal("credits", ""), H - 60);
        if (hasRecovery) Btn("恢复上次编辑", W - 230, H - 60, 192, Recover, false, 44);
        float fade = OutQuint(Progress(pageStarted, 330));
        if (fade < 1)
            for (int i = content; i < used; i++) pool[i].Alpha *= fade;
    }

    void ExampleCard(bool alpha, float x, float y)
    {
        string tint = alpha ? violet : cyan;
        int first = used;
        Box(x, y, 299, 435, EditorTheme.Elevated, 1, 14);
        Box(x, y, 299, 202, tint, .07f, 14);
        var pivot = new Vector2(x + 149, y + 101);
        for (int i = 0; i < 3; i++) Arc(pivot, 51 + i * 18, 1.5f, tint, .45f - i * .14f, 0, 1);
        for (int i = 0; i < 8; i++)
        {
            var v = Geometry.Polar((i + (alpha ? .5 : 0)) * Math.Tau / 8);
            var p = pivot + new Vector2(v.X, v.Y) * (i % 2 == 0 ? 87 : 69);
            Dot(p.X, p.Y, i % 2 == 0 ? 5 : 3, tint);
        }
        Icon(alpha ? 0xf0d0 : 0xf001, pivot.X, pivot.Y, 40, tint);
        Label(alpha ? "Alpha 演出示例" : "标准谱面示例", x + 23, y + 238, 15, tint, true);
        Label(alpha ? "Orbit" : "Starlight", x + 23, y + 280, 30, bright, true);
        Label(alpha ? "字幕、镜头与滤镜" : "音符、滑轨与节奏", x + 23, y + 321, 15, muted);
        Box(x + 23, y + 351, 253, 1, line);
        Label(alpha ? "打开演出" : "打开编排", x + 23, y + 392, 17, tint, true);
        Icon(0xf061, x + 264, y + 392, 19, tint);
        ButtonFeedback(first, x, y, 299, 435, 14, Hover(x, y, 299, 435, 110, 150) * .13f);
        Hit(x, y, 299, 435, () => OpenExample(alpha));
    }

    void DrawTools()
    {
        for (int i = 0; i < toolsUI.Length; i++)
        {
            int k = i;
            float y = 263 + i * 48 + extraY / 2;
            var btn = toolsUI[k];
            int first = used;
            Box(16, y, 208, 42, EditorTheme.Elevated, 1, 5);
            MixLast(EditorTheme.Hover, Emphasis(new(16, y, 208, 42), btn.Selected.Value, 170, 240, 1));
            if (k == 0) Icon(0xf245, 36, y + 21, 18);
            else if (k <= 3)
            {
                var t = Skin(k == 1 ? "tap" : k == 2 ? "hold" : "star");
                float unit = 19 / Math.Max(t.Width, t.Height);
                Draw(t, 36, y + 21, t.Width * unit, t.Height * unit);
            }
            else
            {
                const float unit = 19 / touchIconWidth;
                foreach (var piece in TouchPieces(k == 5, false))
                {
                    var t = Skin(piece.Name);
                    var pos = new Vector2(36, y + 21) + piece.Direction * touchIconGap * unit;
                    Draw(t, pos.X, pos.Y, t.Width * unit, t.Height * unit, angle: piece.Angle);
                }
            }
            Label(btn.Text, 56, y + 21, 13);
            Label(Shortcut(Cmd.Select + k), 196, y + 21, 13, muted, true, true, 53);
            ButtonFeedback(first, 16, y, 208, 42, 5, Hover(16, y, 208, 42) * .1f);
            Hit(16, y, 208, 42, () => RunCommand(Cmd.Select + k));
        }
    }
}
