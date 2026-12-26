#if !ANDROID
using System.Threading;
using System.Threading.Tasks;
using MaiEditor.Collaboration;
namespace MaiEditor;

public partial class Studio
{
    void Receive(ReceivedMedia item, string? path = null, bool auto = false)
    {
        if (item.Work != null || roomClient is not { Online: true } client) return;
        if (path == null && !item.Info.Shared) throw new InvalidOperationException(Ui.Tr("房主未开放此项下载"));
        var stop = item.Work = new CancellationTokenSource();
        var token = stop.Token;
        var asset = item.Info;
        item.Status = path == null ? Ui.Tr("排队下载") : Ui.Tr("正在匹配内容");
        item.Progress = 0;
        _ = Task.Run(async () =>
        {
            string? local = null;
            string status = Ui.Tr("已验证");
            try
            {
                if (path != null)
                {
                    if (!asset.Matches(path)) throw new FormatException(Ui.Tr("文件与房主素材不匹配"));
                    local = path;
                }
                else
                {
                    await downloadQueue.WaitAsync(token);
                    try
                    {
                        local = await client.Download(asset, new MediaCache(roomCache, client.Room),
                            n => Interlocked.Exchange(ref item.Progress, n), token);
                    }
                    finally { downloadQueue.Release(); }
                }
            }
            catch (OperationCanceledException) { status = Ui.Tr("已暂停，可续传"); }
            catch (Exception ex)
            {
                status = auto ? Ui.Tr("请选择本机文件或下载") : ex is FormatException or IOException ? ex.Message : Ui.Tr("同步中断，请重试");
            }
            Scheduler.Add(() =>
            {
                if (item.Work != stop || client != roomClient) return;
                item.Work = null;
                item.Status = stop.IsCancellationRequested ? Ui.Tr("已暂停，可续传") : status;
                if (local == null || token.IsCancellationRequested || item.Info.Id != asset.Id) return;
                item.Local = local;
                item.Enabled = true;
                item.CheckingMusic = false;
                if (asset.Slot != MediaSlot.Music)
                {
                    updateBackdrop = true;
                    SetPreview(asset.Slot == MediaSlot.Video, true);
                }
            });
        });
    }

    void ConfirmSong(RoomClient client, ReceivedMedia song, string file)
    {
        song.CheckingMusic = true;
        var asset = song.Info;
        _ = Task.Run(() =>
        {
            string? problem = null;
            try { client.ConfirmMusic(asset, file); }
            catch (Exception ex) { problem = ex.Message; }
            Scheduler.Add(() =>
            {
                if (client != roomClient || song.Info.Id != asset.Id) return;
                if (problem == null) song.Status = Ui.Tr("正在确认音轨");
                else
                {
                    song.Status = problem;
                    song.CheckingMusic = false;
                    song.Local = null;
                }
            });
        });
    }

    void MediaDialog()
    {
        if (roomHost != null && hostFiles != null) { HostMediaDialog(hostFiles); return; }
        if (roomClient is not { } client) { Msg(Ui.Tr("请先加入协作房间")); return; }
        var d = Popup(Ui.Tr("同步房间素材"), 948, 655, FontAwesome.Solid.Download);
        d.LiveRoom = true;
        d.Caption(Ui.Tr("仅从信任的房主接收素材。按内容校验，本机曲包和同目录的谱面都不会被改写。"), 30, 111, 17, bright);
        var refresh = new List<Action>();
        foreach (var slot in new[] { MediaSlot.Music, MediaSlot.Background, MediaSlot.Video })
        {
            int y = 154 + (int)slot * 122;
            d.Caption(slot switch { MediaSlot.Music => "BGM", MediaSlot.Background => "BG", _ => "PV" }, 30, y + 21, 22, cyan, true);
            var info = d.Caption("", 128, y + 21, 16, bright, true);
            var state = d.Caption("", 128, y + 60, 15);
            state.MaxWidth = 400;
            ((SpriteText)state).Truncate = true;
            ReceivedMedia? current = null;
            var pick = d.Button(Ui.Tr("本机匹配"), 541, y, 173, 42, () =>
            {
                if (current is { } item)
                    Browse(slot switch
                    {
                        MediaSlot.Music => FileModeChoice.Audio,
                        MediaSlot.Video => FileModeChoice.Video,
                        _ => FileModeChoice.Background
                    }, file => Receive(item, file));
            });
            var receive = d.Button(Ui.Tr("下载"), 725, y, 192, 42, () =>
            {
                if (current == null) return;
                if (current.Work != null) { current.Work.Cancel(); return; }
                if (current.Local != null)
                {
                    current.Enabled = !current.Enabled;
                    if (current.Enabled && slot != MediaSlot.Music) SetPreview(slot == MediaSlot.Video, true);
                    updateBackdrop = true;
                }
                else Receive(current);
            }, true);
            refresh.Add(() =>
            {
                current = received.GetValueOrDefault(slot);
                if (current == null)
                {
                    info.Text = slot == MediaSlot.Music ? Ui.Tr("无音频房间，使用虚拟时钟") : Ui.Tr("房主未共享");
                    state.Text = "";
                    pick.Alpha = receive.Alpha = 0;
                    return;
                }
                var file = current.Info;
                var n = Interlocked.Read(ref current.Progress);
                bool work = current.Work != null;
                info.Text = $"{file.Extension}    ·    {file.Bytes / 1048576d:0.##} MiB    ·    {file.OriginalHash[..12]}";
                state.Text = work && n > 0 ? Ui.F($"已校验 {n / 1048576d:0.##} MiB    {n * 100d / file.Bytes:0}%") :
                    !current.Enabled ? Ui.Tr("已停用，文件保留在缓存中") : current.Status;
                pick.Alpha = !work && current.Local == null ? 1 : 0;
                receive.Alpha = current.Local == null ? file.Shared || work ? 1 : 0 : slot == MediaSlot.Music ? 0 : 1;
                receive.Set(work ? Ui.Tr("暂停") : current.Local != null ? current.Enabled ? Ui.Tr("停用") : Ui.Tr("启用") :
                    n > 0 ? Ui.Tr("继续下载") : Ui.Tr("同意下载并载入"), 15, 192, true);
            });
        }
        var readiness = d.Caption("", 30, 518, 16, gold, true);
        d.Caption(Ui.Tr("素材单独缓存，可在加入页清理。BG、PV 可跳过，视频停用时优先显示背景图。"), 30, 554, 15);
        d.Button(Ui.Tr("返回编辑"), 742, 584, 176, 44, d.Close, true);
        d.RefreshPanel = () =>
        {
            foreach (var refreshRow in refresh) refreshRow();
            readiness.Text = !client.Online ? client.Status : client.Self?.Role == RoomRole.Viewer ? Ui.Tr("旁观模式") :
                client.CanWrite ? Ui.Tr("音乐已就绪，允许编辑") : Ui.Tr("等待音乐    ·    请匹配本机音乐，或在获授权后下载");
        };
        d.RefreshPanel();
    }

    void SharingOptions(EditorDialog d, int top, HostFiles files, Action<HostFiles> changed)
    {
        d.Check(files.Music == "" ? Ui.Tr("BGM 未载入") : Ui.Tr("分享 BGM"), 30, top, 235, () => files.MusicMode == 2,
            enabled => changed(files = files with { MusicMode = enabled ? 2 : 1 }), files.Music != "");
        d.Check(files.Background == null ? Ui.Tr("BG 未载入") : Ui.Tr("分享背景"), 308, top, 235, () => files.SendPicture,
            enabled => changed(files = files with { SendPicture = enabled }), files.Background != null);
        d.Check(files.Video == null ? Ui.Tr("PV 未载入") : Ui.Tr("分享视频"), 587, top, 235, () => files.SendVideo,
            enabled => changed(files = files with { SendVideo = enabled }), files.Video != null);
        d.Caption(files.Music == "" ? Ui.Tr("使用虚拟时钟") : Ui.Tr("关闭时须匹配本机音乐"), 30, top + 58, 14);
    }

    void HostMediaDialog(HostFiles files)
    {
        if (roomHost is not { } host) return;
        var d = Popup(Ui.Tr("房间素材与传输"), 860, 551, FontAwesome.Solid.Music);
        d.LiveRoom = true;
        d.Caption(Ui.Tr("点击各项切换是否允许下载。仅匹配模式要求成员自行选择相同的音乐文件。"), 30, 110, 16, bright);
        SharingOptions(d, 147, files, next => files = next);
        d.Caption(Ui.Tr("调整共享文件"), 30, 236, 17, bright, true);
        d.Button(Ui.Tr("替换音乐"), 30, 265, 182, 42, () => { d.Close(); OpenDialog(1); });
        d.Button(Ui.Tr("替换 BG"), 224, 265, 158, 42, () => { d.Close(); OpenDialog(PictureFile); });
        d.Button(Ui.Tr("替换 PV"), 394, 265, 158, 42, () => { d.Close(); OpenDialog(MovieFile); });
        d.Button(Ui.Tr("切换到无音频房间"), 564, 265, 250, 42, () =>
        {
            d.Close();
            HostMediaDialog(files with { Music = "", MusicMode = 0, Length = 0 });
        });
        d.Caption(Ui.Tr("总上传限速   KiB/s"), 30, 359, 16);
        var rateInput = d.Field(host.KilobytesPerSecond.ToString(), 205, 337, 166, () => { });
        bool allow = host.ViewersReceive;
        d.Check(Ui.Tr("允许旁观者下载"), 430, 337, 249, () => allow, enabled => allow = enabled);
        d.Caption(Ui.Tr("更换音乐后，成员需要重新匹配才能编辑。确认后将更新所有人的素材清单。"), 30, 424, 15);
        d.Actions(Ui.Tr("应用更改"), () =>
        {
            if (!int.TryParse(rateInput.Text, out int cap) || cap is < 128 or > 65536)
                throw new FormatException(Ui.Tr("限速范围为 128 到 65536 KiB/s"));
            host.KilobytesPerSecond = cap;
            host.AllowViewers(allow);
            PublishFiles(files, d);
        });
    }
}
#endif
