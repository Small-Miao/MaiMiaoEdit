using MajdataCore;

namespace MaiEditor;

public partial class Studio
{
    bool eventsTab;
    int eventScroll;
    int eventPosition = -1;
    string eventQuery = "";
    // 标记指令单独占行。叠加流本身可以含有物件和内嵌的效果指令。
    static bool IsMarkerText(string raw) => raw.StartsWith('@') || raw.StartsWith('&');
    AlphaTimeline? eventSource;
    AlphaToken[] filteredEvents = [];



    void FilterEvents()
    {
        eventSource = chart.Alpha;
        var input = eventQuery;
        filteredEvents = eventSource?.Markers.SelectMany(set => set).Where(t =>
                AlphaClip.IsMarker(t) &&
                (input.Length == 0 || t.Name.Contains(input, StringComparison.OrdinalIgnoreCase) ||
                 t.Raw.Contains(input, StringComparison.OrdinalIgnoreCase) || AlphaWorkbench.NameOf(t.Name).Contains(input)))
            .ToArray() ?? [];
        eventScroll = 0;
    }

    void EventTable(float width)
    {
        if (!ReferenceEquals(eventSource, chart.Alpha)) FilterEvents();
        var rows = filteredEvents;
        eventScroll = Math.Clamp(eventScroll, 0, Math.Max(0, rows.Length - timingRows));
        var chosen = eventPosition >= 0 ? rows.FirstOrDefault(t => t.Position == eventPosition) : null;
        if (chosen == null && rows.Length > 0)
        {
            double time = Time;
            int lo = 0, hi = rows.Length;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (rows[mid].Time < time) lo = mid + 1;
                else hi = mid;
            }
            if (lo == rows.Length || lo > 0 && time - rows[lo - 1].Time <= rows[lo].Time - time)
            {
                lo--;
                while (lo > 0 && rows[lo - 1].Time == rows[lo].Time) lo--;
            }
            chosen = rows[lo];
        }
        Label(Ui.Tr("标记"), width - 315, 145, 16, muted, true, true, 105);
        Btn(eventQuery.Length == 0 ? Ui.Tr("搜索") : eventQuery, width - 242, 126, 222, () =>
            Input(Ui.Tr("搜索标记"), eventQuery, s => { eventQuery = s.Trim(); FilterEvents(); }), false, 36, muted, 16);
        Label(Ui.Tr("时间"), 30, 199, 17, muted, true);
        Label(Ui.Tr("事件"), 194, 199, 17, muted, true);
        Label(Ui.Tr("音符流"), 401, 199, 17, muted, true);
        Label(Ui.Tr("参数"), 525, 199, 17, muted, true);
        if (rows.Length == 0) Label(Ui.Tr("暂无标记"), width / 2, 457, 21, muted, true, true);
        for (int i = eventScroll; i < Math.Min(rows.Length, eventScroll + timingRows); i++)
        {
            var item = rows[i];
            float y = 221 + 42 * (i - eventScroll);
            bool active = chosen == item;
            string colour = EventColour(item);
            string value = item.Raw.Replace('\r', ' ').Replace('\n', ' ');
            if (item.Command != null && value.Contains('*')) value = value[(value.IndexOf('*') + 1)..^1];
            Box(16, y, width - 32, 39, active ? EditorTheme.Selected : EditorTheme.Elevated, active ? 1 : .74f);
            Box(16, y, 3, 39, colour);
            Label(Stamp(item.Time), 30, y + 19, 17);
            Label(AlphaWorkbench.NameOf(item.Name), 194, y + 19, 17, colour, true, false, 195);
            Label(item.Stream == 0 ? Ui.Tr("主谱") : Ui.Tr("叠加 ") + item.Stream, 401, y + 19, 16, muted);
            int cut = Math.Max(10, (int)((width - 663) / 11));
            Label(value.Length > cut ? value[..cut] + "…" : value, 525, y + 19, 16, bright, false, false, width - 650);
            Hit(16, y, width - 144, 39, () => { eventPosition = item.Position; Seek(item.Time); });
            Btn(Ui.Tr("编辑"), width - 104, y + 3, 80, () => ShowAlpha(item), active, 32, cyan, 16);
        }
        Label(rows.Length == 0 ? "0" : $"{eventScroll + 1} – {Math.Min(rows.Length, eventScroll + timingRows)}   /   {rows.Length}", 25, 750, 16, muted);
        Btn(Ui.Tr("+  新增标记"), 18, 779, 166, () => ShowAlpha(), true, 38, cyan, 17);
        if (chosen != null)
        {
            Btn(Ui.Tr("定位"), 196, 779, 105, () => Seek(chosen.Time), false, 38, cyan, 16);
            Btn(Ui.Tr("移至当前拍"), 312, 779, 154, () => MoveEvent(chosen), false, 38, cyan, 16);
            Btn(Ui.Tr("删除"), 478, 779, 104, () => DeleteEvent(chosen), false, 38, cyan, 16);
            if (chosen.Stream > 0)
                Btn(Ui.Tr("编辑此流"), 594, 779, 124, () => ChooseStream(chosen.Stream, true), true, 38, cyan, 16);
        }
        if (chart.Alpha is { ClipStart: not null, ClipEnd: not null })
            Btn(Ui.Tr("区间试听"), width - 163, 779, 145, PlayAlphaClip, false, 38, cyan, 16);
    }

    void MoveEvent(AlphaToken item)
    {
        int stream = item.Name == "叠加流" ? 0 : item.Stream;
        double time = Snap(Time, AlphaEditing.Ruler(chart, EventGrid(stream)));
        if (Math.Abs(time - item.Time) < .00001) return;
        var text = AlphaEditing.Write(body, chart, time, stream, item.Raw, item);
        Commit(text);
        eventPosition = chart.Alpha?.Tokens.FirstOrDefault(t => Math.Abs(t.Time - time) < .001 && t.Raw == item.Raw && (t.Stream == stream || t.Name == "叠加流"))?.Position ?? -1;
    }

    void DeleteEvent(AlphaToken item)
    {
        void Delete() => Commit(AlphaEditing.Write(body, chart, item.Time, item.Stream, "", item));
        if (item.Name == "叠加流")
            Confirm(Ui.Tr("删除叠加流"), Ui.Tr("同时删除此流中的物件和事件？"), Ui.Tr("删除"), Delete);
        else Delete();
    }
}
