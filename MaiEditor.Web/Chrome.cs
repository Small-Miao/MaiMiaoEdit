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
        Add(Primitive.Gradient, 0, 0, W, H, HomeLayout.Light, 1);
        int content = used;
        float left = (W - HomeLayout.Width) / 2f, top = (H - HomeLayout.Height) / 2f;
        var c = new Vector2(left + HomeLayout.CenterX, top + HomeLayout.CenterY);
        Arc(c, 411, 2, cyan, .065f, 0, 1);
        Arc(c, 544, 1.5f, cyan, .05f, 0, 1);
        Box(0, 0, W, 64, EditorTheme.Menu);
        Draw(logo, 48, 32, 36, 36);
        Label("MaiEditor", 78, 31, 23, bright, true);
        Label(version, 203, 34, 14, muted);
        Box(282, 20, 1, 24, line);
        void Link(string label, int x, int width, int icon, Action action, float y = 10)
        {
            float hover = Hover(x, y, width, 44, 100, 150);
            if (hover > 0) Box(x, y, width, 44, bright, .08f * hover, 6);
            Icon(icon, x + 22, y + 22, 18, HomeLayout.Link);
            MixLast(bright, hover);
            Label(label, x + 41, y + 22, 15, HomeLayout.Link, true);
            MixLast(bright, hover);
            Hit(x, y, width, 44, action);
        }
        Link(Ui.Tr("更新日志"), 300, 119, 0xf1da, () => Signal("changelog", JsonSerializer.Serialize(ReleaseNotes.All.Value, WebJson.Default.Releases)));
        Link(Ui.Tr("快捷键"), 423, 108, 0xf11c, ShortcutDialog);
        Link(toy ? Ui.Tr("云存档") : Ui.Tr("项目目录"), 535, 119, toy ? 0xf0c2 : 0xf07c,
            () => { if (toy) Signal("cloud", ""); else Discard(() => Signal("open", "directory")); });
        if (!toy) Link(Ui.Tr("打开审阅"), 658, 119, 0xf086, BrowseReview);
        Link(Ui.Tr("设置"), toy ? 658 : 781, 90, 0xf013, OpenSettings);
        int audioX = W - 439;
        float volume = cfg.Muted ? 0 : cfg.Master;
        Icon(volume == 0 ? 0xf6a9 : 0xf028, audioX + 15, 32, 19, cfg.Muted ? gold : bright);
        Hit(audioX - 2, 7, 37, 50, ToggleMute);
        Box(audioX + 36, 29, 128, 6, EditorTheme.Hover, 1, 3);
        Box(audioX + 36, 29, 128 * volume, 6, cyan, 1, 3);
        Dot(audioX + 36 + 128 * volume, 32, 7, bright);
        Label(cfg.Muted ? Ui.Tr("静音") : $"{volume:0%}", audioX + 181, 32, 15, bright, true);
        Hit(audioX + 35, 7, 131, 50, () => { cfg.Master = Math.Clamp((mouse.X - audioX - 36) / 128, 0, 1); cfg.Muted = false; Store(); });
        Link(Ui.Tr("全屏"), W - 208, 98, 0xf065, WindowModeToggle);
        Link(Ui.Tr("退出"), W - 110, 94, 0xf2f5, () => Signal("exit", ""));
        if (hasProject) Btn(Ui.Tr("继续编辑"), W - 562, 11, 114, () => welcome = null, true, 42);

        Arc(c, HomeLayout.Mark * .58f, 2, cyan, .34f, 0, 1);
        Arc(c, HomeLayout.Mark * .675f, 1, cyan, .22f, 0, 1);
        for (int i = 0; i < 64; i++)
        {
            var v = Geometry.Polar((i + 4) * Math.Tau / 64);
            var d = new Vector2(v.X, v.Y);
            bool major = i % 8 == 0;
            float length = major ? 8.5f : 3;
            float r = HomeLayout.Mark * .631f;
            Line(c + d * (r - length), c + d * (r + length), major ? 4 : 2, major ? cyan : muted, major ? .95f : .4f);
        }
        Draw(logo, c.X, c.Y, HomeLayout.Mark, HomeLayout.Mark);
        Label("MaiEditor", c.X, top + 326, 66, bright, true, true);
        Label(Ui.Tr("S I M A I    /    谱 面 编 辑 器"), c.X, top + 378, 16, muted, true, true);
        void MainButton(int y, string label, int icon, Cmd cmd, bool active)
        {
            float x = left + HomeLayout.ActionsX, py = top + y;
            const int width = HomeLayout.ActionsWidth;
            int first = used;
            Box(x, py, width, 64, active ? cyan : EditorTheme.Button, 1, 9);
            Icon(icon, x + 36, py + 32, 23, active ? EditorTheme.Canvas : bright);
            Label(label, x + 70, py + 32, 21, active ? EditorTheme.Canvas : bright, true);
            Label(Shortcut(cmd), x + width - 60, py + 32, 15, active ? EditorTheme.Canvas : muted, true, true, 94);
            ButtonFeedback(first, x, py, width, 64, 9, Hover(x, py, width, 64, 40, 800) * .13f);
            Hit(x, py, width, 64, () => RunCommand(cmd));
        }
        MainButton(HomeLayout.NewY, Ui.Tr("新建项目"), 0xf067, Cmd.New, true);
        MainButton(HomeLayout.OpenY, toy ? Ui.Tr("打开 .maiz 谱面包") : Ui.Tr("打开项目"), 0xf07c, Cmd.Open, false);
        float rx = left + HomeLayout.PanelX + 18 * (1 - OutQuint(Progress(pageStarted, 280)));
        DrawRecent(rx, top);
        Box(0, H - 64, W, 1, line, .7f);
        Icon(0xf1c7, 45, H - 32, 19, muted);
        Label(toy ? Ui.Tr("Bilibili Toy    /    仅支持 .maiz 谱面包") : Ui.Tr("maidata.txt 谱面    /    .maiz 谱面包    /    .maireview 审阅包"), 68, H - 32, 15, muted);
        Link(Ui.Tr("第三方致谢"), W - (hasRecovery ? 381 : 179), 151, 0xf004, () => Signal("credits", ""), H - 54);
        if (hasRecovery) Btn(Ui.Tr("恢复上次编辑"), W - 230, H - 54, 192, Recover, false, 44);
        float fade = OutQuint(Progress(pageStarted, 330));
        if (fade < 1)
            for (int i = content; i < used; i++) pool[i].Alpha *= fade;
    }

    void ScrollRecent(int first) => recentOffset = HomeLayout.Offset(first, recent.Length);

    void DrawRecent(float x, float y)
    {
        Box(x, y, HomeLayout.PanelWidth, HomeLayout.Height, EditorTheme.Base, 1, 20);
        Icon(0xf1da, x + 46, y + 46, 23, cyan);
        Label(Ui.Tr("最近项目"), x + 74, y + 46, 25, bright, true);
        if (recent.Length > 0)
            Label(HomeLayout.Count(recentOffset, recent.Length), x + HomeLayout.PanelWidth - 86, y + 46, 15, muted, true, true);
        float left = x + HomeLayout.Inset, top = y + HomeLayout.ListTop;
        for (int i = recentOffset; i < Math.Min(recentOffset + HomeLayout.Rows, recent.Length); i++)
        {
            var r = recent[i];
            float py = top + (i - recentOffset) * HomeLayout.Stride;
            Box(left, py, HomeLayout.ContentWidth, HomeLayout.RowHeight, panel, 1, 10);
            MixLast(EditorTheme.Hover, Hover(left, py, HomeLayout.ContentWidth, HomeLayout.RowHeight, 110, 150));
            if (i == 0) Box(left, py + 14, 4, 58, cyan);
            if (r.cover) Draw(new Texture("recent:" + i, 72, 72), left + 47, py + 43, 62, 62);
            else
            {
                Box(left + 16, py + 12, 62, 62, ink, 1, 9);
                Icon(0xf001, left + 47, py + 43, 24, cyan);
            }
            Label(r.title, left + 96, py + 27, 21, bright, true, false, 424);
            Label((r.artist.Length > 0 ? r.artist + "   ·   " : "") + r.folder, left + 96, py + 59, 15, muted, false, false, 424);
            Label(r.opened, left + 540, py + 27, 14, muted, false, false, 130);
            for (int k = 1; k <= 7; k++)
                if ((r.levels & (1 << k)) != 0)
                    Dot(left + 546 + (k - 1) * 16, py + 59, 5.5f, colours[k]);
            Hit(left, py, HomeLayout.ContentWidth, HomeLayout.RowHeight, () => Discard(() => Signal("openRecent", r.id)));
            Btn("×", x + HomeLayout.PanelWidth - 80, py + 23, 40, () => Signal("forget", r.id), false, 40);
        }
        ListScrollbar(x + HomeLayout.Rail, top, HomeLayout.ListHeight, recent.Length, HomeLayout.Rows, recentOffset, ScrollRecent);
        if (recent.Length >= 3) return;
        float offset = recent.Length * HomeLayout.Stride, height = HomeLayout.ListHeight - offset;
        float cx = left + HomeLayout.ContentWidth / 2, cy = top + offset + height / 2 - 43;
        Box(left, top + offset, HomeLayout.ContentWidth, height, HomeLayout.Drop, 1, 14);
        MixLast(EditorTheme.Hover, Hover(left, top + offset, HomeLayout.ContentWidth, height, 110, 150));
        foreach (var bar in HomeLayout.Wave)
            Box(cx + bar.X - 2, cy - bar.Height / 2, 4, bar.Height, cyan, bar.Opacity);
        Dot(cx, cy, 55, cyan, .10f);
        Arc(new(cx, cy), 55, 2, cyan, .48f, 0, 1);
        Icon(0xf07c, cx + 2, cy, 46, cyan);
        Label(toy ? Ui.Tr("拖入 .maiz 谱面包，或点击打开") : Ui.Tr("拖入谱面包，或点击打开"), cx, cy + 96, 24, bright, true, true);
        Label(recent.Length == 0 ? Ui.Tr("打开过的项目会出现在这里") : Ui.Tr("打开其他项目"), cx, cy + 137, 16, muted, false, true);
        Hit(left, top + offset, HomeLayout.ContentWidth, height, () => OpenDialog());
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
