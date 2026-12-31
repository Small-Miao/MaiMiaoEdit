// 圆盘使用相对半径，时间轴使用谱面时刻和小数轨道。不会发送桌面坐标或输入框内容。
#if !ANDROID
using MaiEditor.Collaboration;
using Pointer = MaiEditor.Collaboration.Pointer;
#endif
namespace MaiEditor;

public partial class Studio
{
#if ANDROID
    string RoomPickHint(Note _) => "";
#else
    static readonly string[] pointerColours = ["60F3C1", "FF98BA", "88CDFF", "FFCA72", "C8A2FF", "CDE575", "FF9C78", "77E7ED"];
    readonly Dictionary<Guid, int> roomColours = [];
    readonly Dictionary<Note, int> noteIndices = [];
    readonly Dictionary<long, Note> notesById = [];
    Chart? mappedChart;
    LevelMap? mappedLevel;
    bool sharePosition = true, showOthers = true;
    double nextCursor, nextFollow;
    Guid following;
    Pointer? lastPointer;

    string MemberColour(Guid id)
    {
        if (!roomColours.TryGetValue(id, out int index))
        {
            // 成员离开后把颜色优先让给新成员，历史聊天仍可使用原先的颜色。
            var used = roomClient?.Lobby?.Members.Where(m => roomColours.ContainsKey(m.Id))
                .Select(m => roomColours[m.Id]).ToHashSet() ?? [];
            index = Enumerable.Range(0, pointerColours.Length).FirstOrDefault(i => !used.Contains(i));
            roomColours[id] = index;
        }
        return pointerColours[index];
    }

    void MapRoomNotes()
    {
        if (roomSheet == null) return;
        var map = roomSheet.Map(doc.Level);
        if (mappedChart == chart && mappedLevel == map) return;
        mappedChart = chart;
        mappedLevel = map;
        notesById.Clear();
        noteIndices.Clear();
        // 本地草稿的物件顺序可能与已确认版本不同，不按下标套用房间编号。
        if (roomScript?.Preview == chart) return;
        var notes = Edits.Expand(chart.Notes);
        if (map.Keys.Length != notes.Count) return;
        for (int i = 0; i < notes.Count; i++)
        {
            var note = notes[i];
            long id = map.Keys[i].Id;
            noteIndices[note] = i;
            notesById[id] = note;
        }
    }

    long NoteId(Note note) => noteIndices.TryGetValue(note, out int i) ? KeyAtIndex(i).Id : 0;

    string? Occupant(int levelId, IEnumerable<long> keys)
    {
        if (roomClient?.Lobby is not { } lobby) return null;
        var ids = keys.ToHashSet();
        foreach (var held in lobby.Locks)
        {
            if (held.Member == roomClient.Id) continue;
            if (held.Level == 0 || held.Level == levelId &&
                (ids.Count == 0 || held.Targets.Length == 0 || held.Targets.Any(ids.Contains)))
                return lobby.Members.FirstOrDefault(m => m.Id == held.Member)?.Name ?? Ui.Tr("其他成员");
        }
        return null;
    }

    string RoomPickHint(Note note)
    {
        if (!InRoom || roomSheet == null) return "";
        MapRoomNotes();
        return Occupant(doc.Level, Edits.VisualNotes(note).Select(NoteId)) is { } who ? "  ·  " + who + Ui.Tr(" 占用") : "";
    }

    Pointer? LocalPointer()
    {
        if (!sharePosition || OverChat || full || welcome != null || settings != null || modal || !IsActive.Value) return null;
        long key = focus is { } note ? NoteId(note.Slides.Count > 1 ? Edits.VisualNotes(note)[0] : note) : 0;
        var pointer = new Pointer(doc.Level, Time, Selected: key, Playing: Playing);
        if (page == simaiPage && roomScript is { } script && scriptCaretTime is { } at && Math.Abs(at) <= 86400000)
            return pointer with { Surface = CursorSurface.Script, X = at, Y = script.SharedCaret };
        if (mouse.X >= trackGutter && mouse.X < timelineW && mouse.Y >= NoteTracks.Top && mouse.Y < NoteTracks.Bottom)
            return pointer with { Surface = CursorSurface.Timeline, X = Ms(mouse.X), Y = (mouse.Y - NoteTracks.Top) / NoteTracks.LaneHeight };
        bool liveDisc = Reviewing && (!review!.Single || !previewingOld);
        if ((page is 1 or 3 || liveDisc) && R > 1 && mouse.Y >= NoteTracks.Bottom && mouse.Y < H - 50 &&
            (liveDisc ? mouse.X < ReviewLeft : compact && page == 1 || mouse.X >= 240 && mouse.X < W - 360))
        {
            var relative = (mouse - centre) / R;
            if (relative.Length <= 1.16f)
                return pointer with { Surface = CursorSurface.Disc, X = relative.X, Y = relative.Y };
        }
        return pointer;
    }

    Vector2? RemotePoint(Pointer p)
    {
        if (p.Level != doc.Level) return null;
        if (p.Surface is CursorSurface.Timeline or CursorSurface.Script)
        {
            float x = Tx(p.X);
            if (x >= trackGutter && x < timelineW)
                return new Vector2(x, p.Surface == CursorSurface.Script ? NoteTracks.Top + 8 : (float)(NoteTracks.Top + p.Y * NoteTracks.LaneHeight));
        }
        bool liveDisc = Reviewing && (!review!.Single || !previewingOld);
        if (p.Surface == CursorSurface.Disc && (page is 1 or 3 || liveDisc))
        {
            var pos = centre + new Vector2((float)p.X, (float)p.Y) * R;
            if (pos.Y >= NoteTracks.Bottom && pos.Y < H - 50 && (liveDisc ? pos.X < ReviewLeft : compact && page == 1 || pos.X >= 240 && pos.X < W - 360))
                return pos;
        }
        return null;
    }

    void BroadcastPointer(RoomClient client)
    {
        MapRoomNotes();
        if (Clock.CurrentTime < nextCursor) return;
        nextCursor = Clock.CurrentTime + 100;
        var pointer = LocalPointer();
        if (pointer != lastPointer)
        {
            client.Move(pointer);
            lastPointer = pointer;
        }
    }

    void JumpToMember(Guid id, bool follow)
    {
        if (EditingGesture || full) throw new InvalidOperationException(Ui.Tr("请先结束当前编辑或预览"));
        var person = roomClient?.Lobby?.Members.FirstOrDefault(m => m.Id == id);
        if (person?.Cursor is not { } p) throw new InvalidOperationException(Ui.Tr("该成员当前未分享位置"));
        if (doc.Get("inote_" + p.Level) == "") throw new InvalidOperationException(Ui.Tr("该难度已不存在"));
        if (doc.Level != p.Level) Switch(p.Level);
        page = 1;
        Seek(p.Playback);
        MapRoomNotes();
        selected.Clear();
        if (notesById.TryGetValue(p.Selected, out var n))
        {
            if (!IncludesStream(n.Stream)) ChooseStream(n.Stream);
            if (LayerEditable(n.Stream)) selected.Add(n);
        }
        following = follow ? id : default;
        nextFollow = Clock.CurrentTime + 250;
    }

    void FollowMember(Lobby lobby)
    {
        if (following == default || modal || settings != null || full || Clock.CurrentTime < nextFollow) return;
        nextFollow = Clock.CurrentTime + 220;
        var target = lobby.Members.FirstOrDefault(p => p.Id == following);
        if (EditingGesture || target?.Cursor is not { } cursor || doc.Get("inote_" + cursor.Level) == "")
        {
            following = default;
            Msg(Ui.Tr("已停止跟随"));
            return;
        }
        if (cursor.Level != doc.Level) Switch(cursor.Level);
        if (Math.Abs(Time - cursor.Playback) > (cursor.Playing ? 280 : 15))
            Seek(cursor.Playback);
    }

    void DrawRoomPointers()
    {
        if (roomClient is not { Online: true, Lobby: { } lobby } client || roomSheet == null) return;
        MapRoomNotes();
        if (following != default)
            Btn(Ui.Tr("停止跟随"), timelineW - 95, NoteTracks.Bottom + 5, 86, () => following = default, true, 28, gold, 12);
        foreach (var member in lobby.Members)
        {
            if (member.Id == client.Id) continue;
            string tint = MemberColour(member.Id);
            var held = lobby.Locks.FirstOrDefault(l => l.Member == member.Id && (l.Level == 0 || l.Level == doc.Level));
            if (held is { Targets.Length: 0 })
            {
                Box(trackGutter, NoteTracks.Bottom - 2, trackWidth, 2, tint);
                Label(member.Name + Ui.Tr(" 正在编辑 ") + (held.Level == 0 ? Ui.Tr("项目") : "Simai"), playheadX + 14, 51, 12, tint, true);
            }
            if (held != null || showOthers && member.Cursor?.Selected > 0)
            {
                bool Marked(Note note, out bool locked)
                {
                    if (note.Slides.Count < 2) return MarkedId(NoteId(note), out locked);
                    locked = false;
                    bool pointed = false;
                    foreach (var path in Edits.VisualNotes(note))
                    {
                        pointed |= MarkedId(NoteId(path), out locked);
                        if (locked) return true;
                    }
                    return pointed;
                }
                bool MarkedId(long id, out bool locked)
                {
                    locked = held?.Targets.Contains(id) == true;
                    return locked || id != 0 && showOthers && member.Cursor?.Level == doc.Level && member.Cursor.Selected == id;
                }
                bool labelled = false;
                foreach (var (n, x, y, size) in timelineHits)
                    if (Marked(n, out var locked))
                    {
                        Ring(x, y, size * .76f, tint, 32, locked ? 1 : .57f);
                        if (locked && !labelled)
                        {
                            DrawName(new(Math.Clamp(x + 13, 38, timelineW - 124), Math.Clamp(y - 22, 41, NoteTracks.Bottom - 22)), member.Name + Ui.Tr(" · 占用"), tint);
                            labelled = true;
                        }
                    }
                if (page is 1 or 3 || ReviewEditing)
                    foreach (var (pos, n) in markerTargets)
                        if (Marked(n, out var locked)) Ring(pos.X, pos.Y, R * .135f, tint, 12, locked ? .9f : .4f);
            }
            if (!showOthers || member.Cursor is not { } cursor || RemotePoint(cursor) is not { } point) continue;
            DrawPeerCursor(point, tint);
            float right = cursor.Surface is CursorSurface.Timeline or CursorSurface.Script ? timelineW : Reviewing ? ReviewLeft : compact ? W : W - 360;
            float left = point.X + 149 > right ? point.X - 124 : point.X + 25;
            DrawName(new(left, Math.Min(H - 74, point.Y + 14)), member.Name, tint);
        }
    }

    void DrawName(Vector2 origin, string name, string tint)
    {
        int width = Math.Clamp(14 + name.Sum(c => c < 128 ? 8 : 14), 44, 120);
        Box(origin.X, origin.Y, width, 21, ink, .92f, 5);
        Box(origin.X, origin.Y + 4, 3, 13, tint);
        Label(name, origin.X + 7, origin.Y + 10, 12, tint, true, false, width - 10);
    }
#endif
}
