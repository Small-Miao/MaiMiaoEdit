// 单机使用 Document 的本地事务。协作只把意图交给房主，回执前不改动当前谱面。
#if !ANDROID
using MaiEditor.Collaboration;
#endif
namespace MaiEditor;

public partial class Studio
{
    bool ComposeSurface => page == 1
#if !ANDROID
        || ReviewEditing
#endif
        ;
#if ANDROID || WEB
    bool InRoom => false;
    bool DocumentDirty => doc.Dirty;
#else
    bool InRoom => roomClient != null;
    bool DocumentDirty => InRoom ? roomSheet != null && roomClient!.Lobby?.Saved != roomSheet.Revision : doc.Dirty;
#endif

    bool UnsavedWork => doc.Dirty
#if !ANDROID
        || ReviewDirty
#endif
        ;

    void ClearReview()
    {
#if !ANDROID
        review = null;
#endif
    }

    void RequireOffline()
    {
        if (InRoom) throw new InvalidOperationException("请先从协作菜单离开房间，再切换项目");
    }

    void ApplySource(string source, int switchTo = 0, Chart? parsed = null)
    {
#if !ANDROID && !WEB
        if (InRoom)
        {
            if (roomHost == null) throw new InvalidOperationException("只有房主可以更改项目信息、难度和 Timing");
            if (source != doc.Text)
            {
                SendRoom(EditKind.Project, text: source);
                switchAfterCommit = switchTo;
                return;
            }
        }
        else
#endif
            doc.Change(source);
        if (switchTo > 0) Switch(switchTo);
        else ReloadChart(parsed);
    }

    void UndoEdit(bool redo)
    {
#if !ANDROID && !WEB
        if (InRoom)
        {
            SendRoom(redo ? EditKind.Redo : EditKind.Undo);
            return;
        }
#endif
        doc.Undo(redo);
        Reload();
    }

#if !ANDROID && !WEB
    RoomClient? roomClient;
    RoomHost? roomHost;
    Sheet? roomSheet;
    long shownMusic;
    Guid reservation, sentEdit;
    long[]? afterSelection;
    int switchAfterCommit;
    double? seekAfterCommit;
    string? submittedDraft, backupDraft;
    bool playOnCommit;

    RoomClient Writer()
    {
        if (roomClient is not { CanWrite: true } writer || roomSheet == null)
            throw new InvalidOperationException("当前只读，请检查房间连接、角色和音乐同步状态");
        if (writer.Busy || sentEdit != Guid.Empty)
            throw new InvalidOperationException("上一步正在同步，请稍候");
        if (writer.Lobby?.Music != shownMusic || mediaChanging)
            throw new InvalidOperationException("音乐已变更，请先完成同步");
        if (doc.Text != roomSheet.Source)
            throw new InvalidOperationException("显示版本已更改，请重新同步");
        return writer;
    }

    int NoteIndex(Note note)
    {
        int i = chart.Notes.IndexOf(note);
        return i >= 0 ? i : throw new FormatException("此物件已失效，请重新选择");
    }

    NoteKey KeyAtIndex(int index) => roomSheet!.Map(doc.Level).Keys[index];

    void Reserve(IEnumerable<Note>? notes)
    {
        if (!InRoom || reservation != default) return;
        var writer = Writer();
        var keys = notes?.Select(n => KeyAtIndex(NoteIndex(n))).ToArray() ?? [];
        var busy = Occupant(doc.Level, keys.Select(k => k.Id));
        if (busy != null) throw new InvalidOperationException(busy + " 正在编辑这里");
        var sheet = roomSheet!;
        var id = Guid.NewGuid();
        writer.Acquire(new(id, doc.Level, sheet.Map(doc.Level).Epoch, sheet.Revision, keys));
        reservation = id;
    }

    void ReleaseReservation()
    {
        var id = reservation;
        reservation = default;
        if (id != default) Safe(() => roomClient?.Release(id));
    }

    void SendRoom(EditKind kind, Mutation[]? changes = null, string? text = null, string? draft = null)
    {
        var writer = Writer();
        var sheet = roomSheet!;
        var id = Guid.NewGuid();
        writer.Send(new(id, doc.Level, sheet.Map(doc.Level).Epoch, sheet.Revision, shownMusic, kind, changes, text, reservation));
        sentEdit = id;
        reservation = default;
        submittedDraft = draft;
        switchAfterCommit = 0;
        seekAfterCommit = null;
        playOnCommit = false;
    }

    void RoomNotes(IEnumerable<NoteEdit> edits, double? seek = null, bool sound = false)
    {
        Writer();
        var changes = edits.Select(e =>
        {
            var k = e.Index < 0 ? default : KeyAtIndex(e.Index);
            return new Mutation(k.Id, k.Version, e.Raw, e.Time, e.Duplicate, e.Stream);
        }).ToArray();
        if (changes.Length == 0) return;
        SendRoom(EditKind.Notes, changes, draft: string.Join("/", changes.Where(c => c.Raw.Length > 0).Select(c => c.Raw)));
        seekAfterCommit = seek;
        playOnCommit = sound;
    }

    void ReadNotices(RoomClient client)
    {
        while (client.TakeNotice() is { } notice)
        {
            if (notice.Selection != null)
            {
                if (notice.Operation == sentEdit) afterSelection = notice.Selection;
                continue;
            }
            if (notice.Operation == sentEdit && sentEdit != default)
            {
                if (notice.Failure)
                {
                    if (!string.IsNullOrEmpty(submittedDraft)) backupDraft = submittedDraft;
                    switchAfterCommit = 0;
                    newStreamAt = null;
                    afterSelection = null;
                    seekAfterCommit = null;
                    playOnCommit = false;
                }
                submittedDraft = null;
                sentEdit = default;
            }
            if (!notice.Failure) continue;
            string hint = notice.Text;
            if (notice.Operation == reservation && reservation != default)
            {
                // 保留未获授权的草稿，提交仍携带原占用号，不可降级成无占用写入。
                if (ObjectDrag) ClearObjectDrag();
                hint += "，未写入房间";
            }
            if (dialogs.TryPeek(out var d)) d.Status.Text = hint;
            Msg(hint);
        }
    }

    bool EditingGesture => DrawingExtension || session != null || pending.Active || connection != null || converting != null ||
        drag != "" || splitting || popup != null;

    void ApplyRoomSheet(Sheet next)
    {
        if (roomSheet == next && afterSelection == null) return;
        var prior = roomSheet;
        int current = switchAfterCommit == 0 ? doc.Level : switchAfterCommit;
        var keep = afterSelection?.ToHashSet() ?? (prior != null && current == doc.Level
            ? selected.Select(n => chart.Notes.IndexOf(n)).Where(i => i >= 0).Select(i => prior.Map(current).Keys[i].Id).ToHashSet()
            : []);
        var fresh = new Document(next.Source, roomHost != null ? roomPath : null);
        if (fresh.Get("inote_" + current) != "") fresh.Level = current;
        bool redraw = prior == null || current != doc.Level || fresh.Level != doc.Level ||
            prior.Map(doc.Level).LastEdit != next.Map(doc.Level).LastEdit ||
            fresh.Get("title") != doc.Get("title") || fresh.Get("lv_" + doc.Level) != doc.Get("lv_" + doc.Level);
        roomSheet = next;
        doc = fresh;
        if (redraw)
        {
            timingIndex = -1;
            if (prior == null) streamDifficulty = 0;
            Reload();
            var keys = next.Map(doc.Level).Keys;
            if (keep.Count > 0)
                for (int i = 0; i < keys.Length; i++)
                    if (keep.Contains(keys[i].Id) && IncludesStream(chart.Notes[i].Stream)) selected.Add(chart.Notes[i]);
        }
        if (seekAfterCommit.HasValue) Seek(seekAfterCommit.Value);
        if (playOnCommit && focus is { } note)
        {
            Sound(note.Touch ? "touch" : note.Flags.Contains('b') ? "break" : "judge");
            // 与单机放置一致，触摸区模式完成后应能直接选择下一条 Slide 的起点。
            if (tool == 3 && slideMode == SlideMode.Sensors && note.Slides.Count > 0) selected.Clear();
        }
        afterSelection = null;
        switchAfterCommit = 0;
        seekAfterCommit = null;
        playOnCommit = false;
    }
#endif
}
