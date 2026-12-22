// Design 的常驻侧栏。复用桌面事件模板、时间轴选择和文档撤销栈。
namespace MaiEditor;

public partial class Studio
{
    sealed partial class AlphaWorkbench
    {
        const int rows = 11;
        int group = 1, offset, fieldOffset, focusField, listOffset;
        SlidingTab groupTab;
        string search = "";
        Entry[] library = items.Where(e => e.Group == 1).ToArray();
        Chart? bound;
        AlphaToken[] nearby = [];
        List<AlphaArgument> arguments = [];
        string[] variants = [];
        readonly Dictionary<string, string> modes = new(StringComparer.OrdinalIgnoreCase);

        public void SyncDesign()
        {
            if (app.designDrag != null || slider != null || ReferenceEquals(bound, app.chart))
                return;
            bound = app.chart;
            nearby = bound.Alpha?.Markers.SelectMany(set => set).Where(AlphaClip.IsDesignEvent).ToArray() ?? [];
            listOffset = -1;
            if (app.designSelection.Count == 0)
                return;
            // 撤销和文本编辑会重建词元。旧坐标只允许绑定同流、同指令的事件。
            var selected = app.designSelection.Select(t => (t.Position, t.Stream, t.Name)).ToHashSet();
            app.SetDesignSelection(nearby.Where(t => selected.Contains((t.Position, t.Stream, t.Name))));
        }

        public void SelectEffect(bool reveal)
        {
            var current = app.designSelection.Count == 1 ? app.designSelection[0] : null;
            if (current == null || Active == null || current.Position != Active.Position ||
                current.Stream != Active.Stream || current.Name != Active.Name)
            {
                fieldOffset = focusField = foldedSections = 0;
                modes.Clear();
            }
            Active = current;
            listOffset = -1;
            arguments = current == null ? [] : AlphaArgument.Parse(current.Raw);
            variants = current == null ? [] : items.FirstOrDefault(e => e.Name == current.Name)?.Variants ?? [];
            focusField = Math.Clamp(focusField, 0, Math.Max(0, arguments.Count - 1));
            LayoutFields(arguments);
            fieldOffset = Math.Min(fieldOffset, MaxFieldScroll);
            if (!reveal || current == null)
                return;
            int index = Array.FindIndex(library, item => item.Name == current.Name);
            if (index < 0)
            {
                Filter(GroupOf(current.Name), "");
                index = Array.FindIndex(library, item => item.Name == current.Name);
            }
            if (index >= 0)
                offset = Math.Clamp(offset, Math.Max(0, index - rows + 1), Math.Min(index, Math.Max(0, library.Length - rows)));
        }

        void Filter(int category, string query)
        {
            group = category;
            search = query.Trim();
            offset = 0;
            library = items.Where(e => search == "" ? e.Group == group : e.Group is >= 1 and <= 4 &&
                (e.Label.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                 e.Name.Contains(search, StringComparison.OrdinalIgnoreCase))).ToArray();
        }

        int NearbyFirst()
        {
            int lo = 0, hi = nearby.Length;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (nearby[mid].Time < app.Time - .5)
                    lo = mid + 1;
                else
                    hi = mid;
            }
            return Math.Clamp(lo - 2, 0, Math.Max(0, nearby.Length - 9));
        }

        int panOffset;
        public bool BeginFieldPan()
        {
            if (Active == null || MaxFieldScroll == 0 ||
                !app.Over(app.W - 360, NoteTracks.Bottom + fieldTop, 360, fieldWindow)) return false;
            panOffset = fieldOffset;
            return true;
        }

        public void PanFields(float travel) => fieldOffset = Math.Clamp(panOffset - (int)travel, 0, MaxFieldScroll);

        public void ScrollShelf(bool left, int delta)
        {
            if (left)
                offset = Math.Clamp(offset + delta, 0, Math.Max(0, library.Length - rows));
            else if (Active != null)
            {
                fieldOffset = Math.Clamp(fieldOffset + delta * 24, 0, MaxFieldScroll);
            }
            else
            {
                int total = app.designSelection.Count == 0 ? nearby.Length : app.designSelection.Count;
                int first = listOffset >= 0 ? listOffset : app.designSelection.Count == 0 ? NearbyFirst() : 0;
                listOffset = Math.Clamp(first + delta, 0, Math.Max(0, total - 9));
            }
        }

        void Sidebar(int x, int width, string title)
        {
            app.shiftX = x;
            app.shiftY = NoteTracks.Bottom;
            app.Box(0, 0, width, app.workHeight, EditorTheme.Base);
            app.Box(0, 0, width, 60, EditorTheme.Heading);
            app.Label(title, 17, 30, 20, bright, true, false, x > 0 && Active != null ? 133 : width - 88);
            app.Box(15, app.workHeight - 65, width - 30, 1, line);
        }

        void Row(float x, float y, float width, float height, string accent, bool highlighted, Action action)
        {
            float amount = app.Emphasis(new(x + app.shiftX, y + app.shiftY, width, height), highlighted, 100, 150, 1);
            float hover = app.Hover(x, y, width, height);
            app.Box(x, y, width, height, accent, .14f * amount + (.1f - .03f * amount) * hover, 6);
            app.Box(x + 7, y + 8, 3, height - 16, accent, 1, 1);
            app.Hit(x, y, width, height, action);
        }

        public void Design()
        {
            Sidebar(0, 240, "设计事件");
            app.OutlineButton("搜索", 145, 14, 82, 32, () => app.Input("搜索事件名称或指令", search, s => Filter(group, s)), EditorTheme.Subtle);
            if (search.Length > 0)
                app.Btn(search + "   ×", 12, 72, 216, () => Filter(group, ""), true, 38, gold);
            else
            {
                app.Box(12, 110, 216, 1, line);
                for (int i = 1; i <= 4; i++)
                {
                    int k = i, x = 12 + (i - 1) * 54;
                    float hover = app.Hover(x, 72, 54, 39);
                    bool active = group == k;
                    app.Box(x, 72, 54, 39, active ? cyan : muted, (active ? .14f : 0) + .09f * hover);
                    app.Label(groups[k], x + 27, 91, 16, active ? cyan : muted, true, true);
                    app.Hit(x, 72, 54, 39, () => Filter(k, ""));
                }
                app.Box(19 + groupTab.Position(app, group - 1) * 54, 108, 40, 3, cyan);
            }
            if (library.Length == 0)
                app.Label("没有匹配的事件", 18, 164, 16, muted);
            for (int i = 0; i < rows && i + offset < library.Length; i++)
            {
                var item = library[i + offset];
                int y = 122 + 48 * i;
                string accent = EventTint(item.Name);
                bool current = Active?.Name == item.Name;
                Row(10, y, library.Length > rows ? 211 : 220, 43, accent, current, () => app.AddEffect(item.Name, item.Variants[0]));
                app.Label(item.Label, 27, y + 21, 17, current ? accent : bright, true, false, 98);
                app.Label(item.Name, 174, y + 21, 12, muted, true, true, 91);
            }
            app.ListScrollbar(240 - railWidth, 122, rows * 48 - 5, library.Length, rows, offset, first => offset = first);
            int footer = app.workHeight - 53;
            app.Label(library.Length == 0 ? "0" : $"{offset + 1} – {Math.Min(offset + rows, library.Length)}   /   {library.Length}",
                18, footer + 19, 15, muted);
            app.Btn("‹", 136, footer, 41, () => ScrollShelf(true, -rows), false, 38, muted, 21);
            app.Btn("›", 184, footer, 41, () => ScrollShelf(true, rows), false, 38, muted, 21);

            int count = app.designSelection.Count;
            Sidebar(app.W - 360, 360, Active != null ? NameOf(Active.Name) : count == 0 ? "事件轨道" : $"已选 {count} 个事件");
            if (count > 0)
                app.Btn("×", 302, 11, 42, app.ClearEffects, false, 38, muted, 22);
            if (Active != null)
                Inspector(Active);
            else
                EventList(count != 0);
        }

        void EventList(bool multiple)
        {
            IReadOnlyList<AlphaToken> events = multiple ? app.designSelection : nearby;
            int first = listOffset >= 0 ? listOffset : multiple ? 0 : NearbyFirst();
            int footer = app.workHeight - 53;
            if (app.Playing && !multiple)
                listOffset = -1;
            app.Label(multiple ? "选中事件" : events.Count == 0 ? "快速添加" : "附近事件", 17, 87, 16, muted, true);
            if (events.Count > 9)
            {
                app.Label($"{first + 1} – {first + 9} / {events.Count}", 124, 87, 14, muted, false, false, 104);
                app.Btn("‹", 242, 70, 47, () => ScrollShelf(false, -9), false, 33);
                app.Btn("›", 296, 70, 47, () => ScrollShelf(false, 9), false, 33);
            }
            if (events.Count == 0)
            {
                string[] quick = ["TEXT", "COLOR", "JUDGELINE", "NEON", "PVOVERLAY", "AUDIO"];
                for (int i = 0; i < quick.Length; i++)
                {
                    var item = items.First(e => e.Name == quick[i]);
                    app.Btn("+  " + item.Label, 15 + i % 2 * 168, 119 + i / 2 * 58, 160, () => app.AddEffect(item.Name, item.Variants[0]), i == 0, 48);
                }
                app.Label("选择左侧事件，也可直接在时间轴上添加。", 18, 332, 15, muted, false, false, 323);
            }
            for (int i = 0; i < 9 && first + i < events.Count; i++)
            {
                var token = events[first + i];
                int y = 115 + i * 59;
                string accent = EventColour(token);
                Row(14, y, 332, 54, accent, true, () => app.InspectDesign(token, app.ShiftDown));
                app.Label(NameOf(token.Name), 28, y + 17, 16, accent, true, false, 180);
                app.Label(Stamp(token.Time), 285, y + 17, 14, muted, true, true, 111);
                app.Label(Summary(token.Raw[(token.Raw.IndexOf('*') + 1)..^1]), 28, y + 38, 14, bright, false, false, 301);
                app.Hit(228, y, 116, 30, () => { app.Seek(token.Time); app.InspectDesign(token, app.ShiftDown); });
            }
            if (multiple)
            {
                app.Btn("复制", 16, footer, 94, () => app.DesignCommand(Cmd.Copy), false, 39);
                app.Btn("移至当前拍", 117, footer, 123, () => app.DesignCommand(Cmd.MoveHere), false, 39);
                app.OutlineButton("删除", 260, footer, 84, 39, app.DeleteEffects, EditorTheme.Delete);
                return;
            }
            app.Btn("编辑 Simai", 16, footer, 159, app.ShowEditor, false, 39);
            app.Btn("全部事件", 184, footer, 160, () =>
            {
                app.SwitchPage(2);
                app.eventsTab = true;
                app.eventGroup = 0;
                app.eventQuery = "";
                app.FilterEvents();
            }, false, 39);
        }
    }
}
