namespace MaiEditor;

public partial class Studio
{
    const int allStreams = -1;
    int streamDifficulty, layerRevision;
    readonly StreamLayers layers = new();
    AlphaToken[] boundLayers = [];
    string layerSource = "";
    bool layerReferences;
    AlphaTimeline? layerScene;
    int composeStream => layers.Solo ?? (layers.Count > 1 ? allStreams : 0);
    readonly Dictionary<int, Chart> localGrids = [];
    Document? streamDocument;
    Chart? streamMap, displayedMap, streamRuler, displayedRuler;
    bool showReferences = true;
    readonly List<Note> referenceNotes = [];
    NoteTracks.Entry[] referenceTracks = [];
    (double Time, bool Focus)? newStreamAt;
    int? copiedLayer, deletedLayer;

    // 图层状态只影响编排与演出视图。校验、保存、审阅和 F5 都使用完整谱面。
    bool LayerSurface => !full && page is 1 or 3;
    int ActiveLayer => layers.Target <= (chart.Alpha?.Streams.Length ?? 0) ? layers.Target : 0;
    // 旧菜单中单流的参照模式在演出页仍然试听全谱。图层栏的可见性在两页一致。
    Chart EditMap => LayerSurface && (page == 1 || !layerReferences) && streamMap != null ? streamMap : chart;
    int EditStream => LayerSurface ? ActiveLayer : 0;
    Chart Ruler => !full && page is 1 or 3 && streamRuler != null ? streamRuler : chart;
    AlphaTimeline? LayerTimeline => LayerSurface && layerScene != null ? layerScene : chart.Alpha;
    bool ShowReferences => page == 1 && !full && layerReferences && showReferences && layers.Solo != null;
    static string StreamCaption(int id) => id switch { allStreams => Ui.Tr("全部"), 0 => Ui.Tr("主谱"), _ => Ui.Tr("叠加流 ") + id };
    bool IncludesStream(int id) => !LayerSurface || layers.Visible(id);
    bool LayerEditable(int id) => !LayerSurface || layers.Editable(id);
    void EnsureLayerWritable(int id)
    {
        if (LayerEditable(id)) return;
        throw new FormatException(Ui.Tr(layers.Locked(id) ? "请先解锁图层" : "请先显示图层"));
    }

    // 全部模式下，既有物件的时长和拖动吸附仍取各自流的 BPM。
    Chart GridFor(Note? note)
    {
        if (note == null || note.Stream == EditStream) return EditMap;
        if (note.Stream == 0) return chart;
        if (!localGrids.TryGetValue(note.Stream, out var grid))
            localGrids[note.Stream] = grid = AlphaEditing.Stream(chart, note.Stream);
        return grid;
    }
    string StreamSuffix => EditStream == 0 ? "" : "   /   " + LayerName(EditStream);

    void FocusStream(int id)
    {
        layers.ShowAll();
        layers.Select(0);
        layerReferences = id >= 0 && layers.Count > 1;
        if (layerReferences) layers.ToggleSolo(id);
        RevealLayer();
    }

    void RestoreStream(Chart next)
    {
        var streams = next.Alpha?.Streams ?? [];
        if (streamDifficulty != doc.Level || streamDocument != doc && !InRoom || streams.Length == 0)
        {
            layers.Reset(streams.Length);
            layerReferences = false;
            layerOffset = 0;
        }
        else
        {
            var created = newStreamAt is { } request ? streams.LastOrDefault(t =>
                Math.Abs(t.Time - request.Time) < .001 && t.Raw == emptyStream) : null;
            int? added = created?.Stream ?? copiedLayer;
            layers.Rebind(boundLayers, streams, added ?? deletedLayer);
            if (added is int id && id < layers.Count)
            {
                if (newStreamAt is { Focus: true }) FocusStream(id);
                else
                {
                    layers.Select(id);
                    layerReferences = false;
                }
            }
            if (layers.Solo == null) layerReferences = false;
            if (boundLayers.Length != streams.Length) RevealLayer();
        }
        newStreamAt = null;
        copiedLayer = deletedLayer = null;
        boundLayers = streams;
        layerSource = body;
        layerNames = streams.Length == 0 || next.Errors.Count > 0 ? [] :
            [LayerText.Name(layerSource, null), .. streams.Select(t => LayerText.Name(layerSource, t))];
        streamDifficulty = doc.Level;
        streamDocument = doc;
    }

    void PrepareStream()
    {
        localGrids.Clear();
        streamStats = null;
        referenceNotes.Clear();
        referenceTracks = [];
        streamMap = !layers.Filtered && ActiveLayer == 0 ? null : AlphaEditing.ForNotes(chart, ActiveLayer, layers.Visible);
        streamRuler = AlphaEditing.Ruler(chart, streamMap ?? chart);
        layerScene = !layerReferences && layers.Filtered ? chart.Alpha?.VisibleScene(layers.Visible) : null;
        if (layerReferences && layers.Solo != null)
        {
            referenceNotes.AddRange(chart.Notes.Where(n => !layers.Visible(n.Stream)));
            referenceTracks = NoteTracks.Layout(referenceNotes);
        }
        designReady = false;
        layerRevision++;
        displayedMap = null;
        SyncStreamSurface();
    }

    IEnumerable<Note> VisualNotes(IEnumerable<Note> notes)
    {
        foreach (var n in notes)
            if (n.Slides.Count <= 1) yield return n;
            else foreach (var branch in Edits.VisualNotes(n)) yield return branch;
    }

    void LayoutTimeline() => trackLayout = NoteTracks.Layout(session == null ? VisualNotes(EditMap.Notes) : EditMap.Notes);

    void SyncStreamSurface()
    {
        var active = EditMap;
        if (displayedRuler != Ruler)
        {
            displayedRuler = Ruler;
            timingChanges = NoteTracks.TimingChanges(Ruler);
        }
        if (ReferenceEquals(displayedMap, active)) return;
        displayedMap = active;
        selected.RemoveWhere(n => !LayerEditable(n.Stream));
        ResetPicks();
        timelineHits.Clear();
        timelineTails.Clear();
        targets.Clear();
        guideStars.Clear();
        LayoutTimeline();
        breaks.Clear();
        for (int i = 1; i < active.Notes.Count; i++)
        {
            double start = active.Notes[i - 1].End, end = active.Notes[i].Time;
            if (end - start >= 2000) breaks.Add((start, end));
        }
        BuildSounds();
    }

    void ChooseStream(int id, bool locate = false)
    {
        if (id < allStreams || id > (chart.Alpha?.Streams.Length ?? 0)) throw new FormatException(Ui.Tr("叠加流已变化，请重新选择"));
        if (session != null || alphaDesk != null) return;
        if (Playing) Toggle();
        ClosePopup();
        if (ObjectDrag) ClearObjectDrag();
        if (pending.Active || converting != null) CancelDrawing();
        selected.Clear();
        activeNode = null;
        drag = "";
        page = 1;
        timingIndex = -1;
        compact = false;
        FocusStream(id);
        PrepareStream();
        var start = id <= 0 ? (double)doc.FirstMilliseconds(doc.Level) : chart.Alpha!.Streams[id - 1].Time;
        if (locate || id > 0 && Time < start) Seek(start);
    }

    const string emptyStream = "@*{8},*@";

    void AddStream() => CreateLayer(true);

    void CreateLayer(bool focus)
    {
        if (Playing) Toggle();
        double when = Snap(Time, chart);
        var text = AlphaEditing.Write(body, chart, when, 0, emptyStream);
        newStreamAt = (when, focus);
        try { Commit(text); }
        catch { newStreamAt = null; throw; }
        Seek(when);
    }

    void Isolate(Note note)
    {
        ChooseStream(note.Stream);
        selected.Add(note);
    }

    string PickLabel(Target target) =>
        (page == 1 && composeStream == allStreams && chart.Alpha?.Streams.Length > 0
            ? LayerName(target.Note.Stream) + "  ·  " : "") +
        target.Label + RoomPickHint(target.Note);

    void StreamControls()
    {
        if (chart.Alpha?.Streams.Length is not > 0)
        {
            Label(AudioCaption == "" ? Ui.Tr("未载入音轨") : AudioCaption, 16, 222, 14, muted, false, false, 106);
            Btn(Ui.Tr("+  叠加流"), 127, 207, 97, () => CreateLayer(false), false, 31, cyan, 15);
            return;
        }
        if (!layerReferences)
        {
            string label = !layers.Filtered && ActiveLayer == 0 ? Ui.F($"全部   ·   {chart.Alpha.Streams.Length} 条叠加流    ›")
                : TargetLabel + "   ›";
            Btn(label, 16, 207, 208, StreamMenu, true, 32, cyan, 16);
            return;
        }
        Btn(LayerName(composeStream) + "   ›", 16, 207, 132, StreamMenu, true, 32, cyan, 16);
        Btn(Ui.Tr("参照"), 155, 207, 69, () => showReferences = !showReferences, showReferences, 32, cyan, 15);
    }

    // 复用真实图形，先绘制无命中的底层，避免参照音符压住当前流或占用轨道行高。
    void DrawStreamReferences(double now)
    {
        if (!ShowReferences || referenceNotes.Count == 0) return;
        int begin = used;
        DrawMapNotes(chart, now, 0, null, referenceNotes);
        for (int i = begin; i < used; i++) pool[i].Alpha *= .18f;
        targets.Clear();
        guideStars.Clear();
    }
}
