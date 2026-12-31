// 聊天在底部抽屉与右侧属性区之间切换，各页共用输入草稿。只信任结构化的房间物件编号，正文始终按纯文本显示。
#if !ANDROID
using MaiEditor.Collaboration;
using osu.Framework.Input.Events;
using osuTK.Input;
namespace MaiEditor;

public partial class Studio
{
    ChatDrawer? chatDrawer;
    Container? chatArea;
    QuietAction chatLauncher = null!;
    ConversationView? dockChat => chatDrawer?.Chat;
    DialogField? chatInput => dockChat?.Input;
    string chatDraft = "";
    bool chatOpen;
    long chatRead, lastMessage;
    int lastUnread = -1;
    bool textHasF8;
    const int chatWidth = 147;
    bool ChatVisible => chatOpen && InRoom && !full && session == null && welcome == null;
    bool CanDockChat => !compact && page is 1 or 3 && extensionShelf == null && alphaDesk == null;
    bool ChatDocked => ChatVisible && CanDockChat && cfg.DockChat;
    bool OverChat => ChatVisible && chatDrawer != null && mouse.X >= W - chatDrawer.Width &&
        mouse.Y >= H - 50 - chatDrawer.Height + chatDrawer.Y && mouse.Y < H - 50;
    void DockChat(bool docked)
    {
        if (docked && !CanDockChat) { Msg(Ui.Tr("在编排或演出页展开侧栏后可以停靠聊天")); return; }
        cfg.DockChat = docked;
        saveAt = Clock.CurrentTime + 500;
        ChatDialog();
    }
    bool ChatTyping => ChatVisible && chatInput?.HasFocus == true;

    void ChatDialog()
    {
        if (roomSheet == null || roomClient == null) { RoomPanel(); return; }
        if (session != null || pending.Active || ObjectDrag || drag != "" || full || modal || welcome != null)
            throw new InvalidOperationException(Ui.Tr("请先完成当前操作"));
        ClosePopup();
        if (chatDrawer == null)
        {
            chatDrawer = new ChatDrawer(this, roomClient);
            // 打开和收起动画均裁在传输栏上方。
            stage.Add(chatArea = new Container { Depth = -40, Masking = true, Size = new(W, H - 50), Child = chatDrawer });
        }
        chatOpen = true;
        chatDrawer.Display(true);
    }
    void ToggleChat()
    {
        if (ChatVisible) CloseChat();
        else ChatDialog();
    }
    void CloseChat()
    {
        chatOpen = false;
        chatDrawer?.Display(false);
    }
    bool HandleChatKey(KeyDownEvent e)
    {
        if (!ChatVisible || modal || settings != null) return false;
        if (ChatDocked && e.Key == Key.Escape && !ChatTyping && (EditingGesture || designDrag != null)) return false;
        if (e.Key != Key.Escape && MatchKey(Chord(e)) != Cmd.Chat) return false;
        if (!e.Repeat) CloseChat();
        return true;
    }
    void ClearRoomChat()
    {
        CloseChat();
        chatRead = lastMessage = 0;
        chatDraft = "";
        lastUnread = -1;
        chatLauncher.Alpha = 0;
        if (chatArea != null) stage.Remove(chatArea, true);
        chatArea = null;
        chatDrawer = null;
        roomBadge = Ui.Tr("本机");
    }

    void ShareNote(Note? note, string messageText = "")
    {
        SendNote(note, messageText);
        ChatDialog();
        chatDrawer?.Filter(false);
    }

    void SendNote(Note? note, string messageText)
    {
        if (roomSheet == null || roomClient == null) throw new InvalidOperationException(Ui.Tr("请先加入协作房间"));
        if (note == null) throw new InvalidOperationException(Ui.Tr("请先选中一个要分享的 Note"));
        var id = KeyAtIndex(NoteIndex(Edits.VisualNotes(note)[0])).Id;
        roomClient.Say(messageText, doc.Level, id);
    }

    static string ReviewCaption(ReviewLink link) => Ui.F($"审阅  r{link.Revision}  ·  {levels[link.Level]}  ·  {link.Count} 条批注");

    static string LinkCaption(NoteLink link, bool switchLevel = false)
    {
        string lane = link.Raw.StartsWith('C') ? Ui.Tr("中心") : Ui.F($"{link.Lane} 轨");
        string target = switchLevel ? Ui.F($"切至 {levels[link.Level]}  ›") : levels[link.Level] + " ·";
        return $"{target} {Stamp(link.Time)} · {lane} · {Ui.Tr(link.Kind)}";
    }

    void OpenNoteLink(NoteLink link)
    {
        if (roomClient?.Current is not { } sheet || roomSheet == null) return;
        if (EditingGesture || modal || sentEdit != default) throw new InvalidOperationException(Ui.Tr("请先完成当前操作"));
        following = default;
        if (Playing) Toggle();
        ApplyRoomSheet(sheet);
        bool exists = doc.Get("inote_" + link.Level) != "";
        if (exists && doc.Level != link.Level) Switch(link.Level);
        if (Reviewing) review!.Old = false;
        else page = 1;
        tool = 0;
        ResetPicks();
        selected.Clear();
        MapRoomNotes();
        if (exists && notesById.TryGetValue(link.Id, out var target))
        {
            if (page == 1 && !IncludesStream(target.Stream)) ChooseStream(target.Stream);
            if (LayerEditable(target.Stream)) selected.Add(target);
            Seek(target.Time);
            Msg($"{levels[link.Level]}   ·   {Stamp(target.Time)}   ·   {Ui.Tr(target.Kind)}  {target.Raw}");
        }
        else
        {
            Seek(link.Time);
            Msg(exists ? Ui.Tr("物件已删除或难度已重建，已跳到分享时刻") : Ui.Tr("原难度已删除，仅定位分享时刻"));
        }
    }

    void UpdateChat(RoomClient client)
    {
        if (chatArea != null) chatArea.Size = new(W, H - 50);
        chatDrawer?.Display(ChatVisible);
        chatLauncher.Alpha = !full && session == null && welcome == null ? 1 : 0;
        chatLauncher.Position = new(W - 340 - chatWidth, H - 50);
        var lines = client.Messages;
        int unread = lines.Count(m => m.Serial > chatRead && m.Member != client.Id);
        bool inText = simaiPane?.InitialFocus?.HasFocus == true && Shortcut(Cmd.Chat) == "F8";
        if (unread != lastUnread || inText != textHasF8)
        {
            textHasF8 = inText;
            lastUnread = unread;
            chatLauncher.Title.Text = unread > 0 ? Ui.Tr("聊天   ") + unread : inText ? Ui.Tr("房间聊天") : Caption(Ui.Tr("聊天"), Cmd.Chat);
            chatLauncher.Active = unread > 0;
        }
        int count = lines.Count;
        if (count == 0 || lines[^1].Serial == lastMessage) return;
        var latest = lines[^1];
        if (latest.Member != client.Id && !ChatVisible && !full && !modal)
            chatLauncher.FlashColour(Col(roomPink), 420);
        lastMessage = latest.Serial;
    }
}
#endif
