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
        List<AlphaArgument> arguments = [];
        readonly Dictionary<string, string> modes = new(StringComparer.OrdinalIgnoreCase);

        public void SyncDesign()
        {
            if (app.designDrag != null || slider != null || ReferenceEquals(bound, app.chart))
                return;
            bound = app.chart;
            RefreshEventIndex();
            listOffset = -1;
            if (app.designSelection.Count == 0)
                return;
            // 撤销和文本编辑会重建词元。旧坐标只允许绑定同流、同指令的事件。
            var selected = app.designSelection.Select(t => (t.Position, t.Stream, t.Name)).ToHashSet();
            app.SetDesignSelection(bound.Alpha?.Tokens.Where(t => selected.Contains((t.Position, t.Stream, t.Name))) ?? []);
        }

        public void SelectEffect(bool reveal)
        {
            var current = app.designSelection.Count == 1 ? app.designSelection[0] : null;
            if (current == null || Active == null || current.Position != Active.Position ||
                current.Stream != Active.Stream || current.Name != Active.Name)
            {
                fieldOffset = focusField = foldedSections = 0;
                if (current == null || Active == null || current.Position != Active.Position || current.Stream != Active.Stream) propertyTarget = "";
                modes.Clear();
            }
            Active = current;
            listOffset = -1;
            ReadProperties(current?.Raw ?? "");
            arguments = properties.Fields;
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
            library = items.Where(e => search == "" ? e.Group == group : designCategories.Contains(e.Group) &&
                (e.Label.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                 e.Name.Contains(search, StringComparison.OrdinalIgnoreCase))).ToArray();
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
            else if (app.designSelection.Count == 0)
                ScrollList(ListFirst() + delta);
            else listOffset = Math.Clamp(Math.Max(0, listOffset) + delta, 0, Math.Max(0, app.designSelection.Count - listRows));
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
            Sidebar(0, 240, "");
            app.Btn(app.DesignStreamCaption, 12, 12, 128, app.PickDesignStream, true, 36, cyan, 15);
            app.OutlineButton(Ui.Tr("搜索"), 145, 14, 82, 32, () => app.Input(Ui.Tr("搜索事件名称或指令"), search, s => Filter(group, s)), EditorTheme.Subtle);
            if (search.Length > 0)
                app.Btn(search + "   ×", 12, 72, 216, () => Filter(group, ""), true, 38, gold);
            else
            {
                app.Box(12, 110, 216, 1, line);
                float width = 216f / designCategories.Length;
                for (int i = 0; i < designCategories.Length; i++)
                {
                    int k = designCategories[i];
                    float x = 12 + i * width;
                    float hover = app.Hover(x, 72, width, 39);
                    bool active = group == k;
                    app.Box(x, 72, width, 39, active ? cyan : muted, (active ? .14f : 0) + .09f * hover);
                    app.Label(Ui.Tr(groups[k]), x + width / 2, 91, 15, active ? cyan : muted, true, true, width - 4);
                    app.Hit(x, 72, width, 39, () => Filter(k, ""));
                }
                app.Box(19 + groupTab.Position(app, Array.IndexOf(designCategories, group)) * width, 108, width - 14, 3, cyan);
            }
            if (library.Length == 0)
                app.Label(Ui.Tr("没有匹配的事件"), 18, 164, 16, muted);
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
            Sidebar(app.W - 360, 360, Active != null ? NameOf(Active.Name) : count == 0 ? Ui.Tr("事件列表") : Ui.F($"已选 {count} 个事件"));
            if (count > 0)
                app.Btn("×", 302, 11, 42, app.ClearEffects, false, 38, muted, 22);
            if (Active != null)
                Inspector(Active);
            else
                EventList(count != 0);
        }

        void EventList(bool multiple)
        {
            RefreshEventIndex();
            IReadOnlyList<AlphaToken> events = multiple ? app.designSelection : effects;
            int first = multiple ? Math.Max(0, listOffset) : ListFirst();
            int footer = app.workHeight - 53;
            if (!multiple)
            {
                app.Label(events.Count == 0 ? "0" : $"{first + 1} – {Math.Min(first + listRows, events.Count)} / {events.Count}",
                    272, 30, 14, muted, true, true, 142);
                app.Btn(FilterCaption + "   ›", 16, 70, 208, PickFilter, true, 36, cyan, 16);
                app.Btn(Ui.Tr("跟随定位"), 231, 70, 110, () => manualFirst = -1, manualFirst < 0, 36, cyan, 15);
            }
            else app.Label(Ui.Tr("选中事件"), 17, 87, 16, muted, true);
            if (events.Count == 0)
                app.Label(filterType != null || filterGroup != 0 ? Ui.Tr("没有匹配的事件") : Ui.Tr("从左侧添加第一个事件"), 24, 154, 17, muted, max: 305);
            for (int i = 0; i < listRows && first + i < events.Count; i++)
            {
                var token = events[first + i];
                int y = 116 + i * 59;
                string accent = EventColour(token);
                Row(14, y, 326, 54, accent, true, () => OpenListItem(token));
                app.Label(EventTitle(token), 28, y + 17, 16, accent, true, false, 175);
                app.Label(Stamp(token.Time), 276, y + 17, 14, muted, true, true, 109);
                app.Label(Summary(EventDetails(token)), 28, y + 38, 14, bright, false, false, 299);
            }
            app.ListScrollbar(360 - railWidth, 116, listRows * 59 - 5, events.Count, listRows, first, at =>
            {
                if (multiple) listOffset = at;
                else ScrollList(at);
            });
            if (multiple)
            {
                app.Btn(Ui.Tr("复制"), 16, footer, 94, () => app.DesignCommand(Cmd.Copy), false, 39);
                app.Btn(Ui.Tr("移至当前拍"), 117, footer, 123, () => app.DesignCommand(Cmd.MoveHere), false, 39);
                app.OutlineButton(Ui.Tr("删除"), 260, footer, 84, 39, app.DeleteEffects, EditorTheme.Delete);
                return;
            }
            app.Btn(Ui.Tr("上一页"), 16, footer, 101, () => ScrollList(ListFirst() - listRows), false, 40);
            app.Btn(Ui.Tr("下一页"), 124, footer, 101, () => ScrollList(ListFirst() + listRows), false, 40);
            app.Btn(Ui.Tr("编辑 Simai"), 232, footer, 110, app.ShowEditor, false, 40);
        }
    }
}
