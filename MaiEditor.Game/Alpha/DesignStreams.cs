// Design 的流筛选与物件编排共用流号。显隐与写入目标分开，旧菜单的参照仍保留灰色。
namespace MaiEditor;

public partial class Studio
{
    const string referenceGrey = "C0C0C0";
    int EventStream => LayerSurface && layers.Count > 1 ? composeStream : allStreams;
    int DesignTarget => EditStream;
    bool IncludesEvent(int stream) => IncludesStream(stream);
    bool InDesignStream(AlphaToken t) => LayerEditable(t.Stream);
    string DesignStreamCaption => chart.Alpha?.Streams.Length > 0
        ? (!layers.Filtered && ActiveLayer == 0 ? Ui.Tr("全部 → 主谱") : TargetLabel) + "  ›"
        : Ui.Tr("+  叠加流");

    Chart EventGrid(int id)
    {
        if (id <= 0) return chart;
        if (!localGrids.TryGetValue(id, out var grid))
            localGrids[id] = grid = AlphaEditing.Stream(chart, id);
        return grid;
    }

    double DesignTime(double time)
    {
        var grid = EventGrid(DesignTarget);
        return Math.Max(DesignTarget == 0 ? 0 : grid.Tempos[0].Time, Snap(time, Ruler));
    }

    void OpenDesignEvent(AlphaToken token)
    {
        if (Playing) Toggle();
        ClosePopup();
        if (page != 3) OpenWorkspace(3);
        if (layers.Locked(token.Stream)) { Msg(Ui.Tr("请先解锁图层")); return; }
        if (!InDesignStream(token)) ChooseDesignStream(token.Stream);
        Seek(token.Time);
        InspectDesign(token);
    }

    void ChooseDesignStream(int id, bool locate = false)
    {
        if (page != 3 || designDrag != null || alphaDesk != null) return;
        if (id < allStreams || id > (chart.Alpha?.Streams.Length ?? 0)) throw new FormatException(Ui.Tr("叠加流已变化，请重新选择"));
        if (Playing) Toggle();
        ClosePopup();
        FocusStream(id);
        PrepareStream();
        ResetPicks();
        drag = "";
        var start = id <= 0 ? (double)doc.FirstMilliseconds(doc.Level) : chart.Alpha!.Streams[id - 1].Time;
        if (locate || id > 0 && Time < start) Seek(start);
        ClearEffects();
    }

    void PickDesignStream()
    {
        if (chart.Alpha?.Streams.Length is not > 0) { CreateLayer(false); return; }
        StreamMenu();
    }

    // 只在重解析、改变过滤条件或折叠方式时重建列表。跟随定位与手动滚动使用同一份有序索引。
    sealed partial class AlphaWorkbench
    {
        const int listRows = 9;
        int filterGroup;
        string? filterType;
        int manualFirst = -1;
        AlphaToken[] effects = [];
        AlphaTimeline? eventMap;
        bool listDirty = true;
        int shownStream = int.MinValue, shownLayers;
        public IReadOnlyList<AlphaToken> ListedEffects => effects;
        string FilterCaption => filterType != null ? NameOf(filterType) : filterGroup > 0 ? Ui.Tr(groups[filterGroup]) : Ui.Tr("全部事件");
        public void FilterDesign(int category = 0, string? type = null)
        {
            filterGroup = category;
            filterType = type;
            manualFirst = -1;
            listDirty = true;
        }

        void PickFilter()
        {
            var options = new List<Option> { new(Ui.Tr("全部事件"), () => FilterDesign()) };
            foreach (int category in designCategories)
                options.Add(new(Ui.Tr(groups[category]), () => FilterDesign(category)));
            foreach (var name in eventMap?.Tokens.Where(t => app.InDesignStream(t) && AlphaClip.IsDesignEvent(t))
                         .Select(t => t.Name).Distinct().Order(StringComparer.Ordinal) ?? Enumerable.Empty<string>())
                options.Add(new(NameOf(name), () => FilterDesign(type: name), name, Tint: EventTint(name)));
            app.ShowPopup(Ui.Tr("筛选事件"), options, new(app.W - 336, NoteTracks.Bottom + 109));
        }

        bool RefreshEventIndex()
        {
            var map = app.chart.Alpha;
            if (shownStream != app.EventStream) manualFirst = -1;
            if (listDirty || listedVersion != app.automationVersion || !ReferenceEquals(eventMap, map) || shownStream != app.EventStream || shownLayers != app.layerRevision)
            {
                listDirty = false;
                listedVersion = app.automationVersion;
                eventMap = map;
                effects = map?.Markers.SelectMany(set => set).Where(t => app.InDesignStream(t) && AlphaClip.IsDesignEvent(t) &&
                    (app.FoldedRun(t) is not { } run || t == run.Anchor) &&
                    (filterType == null || t.Name == filterType) && (filterGroup == 0 || GroupOf(t.Name) == filterGroup)).ToArray() ?? [];
                shownStream = app.EventStream;
                shownLayers = app.layerRevision;
                if (manualFirst >= 0) ScrollList(manualFirst);
                return true;
            }
            return false;
        }

        void ScrollList(int first) => manualFirst = Math.Clamp(first, 0, Math.Max(0, effects.Length - listRows));
        int ListFirst()
        {
            if (manualFirst >= 0) return manualFirst;
            double time = app.Time - .5;
            int first = 0, end = effects.Length;
            while (first < end)
            {
                int mid = first + (end - first) / 2;
                if (effects[mid].Time < time) first = mid + 1;
                else end = mid;
            }
            return Math.Clamp(first - 2, 0, Math.Max(0, effects.Length - listRows));
        }

        void OpenListItem(AlphaToken item)
        {
            if (!app.InDesignStream(item)) return;
            if (!app.ShiftDown) app.Seek(item.Time);
            app.InspectDesign(item, app.ShiftDown);
        }

        string EventTitle(AlphaToken item) => NameOf(item.Name) +
            (app.chart.Alpha?.Streams.Length > 0 ? " · " + app.LayerName(item.Stream) : "");
        string EventDetails(AlphaToken item)
        {
            if (app.FoldedRun(item) is { } run)
            {
                string target = run.Target == "" ? "" : TargetName(run.Target) + " · ";
                string length = Number(Math.Round(run.Duration / 1000, 3)) + " s";
                if (run.IsPair) return target + Ui.Tr("开启 → 关闭") + " · " + length;
                return target + Ui.F($"曲线 · {run.SegmentCount} 段") + " · " +
                    Number(Math.Round(run.Values[0], 3)) + " → " + Number(Math.Round(run.Values[^1], 3)) + " · " + length;
            }
            int star = item.Raw.IndexOf('*');
            return star < 0 ? item.Raw : item.Raw[(star + 1)..^1];
        }
    }
}
