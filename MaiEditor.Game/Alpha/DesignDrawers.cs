using osu.Framework.Graphics.Sprites;
using osu.Game.Graphics.Sprites;

namespace MaiEditor;

public partial class Studio
{
    AlphaWorkbench? designShelf;
    int designGroup = 1;
    bool skipDesignEntry;

    void SyncDesign()
    {
        if (page != 3 || full || alphaDesk != null)
        {
            CloseDesign();
            skipDesignEntry = false;
            return;
        }
        if (designShelf == null && !modal)
        {
            designShelf = new AlphaWorkbench(this, true, skipDesignEntry);
            designShelf.OpenShelf();
            skipDesignEntry = false;
        }
        designShelf?.RefreshShelf();
    }

    void CloseDesign(bool swap = false)
    {
        designShelf?.CloseShelf(swap);
        designShelf = null;
        designSelection.Clear();
        visibleSelection.Clear();
    }

    sealed partial class AlphaWorkbench
    {
        AlphaTimeline? visibleMap;
        int firstEvent = -1;
        readonly List<Action<int>> nearbyRows = [];

        public void OpenShelf()
        {
            group = app.designGroup;
            Library();
        }

        public void CloseShelf(bool swap)
        {
            swapDrawers = swap;
            dialog.Hide();
            dialog.Expire();
        }

        public void RefreshShelf()
        {
            Layout();
            if (app.designDrag != null || changing) return;
            if (app.designSelection.Count > 0)
            {
                if (ReferenceEquals(original, app.chart)) return;
                // 撤销或外部刷新后按源位置重新绑定，避免把修改写入其他事件。
                var positions = app.designSelection.Select(t => (t.Position, t.Stream, t.Name)).ToHashSet();
                app.SetDesignSelection(app.chart.Alpha?.Tokens.Where(t => positions.Contains((t.Position, t.Stream, t.Name))) ?? []);
                return;
            }
            var map = app.chart.Alpha;
            if (!ReferenceEquals(visibleMap, map))
            {
                visibleMap = map;
                firstEvent = -1;
                effects = map?.Markers.SelectMany(set => set).Where(AlphaClip.IsDesignEvent).ToArray() ?? [];
            }
            double time = app.Time - .5;
            int nearby = 0, end = effects.Length;
            while (nearby < end)
            {
                int mid = nearby + (end - nearby) / 2;
                if (effects[mid].Time < time) nearby = mid + 1;
                else end = mid;
            }
            int first = Math.Clamp(nearby - 2, 0, Math.Max(0, effects.Length - 9));
            if (firstEvent == first) return;
            if (firstEvent >= 0)
            {
                firstEvent = first;
                for (int i = 0; i < nearbyRows.Count; i++) nearbyRows[i](first + i);
                return;
            }
            firstEvent = first;
            nearbyRows.Clear();
            right.Clear();
            right.Add(Block(0, 0, 360, app.workHeight, SidebarColour));
            right.Add(Block(0, 0, 360, 60, EditorTheme.Heading));
            Text(right, "事件轨道", 18, 30, 22, bright, true);
            ActionButton(right, app.showAutomationLane ? "曲线 · 开" : "曲线轨", 152, 14, 92, 32, () =>
            {
                app.showAutomationLane = !app.showAutomationLane;
                firstEvent = -1;
            }, app.showAutomationLane ? cyan : muted, app.showAutomationLane, 14).Framed(app.showAutomationLane ? EditorTheme.Current : EditorTheme.Subtle);
            ActionButton(right, "复位滤镜", 252, 14, 92, 32, app.ResetAllActiveFiltersAtPlayhead,
                gold, false, 14).Framed(EditorTheme.Subtle);
            Text(right, effects.Length == 0 ? "新建效果" : "附近事件", 18, 91, 17, muted, true);
            if (effects.Length == 0)
            {
                string[] quick = ["TEXT", "COLOR", "JUDGELINE", "NEON", "PVOVERLAY", "AUDIO"];
                for (int i = 0; i < quick.Length; i++)
                {
                    var item = items.First(e => e.Name == quick[i]);
                    ActionButton(right, "+   " + item.Label, 17 + i % 2 * 166, 120 + i / 2 * 56, 158, 48,
                        () => Choose(item), i == 0 ? cyan : bright, true, 17);
                }
                right.Add(Block(17, 302, 326, 1, line));
                Text(right, "快捷演出宏", 18, 328, 17, muted, true);
                var presets = app.AllMacroPresets.Take(4).ToArray();
                for (int i = 0; i < presets.Length; i++)
                {
                    var preset = presets[i];
                    ActionButton(right, preset.Name, 17 + i % 2 * 166, 354 + i / 2 * 52, 158, 44,
                        () => app.ApplyMacroPreset(preset), gold, false, 15).Framed(EditorTheme.Subtle);
                }
                return;
            }
            for (int row = 0; row < Math.Min(9, effects.Length); row++)
            {
                int y = 116 + row * 59;
                var action = ActionButton(right, "", 14, y, 332, 54, () => { });
                var tint = Block(15, y + 8, 3, 38, cyan);
                var heading = UiText("", 29, y + 17, 17, cyan, true, 173);
                var at = UiText("", 225, y + 17, 15, muted, true, 112);
                var description = UiText("", 29, y + 38, 15, bright, false, 299);
                right.Add(tint);
                right.Add(heading);
                right.Add(at);
                right.Add(description);
                void Bind(int index)
                {
                    var item = effects[index];
                    var colour = EventColour(item);
                    action.SetRow("", colour, true, () => dialog.Run(() => app.InspectDesign(item, app.ShiftDown)));
                    heading.Colour = tint.Colour = Col(colour);
                    heading.Text = NameOf(item.Name);
                    at.Text = Stamp(item.Time);
                    description.Text = Short(item.Raw[(item.Raw.IndexOf('*') + 1)..^1]);
                }
                nearbyRows.Add(Bind);
                Bind(first + row);
            }
            right.Add(Block(16, 657, 328, 1, line));
            ActionButton(right, "谱面事件", 16, 670, 328, 41, () =>
            {
                app.page = 2;
                app.eventsTab = true;
                app.eventGroup = 0;
                app.eventQuery = "";
                app.FilterEvents();
            }, muted, true, 17, icon: FontAwesome.Solid.List);
        }
        AlphaToken[] effects = [];
    }
}
