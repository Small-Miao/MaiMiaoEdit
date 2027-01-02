#if !ANDROID
using MaiEditor.Collaboration;

namespace MaiEditor;

public partial class Studio
{
    RoomScriptDraft? roomScript;

    // 所有回执、远端文本和本地缓冲区都在窗口线程交汇。每次只发送一份解析成功的快照。
    sealed class RoomScriptDraft(Studio app, SimaiBuffer buffer, Action reset, Action refresh)
    {
        public readonly int Level = app.doc.Level;
        readonly RoomClient client = app.roomClient!;
        Chart confirmed = app.chart;
        string basis = app.body.ReplaceLineEndings("\n");
        long epoch = app.roomSheet!.Map(app.doc.Level).Epoch;
        long lastEdit = app.roomSheet!.Map(app.doc.Level).LastEdit;
        double due;
        string? outgoing;
        Guid operation;
        bool rejected, invalid, awaitingParse, checkedTargets;
        Guid lease;
        double releaseAt;
        public bool Conflict { get; private set; }
        public Chart? Preview { get; private set; }
        public bool Dirty => !buffer.Text.AsSpan().TrimEnd().SequenceEqual(basis);
        public bool CanUndoRoom => !Dirty && outgoing == null && !Conflict;
        public int SharedCaret => ScriptChanges.Track(buffer.Text, basis, buffer.Caret);
        public IEnumerable<(int Offset, string Colour)> PeerCarets()
        {
            if (!app.showOthers || !client.Online || Conflict || client.Lobby is not { } lobby) yield break;
            foreach (var peer in lobby.Members)
                if (peer.Id != client.Id && peer.Cursor is { Surface: CursorSurface.Script } p &&
                    p.Level == Level && p.Y <= basis.Length)
                    yield return (ScriptChanges.Track(basis, buffer.Text, (int)p.Y), app.MemberColour(peer.Id));
        }
        public string State => Conflict ? Ui.Tr("冲突 · 已保留草稿") :
            !client.CanWrite ? Ui.Tr("只读 · 仅本地") :
            outgoing != null ? Ui.Tr("同步中") :
            invalid ? Ui.Tr("待修复") :
            rejected ? Ui.Tr("同步被拒绝 · 可重试") :
            Dirty ? Ui.Tr("待同步") : Ui.Tr("已同步");

        public void Changed()
        {
            Release();
            awaitingParse = true;
            rejected = false;
            due = app.Clock.CurrentTime + 350;
        }

        public void Release()
        {
            if (lease != default && app.reservation == lease) app.ReleaseReservation();
            lease = default;
            checkedTargets = false;
        }

        public void ExpireLease()
        {
            if (lease != default && (!client.Online || app.Clock.CurrentTime >= releaseAt))
                Release();
        }

        public void Parsed(Chart parsed)
        {
            awaitingParse = false;
            invalid = parsed.Errors.Count != 0;
            if (invalid || app.roomClient != client || app.doc.Level != Level) return;
            if (Dirty)
            {
                Preview = parsed;
                app.UseChart(parsed);
            }
            else Restore();
        }

        void Restore()
        {
            if (Preview == app.chart && app.roomClient == client && app.doc.Level == Level)
                app.UseChart(confirmed);
            Preview = null;
        }

        public void Complete(Guid id, bool failed)
        {
            if (failed && id == lease)
            {
                Release();
                rejected = true;
                refresh();
                return;
            }
            if (outgoing == null || operation != id) return;
            // 回执只确认发出时的文字。等待期间键入的内容仍在 buffer 中。
            if (!failed) basis = outgoing;
            rejected = failed;
            outgoing = null;
            refresh();
        }

        void Replace(string text)
        {
            int caret = ScriptChanges.Track(buffer.Text, text, buffer.Caret);
            int anchor = ScriptChanges.Track(buffer.Text, text, buffer.Anchor);
            buffer.Reset(text, anchor);
            buffer.Move(caret, true);
            reset();
        }

        void Receive(LevelMap map)
        {
            Release();
            string latest = app.body.ReplaceLineEndings("\n");
            confirmed = app.chart;
            bool stale = map.Epoch != epoch && basis != latest && Dirty;
            lastEdit = map.LastEdit;
            epoch = map.Epoch;
            if (Conflict)
            {
                if (Preview != null) app.UseChart(Preview);
                return;
            }
            if (stale || !ScriptChanges.TryMerge(basis, buffer.Text, latest, out var merged))
            {
                Conflict = true;
                app.backupDraft = buffer.Text;
                app.Msg(Ui.Tr("同一处已被修改，自动同步暂停。取最新会将本地草稿备份到房间设置。"));
                if (Preview != null) app.UseChart(Preview);
                refresh();
                return;
            }
            basis = latest;
            rejected = false;
            Replace(merged);
        }

        public void Tick(bool immediate = false)
        {
            if (app.roomClient != client || app.doc.Level != Level || app.roomSheet is not { } sheet ||
                outgoing != null || app.sentEdit != default || client.Busy) return;
            var map = sheet.Map(Level);
            if (map.LastEdit != lastEdit) Receive(map);
            if (Conflict || invalid || awaitingParse || !Dirty || !client.CanWrite ||
                !immediate && (rejected || app.Clock.CurrentTime < due - 230) ||
                client.Current?.Revision != sheet.Revision || app.shownMusic != client.Lobby?.Music || app.mediaChanging) return;
            try
            {
                if (!immediate && !checkedTargets && Preview != null && app.Clock.CurrentTime < due)
                {
                    checkedTargets = true;
                    var keys = ScriptChanges.Targets(confirmed, Preview, map);
                    if (keys.Length > 0)
                    {
                        var id = Guid.NewGuid();
                        client.Acquire(new(id, Level, map.Epoch, sheet.Revision, keys));
                        lease = app.reservation = id;
                        releaseAt = app.Clock.CurrentTime + 1800;
                    }
                }
                if (!immediate && app.Clock.CurrentTime < due) return;
                if (lease != default && !client.HasLease(lease) && !immediate) return;
                string value = buffer.Text.TrimEnd();
                if (value.Length == 0) return;
                var text = value.ReplaceLineEndings(app.doc.Text.Contains("\r\n") ? "\r\n" : "\n");
                app.SendRoom(EditKind.Script, draft: text, script: ScriptChanges.Between(app.body, text));
                lease = default;
                outgoing = value;
                operation = app.sentEdit;
                refresh();
            }
            catch (InvalidOperationException e)
            {
                Release();
                rejected = true;
                app.backupDraft = buffer.Text;
                app.Msg(e.Message);
                refresh();
            }
        }

        public void Synchronize()
        {
            if (!Conflict) { Tick(true); return; }
            app.backupDraft = buffer.Text;
            Conflict = rejected = false;
            basis = app.body.ReplaceLineEndings("\n");
            Replace(basis);
            app.Msg(Ui.Tr("已载入最新正文，可在房间设置复制未提交的草稿"));
        }

        public void Close()
        {
            if (app.roomScript != this) return;
            Tick(true);
            Release();
            if (Conflict || Dirty && buffer.Text.TrimEnd() != outgoing)
            {
                app.backupDraft = buffer.Text;
                app.Msg(Ui.Tr("未同步的正文已保留，可在房间设置复制草稿"));
            }
            Restore();
            app.roomScript = null;
        }
    }
}
#endif
