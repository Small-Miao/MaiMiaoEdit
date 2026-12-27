namespace MaiEditor;

public partial class Studio
{
    const int allStreams = -1;
    int composeStream, streamDifficulty;
    readonly Dictionary<int, Chart> localGrids = [];
    Document? streamDocument;
    Chart? streamMap, displayedMap, streamRuler, displayedRuler;
    bool showReferences = true;
    readonly List<Note> referenceNotes = [];
    NoteTracks.Entry[] referenceTracks = [];
    double? newStreamAt;

    // 完整谱面始终用于保存、Design、审阅和 F5。只有 Compose 的工具和试听使用当前流。
    Chart EditMap => page == 1 && !full && streamMap != null ? streamMap : chart;
    Chart Ruler => !full && page is 1 or 3 && streamRuler != null ? streamRuler : chart;
    int EditStream => ReferenceEquals(EditMap, chart) || composeStream > (chart.Alpha?.Streams.Length ?? 0) ? 0 : composeStream;
    bool ShowReferences => showReferences && !ReferenceEquals(EditMap, chart);
    static string StreamCaption(int id) => id switch { allStreams => Ui.Tr("全部"), 0 => Ui.Tr("主谱"), _ => Ui.Tr("叠加流 ") + id };
    bool IncludesStream(int id) => EditMap == chart || id == EditStream;

    // 全部模式下，既有物件的时长和拖动吸附仍取各自流的 BPM。
    Chart GridFor(Note? note)
    {
        if (note == null || note.Stream == EditStream) return EditMap;
        if (note.Stream == 0) return chart;
        if (!localGrids.TryGetValue(note.Stream, out var grid))
            localGrids[note.Stream] = grid = AlphaEditing.Stream(chart, note.Stream);
        return grid;
    }
    string StreamSuffix => EditStream == 0 ? "" : "   /   " + StreamCaption(EditStream);

    void RestoreStream(Chart next)
    {
        var streams = next.Alpha?.Streams ?? [];
        if (streamDifficulty != doc.Level || streamDocument != doc && !InRoom)
        {
            composeStream = streams.Length > 0 ? allStreams : 0;
            newStreamAt = null;
        }
        else if (composeStream > 0 && chart.Alpha?.Streams is { } prior && composeStream <= prior.Length)
        {
            // 流号按源码顺序分配。整体插入、删除或移动标记后，不能把同一序号直接套到相邻流。
            var old = prior[composeStream - 1];
            if (prior.Length != streams.Length || old.Time != streams[composeStream - 1].Time)
            {
                var matches = streams.Where(t => t.Raw == old.Raw).ToArray();
                composeStream = matches.Length == 1 ? matches[0].Stream : 0;
            }
        }
        if (newStreamAt is { } time && streams.LastOrDefault(t =>
            Math.Abs(t.Time - time) < .001 && t.Raw == emptyStream) is { } created)
        {
            composeStream = created.Stream;
            newStreamAt = null;
        }
        if (streams.Length == 0 || composeStream > streams.Length) composeStream = 0;
        streamDifficulty = doc.Level;
        streamDocument = doc;
    }

    void PrepareStream()
    {
        localGrids.Clear();
        referenceNotes.Clear();
        referenceTracks = [];
        var map = composeStream == allStreams ? chart :
            AlphaEditing.ForNotes(chart, composeStream <= (chart.Alpha?.Streams.Length ?? 0) ? composeStream : 0);
        streamMap = ReferenceEquals(chart, map) ? null : map;
        streamRuler = AlphaEditing.Ruler(chart, map);
        if (streamMap != null)
        {
            referenceNotes.AddRange(chart.Notes.Where(n => n.Stream != composeStream));
            referenceTracks = NoteTracks.Layout(referenceNotes);
        }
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
        if (active != chart) selected.RemoveWhere(n => n.Stream != composeStream);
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
        composeStream = id;
        PrepareStream();
        var start = id <= 0 ? (double)doc.FirstMilliseconds(doc.Level) : chart.Alpha!.Streams[id - 1].Time;
        if (locate || id > 0 && Time < start) Seek(start);
    }

    const string emptyStream = "@*{8},*@";

    void AddStream()
    {
        if (Playing) Toggle();
        double when = Snap(Time, chart);
        var text = AlphaEditing.Write(body, chart, when, 0, emptyStream);
        newStreamAt = when;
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
            ? (target.Note.Stream == 0 ? Ui.Tr("主谱") : "#" + target.Note.Stream) + "  ·  " : "") +
        target.Label + RoomPickHint(target.Note);

    void StreamControls()
    {
        if (chart.Alpha?.Streams.Length is not > 0)
        {
            Label(AudioCaption == "" ? Ui.Tr("未载入音轨") : AudioCaption, 16, 222, 14, muted, false, false, 106);
            Btn(Ui.Tr("+  叠加流"), 127, 207, 97, AddStream, false, 31, cyan, 15);
            return;
        }
        if (composeStream == allStreams)
        {
            Btn(Ui.F($"全部   ·   {chart.Alpha.Streams.Length} 条叠加流    ›"), 16, 207, 208, StreamMenu, true, 32, cyan, 16);
            return;
        }
        Btn(StreamCaption(composeStream) + "   ›", 16, 207, 132, StreamMenu, true, 32, cyan, 16);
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
