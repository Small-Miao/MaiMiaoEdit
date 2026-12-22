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
    Document? hostedProject;
    string? hostedBaseline;
    Document LocalHostVersion(string source)
    {
        if (hostedProject == null) return new Document(source) { Level = doc.Level };
        if (hostedBaseline != source)
        {
            hostedProject.ApplyStandard(source,hostedBaseline);
            hostedBaseline = source;
        }
        hostedProject.Level = doc.Level;
        return hostedProject;
    }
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
        d.Status.Text = "正在核对房间身份";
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
            throw new InvalidOperationException("尚未取得房间快照");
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
            roomFileText = doc.SavedStandard;
            hostedProject = doc.Project == null ? null : doc;
            hostedBaseline = hostedProject == null ? null : client.Current.Source;
            roomSaved = !doc.Dirty && doc.Path != null ? client.Current.Revision : -1;
            if (roomSaved >= 0) host.MarkSaved(roomSaved);
        }
        // 加入房间时先浏览，主动切到文本模式才申请当前难度独占。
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
        Msg(host == null ? "已加入房间    ·    从底栏或按 " + Shortcut(Cmd.Chat) + " 展开聊天" : "房间已创建");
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
        if (lastJoin != client.State)
        {
            lastJoin = client.State;
            lastPointer = null;
            following = default;
            if (!client.Online && submittedDraft != null) backupDraft = submittedDraft;
            if (client.Online && client.Self?.Ready != true && received.TryGetValue(MediaSlot.Music, out var song))
                song.CheckingMusic = false;
            Msg(client.Status + (client.Online ? "" : "    ·    当前只读"));
        }
        if (client.Online && !full && !EditingGesture && (!modal || dialogs.Peek().LiveRoom))
        {
            if (sentEdit == default && client.Current is { } next) ApplyRoomSheet(next);
            UpdateRoomMedia(client, lobby);
            FollowMember(lobby);
        }
        if (client.Online) BroadcastPointer(client);
        UpdateChat(client);
        ReceiveSharedReview(client);
        if (!tick) return;
        var request = roomHost?.Pending.FirstOrDefault();
        if (request != null && request.Id != shownRequest)
        {
            shownRequest = request.Id;
            Msg(request.Name + " 正在申请加入，请点「协作」处理");
        }
        roomBadge = request != null ? "待审批" : !client.Online ? "断线" :
            !client.CanWrite ? "只读" : lobby.Members.Length + " 人";
    }

    void SaveRoom(string path)
    {
        if (roomClient is not { Online: true } client || roomSheet is not { } snapshot ||
            client.Busy || sentEdit != default || snapshot.Revision != client.Current?.Revision)
            throw new InvalidOperationException("请等待房间同步完成后再保存");
        if (client.Self?.Role == RoomRole.Viewer)
            throw new InvalidOperationException("旁观者不能导出房间谱面");
        path = Path.GetFullPath(path);
        if (!path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            throw new FormatException("请选择 .txt 谱面文件");
        if (roomHost == null && File.Exists(path))
            throw new IOException("请使用新文件名另存协作副本，避免覆盖本机谱面");
        if (roomPath != null && string.Equals(path, Path.GetFullPath(roomPath), StringComparison.OrdinalIgnoreCase) &&
            (!File.Exists(path) || File.ReadAllText(path) != roomFileText))
            throw new IOException("磁盘中的谱面已被更改，请另存为新文件");
        var output = LocalHostVersion(snapshot.Source);
        output.Save(path);
        if (roomHost != null)
        {
            roomPath = path;
            roomFileText = output.SavedStandard;
            roomHost.MarkSaved(roomSaved = snapshot.Revision);
            doc = new Document(snapshot.Source, path) { Level = doc.Level };
            Remember();
        }
        Msg((roomHost == null ? "已另存副本" : "房主已保存") + $"   r{snapshot.Revision}");
    }

    void LeaveRoomDialog(bool exit = false, bool home = false)
    {
        if (!InRoom) { Msg("当前没有加入协作房间"); return; }
        bool host = roomHost != null;
        string prompt = host ? "成员将断开，最新谱面留在本机。未保存的改动会保留恢复记录。" :
            "将恢复入房前的本机项目。需要副本时，请先另存为。";
        if (exit || EditingGesture || sentEdit != default)
            prompt = "未确认的编辑和本机草稿可能丢失。房主的已提交版本有恢复记录。";
        if (ReviewDirty && (!host || exit)) prompt = ReviewReadOnly
            ? "本机仍有未保存的审阅改动。请联系房主恢复编辑权限，离开将丢失这些改动。"
            : "尚有未保存的审阅批注，离开前请先保存审阅包。";
        Confirm(host ? "关闭协作房间？" : "离开房间？", prompt, host ? "关闭房间" : "离开", () => { }, () =>
        {
            while (dialogs.TryPeek(out var parent)) parent.Close();
            LeaveRoom(home);
            if (!exit) return;
            if (!host && ReviewDirty)
                Confirm("本机审阅尚未保存", "已恢复入房前的项目。直接退出将丢失原有的对照或讨论，请取消后先保存审阅包。", "仍然退出", () => { }, ExitAfterRoom);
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
        roomClient = null;
        roomSheet = null;
        mappedLevel = null;
        mappedChart = null;
        roomColours.Clear();
        noteIds.Clear();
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
            bool keepJournal = false;
            if (hostedProject != null)
            {
                try { local = LocalHostVersion(latest.Source); }
                catch (Exception ex) when (ex is FormatException or InvalidDataException or InvalidOperationException or ArithmeticException)
                {
                    // 服务已经关闭。保留房主最后一份可编辑工程和完整房间日志，允许从协作恢复记录取回标准谱。
                    local = hostedProject;
                    keepJournal = true;
                }
            }
            else if (!saved) local.Change(latest.Source);
            if (local.Get(local.Key) == "") local.Level = new Document(local.Text).Level;
            doc = local;
            Reload();
            if (saved && !keepJournal && roomJournal != null) Safe(() => File.Delete(roomJournal));
            Msg(keepJournal ? "无法合回工程，已保留本机原稿。最新标准谱可从协作恢复记录打开" :
                saved ? "房间已关闭，谱面已保存" : "房间已关闭，最新版本已保留在编辑器中");
        }
        else if (beforeRoom is { } project)
        {
            StartDocument(project.Source, null, project.Page);
            review = suspendedReview;
            suspendedReview = null;
            if (File.Exists(project.Music)) Safe(() => ChangeTrack(project.Music));
            if (File.Exists(project.Picture)) Safe(() => Background(project.Picture));
            if (File.Exists(project.Video)) Safe(() => Background(project.Video));
            Seek(project.Position);
            compact = project.Compact;
            home |= project.Home;
            Msg("已离开房间，已恢复本机项目");
        }
        beforeRoom = null;
        hostedProject = null;
        hostedBaseline = null;
        roomPath = roomFileText = roomJournal = null;
        roomSaved = -1;
        if (home) ShowHome(false, true);
    }

    void RecoverRoom()
    {
        RequireOffline();
        var journals = Directory.Exists(roomData) ? new DirectoryInfo(roomData).GetFiles("*.mjr")
            .Where(f => !f.Attributes.HasFlag(FileAttributes.ReparsePoint)).OrderByDescending(f => f.LastWriteTime).ToArray() : [];
        var d = Popup("协作恢复记录", 714, 585, FontAwesome.Solid.History);
        d.Caption("以未保存的本地谱面打开。如需继续协作，请重新开房邀请。", 30, 112, 16);
        int start = 0;
        if (journals.Length == 0) d.Caption("暂无恢复记录", 30, 185, 20, bright);
        var buttons = Enumerable.Range(0, 6).Select(i => d.Button("", 30, 150 + 55 * i, 654, 45, () =>
        {
            var path = journals[start + i].FullName;
            DocumentTask("协作恢复", () => new RoomJournal(path).Read(), sheet =>
            {
                void OpenRecovered()
                {
                    var next = new Document { Level = new Document(sheet.Source).Level };
                    next.Change(sheet.Source);
                    StartDocument(next, null, 1);
                    d.Close();
                }
                if (UnsavedWork) Confirm("先放弃本机更改？", "请先保存需要保留的内容。", "放弃", () => { }, OpenRecovered);
                else OpenRecovered();
            }, "正在核对快照与操作记录…");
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
                    buttons[i].Set($"{record.LastWriteTime:yyyy-MM-dd HH:mm:ss}     ·     {record.Length / 1024d:0.#} KiB     ·     恢复为本地谱面", 16, 654, false);
                }
            }
        }
        d.Button("上一页", 362, 511, 152, 44, () => Page(start - 6));
        d.Button("下一页", 529, 511, 155, 44, () => Page(start + 6));
        Page(0);
    }
}
#endif
