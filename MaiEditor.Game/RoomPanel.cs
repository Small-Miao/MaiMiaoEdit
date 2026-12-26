// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// 参考 MultiplayerMatchSubScreen 与 ParticipantPanel 的成员卡、聊天分栏和房主标识，许可见 OSU-LICENCE.txt。
#if !ANDROID
using MaiEditor.Collaboration;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.Containers;
using osu.Framework.Graphics.Colour;
namespace MaiEditor;

public partial class Studio
{
    void InviteDialog()
    {
        if (roomHost is not { } host) return;
        var d = Popup(Ui.Tr("邀请成员"), 864, 515, FontAwesome.Solid.UserPlus);
        d.LiveRoom = true;
        d.Caption(Ui.Tr("成员连接地址"), 30, 112, 17, bright, true);
        var address = d.Field(externalAddress ?? host.Address, 30, 135, 590, () => { }, Ui.Tr("域名或 IP:端口"));
        d.Button(Ui.Tr("还原监听地址"), 632, 135, 202, 44, () => address.Text = host.Address);
        d.Caption(Ui.Tr("使用自建 TCP 映射时，填写映射服务分配的外部地址与端口。"), 30, 213, 16);
        d.Caption(Ui.Tr("请与成员核对 SHA-256 指纹"), 30, 266, 17, bright, true);
        d.Caption(host.Fingerprint, 30, 299, 15, cyan);
        d.Caption(Ui.Tr("每份邀请只能使用一次，10 分钟内有效。只发给你信任的成员。"), 30, 351, 16);
        void Copy(RoomRole role)
        {
            externalAddress = RoomInvitation.CheckAddress(address.Text);
            roomClipboard.SetText(host.Invite(role, externalAddress).CopyText());
            d.Status.Text = RoleLabel(role) + Ui.Tr("邀请已复制到剪贴板");
        }
        d.Button(Ui.Tr("撤销待用邀请"), 31, 384, 188, 46, () => { host.CancelInvites(); d.Status.Text = Ui.Tr("已撤销邀请及待审批申请"); });
        d.Button(Ui.Tr("复制旁观邀请"), 411, 384, 196, 46, () => Copy(RoomRole.Viewer));
        d.Button(Ui.Tr("复制编辑邀请"), 620, 384, 214, 46, () => Copy(RoomRole.Editor), true);
    }

    const string roomInk = ink, roomHeader = panel, roomSubtle = muted, roomPink = EditorTheme.Collab;
    const int lobbyWidth = 1222, lobbyHeight = 826;
    ConversationView? meetingChat;

    void RoomPanel()
    {
        if (roomClient is not { } client || client.Lobby == null) { HostDialog(); return; }
        CloseChat();
        var host = roomHost;
        var d = Popup(null, lobbyWidth, lobbyHeight);
        d.LiveRoom = true;
        var card = d.Card;
        card.Add(Block(0, 0, lobbyWidth, lobbyHeight, roomInk));
        card.Add(Block(0, 0, lobbyWidth, 99, roomHeader));
        card.Add(Block(0, 722, lobbyWidth, 104, panel));
        card.Add(Glyph(FontAwesome.Solid.Users, 51, 49, 36, roomPink));
        d.Caption(title, 94, 33, 26, bright, true).MaxWidth = 506;
        var summary = d.Caption("", 95, 68, 16, roomSubtle);
        summary.MaxWidth = 535;
        ((SpriteText)summary).Truncate = true;
        void ActionAt(string text, int x, int width, IconUsage symbol, Action action, string colour = bright)
            => card.Add(new QuietAction(text, x, 25, width, 48, () => d.Run(action), symbol, colour));
        ActionAt(Ui.Tr("素材"), 683, 113, FontAwesome.Solid.Music, MediaDialog);
        ActionAt(Ui.Tr("房间设置"), 803, 148, FontAwesome.Solid.Cog, RoomOptions);
        if (host != null)
            ActionAt(Ui.Tr("邀请成员"), 956, 157, FontAwesome.Solid.UserPlus, InviteDialog, roomPink);
        else ActionAt(Ui.Tr("加入信息"), 956, 157, FontAwesome.Solid.InfoCircle, RoomInfo);
        card.Add(new QuietAction("", 1146, 25, 50, 48, d.Close, FontAwesome.Solid.Times, roomSubtle));

        var count = d.Caption("", 37, 151, 20, bright, true);
        var request = d.Caption("", 197, 151, 15, gold, true);
        request.MaxWidth = 204;
        ((SpriteText)request).Truncate = true;
        JoinRequest? current = null;
        void Decide(bool allow)
        {
            if (current != null)
            {
                host?.Approve(current.Id, allow);
                Msg(allow ? Ui.F($"已同意 {current.Name} 加入") : Ui.F($"已拒绝 {current.Name} 的申请"));
            }
            current = null;
        }
        var accept = d.Button(Ui.Tr("同意"), 408, 132, 86, 39, () => Decide(true), true, cyan);
        var deny = new QuietAction(Ui.Tr("拒绝"), 500, 132, 78, 39, () => Decide(false), colour: roomSubtle, centred: true);
        card.Add(deny);
        var ready = d.Caption("", 204, 151, 15, roomSubtle);

        // 每张成员卡绑定唯一成员编号。房间重排或用户下线时不复用上一位成员的操作对象。
        var cards = new Dictionary<Guid, MemberRow>();
        var members = new OsuScrollContainer { Position = new(28, 187), Size = new(563, 506), Masking = true };
        card.Add(members);
        card.Add(meetingChat = new ConversationView(this, client, 597, 570, d) { Position = new(599, 123) });
        d.Closed += () => meetingChat = null;
        var address = d.Caption(host?.Address ?? client.Address, 36, 764, 17, bright, true);
        address.MaxWidth = 370;
        ((SpriteText)address).Truncate = true;
        var saved = d.Caption("", 36, 795, 14, roomSubtle);
        card.ChangeChildDepth(d.Status, -1);
        d.Status.X = 417;
        d.Status.Y = 798;
        d.Status.MaxWidth = 300;
        var copy = new QuietAction(Ui.Tr("保存副本"), 465, 747, 154, 47, () => d.Run(() => SaveDialog(true)),
            FontAwesome.Solid.Save, roomSubtle);
        card.Add(copy);
        if (host != null)
            card.Add(new QuietAction(Ui.Tr("保存谱面"), 639, 747, 147, 47, () => d.Run(() => SaveDialog(false)), FontAwesome.Solid.Save));
        card.Add(new QuietAction(host == null ? Ui.Tr("离开房间") : Ui.Tr("关闭房间"), 805, 747, 153, 47,
            () => d.Run(() => LeaveRoomDialog()), FontAwesome.Solid.SignOutAlt, EditorTheme.Danger));
        d.Button(Ui.Tr("返回编辑"), 975, 743, 219, 54, d.Close, true, cyan);
        d.RefreshPanel = () =>
        {
            if (roomClient != client || client.Lobby == null) { d.Close(); return; }
            var lobby = client.Lobby;
            copy.Alpha = client.Online && client.Self?.Role != RoomRole.Viewer ? 1 : 0;
            var outstanding = host?.Pending ?? [];
            current = outstanding.FirstOrDefault();
            request.Text = current == null ? "" : Ui.F($"{current.Name} · {RoleLabel(current.Role)}申请");
            accept.Alpha = deny.Alpha = current == null ? 0 : 1;
            ready.Text = current != null ? "" : Ui.F($"{lobby.Members.Count(p => p.Ready)} 人已就绪");
            count.Text = Ui.F($"成员    {lobby.Members.Length} / 8");
            summary.Text = Ui.F($"多人编谱    /    {RoleLabel(client.Self?.Role ?? RoomRole.Viewer)}    ·    {client.Status}    ·    r{roomSheet?.Revision}");
            saved.Text = lobby.Saved >= 0 ? Ui.F($"房主已保存 r{lobby.Saved}") : Ui.Tr("房主尚未保存");
            var people = host?.People ?? lobby.Members;
            foreach (var id in cards.Keys.Where(id => people.All(p => p.Id != id)).ToArray())
            {
                members.Remove(cards[id], true);
                cards.Remove(id);
            }
            int index = 0;
            foreach (var person in people.OrderByDescending(p => p.Role == RoomRole.Host))
            {
                if (!cards.TryGetValue(person.Id, out var row))
                {
                    cards[person.Id] = row = new MemberRow(this, person, d);
                    members.Add(row);
                }
                row.Y = index++ * 63;
                row.Refresh(person, lobby);
            }
        };
        d.RefreshPanel();
    }

    sealed partial class MemberRow : OsuClickableContainer
    {
        readonly Studio app;
        readonly OsuSpriteText name, role, where;
        readonly osu.Framework.Graphics.Shapes.Circle ready;
        readonly osu.Framework.Graphics.Shapes.Box light;
        readonly SpriteIcon crown;
        public MemberRow(Studio owner, Participant person, EditorDialog panel)
        {
            app = owner;
            Size = new(548, 56);
            CornerRadius = 6;
            Masking = true;
            string tint = app.MemberColour(person.Id);
            Add(Block(0, 0, 548, 56, EditorTheme.Button));
            Add(light = Block(0, 0, 548, 56, bright, .22f));
            light.Colour = ColourInfo.GradientHorizontal(Col(tint), Color4.Transparent);
            Add(new osu.Framework.Graphics.Shapes.Circle { Position = new(11, 8), Size = new(40), Colour = Col(tint) });
            string initial = System.Globalization.StringInfo.GetNextTextElement(person.Name);
            var avatar = UiText(initial, 31, 28, 22, ink, true, 32);
            avatar.Origin = Anchor.Centre;
            avatar.Shadow = false;
            Add(avatar);
            Add(name = UiText("", 65, 17, 18, bright, true, 216));
            Add(role = UiText("", 65, 39, 14, tint, false, 197));
            Add(crown = Glyph(FontAwesome.Solid.Crown, 122, 39, 14, "F7E65D"));
            Add(ready = new osu.Framework.Graphics.Shapes.Circle { Size = new(9), Position = new(275, 24) });
            Add(where = UiText("", 296, 28, 15, bright, false, 211));
            Add(Glyph(FontAwesome.Solid.ChevronRight, 523, 28, 13, muted));
            Action = () => panel.Run(() => app.MemberDetails(person.Id, panel));
            this.FadeInFromZero(240, Easing.OutQuint);
        }

        public void Refresh(Participant p, Lobby lobby)
        {
            bool self = p.Id == app.roomClient?.Id;
            bool online = lobby.Members.Any(m => m.Id == p.Id);
            role.Text = RoleLabel(p.Role);
            name.Text = p.Name + (self ? Ui.Tr("   ·   我") : "");
            crown.Alpha = p.Role == RoomRole.Host ? 1 : 0;
            ready.Colour = Col(!online ? roomSubtle : !p.Ready ? gold : cyan);
            var held = lobby.Locks.FirstOrDefault(l => l.Member == p.Id);
            where.Text = !online ? Ui.Tr("暂离") : !p.Ready ? Ui.Tr("等待音乐") : held != null
                ? held.Targets.Length > 0 ? Ui.F($"编辑中  ·  {held.Targets.Length} 个物件") : Ui.Tr("独占编辑")
                : p.Cursor is { } cursor ? $"{levels[cursor.Level]}   {Stamp(cursor.Playback)}" : self ? Ui.Tr("已就绪") : Ui.Tr("未分享位置");
            light.Alpha = IsHovered ? .38f : .12f;
        }
    }

    void MemberDetails(Guid id, EditorDialog parent)
    {
        if (roomClient is not { } client) return;
        var person = (roomHost?.People ?? client.Lobby!.Members).FirstOrDefault(p => p.Id == id);
        if (person == null) throw new FormatException(Ui.Tr("该成员已离开"));
        if (client.Id == id) { RoomOptions(); return; }
        var d = Popup(person.Name, 662, 336, FontAwesome.Solid.User);
        d.LiveRoom = true;
        d.Caption(RoleLabel(person.Role) + "    ·    " + (person.Cursor == null ? Ui.Tr("当前未分享位置") : Ui.Tr("点击编辑区可停止跟随")), 29, 116, 17, bright);
        void Jump(bool follow)
        {
            if (follow && following == id) following = default;
            else JumpToMember(id, follow);
            d.Close();
            parent.Close();
        }
        if (person.Cursor != null || following == id)
        {
            d.Button(Ui.Tr("定位到谱面"), 31, 154, 171, 43, () => Jump(false));
            d.Button(following == id ? Ui.Tr("停止跟随") : Ui.Tr("跟随播放位置"), 214, 154, 180, 43, () => Jump(true), true);
        }
        if (roomHost is { } host && person.Role != RoomRole.Host)
        {
            var next = person.Role == RoomRole.Editor ? RoomRole.Viewer : RoomRole.Editor;
            d.Button(Ui.Tr("设为") + RoleLabel(next), 31, 219, 171, 43, () => { host.Moderate(id, next); d.Close(); });
            d.Card.Add(new QuietAction(Ui.Tr("移除成员"), 214, 219, 168, 43, () => Confirm(Ui.Tr("移除成员？"),
                person.Name + Ui.Tr(" 的连接和重连凭据将立即失效。"), Ui.Tr("移除"), () => host.Moderate(id, null), d.Close),
                FontAwesome.Solid.UserTimes, EditorTheme.Danger));
        }
        d.Button(Ui.Tr("返回"), 490, 264, 140, 43, d.Close);
    }

    void RoomInfo()
    {
        if (roomClient == null) return;
        var d = Popup(Ui.Tr("连接信息"), 760, 301, FontAwesome.Solid.InfoCircle);
        d.Caption(roomClient.Address, 30, 118, 18, bright).MaxWidth = 700;
        d.Caption(Ui.Tr("当前连接使用房主批准的邀请，编辑器不会代为启动隧道或配置路由器。"), 30, 173, 16);
        d.Button(Ui.Tr("知道了"), 576, 229, 154, 44, d.Close, true);
    }

    void RoomOptions()
    {
        var d = Popup(Ui.Tr("房间设置"), 683, 397, FontAwesome.Solid.Cog);
        d.Check(Ui.Tr("向房间分享我的鼠标和播放位置"), 31, 94, 620, () => sharePosition, v => sharePosition = v);
        d.Check(Ui.Tr("显示其他人的鼠标"), 31, 147, 620, () => showOthers, v => showOthers = v);
        d.Caption(Ui.Tr("只分享圆盘与时间轴位置。流速、音量与播放 Offset 保留在各自设备上。"), 31, 222, 16);
        if (!string.IsNullOrEmpty(backupDraft))
            d.Button(Ui.Tr("复制未提交的草稿"), 31, 262, 206, 43, () =>
            {
                if (!string.IsNullOrEmpty(backupDraft)) roomClipboard.SetText(backupDraft);
                d.Status.Text = Ui.Tr("已复制本机草稿");
            });
        d.Button(Ui.Tr("完成"), 499, 325, 153, 44, d.Close, true);
    }
}
#endif
