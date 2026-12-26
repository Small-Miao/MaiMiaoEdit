#if !ANDROID
using MaiEditor.Collaboration;
namespace MaiEditor;

public partial class Studio
{
    bool ReviewReadOnly => InRoom && roomClient?.Self?.Role == RoomRole.Viewer;

    void ShareReviewDialog()
    {
        if (roomClient is not { CanWrite: true } client) throw new InvalidOperationException(Ui.Tr("请先以编辑者身份就绪"));
        var data = AuditSnapshot();
        Confirm(Ui.Tr("把审阅发到房间？"), Ui.F($"所有成员都能查看两份完整谱面、{data.Marks.Length} 条批注和回复。不附带音乐。房间仅临时保留最近 3 份，请另存重要内容。"),
            Ui.Tr("发送到聊天"), () => { }, () => DocumentTask(Ui.Tr("发送审阅"), () =>
            {
                client.ShareReview(data);
                return true;
            }, _ =>
            {
                if (client == roomClient) Msg(Ui.Tr("已提交分享，请在房间聊天查看回执"));
            }), EditorTheme.Collab);
    }

    void RequestReview(ReviewLink link)
    {
        if (roomClient == null || EditingGesture || sentEdit != default) throw new InvalidOperationException(Ui.Tr("请先完成当前操作"));
        roomClient.FetchReview(link);
        Msg(Ui.Tr("正在接收审阅…"));
    }

    // 聊天引用只更新本机的对照基准和讨论，不将快照中的新版写回共享谱面。
    void ReceiveSharedReview(RoomClient client)
    {
        if (!client.Online || modal || settings != null || full || EditingGesture || sentEdit != default ||
            !client.HasReview || client.TakeReview() is not { } item) return;
        var snapshot = item.Data;
        var d = Popup(Ui.Tr("查看房间审阅"), 808, 336, FontAwesome.Solid.CodeBranch);
        bool matched = snapshot.After == doc.Text;
        d.Caption(ReviewCaption(item.Link), 30, 114, 20, cyan, true);
        d.Caption(matched ? Ui.Tr("将原稿和讨论放到当前谱面旁边。房间谱面保持原样。") :
            Ui.Tr("房间谱面已变化。打开后将对照最新版本，讨论仍指向分享时的位置。"), 30, 164, 16, bright);
        d.Caption(ReviewDirty ? Ui.Tr("打开将替换本机尚未保存的审阅。可先取消并保存。") : ReviewReadOnly ?
            Ui.Tr("旁观者可以查看和定位，无法修改、另存或转发。") : Ui.Tr("另存快照可以保留分享时的两版谱面和全部讨论。"), 30, 205, 16, ReviewDirty ? gold : muted);
        if (!ReviewReadOnly)
            d.Button(Ui.Tr("另存快照"), 30, 266, 171, 46, () =>
            {
                d.Close();
                Browse(FileModeChoice.ExportReview, path => Scheduler.Add(() =>
                {
                    if (client != roomClient || ReviewReadOnly || !client.Online) { Msg(Ui.Tr("当前无法另存审阅")); return; }
                    DocumentTask(Ui.Tr("保存房间审阅"), () => ReviewFile.Write(path, snapshot, null, false), _ => Msg(Ui.Tr("已保存分享时的快照")));
                }));
            });
        d.Actions(ReviewDirty ? Ui.Tr("替换并打开") : Ui.Tr("打开对照"), () =>
        {
            if (client != roomClient || !client.Online || EditingGesture || sentEdit != default)
                throw new InvalidOperationException(Ui.Tr("请先恢复房间连接并完成同步"));
            d.Close();
            if (Playing) Toggle();
            chatOpen = false;
            if (doc.Level != snapshot.Level && doc.Get("inote_" + snapshot.Level) != "") Switch(snapshot.Level);
            review = new(snapshot.Before, doc.Text) { SourceLabel = Ui.Tr("房间原稿"), Marks = [.. snapshot.Marks], Changed = !ReviewReadOnly };
            Seek(snapshot.Position);
            EnterReview();
        });
    }
}
#endif
