using MajdataCore;
#if !WEB
using osu.Framework.Graphics.Sprites;
using osu.Game.Graphics.Sprites;
#endif

namespace MaiEditor;

public partial class Studio
{
    sealed partial class AlphaWorkbench
    {
        sealed record Entry(string Name, string LabelKey, int Group, string[] Variants)
        {
            public string Label => Ui.Tr(LabelKey);
        }

        static readonly Dictionary<string, string> names = new()
        {
            ["SV"] = "轨道变速", ["HS"] = "物件流速", ["SPAWN"] = "出生位置", ["DESTROY"] = "终点位置",
            ["SPAWNMODE"] = "出生模式", ["FAKE"] = "假物件", ["BOUNCE"] = "往返",
            ["COLOR"] = "颜色", ["COLORV"] = "实时颜色", ["SIZE"] = "缩放", ["SIZEV"] = "实时缩放",
            ["ALPHA"] = "透明度", ["ALPHAV"] = "实时透明度", ["ANGLE"] = "角度", ["ANGLEV"] = "实时角度",
            ["JLINE"] = "判定线颜色", ["JUDGELINE"] = "判定线样式", ["JUDGELINEEXPAND"] = "判定线展开",
            ["COMBODISPLAY"] = "圆心显示", ["SHOWJUDGEINFO"] = "判定信息", ["SHOWCOMBOINFO"] = "连击信息",
            ["SHOWJUDGETEXT"] = "判定文字", ["INNERBRIGHTNESS"] = "内侧暗度", ["OUTERBRIGHTNESS"] = "外侧暗度",
            ["GAUSSIAN"] = "模糊", ["NEON"] = "霓虹", ["TRAIL"] = "拖影", ["FLASH"] = "闪白", ["FADE"] = "压暗",
            ["BRIGHTNESS"] = "亮度", ["SATURATION"] = "饱和度", ["CONTRAST"] = "对比度", ["RAINBOW"] = "彩虹",
            ["VIGNETTE"] = "暗角", ["GLITCH"] = "故障", ["TVNOISE"] = "电视噪点", ["ZOOM"] = "镜头缩放",
            ["HUE"] = "色相", ["ROTATE"] = "旋转", ["FLIP"] = "翻转", ["MOVE"] = "位移", ["TINT"] = "染色",
            ["SHAKE"] = "抖动", ["SHATTER"] = "碎裂", ["RADIALBLUR"] = "径向模糊", ["RIPPLE"] = "波纹",
            ["PIXELATE"] = "像素化", ["LENSDISTORT"] = "镜头畸变", ["SPLIT"] = "分屏", ["KALEIDOSCOPE"] = "万花筒",
            ["BLOOM"] = "泛光", ["INVERT"] = "反色", ["POSTERIZE"] = "色阶",
            ["TEXT"] = "字幕", ["AUDIO"] = "附加音轨", ["PVOVERLAY"] = "视频叠加",
            ["Meter"] = "拍号", ["ClipStart"] = "片段起点", ["ClipEnd"] = "片段终点",
            ["SectionColor"] = "区段颜色", ["SectionReset"] = "取消着色"
        };
        static readonly string[] groups = ["物件", "外观", "显示", "滤镜", "媒体", "标记", "轨道"];
        static readonly int[] designCategories = [1, 2, 3, 4, 6];
        static string[] Templates(AlphaCommandDescriptor item) =>
            AlphaCommandExamples.Examples(item.name).Split(" / ", StringSplitOptions.RemoveEmptyEntries);

        static readonly Entry[] items =
        [
            new("D Tap", "D 键", 0, ["1d", "1db", "1dx", "1d$"]),
            new("D Hold", "D 键长按", 0, ["1dh[4:1]", "1dbh[4:1]"]),
            new("D Slide", "D 键滑条", 0, ["1d-5d[4:1]", "1d-5[4:1]*-7[8:1]"]),
            new("Touch Slide", "触摸轨迹", 0, ["A1-E5[4:1]", "B2qqE7[4:1]", "A1pB4[4:1]", "4d-E1-B3[8:1]"]),
            new("SlideCode", "自由路径", 0, ["1A3B5K7[4:1]", "B1CKE5[4:1]", "5Q9A1P98CQ49K5[4:1]"]),
            new("P / Q", "绕圆", 0, ["1P85[4:1]", "1Q85[4:1]", "1dQ05d[8:1]", "A1P9A5[4:1]"]),
            new("rp / rq", "反向环", 0, ["1rp5[4:1]", "3rq7[4:1]"]),
            new(">> / <<", "多圈弧线", 0, ["A1>>B4[4:1]", "A1<<A5[2:1]"]),
            new("Noise Zone", "噪域", 0, ["XD1[4:1]", "XC", "XA1[4:1]"]),
            new("Trajectory", "轨迹继承", 0, ["1~[5-7[8:1]]"]),
            new("Radius", "触摸半径", 0, ["A1~[2.8]"]),
            new("Skin", "单物件贴图", 0, ["1~[head.png]", "A1~[touch.png]", "1~[head.png]-5~[rail.png][4:1]"]),
            ..AlphaCommandGrammar.Commands.Select(c => new Entry(c.name, names.GetValueOrDefault(c.name, c.Canonical),
                c.name switch
                {
                    "JLINE" => 2, "TEXT" => 4,
                    "SV" or "HS" or "SPAWN" or "SPAWNMODE" or "BOUNCE" or "DESTROY" or "FAKE" => 6,
                    _ => c.category switch
                    {
                        AlphaCommandCategory.Note => 1, AlphaCommandCategory.Display => 2,
                        AlphaCommandCategory.Filter => 3, _ => 4
                    }
                }, Templates(c))),
            new("叠加流", "独立时间轴", 5, ["@{8},,,,", "@*{8},,,, *@", "@{8}1,2,3,4,"]),
            new("Meter", "拍号", 5, ["@3/4", "@4/4", "@6/8", "@7/8"]),
            new("SectionColor", "区段颜色", 5, ["@66FFCC", "@FFA8C9", "@8CB7FF", "@FFD966"]),
            new("SectionReset", "取消着色", 5, ["@NULL"]),
            new("ClipStart", "片段起点", 5, ["@start"]),
            new("ClipEnd", "片段终点", 5, ["@end"])
        ];

#if !WEB
        int indexOfToken;
        static string Short(string text, int length = 40) => Summary(text, length);

        void Text(Container parent, string value, float x, float y, int size = 16, string colour = bright, bool bold = false, int width = 500) =>
            parent.Add(UiText(Short(value, 100), x, y, size, colour, bold, width));

        QuietAction ActionButton(Container parent, string label, float x, float y, float width, float height, Action click,
            string color = bright, bool active = false, int size = 16, bool centered = true, IconUsage? icon = null)
        {
            var item = new QuietAction(Short(label, 80), x, y, width, height, () => dialog.Run(click), icon, color, size, centered)
            { Active = active };
            parent.Add(item);
            return item;
        }

        void Solid(Container parent, string label, float x, float y, int w, int h, Action click, string? accent = null,
            Anchor anchor = Anchor.TopLeft)
        {
            var item = new StudioButton { Anchor = anchor, Position = new(x, y), Size = new(w, h),
                BackgroundColour = Col(accent ?? EditorTheme.Button), Action = () => dialog.Run(click) };
            item.Set(label, 16, w, accent != null);
            parent.Add(item);
        }

        Action<int>? scrollLibrary;
        Drawable? groupLine;

        void Library()
        {
            float? previousX = groupLine?.X;
            groupLine = null;
            left.Clear();
            left.Add(Block(0, 0, 240, app.workHeight, SidebarColour));
            left.Add(Block(0, 0, 240, 60, EditorTheme.Heading));
            string heading = app.page switch { 1 => Ui.Tr("扩展物件"), 2 => browsing ? Ui.Tr("谱面事件") : Ui.Tr("新增事件"), _ => Ui.Tr("设计事件") };
            if (app.page == 3)
                ActionButton(left, app.DesignStreamCaption, 12, 12, 128, 36, app.PickDesignStream, cyan, true, 15).Framed(EditorTheme.Subtle);
            else Text(left, heading, 18, 30, 21, bright, true, 122);
            ActionButton(left, Ui.Tr("搜索"), 145, 14, 82, 32, () => app.Input(Ui.Tr("搜索事件名称或指令"), search,
                s => { search = s.Trim(); offset = 0; Library(); }), muted, false, 15, false, FontAwesome.Solid.Search).Framed(EditorTheme.Subtle);
            int y = 72;
            int[] categories = app.page switch { 1 => [0], 2 => [5], _ => designCategories };
            if (search != "")
            {
                ActionButton(left, search + "   ×", 12, y, 216, 38, () => { search = ""; offset = 0; Library(); }, gold, true);
                y += 49;
            }
            else if (!browsing && categories.Length > 1)
            {
                int width = 216 / categories.Length;
                left.Add(Block(12, y + 38, 216, 1, line));
                for (int i = 0; i < categories.Length; i++)
                {
                    int k = categories[i];
                    var tab = ActionButton(left, Ui.Tr(groups[k]), 12 + i * width, y, width, 39, () =>
                    {
                        group = k;
                        if (app.page == 3) app.designGroup = k;
                        offset = 0;
                        Library();
                    }, group == k ? cyan : muted, group == k, 16);
                    tab.CornerRadius = 0;
                    if (group != k) continue;
                    float target = 12 + i * width + 7;
                    groupLine = Block(previousX ?? target, y + 36, width - 14, 3, cyan);
                    left.Add(groupLine);
                    if (groupLine.X != target) groupLine.MoveToX(target, tabDuration, Easing.OutCubic);
                }
                y += 50;
            }
            int step = browsing ? 57 : 48;
            int count = (663 - y) / step;
            bool Match(string text) => search.Length == 0 || text.Contains(search, StringComparison.OrdinalIgnoreCase);
            var list = items.Where(x => search == "" ? x.Group == group :
                categories.Contains(x.Group) && (Match(x.Name) || Match(x.Label))).ToArray();
            var eventsHere = browsing && original.Alpha != null
                ? original.Alpha.Markers.SelectMany(set => set)
                    .Where(t => AlphaClip.IsMarker(t) && (Match(t.Name) || Match(t.Raw) || Match(NameOf(t.Name)))).ToArray()
                : [];
            int length = browsing ? eventsHere.Length : list.Length;
            offset = Math.Clamp(offset, 0, Math.Max(0, length - count));
            if (length == 0) Text(left, search != "" ? Ui.Tr("没有匹配结果") : Ui.Tr("当前难度还没有事件"), 20, y + 21, 16, muted);
            // 保留搜索、分类和页脚。滚轮只改可见行的文字与动作。
            var rows = new List<Action<int>>();
            var rail = new RowScrollbar(240 - railWidth, y, count * step - 5, first => scrollLibrary?.Invoke(first - offset));
            int rowWidth = length > count ? 211 : 220;
            for (int row = 0; row < Math.Min(count, length); row++, y += step)
            {
                if (browsing)
                {
                    var button = ActionButton(left, "", 10, y, rowWidth, 53, () => { });
                    var name = UiText("", 20, y + 16, 18, bright, true, 196);
                    var location = UiText("", 20, y + 38, 16, muted);
                    left.Add(name);
                    left.Add(location);
                    rows.Add(index =>
                    {
                        var t = eventsHere[index];
                        bool active = t == token;
                        button.SetRow("", cyan, active, () => dialog.Run(() => { indexOfToken = index; LoadToken(t); }));
                        name.Text = NameOf(t.Name);
                        name.Colour = Col(active ? cyan : bright);
                        location.Text = Stamp(t.Time) + (t.Stream == 0 ? "" : "    " + StreamName(t.Stream));
                    });
                }
                else
                {
                    var button = ActionButton(left, "", 10, y, rowWidth, 43, () => { }, size: 18, centered: false);
                    var marker = Block(17, y + 8, 3, 26, cyan);
                    var code = UiText("", 218, y + 21, 12, muted, true, 91);
                    code.Origin = Anchor.CentreRight;
                    left.Add(code);
                    var glyph = new Sprite { Origin = Anchor.Centre, Position = new(31, y + 21.5f) };
                    left.Add(marker);
                    left.Add(glyph);
                    rows.Add(index =>
                    {
                        var item = list[index];
                        bool active = title == item.Name && (dialog.Docked || token == null);
                        var tool = item.Group == 0 ? (AlphaTool?)Array.IndexOf(items, item) : null;
                        string label = tool is { } key ? ToolName(key) : item.Label;
                        string tint = tool is { } kind ? ExtensionColour(kind) : EventTint(item.Name);
                        button.SetRow(Short(label, 80), active ? tint : bright, active, () => dialog.Run(() => Choose(item)));
                        button.Title.X = tool != null ? 40 : 17;
                        bool showCode = tool == null && app.page == 3;
                        button.Title.MaxWidth = showCode ? 98 : 214 - button.Title.X;
                        code.Text = showCode ? item.Name : "";
                        marker.Colour = Col(tint);
                        marker.Alpha = tool == null ? 1 : 0;
                        glyph.Alpha = tool != null ? 1 : 0;
                        if (tool is { } icon)
                        {
                            glyph.Texture = app.ExtensionGlyph(icon);
                            glyph.Size = new(20);
                            glyph.Colour = Col(tint);
                        }
                    });
                }
            }
            left.Add(rail);
            left.Add(Block(16, 668, 208, 1, line));
            var range = UiText("", 18, 697, 15, muted);
            left.Add(range);
            void BindRows()
            {
                rail.Sync(length, count, offset);
                range.Text = length == 0 ? "0" : $"{offset + 1} – {offset + rows.Count}   /   {length}";
                for (int i = 0; i < rows.Count; i++) rows[i](offset + i);
            }
            scrollLibrary = delta =>
            {
                int next = Math.Clamp(offset + delta, 0, Math.Max(0, length - count));
                if (next == offset) return;
                offset = next;
                BindRows();
            };
            BindRows();
            ActionButton(left, "‹", 137, 677, 40, 38, () => scrollLibrary(-count), muted, true, 23);
            ActionButton(left, "›", 184, 677, 40, 38, () => scrollLibrary(count), muted, true, 23);
        }

#endif
        public static string ToolName(AlphaTool tool) =>
            tool <= AlphaTool.Reverse ? items[(int)tool].Name : items[(int)tool].Label;

        public static string NameOf(string name) => Ui.Tr(names.GetValueOrDefault(name, name));
        static string StreamName(int id) => id == 0 ? Ui.Tr("主谱") : Ui.Tr("叠加 ") + id;

#if !WEB
        void Choose(Entry item)
        {
            if (app.page == 3) app.designGroup = item.Group;
            if (dialog.Docked)
            {
                if (item.Group == 0) SetTool(item);
                else app.AddEffect(item.Name, item.Variants[0]);
                return;
            }
            token = null;
            note = null;
            if (item.Group == 5) stream = 0;
            time = app.Snap(app.Time);
            Set(item.Name, item.Variants, item.Group == 0);
        }
#endif
    }
}
