// Design 的常驻侧栏。复用桌面事件模板、时间轴选择和文档撤销栈。
namespace MaiEditor;

public partial class Studio
{
    sealed partial class AlphaWorkbench
    {
        const int rows = 11, fieldsPerPage = 6;
        int group = 1, offset, fieldPage, focusField, listOffset;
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
                fieldPage = focusField = 0;
                modes.Clear();
            }
            Active = current;
            listOffset = -1;
            arguments = current == null ? [] : AlphaArgument.Parse(current.Raw);
            variants = current == null ? [] : items.FirstOrDefault(e => e.Name == current.Name)?.Variants ?? [];
            focusField = Math.Clamp(focusField, 0, Math.Max(0, arguments.Count - 1));
            fieldPage = focusField / fieldsPerPage;
            if (!reveal || current == null)
                return;
            int index = Array.FindIndex(library, item => item.Name == current.Name);
            if (index < 0)
            {
                Filter(GroupOf(current.Name), "");
                index = Array.FindIndex(library, item => item.Name == current.Name);
            }
            if (index >= 0)
                offset = Math.Clamp(offset, Math.Max(0, index - rows + 1), index);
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

        public void ScrollShelf(bool left, int delta)
        {
            if (left)
                offset = Math.Clamp(offset + delta, 0, Math.Max(0, library.Length - rows));
            else if (Active != null)
            {
                fieldPage = Math.Clamp(fieldPage + Math.Sign(delta), 0, Math.Max(0, arguments.Count - 1) / fieldsPerPage);
                focusField = fieldPage * fieldsPerPage;
            }
            else
            {
                int total = app.designSelection.Count == 0 ? nearby.Length : app.designSelection.Count;
                int first = listOffset >= 0 ? listOffset : app.designSelection.Count == 0 ? NearbyFirst() : 0;
                listOffset = Math.Clamp(first + delta, 0, Math.Max(0, total - 9));
            }
        }

        // 画布按钮会缩放过长文本。侧栏保留可读的摘要，点开仍编辑完整原文。
        static string Summary(string value, int limit = 36)
        {
            if (value.Length <= limit)
                return value;
            int end = char.IsHighSurrogate(value[limit - 1]) ? limit - 1 : limit;
            return value[..end] + "…";
        }

        void Sidebar(int x, int width, string title)
        {
            app.shiftX = x;
            app.shiftY = NoteTracks.Bottom;
            app.Box(0, 0, width, app.workHeight, panel);
            app.Box(0, 0, width, 60, "2C3935");
            float entry = OutQuint(app.Progress(app.pageStarted, 235));
            app.Label(title, 17 + (1 - entry) * 26, 30, 20, bright, true, false, x > 0 && Active != null ? 133 : width - 88);
            app.Box(15, app.workHeight - 65, width - 30, 1, line);
        }

        void Row(float x, float y, float width, float height, string accent, bool highlighted, Action action)
        {
            app.Box(x, y, width, height, "2B3733", 1, 6);
            app.MixLast("3D514A", app.Hover(x, y, width, height));
            app.MixLast("48645B", app.Emphasis(new(x + app.shiftX, y + app.shiftY, width, height), highlighted, 100, 150, 1));
            app.Box(x + 5, y + 8, 3, height - 16, accent, 1, 1);
            app.Hit(x, y, width, height, action);
        }

        public void Design()
        {
            Sidebar(0, 240, "设计事件");
            app.Btn("搜索", 160, 12, 66, () => app.Input("搜索事件名称或指令", search, s => Filter(group, s)), false, 36);
            if (search.Length > 0)
                app.Btn(search + "   ×", 12, 72, 216, () => Filter(group, ""), true, 38, gold);
            else
            for (int i = 1; i <= 4; i++)
            {
                int k = i;
                app.Btn(groups[k], 12 + (i - 1) * 55, 72, 51, () => Filter(k, ""), group == k, 38, cyan, 15);
            }
            if (library.Length == 0)
                app.Label("没有匹配的事件", 18, 164, 16, muted);
            for (int i = 0; i < rows && i + offset < library.Length; i++)
            {
                var item = library[i + offset];
                int y = 122 + 48 * i;
                string accent = EventTint(item.Name);
                Row(12, y, 216, 42, accent, Active?.Name == item.Name, () => app.AddEffect(item.Name, item.Variants[0]));
                app.Label(item.Label, 26, y + 21, 16, bright, true, false, 109);
                app.Label(item.Name, 174, y + 21, 11, muted, true, true, 95);
            }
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
                Row(14, y, 332, 54, accent, false, () => app.InspectDesign(token, app.ShiftDown));
                app.Label(NameOf(token.Name), 28, y + 17, 16, accent, true, false, 180);
                app.Label(Stamp(token.Time), 285, y + 17, 14, muted, true, true, 111);
                app.Label(Summary(token.Raw[(token.Raw.IndexOf('*') + 1)..^1]), 28, y + 38, 14, bright, false, false, 301);
                app.Hit(228, y, 116, 30, () => { app.Seek(token.Time); app.InspectDesign(token, app.ShiftDown); });
            }
            if (multiple)
            {
                app.Btn("复制", 16, footer, 94, () => app.DesignCommand(Cmd.Copy), false, 39);
                app.Btn("移至当前拍", 117, footer, 123, () => app.DesignCommand(Cmd.MoveHere), false, 39);
                app.Btn("删除", 247, footer, 97, app.DeleteEffects, false, 39);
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
