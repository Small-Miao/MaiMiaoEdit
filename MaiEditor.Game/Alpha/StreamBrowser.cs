using osu.Game.Graphics.Sprites;
using osuTK.Input;
using Fill = osu.Framework.Graphics.Shapes.Box;

namespace MaiEditor;

public partial class Studio
{
    void StreamMenu() => OpenStreamBrowser(null, new(16, 243 + extraY / 2));

    void OpenStreamBrowser(AlphaToken[]? markers, Vector2 anchor)
    {
        ClosePopup();
        if (Playing) Toggle();
        popupPage = page;
        menuMouse = mouse;
        var picker = new StreamBrowser(this, chart, composeStream, markers: markers);
        if (markers != null) anchor += new Vector2(-picker.Width / 2, anchor.Y > H / 2f ? -picker.Height - 10 : 9);
        picker.Position = new(Math.Clamp(anchor.X, 6, W - picker.Width - 6), Math.Clamp(anchor.Y, 6, H - picker.Height - 6));
        popupLayer.Add(popup = picker);
        picker.FadeInFromZero(95, Easing.OutQuint);
    }

    // 仅打开时扫描一次谱面，滚动和筛选沿用同六个可见行。排序不改变源码顺序或写入目标。
    sealed partial class StreamBrowser : Container
    {
        sealed class Entry(int id, double start)
        {
            public readonly int Id = id;
            public readonly string Number = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            public int Count;
            public double Start = start, End = start, Distance = double.PositiveInfinity;
        }

        const int pageSize = 6, top = 88, rowHeight = 36;
        readonly Studio app;
        readonly int current;
        readonly Action<int>? pickTarget;
        readonly Action close;
        readonly Container footer = new() { Size = new(284, 36) };
        readonly Container actionsBar = new() { Size = new(284, 38) };
        readonly Container pages = new() { Size = new(284, 36) };
        readonly bool node;
        bool CanLocate => !node && pickTarget == null && current > 0;
        bool HasActions => !node && pickTarget == null;
        readonly Entry[] ordered, nearby;
        readonly List<Entry> results = [];
        readonly (QuietAction Button, OsuSpriteText Count, Fill Span)[] rows;
        readonly OsuSpriteText search, empty, range;
        readonly QuietAction near, number, clear;
        readonly double length;
        string query = "";
        bool byNumber;
        int offset, cursor = -1;

        public StreamBrowser(Studio editor, Chart map, int current, Action<int>? pickTarget = null, Action? cancel = null,
            AlphaToken[]? markers = null)
        {
            app = editor;
            this.current = current;
            this.pickTarget = pickTarget;
            close = cancel ?? app.ClosePopup;
            node = markers != null;
            double time = app.Time;
            length = Math.Max(1, app.Duration);
            ordered = (markers ?? map.Alpha!.Streams).Select(t => new Entry(t.Stream, t.Time)).ToArray();
            var entries = ordered.ToDictionary(entry => entry.Id);
            foreach (var note in map.Notes)
            {
                if (!entries.TryGetValue(note.Stream, out var entry)) continue;
                double end = note.End;
                entry.Distance = Math.Min(entry.Distance, Math.Max(0, Math.Max(note.Time - time, time - end)));
                entry.Start = entry.Count == 0 ? note.Time : Math.Min(entry.Start, note.Time);
                entry.End = entry.Count == 0 ? end : Math.Max(entry.End, end);
                entry.Count++;
            }
            foreach (var item in ordered)
                if (item.Count == 0) item.Distance = Math.Abs(time - item.Start);
            nearby = ordered.OrderBy(item => item.Distance).ThenBy(item => item.Id).ToArray();
            rows = new (QuietAction, OsuSpriteText, Fill)[Math.Min(pageSize, ordered.Length)];
            Width = 284;
            Masking = true;
            CornerRadius = 10;
            BorderThickness = 1.5f;
            BorderColour = Col(EditorTheme.Border);
            Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = Col(EditorTheme.Elevated) });
            if (!node && pickTarget == null)
            {
                Add(new QuietAction("全部", 9, 9, 84, 32, () => Open(allStreams), colour: cyan, centred: true) { Active = current == allStreams });
                Add(new QuietAction("+ 新建", 187, 9, 88, 32, () =>
                {
                    if (app.popup != this) return;
                    close();
                    app.Safe(app.AddStream);
                }, colour: cyan, centred: true));
            }
            else
            {
                Add(UiText(node ? "切换叠加流" : "目标流", 16, 25, 16, bright, true));
                Add(new QuietAction("", 238, 9, 36, 32, close, FontAwesome.Solid.Times, muted));
            }
            if (!node) Add(new QuietAction("主谱", 98, 9, 84, 32, () => Open(0), colour: cyan, centred: true) { Active = current == 0 });
            Add(new Container
            {
                Position = new(10, 48), Size = new(148, 31), Masking = true, CornerRadius = 6,
                Child = new Fill { RelativeSizeAxes = Axes.Both, Colour = Col(ink) }
            });
            Add(Glyph(FontAwesome.Solid.Search, 25, 64, 13, muted));
            Add(search = UiText("", 39, 64, 15, muted, max: 89));
            Add(clear = new QuietAction("", 126, 48, 32, 31, () => Filter(""), FontAwesome.Solid.Times, muted));
            Add(near = new QuietAction("附近", 166, 48, 53, 31, () => Sort(false), colour: cyan, size: 15, centred: true));
            Add(number = new QuietAction("编号", 222, 48, 53, 31, () => Sort(true), colour: cyan, size: 15, centred: true));
            Add(Block(10, top - 5, 264, 1, muted, .15f));
            for (int i = 0; i < rows.Length; i++)
            {
                int row = i;
                var action = new QuietAction("", 9, top + i * rowHeight, 266, rowHeight - 2, () => SelectRow(row));
                action.Title.MaxWidth = 103;
                var count = UiText("", 255, 17, 14, muted, max: 74);
                count.Origin = Anchor.CentreRight;
                action.Add(count);
                action.Add(Block(117, 16, 62, 2, muted, .22f));
                var span = Block(117, 14, 4, 6, cyan);
                action.Add(span);
                action.Add(Block(Plot(time), 11, 1.5f, 12, bright, .8f));
                rows[i] = (action, count, span);
                Add(action);
            }
            Add(empty = UiText("没有匹配的流", 20, top + rowHeight / 2, 15, muted));
            Add(footer);
            if (CanLocate)
                footer.Add(new QuietAction("定位到流起点", 9, 2, 127, 32, () => Open(current, true), colour: cyan, size: 15));
            footer.Add(pages);
            pages.Add(range = UiText("", 204, 17, 14, muted));
            range.Origin = Anchor.CentreRight;
            pages.Add(new QuietAction("", 210, 2, 32, 30, () => Scroll(-pageSize), FontAwesome.Solid.ChevronLeft, muted));
            pages.Add(new QuietAction("", 243, 2, 32, 30, () => Scroll(pageSize), FontAwesome.Solid.ChevronRight, muted));
            if (HasActions)
            {
                Add(actionsBar);
                actionsBar.Add(Block(10, 0, 264, 1, muted, .15f));
                if (current > 0)
                {
                    actionsBar.Add(new QuietAction("合入主谱", 9, 4, 96, 31, () =>
                    {
                        if (app.popup != this) return;
                        close();
                        app.Safe(() => app.MergeStreamToMain(current));
                    }, colour: gold, size: 14, centred: true));
                    actionsBar.Add(new QuietAction("改名", 110, 4, 72, 31, () =>
                    {
                        if (app.popup != this) return;
                        close();
                        app.Safe(() => app.RenameLayer(current));
                    }, colour: muted, size: 14, centred: true));
                    actionsBar.Add(new QuietAction(app.IsStreamLocked(current) ? "解锁" : "锁定", 187, 4, 88, 31, () =>
                    {
                        if (app.popup != this) return;
                        close();
                        app.Safe(() => app.ToggleLayerLock(current));
                    }, colour: muted, size: 14, centred: true));
                }
                else
                {
                    actionsBar.Add(new QuietAction("智能合并打包", 9, 4, 158, 31, () =>
                    {
                        if (app.popup != this) return;
                        close();
                        app.Safe(app.ShowAutoPackDialog);
                    }, colour: gold, size: 14, centred: true));
                    actionsBar.Add(new QuietAction(app.CompanionActive ? "MME ✓" : "+ 启用 MME", 172, 4, 103, 31, () =>
                    {
                        if (app.popup != this) return;
                        close();
                        app.Safe(() => app.EnsureCompanion(true));
                    }, colour: cyan, size: 14, centred: true));
                }
            }
            Filter("");
        }

        float Plot(double time) => 117 + (float)Math.Clamp(time / length, 0, 1) * 60;
        void Open(int id, bool locate = false)
        {
            if (pickTarget != null) pickTarget(id);
            else if (app.popup == this) app.Safe(() => app.ChooseStream(id, locate || node));
        }

        void SelectRow(int row)
        {
            if (offset + row < results.Count) Open(results[offset + row].Id);
        }

        void Sort(bool numeric)
        {
            byNumber = numeric;
            Filter(query);
        }

        void Filter(string digits)
        {
            query = digits;
            search.Text = digits == "" ? "输入流号" : "#" + digits;
            search.Colour = Col(digits == "" ? muted : bright);
            clear.Alpha = digits == "" ? 0 : 1;
            near.Active = !byNumber;
            number.Active = byNumber;
            offset = 0;
            results.Clear();
            var exact = digits == "" ? null : ordered.FirstOrDefault(item => item.Number == digits);
            if (exact != null) results.Add(exact);
            foreach (var item in byNumber ? ordered : nearby)
                if (item != exact && item.Number.StartsWith(digits, StringComparison.Ordinal))
                    results.Add(item);
            cursor = query.Length != 0 && results.Count > 0 ? 0 : -1;
            RefreshRows();
        }

        void RefreshRows()
        {
            empty.Alpha = results.Count == 0 ? 1 : 0;
            bool showFooter = CanLocate || results.Count > pageSize;
            footer.Alpha = showFooter ? 1 : 0;
            footer.Y = top + Math.Clamp(results.Count, 1, pageSize) * rowHeight;
            pages.Alpha = results.Count > pageSize ? 1 : 0;
            float nextY = footer.Y + (showFooter ? 38 : 2);
            actionsBar.Y = nextY;
            Height = nextY + (HasActions ? 42 : 6);
            range.Text = $"{offset + 1}–{Math.Min(offset + rows.Length, results.Count)} / {results.Count}";
            for (int i = 0; i < rows.Length; i++)
            {
                var (button, count, span) = rows[i];
                int index = i + offset;
                if (index >= results.Count)
                {
                    button.Alpha = 0;
                    continue;
                }
                button.Alpha = 1;
                var item = results[index];
                bool active = item.Id == current;
                string layerColor = app.LayerColour(item.Id);
                string caption = app.LayerDisplayName(item.Id) + (app.IsStreamLocked(item.Id) ? " 🔒" : "");
                button.SetRow(caption, active ? layerColor : bright, index == cursor || cursor < 0 && active, button.Action!);
                count.Text = item.Count == 0 ? "空" : $"{item.Count} 物件";
                span.Colour = Col(layerColor);
                span.X = Plot(item.Start) - 1;
                span.Width = Math.Max(3, Plot(item.End) - span.X + 1);
                span.Alpha = item.Count == 0 ? .25f : item.Distance == 0 ? 1 : .62f;
            }
        }

        public void Scroll(int delta)
        {
            int next = Math.Clamp(offset + delta, 0, Math.Max(0, results.Count - pageSize));
            if (next == offset) return;
            offset = next;
            cursor = -1;
            RefreshRows();
        }

        public void Navigate(Key key)
        {
            int digit = key switch
            {
                >= Key.Number0 and <= Key.Number9 => key - Key.Number0,
                >= Key.Keypad0 and <= Key.Keypad9 => key - Key.Keypad0,
                _ => -1
            };
            if (digit >= 0)
            {
                if (query.Length < 9) Filter(query + (char)('0' + digit));
                return;
            }
            if (key == Key.BackSpace && query.Length > 0) Filter(query[..^1]);
            if (key == Key.Delete || key == Key.Escape && query.Length > 0) { Filter(""); return; }
            if (key is Key.Escape or Key.Left) { close(); return; }
            if (key == Key.Tab) { Sort(!byNumber); return; }
            if (results.Count == 0) return;
            if (key is Key.Enter or Key.KeypadEnter)
            {
                if (cursor >= 0) Open(results[cursor].Id);
                return;
            }
            int index = cursor < 0 ? offset : cursor;
            switch (key)
            {
                case Key.Down: index = cursor < 0 ? offset : index + 1; break;
                case Key.Up: index = cursor < 0 ? offset + rows.Length - 1 : index - 1; break;
                case Key.Home: index = 0; break;
                case Key.End: index = results.Count - 1; break;
                case Key.PageDown: index += pageSize; break;
                case Key.PageUp: index -= pageSize; break;
                default: return;
            }
            cursor = Math.Clamp(index, 0, results.Count - 1);
            offset = Math.Clamp(offset, Math.Max(0, cursor - pageSize + 1), cursor);
            RefreshRows();
        }
    }
}
