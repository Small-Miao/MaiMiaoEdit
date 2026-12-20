// 聊天从底部浮出，各页共用输入草稿。只信任结构化的房间物件编号，正文始终按纯文本显示。
#if !ANDROID
using MaiEditor.Collaboration;
using osu.Framework.Input.Events;
using osuTK.Input;
using osu.Framework.Graphics.UserInterface;
namespace MaiEditor;

public partial class Studio
{
    MenuItem roomMenu = null!;
    ChatDrawer? chatDrawer;
    QuietAction chatLauncher = null!;
    ConversationView? dockChat => chatDrawer?.Chat;
    DialogField? chatInput => dockChat?.Input;
    string chatDraft = "";
    bool chatOpen;
    long chatRead, lastMessage;
    int lastUnread = -1;
    const int chatWidth = 147;
    bool ChatVisible => chatOpen && InRoom && !full && session == null && welcome == null;
    bool OverChat => ChatVisible && chatDrawer != null && mouse.Y >= H - chatDrawer.Height + chatDrawer.Y;
    bool ChatTyping => ChatVisible && chatInput?.HasFocus == true;

    void ChatDialog()
    {
        if (roomSheet == null || roomClient == null) { RoomPanel(); return; }
        if (session != null || pending.Active || ObjectDrag || drag != "" || full || modal || welcome != null)
            throw new InvalidOperationException("请先完成当前操作");
        ClosePopup();
        if (chatDrawer == null) stage.Add(chatDrawer = new ChatDrawer(this, roomClient));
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
        if (chatDrawer != null) stage.Remove(chatDrawer, true);
        chatDrawer = null;
        roomMenu.Text.Value = "协作";
    }

    void ShareNote(Note? note, string messageText = "")
    {
        SendNote(note, messageText);
        ChatDialog();
        chatDrawer?.Filter(false);
    }

    void SendNote(Note? note, string messageText)
    {
        if (roomSheet == null || roomClient == null) throw new InvalidOperationException("请先加入协作房间");
        if (note == null) throw new InvalidOperationException("请先选中一个要分享的 Note");
        var id = KeyAtIndex(NoteIndex(note)).Id;
        roomClient.Say(messageText, doc.Level, id);
    }

    static string ReviewCaption(ReviewLink link) => $"审阅  r{link.Revision}  ·  {levels[link.Level]}  ·  {link.Count} 条批注";

    static string LinkCaption(NoteLink link)
    {
        string lane = link.Raw.StartsWith('C') ? "中心" : $"{link.Lane} 轨";
        return $"{levels[link.Level]} · {Stamp(link.Time)} · {lane} · {link.Kind}";
    }

    void OpenNoteLink(NoteLink link)
    {
        if (roomClient?.Current is not { } sheet || roomSheet == null) return;
        if (EditingGesture || modal || sentEdit != default) throw new InvalidOperationException("请先完成当前操作");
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
            selected.Add(target);
            Seek(target.Time);
            Msg($"{levels[link.Level]}   ·   {Stamp(target.Time)}   ·   {target.Kind}  {target.Raw}");
        }
        else
        {
            Seek(link.Time);
            Msg(exists ? "物件已删除或难度已重建，已跳到分享时刻" : "原难度已删除，仅定位分享时刻");
        }
    }

    void UpdateChat(RoomClient client)
    {
        chatDrawer?.Display(ChatVisible);
        chatLauncher.Alpha = !full && session == null && welcome == null ? 1 : 0;
        chatLauncher.Position = new(W - 340 - chatWidth, H - 50);
        var lines = client.Messages;
        int unread = lines.Count(m => m.Serial > chatRead && m.Member != client.Id);
        if (unread != lastUnread)
        {
            lastUnread = unread;
            chatLauncher.Title.Text = unread == 0 ? Caption("聊天", Cmd.Chat) : "聊天   " + unread;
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
