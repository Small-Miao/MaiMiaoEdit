// 只有框架更新线程会换谱、跳转时钟和创建控件。服务和媒体工作在后台线程执行。
#if !ANDROID
using System.Threading;
using System.Threading.Tasks;
using MaiEditor.Collaboration;
using osu.Framework.Allocation;
using osu.Framework.Platform;
namespace MaiEditor;

public partial class Studio
{
    [Resolved] private Clipboard roomClipboard { get; set; } = null!;
    string roomData => Path.Combine(smoke ? Path.GetFullPath("MaiEditor.VisualTests/rooms") : data, "Rooms");
    string roomCache => Path.Combine(smoke ? Path.GetFullPath("MaiEditor.VisualTests/rooms") : data, "RoomCache");
    sealed record LocalProject(Document Source, string Music, string? Picture, string? Video, double Position, int Page, bool Home, bool Compact);
    LocalProject? beforeRoom;
    string? roomPath, roomFileText, roomJournal;
    long roomSaved = -1;
    string roomName = "谱师";
    string? externalAddress;
    double nextRoomTick;
    Guid shownRequest;
    JoinState lastJoin;
    Task stoppingRoom = Task.CompletedTask;

    void AwaitRoom(EditorDialog d, RoomClient candidate, Action retry, RoomHost? host = null, string? journal = null)
    {
        var submit = d.Submit;
        var refresh = d.RefreshPanel;
        d.Submit = null;
        void Cancel()
        {
            stoppingRoom = StopServices(candidate, host);
            if (journal != null && host?.Current.Revision == 0) Safe(() => File.Delete(journal));
        }
        d.Closed += Cancel;
        d.Status.Text = Ui.Tr("正在核对房间身份");
        d.RefreshPanel = () =>
        {
            d.Status.Text = candidate.Status;
            if (candidate.State == JoinState.Ended)
            {
                d.Closed -= Cancel;
                Cancel();
                d.RefreshPanel = () =>
                {
                    if (!stoppingRoom.IsCompleted) return;
                    d.Submit = submit;
                    d.RefreshPanel = refresh;
                    retry();
                };
                return;
            }
            if (!candidate.Online || candidate.Current == null || candidate.Lobby == null) return;
            d.Closed -= Cancel;
            d.Close();
            EnterRoom(candidate, host, journal);
            if (host != null) RoomPanel();
            else if (candidate.Lobby.Media.Length != 0) MediaDialog();
        };
    }

    void EnterRoom(RoomClient client, RoomHost? host = null, string? journal = null)
    {
        if (InRoom || client.Current == null || client.Lobby == null)
            throw new InvalidOperationException(Ui.Tr("尚未取得房间快照"));
        if (Playing) Toggle();
        if (host == null)
        {
            beforeRoom = new(doc, audioFile, imagePath, moviePath, Time, page, welcome != null, compact);
            suspendedReview = review;
            StartDocument(new Document(client.Current.Source), null, 1);
        }
        else
        {
            roomPath = doc.Path;
            roomFileText = doc.SavedText;
            roomSaved = !doc.Dirty && doc.Path != null ? client.Current.Revision : -1;
            if (roomSaved >= 0) host.MarkSaved(roomSaved);
        }
        // 加入房间时先显示可视化工作区。
        if (page == simaiPage) page = 1;
        roomJournal = journal;
        roomHost = host;
        roomClient = client;
        lastJoin = client.State;
        shownMusic = client.Lobby.Music;
        lastPointer = null;
        nextCursor = 0;
        ApplyRoomSheet(client.Current);
        MapRoomNotes();
        UpdateRoomMedia(client, client.Lobby);
        Msg(host == null ? Ui.Tr("已加入房间    ·    从底栏或按 ") + Shortcut(Cmd.Chat) + Ui.Tr(" 展开聊天") : Ui.Tr("房间已创建"));
    }

    void UpdateRoom()
    {
        bool tick = Clock.CurrentTime >= nextRoomTick;
        if (tick)
        {
            nextRoomTick = Clock.CurrentTime + 120;
            if (dialogs.TryPeek(out var open) && open.RefreshPanel is { } refresh) open.Run(refresh);
        }
        if (roomClient is not { } client || client.Lobby is not { } lobby) return;
        ReadNotices(client);
        roomScript?.ExpireLease();
        if (lastJoin != client.State)
        {
            lastJoin = client.State;
            lastPointer = null;
            following = default;
            if (!client.Online && submittedDraft != null) backupDraft = submittedDraft;
            if (client.Online && client.Self?.Ready != true && received.TryGetValue(MediaSlot.Music, out var song))
                song.CheckingMusic = false;
            Msg(client.Status + (client.Online ? "" : Ui.Tr("    ·    当前只读")));
        }
        if (client.Online && !full && !EditingGesture && (!modal || dialogs.Peek().LiveRoom))
        {
            if (sentEdit == default && client.Current is { } next) ApplyRoomSheet(next);
            roomScript?.Tick();
            UpdateRoomMedia(client, lobby);
            FollowMember(lobby);
        }
        // 全屏期间固定演出画面，已在预览前写好的正文仍可送出。
        if (client.Online && full && roomSheet == client.Current) roomScript?.Tick();
        if (client.Online) BroadcastPointer(client);
        UpdateChat(client);
        ReceiveSharedReview(client);
        if (!tick) return;
        var request = roomHost?.Pending.FirstOrDefault();
        if (request != null && request.Id != shownRequest)
        {
            shownRequest = request.Id;
            Msg(request.Name + Ui.Tr(" 正在申请加入，请点「协作」处理"));
        }
        roomBadge = request != null ? Ui.Tr("待审批") : !client.Online ? Ui.Tr("断线") :
            !client.CanWrite ? Ui.Tr("只读") : lobby.Members.Length + Ui.Tr(" 人");
    }

    void SaveRoom(string path)
    {
        if (roomClient is not { Online: true } client || roomSheet is not { } snapshot ||
            client.Busy || sentEdit != default || roomScript?.Dirty == true || snapshot.Revision != client.Current?.Revision)
            throw new InvalidOperationException(Ui.Tr("请等待房间同步完成后再保存"));
        if (client.Self?.Role == RoomRole.Viewer)
            throw new InvalidOperationException(Ui.Tr("旁观者不能导出房间谱面"));
        path = Path.GetFullPath(path);
        if (!path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            throw new FormatException(Ui.Tr("请选择 .txt 谱面文件"));
        if (roomHost == null && File.Exists(path))
            throw new IOException(Ui.Tr("请使用新文件名另存协作副本，避免覆盖本机谱面"));
        if (roomPath != null && string.Equals(path, Path.GetFullPath(roomPath), StringComparison.OrdinalIgnoreCase) &&
            (!File.Exists(path) || File.ReadAllText(path) != roomFileText))
            throw new IOException(Ui.Tr("磁盘中的谱面已被更改，请另存为新文件"));
        var output = new Document(snapshot.Source) { Level = doc.Level };
        output.Save(path, meter);
        if (roomHost != null)
        {
            roomPath = path;
            roomFileText = output.Text;
            roomHost.MarkSaved(roomSaved = snapshot.Revision);
            doc = new Document(snapshot.Source, path) { Level = doc.Level };
            Remember();
        }
        Msg((roomHost == null ? Ui.Tr("已另存副本") : Ui.Tr("房主已保存")) + $"   r{snapshot.Revision}");
    }

    void LeaveRoomDialog(bool exit = false, bool home = false)
    {
        if (!InRoom) { Msg(Ui.Tr("当前没有加入协作房间")); return; }
        bool host = roomHost != null;
        string prompt = host ? Ui.Tr("成员将断开，最新谱面留在本机。未保存的改动会保留恢复记录。") :
            Ui.Tr("将恢复入房前的本机项目。需要副本时，请先另存为。");
        if (exit || EditingGesture || sentEdit != default || roomScript?.Dirty == true)
            prompt = Ui.Tr("未确认的编辑和本机草稿可能丢失。房主的已提交版本有恢复记录。");
        if (ReviewDirty && (!host || exit)) prompt = ReviewReadOnly
            ? Ui.Tr("本机仍有未保存的审阅改动。请联系房主恢复编辑权限，离开将丢失这些改动。")
            : Ui.Tr("尚有未保存的审阅批注，离开前请先保存审阅包。");
        Confirm(host ? Ui.Tr("关闭协作房间？") : Ui.Tr("离开房间？"), prompt, host ? Ui.Tr("关闭房间") : Ui.Tr("离开"), () => { }, () =>
        {
            while (dialogs.TryPeek(out var parent)) parent.Close();
            LeaveRoom(home);
            if (!exit) return;
            if (!host && ReviewDirty)
                Confirm(Ui.Tr("本机审阅尚未保存"), Ui.Tr("已恢复入房前的项目。直接退出将丢失原有的对照或讨论，请取消后先保存审阅包。"), Ui.Tr("仍然退出"), () => { }, ExitAfterRoom);
            else ExitAfterRoom();

            void ExitAfterRoom()
            {
                exitConfirmed = true;
                Safe(Store);
                _ = stoppingRoom.ContinueWith(_ => Scheduler.Add(Exit), TaskScheduler.Default);
            }
        });
    }

    static async Task StopServices(RoomClient client, RoomHost? host)
    {
        // 先同步标记关房，随后读取最终版本，避免最后一项已确认操作遗漏。
        var closing = host?.DisposeAsync().AsTask() ?? Task.CompletedTask;
        try { await client.DisposeAsync(); }
        finally { await closing; }
    }

    void LeaveRoom(bool home = false)
    {
        if (roomClient is not { } client) return;
        if (Playing) Toggle();
        if (session != null) EndSlideEdit(false);
        if (ObjectDrag) ClearObjectDrag();
        CancelDrawing();
        ReleaseReservation();
        ClearRoomChat();
        CloseRoomMedia();
        var host = roomHost;
        stoppingRoom = StopServices(client, host);
        roomHost = null;
        roomScript = null;
        roomClient = null;
        roomSheet = null;
        mappedLevel = null;
        mappedChart = null;
        roomColours.Clear();
        noteIndices.Clear();
        notesById.Clear();
        sentEdit = following = shownRequest = default;
        submittedDraft = backupDraft = externalAddress = null;
        afterSelection = null;
        playOnCommit = false;
        seekAfterCommit = null;
        switchAfterCommit = 0;
        if (host != null)
        {
            var latest = host.Current;
            bool saved = latest.Revision == roomSaved;
            var local = new Document(roomFileText ?? Document.Empty, roomPath) { Level = doc.Level };
            if (!saved) local.Change(latest.Source);
            if (local.Get(local.Key) == "") local.Level = new Document(local.Text).Level;
            doc = local;
            Reload();
            if (saved && roomJournal != null) Safe(() => File.Delete(roomJournal));
            Msg(saved ? Ui.Tr("房间已关闭，谱面已保存") : Ui.Tr("房间已关闭，最新版本已保留在编辑器中"));
        }
        else if (beforeRoom is { } project)
        {
            StartDocument(project.Source, null, project.Page);
            review = suspendedReview;
            suspendedReview = null;
            if (File.Exists(project.Music)) Safe(() => ChangeTrack(project.Music));
            LoadBackgroundFiles(File.Exists(project.Picture) ? project.Picture : null, File.Exists(project.Video) ? project.Video : null);
            Seek(project.Position);
            compact = project.Compact;
            home |= project.Home;
            Msg(Ui.Tr("已离开房间，已恢复本机项目"));
        }
        beforeRoom = null;
        roomPath = roomFileText = roomJournal = null;
        roomSaved = -1;
        if (home) ReturnHome();
    }

    void RecoverRoom()
    {
        RequireOffline();
        var journals = Directory.Exists(roomData) ? new DirectoryInfo(roomData).GetFiles("*.mjr")
            .Where(f => !f.Attributes.HasFlag(FileAttributes.ReparsePoint)).OrderByDescending(f => f.LastWriteTime).ToArray() : [];
        var d = Popup(Ui.Tr("协作恢复记录"), 714, 585, FontAwesome.Solid.History);
        d.Caption(Ui.Tr("以未保存的本地谱面打开。如需继续协作，请重新开房邀请。"), 30, 112, 16);
        int start = 0;
        if (journals.Length == 0) d.Caption(Ui.Tr("暂无恢复记录"), 30, 185, 20, bright);
        var buttons = Enumerable.Range(0, 6).Select(i => d.Button("", 30, 150 + 55 * i, 654, 45, () =>
        {
            var path = journals[start + i].FullName;
            DocumentTask(Ui.Tr("协作恢复"), () => new RoomJournal(path).ReadSource(), source =>
            {
                void OpenRecovered()
                {
                    var next = new Document { Level = new Document(source).Level };
                    next.Change(source);
                    StartDocument(next, null, 1);
                    d.Close();
                }
                if (UnsavedWork) Confirm(Ui.Tr("先放弃本机更改？"), Ui.Tr("请先保存需要保留的内容。"), Ui.Tr("放弃"), () => { }, OpenRecovered);
                else OpenRecovered();
            }, Ui.Tr("正在核对快照与操作记录…"));
        })).ToArray();
        void Page(int n)
        {
            start = Math.Clamp(n, 0, Math.Max(0, journals.Length - 6));
            for (int i = 0; i < buttons.Length; i++)
            {
                buttons[i].Alpha = i + start < journals.Length ? 1 : 0;
                if (buttons[i].Alpha > 0)
                {
                    var record = journals[start + i];
                    buttons[i].Set(Ui.F($"{record.LastWriteTime:yyyy-MM-dd HH:mm:ss}     ·     {record.Length / 1024d:0.#} KiB     ·     恢复为本地谱面"), 16, 654, false);
                }
            }
        }
        d.Button(Ui.Tr("上一页"), 362, 511, 152, 44, () => Page(start - 6));
        d.Button(Ui.Tr("下一页"), 529, 511, 155, 44, () => Page(start + 6));
        Page(0);
    }
}
#endif
