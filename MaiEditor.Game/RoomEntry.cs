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
        RoomRole.Host => "房主", RoomRole.Editor => "编辑者", _ => "旁观者"
    };

    static string Nickname(string name)
    {
        name = name.Trim();
        if (name.Length is < 1 or > 24 || name.Any(char.IsControl))
            throw new FormatException("请填写 1 至 24 个字符的昵称");
        return name;
    }

    void RequireFreeEditor()
    {
        RequireOffline();
        if (EditingGesture || full) throw new InvalidOperationException("请先完成当前操作");
        if (!stoppingRoom.IsCompleted) throw new InvalidOperationException("上个房间正在关闭，请稍等");
    }

    void JoinDialog()
    {
        if (InRoom) { RoomPanel(); return; }
        RequireFreeEditor();
        var d = Popup("加入协作房间", 842, 545, FontAwesome.Solid.SignInAlt);
        d.Caption("填写你在房间中的昵称", 30, 110, 16, bright, true);
        DialogField invite = null!;
        var name = d.Field(roomName == "谱师" ? $"成员{Random.Shared.Next(100, 1000)}" : roomName, 30, 132, 348, () => d.Focus(invite));
        d.Button("恢复房主记录", 435, 132, 175, 44, () => { d.Close(); RecoverRoom(); });
        d.Button("清理过期缓存", 623, 132, 188, 44, () =>
        {
            MediaCache.Clean(roomCache, DateTime.UtcNow.AddHours(-24));
            d.Status.Text = "已清理超过 24 小时的协作缓存";
        });
        d.Caption("一次性邀请", 30, 213, 16, bright, true);
        bool connecting = false;
        d.InitialFocus = invite = d.Field("", 30, 236, 644, Connect, "粘贴房主提供的完整邀请，含地址、端口与证书指纹");
        d.Button("粘贴", 688, 236, 124, 44, () => { if (!connecting) invite.Text = roomClipboard.GetText() ?? ""; });
        var address = d.Caption("连接前，请通过可信渠道核对房主和指纹。", 30, 317, 17, cyan, true);
        address.MaxWidth = 778;
        var fingerprint = d.Caption("", 30, 349, 15, bright);
        d.Caption("获批后先同步谱面。音乐、背景和视频会单独询问，离开后恢复本机项目。", 30, 402, 16);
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
                address.Text = "连接前，请通过可信渠道核对房主和指纹。";
                fingerprint.Text = "";
            }
        };
        d.Actions("申请加入", Connect);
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
        var d = Popup("创建协作房间", 860, 663, FontAwesome.Solid.Users);
        var ips = new[] { IPAddress.Loopback }.Concat(RoomInvitation.Interfaces()).ToArray();
        int network = 0;
        bool starting = false;
        d.Caption("房主昵称", 30, 113, 17, bright, true);
        var name = d.Field(roomName, 30, 139, 356, () => { });
        d.Caption("监听端口", 638, 113, 17, bright, true);
        var port = d.Field("39210", 638, 139, 192, () => { });
        d.Caption("初始角色由邀请决定，加入需房主批准。", 30, 209, 15);
        d.Caption("网卡", 30, 264, 17, bright, true);
        StudioButton nic = null!;
        string Interface() => network == 0 ? "仅本机    ·    127.0.0.1" : $"局域网    ·    {ips[network]}";
        nic = d.Button(Interface(), 148, 240, 324, 46, () =>
        {
            network = (network + 1) % ips.Length;
            nic.Set(Interface(), 16, 324, false);
        });
        d.Caption("点击切换网卡，外部隧道也可指向本机。", 493, 263, 15);
        d.Caption("共享范围", 30, 325, 17, bright, true);
        var files = new HostFiles(audioFile, imagePath, moviePath, audioFile == "" ? 0 : 1, false, false, Duration);
        SharingOptions(d, 355, files, next => files = next);
        d.Caption("房主保留本地恢复记录。仅分享你有权分发的谱面和素材。", 30, 452, 16, bright);
        d.Caption("局域网请选择双方可达的网卡。同机运行 SakuraFrp 时可映射 127.0.0.1 的这个 TCP 端口。", 30, 490, 15);
        d.Caption("分享邀请时可改填映射后的地址。编辑器不会自动配置防火墙或启动隧道。", 30, 520, 15);
        d.Button("加入其他房间", 30, 588, 168, 44, () => { if (!starting) { d.Close(); JoinDialog(); } });
        d.Status.Y = 558;
        d.Status.MaxWidth = 780;
        d.Actions("创建房间", Start);
        void Start()
        {
            if (starting) return;
            if (!int.TryParse(port.Text, out int number) || number is < 1 or > 65535)
                throw new FormatException("请使用 1 到 65535 之间的端口号");
            var player = doc.HasConflict || doc.ProjectWarning != null
                ? throw new InvalidOperationException("请先处理伴随工程冲突") : doc.PlayerText;
            roomName = Nickname(name.Text);
            var cancel = new CancellationTokenSource();
            d.Closed += cancel.Cancel;
            starting = true;
            d.Status.Text = "正在检查谱面和准备共享素材…";
            _ = StartHost(d, player, files, ips[network], number, cancel.Token, () => starting = false);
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
                d.Status.Text = ex is FormatException ? ex.Message : "创建失败，请检查端口冲突、网卡和素材读取权限";
            });
        }
    }
}
#endif
