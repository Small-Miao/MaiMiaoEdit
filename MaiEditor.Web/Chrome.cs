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
        Add(Primitive.Gradient, 0, 0, W, H, "16352E", 1);
        int content = used;
        float left = (W - 1216) / 2f, top = (H - 622) / 2f;
        var c = new Vector2(left + 225, top + 170);
        foreach (var radius in new int[] { 395, 500, 610, 730, 880, 1040 }) Arc(c, radius, 1.6f, cyan, .06f, 0, 1);
        Box(0, 0, W, 86, "0B1614", .43f);
        Draw(logo, 60, 43, 45, 45);
        Label("MaiEditor", 94, 42, 25, bright, true);
        Label(version, 228, 45, 14, muted);
        void Link(string label, int x, int width, int icon, Action action, string colour = muted, float y = 21)
        {
            float hover = Hover(x, y, width, 44, 100, 150);
            if (hover > 0) Box(x, y, width, 44, bright, .08f * hover, 6);
            Icon(icon, x + 22, y + 22, 18, colour);
            MixLast(bright, hover);
            Label(label, x + 41, y + 22, 15, colour, true);
            if (label.Length > 0) MixLast(bright, hover);
            Hit(x, y, width, 44, action);
        }
        Link("更新日志", 305, 119, 0xf1da, () => Signal("changelog", JsonSerializer.Serialize(ReleaseNotes.All.Value, WebJson.Default.Releases)));
        Link("快捷键", 428, 108, 0xf11c, ShortcutDialog);
        Link(toy ? "云存档" : "项目目录", 540, 119, toy ? 0xf0c2 : 0xf07c,
            () => { if (toy) Signal("cloud", ""); else Discard(() => Signal("open", "directory")); }, "FF98BD");
        if (toy) Link("谱面包", 663, 119, 0xf07c, () => OpenDialog(), cyan);
        else Link("打开审阅", 663, 119, 0xf086, BrowseReview, cyan);
        Link("", 792, 44, 0xf013, OpenSettings);
        int audioX = W - 439;
        Icon(cfg.Muted ? 0xf6a9 : 0xf028, audioX + 18, 43, 19, muted);
        Hit(audioX - 2, 18, 41, 50, ToggleMute);
        Box(audioX + 43, 40, 138, 6, "3C524A", 1, 3);
        Box(audioX + 43, 40, 138 * cfg.Master, 6, cyan, 1, 3);
        Dot(audioX + 43 + 138 * cfg.Master, 43, 7, bright);
        Label($"{cfg.Master:0%}", audioX + 193, 43, 13, muted);
        Hit(audioX + 42, 18, 141, 50, () => { cfg.Master = Math.Clamp((mouse.X - audioX - 43) / 138, 0, 1); cfg.Muted = false; Store(); });
        Btn("全屏", W - 195, 22, 86, WindowModeToggle, false, 42);
        Btn("退出", W - 97, 22, 72, () => Signal("exit", ""), false, 42);
        if (hasProject) Btn("继续编辑", W - 587, 22, 132, () => welcome = null, true, 42);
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
            Box(x, py, 408, 66, active ? cyan : "334A43", 1, 9);
            Icon(icon, x + 36, py + 33, 23, active ? ink : bright);
            Label(label, x + 70, py + 33, 21, active ? ink : bright, true);
            Label(Shortcut(cmd), x + 353, py + 33, 15, active ? "22574B" : muted, true, true, 94);
            ButtonFeedback(first, x, py, 408, 66, 9, Hover(x, py, 408, 66, 40, 800) * .13f);
            Hit(x, py, 408, 66, () => RunCommand(cmd));
        }
        MainButton(462, "新建项目", 0xf067, Cmd.New, true);
        MainButton(541, toy ? "打开 .maiz 谱面包" : "打开项目", 0xf07c, Cmd.Open, false);
        float rx = left + 541 + 51 * (1 - OutQuint(Progress(pageStarted, 420)));
        Box(rx, top, 675, 622, "20312D", 1, 19);
        Icon(0xf1da, rx + 46, top + 49, 23, cyan);
        Label("最近项目", rx + 76, top + 49, 25, bright, true);
        Box(rx + 34, top + 91, 607, 1, "395049");
        if (recent.Length == 0)
        {
            Arc(new(rx + 337, top + 268), 59, 2, cyan, .2f, 0, 1);
            Icon(0xf001, rx + 337, top + 268, 47, cyan);
            Label("还没有最近项目", rx + 337, top + 375, 23, bright, true, true);
            Label("打开或保存谱面后，就能在这里继续编辑。", rx + 337, top + 422, 15, muted, false, true);
        }
        else
        {
            Label($"{recentOffset + 1} – {Math.Min(recentOffset + 4, recent.Length)}    /    {recent.Length}", rx + 530, top + 50, 16, muted, true);
            for (int i = 0; i < Math.Min(4, recent.Length - recentOffset); i++)
            {
                var r = recent[recentOffset + i];
                float y = top + 109 + i * 102;
                Box(rx + 26, y, 623, 92, "293E38", 1, 10);
                MixLast("38594F", Hover(rx + 26, y, 623, 92, 110, 150));
                Icon(0xf001, rx + 61, y + 46, 22, cyan);
                Label(r.title, rx + 95, y + 29, 20, bright, true, false, 346);
                Label(r.artist, rx + 95, y + 62, 14, muted, false, false, 412);
                Label(r.opened, rx + 449, y + 29, 13, muted);
                Hit(rx + 26, y, 623, 92, () => Discard(() => Signal("openRecent", r.id)));
                Btn("×", rx + 597, y + 25, 40, () => Signal("forget", r.id), false, 40);
            }
        }
        Btn("打开示例谱面", rx + 29, top + 549, 182, OpenExample, false, 46);
        Btn("Alpha 示例", rx + 223, top + 549, 160, () => OpenExample(true), false, 46);
        if (recent.Length > 4) Btn(recentOffset + 4 < recent.Length ? "下一页" : "第一页", rx + 498, top + 549, 143,
            () => recentOffset = recentOffset + 4 < recent.Length ? recentOffset + 4 : 0, false, 46);
        Box(0, H - 75, W, 1, "35514A");
        Label(Caption(toy ? "打开或拖入单个 .maiz" : "打开项目或拖入 .maiz", Cmd.Open), 42, H - 38, 15, muted);
        Label(Caption("静音", Cmd.Mute), 362, H - 38, 15, muted);
        Label(Caption("切换全屏", Cmd.Window), 590, H - 38, 15, muted);
        Link("第三方致谢", 846, 162, 0xf004, () => Signal("credits", ""), muted, H - 60);
        if (hasRecovery) Btn("恢复上次编辑", W - 230, H - 60, 192, Recover, false, 44);
        float fade = OutQuint(Progress(pageStarted, 330));
        if (fade < 1)
            for (int i = content; i < used; i++) pool[i].Alpha *= fade;
    }

    void DrawTools()
    {
        for (int i = 0; i < toolsUI.Length; i++)
        {
            int k = i;
            float y = 263 + i * 48 + extraY / 2;
            var btn = toolsUI[k];
            int first = used;
            Box(16, y, 208, 42, "394640", 1, 5);
            MixLast("596F68", Emphasis(new(16, y, 208, 42), btn.Selected.Value, 170, 240, 1));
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
