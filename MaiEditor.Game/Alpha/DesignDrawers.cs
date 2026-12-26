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
        RowScrollbar? listRail;
        OsuSpriteText? listRange;
        QuietAction? followAction;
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
            if (RefreshEventIndex())
            {
                firstEvent = -1;
                Library();
            }
            int first = ListFirst();
            if (firstEvent < 0) BuildEventList();
            if (first != firstEvent)
            {
                firstEvent = first;
                for (int i = 0; i < nearbyRows.Count; i++) nearbyRows[i](first + i);
                listRail?.Sync(effects.Length, listRows, first);
                if (listRange != null)
                    listRange.Text = effects.Length == 0 ? "0" : $"{first + 1} – {first + nearbyRows.Count} / {effects.Length}";
            }
            if (followAction != null) followAction.Active = manualFirst < 0;
        }

        void BuildEventList()
        {
            nearbyRows.Clear();
            right.Clear();
            right.Add(Block(0, 0, 360, app.workHeight, SidebarColour));
            right.Add(Block(0, 0, 360, 60, EditorTheme.Heading));
            Text(right, Ui.Tr("事件列表"), 18, 30, 22, bright, true, 175);
            right.Add(listRange = UiText("", 204, 30, 14, muted, true, 137));
            ActionButton(right, FilterCaption + "   ›", 16, 70, 208, 36, PickFilter, cyan, true).Framed(EditorTheme.Subtle);
            followAction = ActionButton(right, Ui.Tr("跟随定位"), 231, 70, 110, 36, () => manualFirst = -1, cyan, manualFirst < 0, 15);
            if (effects.Length == 0)
                Text(right, filterGroup != 0 || filterType != null ? Ui.Tr("没有匹配的事件") : Ui.Tr("从左侧添加第一个事件"), 24, 154, 17, muted, width: 304);
            for (int row = 0; row < Math.Min(listRows, effects.Length); row++)
            {
                int y = 116 + row * 59;
                var action = ActionButton(right, "", 14, y, 326, 54, () => { });
                var tint = Block(15, y + 8, 3, 38, cyan);
                var heading = UiText("", 29, y + 17, 17, cyan, true, 173);
                var at = UiText("", 216, y + 17, 15, muted, true, 116);
                var description = UiText("", 29, y + 38, 15, bright, false, 299);
                right.Add(tint);
                right.Add(heading);
                right.Add(at);
                right.Add(description);
                nearbyRows.Add(index =>
                {
                    var item = effects[index];
                    var colour = EventColour(item);
                    action.SetRow("", colour, true, () => dialog.Run(() => OpenListItem(item)));
                    heading.Colour = tint.Colour = Col(colour);
                    heading.Text = EventTitle(item);
                    at.Text = Stamp(item.Time);
                    description.Text = Short(EventDetails(item));
                });
            }
            right.Add(listRail = new RowScrollbar(360 - railWidth, 116, listRows * 59 - 5, ScrollList));
            right.Add(Block(16, 657, 328, 1, line));
            ActionButton(right, Ui.Tr("上一页"), 16, 670, 101, 40, () => ScrollList(ListFirst() - listRows), muted, true, 15);
            ActionButton(right, Ui.Tr("下一页"), 124, 670, 101, 40, () => ScrollList(ListFirst() + listRows), muted, true, 15);
            ActionButton(right, Ui.Tr("编辑 Simai"), 232, 670, 110, 40, app.ShowEditor, muted, true, 15);
        }
    }
}
