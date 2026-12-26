#if !ANDROID
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using MaiEditor.Collaboration;
namespace MaiEditor;

public partial class Studio
{
    static string RoleLabel(RoomRole role) => role switch
    {
        RoomRole.Host => Ui.Tr("房主"), RoomRole.Editor => Ui.Tr("编辑者"), _ => Ui.Tr("旁观者")
    };

    static string Nickname(string name)
    {
        name = name.Trim();
        if (name.Length is < 1 or > 24 || name.Any(char.IsControl))
            throw new FormatException(Ui.Tr("请填写 1 至 24 个字符的昵称"));
        return name;
    }

    void RequireFreeEditor()
    {
        RequireOffline();
        if (EditingGesture || full) throw new InvalidOperationException(Ui.Tr("请先完成当前操作"));
        if (!stoppingRoom.IsCompleted) throw new InvalidOperationException(Ui.Tr("上个房间正在关闭，请稍等"));
    }

    void JoinDialog()
    {
        if (InRoom) { RoomPanel(); return; }
        RequireFreeEditor();
        var d = Popup(Ui.Tr("加入协作房间"), 842, 545, FontAwesome.Solid.SignInAlt);
        d.Caption(Ui.Tr("填写你在房间中的昵称"), 30, 110, 16, bright, true);
        DialogField invite = null!;
        var name = d.Field(roomName == "谱师" ? Ui.F($"成员{Random.Shared.Next(100, 1000)}") : roomName, 30, 132, 348, () => d.Focus(invite));
        d.Button(Ui.Tr("恢复房主记录"), 435, 132, 175, 44, () => { d.Close(); RecoverRoom(); });
        d.Button(Ui.Tr("清理过期缓存"), 623, 132, 188, 44, () =>
        {
            MediaCache.Clean(roomCache, DateTime.UtcNow.AddHours(-24));
            d.Status.Text = Ui.Tr("已清理超过 24 小时的协作缓存");
        });
        d.Caption(Ui.Tr("一次性邀请"), 30, 213, 16, bright, true);
        bool connecting = false;
        d.InitialFocus = invite = d.Field("", 30, 236, 644, Connect, Ui.Tr("粘贴房主提供的完整邀请，含地址、端口与证书指纹"));
        d.Button(Ui.Tr("粘贴"), 688, 236, 124, 44, () => { if (!connecting) invite.Text = roomClipboard.GetText() ?? ""; });
        var address = d.Caption(Ui.Tr("连接前，请通过可信渠道核对房主和指纹。"), 30, 317, 17, cyan, true);
        address.MaxWidth = 778;
        var fingerprint = d.Caption("", 30, 349, 15, bright);
        d.Caption(Ui.Tr("获批后先同步谱面。音乐、背景和视频会单独询问，离开后恢复本机项目。"), 30, 402, 16);
        d.RefreshPanel = () =>
        {
            try
            {
                var code = RoomInvitation.Parse(invite.Text);
                address.Text = code.Address;
                fingerprint.Text = code.Fingerprint;
            }
            catch (FormatException)
            {
                address.Text = Ui.Tr("连接前，请通过可信渠道核对房主和指纹。");
                fingerprint.Text = "";
            }
        };
        d.Actions(Ui.Tr("申请加入"), Connect);
        void Connect()
        {
            if (connecting) return;
            var code = RoomInvitation.Parse(invite.Text);
            var client = new RoomClient(code, roomName = Nickname(name.Text));
            connecting = true;
            invite.Text = "";
            AwaitRoom(d, client, () =>
            {
                connecting = false;
                d.Focus(invite);
            });
        }
    }

    void HostDialog()
    {
        RequireFreeEditor();
        var d = Popup(Ui.Tr("创建协作房间"), 860, 663, FontAwesome.Solid.Users);
        var ips = new[] { IPAddress.Loopback }.Concat(RoomInvitation.Interfaces()).ToArray();
        int network = 0;
        bool starting = false;
        d.Caption(Ui.Tr("房主昵称"), 30, 113, 17, bright, true);
        var name = d.Field(roomName, 30, 139, 356, () => { });
        d.Caption(Ui.Tr("监听端口"), 638, 113, 17, bright, true);
        var port = d.Field("39210", 638, 139, 192, () => { });
        d.Caption(Ui.Tr("初始角色由邀请决定，加入需房主批准。"), 30, 209, 15);
        d.Caption(Ui.Tr("网卡"), 30, 264, 17, bright, true);
        StudioButton nic = null!;
        string Interface() => network == 0 ? Ui.Tr("仅本机    ·    127.0.0.1") : Ui.F($"局域网    ·    {ips[network]}");
        nic = d.Button(Interface(), 148, 240, 324, 46, () =>
        {
            network = (network + 1) % ips.Length;
            nic.Set(Interface(), 16, 324, false);
        });
        d.Caption(Ui.Tr("点击切换网卡，外部隧道也可指向本机。"), 493, 263, 15);
        d.Caption(Ui.Tr("共享范围"), 30, 325, 17, bright, true);
        var files = new HostFiles(audioFile, imagePath, moviePath, audioFile == "" ? 0 : 1, false, false, Duration);
        SharingOptions(d, 355, files, next => files = next);
        d.Caption(Ui.Tr("房主保留本地恢复记录。仅分享你有权分发的谱面和素材。"), 30, 452, 16, bright);
        d.Caption(Ui.Tr("局域网请选择双方可达的网卡。同机运行 SakuraFrp 时可映射 127.0.0.1 的这个 TCP 端口。"), 30, 490, 15);
        d.Caption(Ui.Tr("分享邀请时可改填映射后的地址。编辑器不会自动配置防火墙或启动隧道。"), 30, 520, 15);
        d.Button(Ui.Tr("加入其他房间"), 30, 588, 168, 44, () => { if (!starting) { d.Close(); JoinDialog(); } });
        d.Status.Y = 558;
        d.Status.MaxWidth = 780;
        d.Actions(Ui.Tr("创建房间"), Start);
        void Start()
        {
            if (starting) return;
            if (!int.TryParse(port.Text, out int number) || number is < 1 or > 65535)
                throw new FormatException(Ui.Tr("请使用 1 到 65535 之间的端口号"));
            roomName = Nickname(name.Text);
            var cancel = new CancellationTokenSource();
            d.Closed += cancel.Cancel;
            starting = true;
            d.Status.Text = Ui.Tr("正在检查谱面和准备共享素材…");
            _ = StartHost(d, doc.Text, files, ips[network], number, cancel.Token, () => starting = false);
        }
    }

    async Task StartHost(EditorDialog d, string source, HostFiles files, IPAddress ip, int port, CancellationToken token, Action retry)
    {
        var log = Path.Combine(roomData, Guid.NewGuid().ToString("N") + ".mjr");
        try
        {
            var server = await Task.Run(async () =>
            {
                var board = new RoomBoard(source, journal: new RoomJournal(log));
                var media = PrepareMedia(files, token);
                try { return await RoomHost.StartAsync(board, media, ip, port, token); }
                catch { media.Dispose(); throw; }
            }, token);
            Scheduler.Add(() =>
            {
                if (token.IsCancellationRequested || !d.Current)
                {
                    _ = server.DisposeAsync();
                    Safe(() => File.Delete(log));
                    return;
                }
                hostFiles = files;
                AwaitRoom(d, server.Local(roomName), retry, server, log);
            });
        }
        catch (Exception ex)
        {
            Scheduler.Add(() =>
            {
                Safe(() => File.Delete(log));
                if (!d.Current) return;
                retry();
                d.Status.Text = ex is FormatException ? ex.Message : Ui.Tr("创建失败，请检查端口冲突、网卡和素材读取权限");
            });
        }
    }
}
#endif
