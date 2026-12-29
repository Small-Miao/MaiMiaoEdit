#if !ANDROID
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using MaiEditor.Collaboration;
using osuTK.Input;
namespace MaiEditor;

public partial class Studio
{
    sealed partial class ConversationView
    {
        public Vector2 LinkPosition(long id)
        {
            var item = entries[id].Link!;
            return app.stage.ToLocalSpace(item.ToScreenSpace(item.Size / 2));
        }

        public void CheckGrouping(WindowChecks w)
        {
            // 独立记录固定在本地时间的分钟和日期边界，避免在实时时钟换分时产生偶发失败。
            var midnight = new DateTimeOffset(new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Local)).ToUnixTimeMilliseconds();
            var first = new ChatLine(1, client.Id, "青柠", midnight - 60003, "开始", null);
            var second = first with { Serial = 2, Sent = midnight - 60002, Text = "继续" };
            var other = first with { Serial = 3, Sent = midnight - 60001, Member = client.Messages.First(m => m.Member != client.Id).Member };
            var minute = other with { Serial = 4, Sent = midnight - 60000 };
            var day = other with { Serial = 5, Sent = midnight };
            using var view = new ConversationView(app, client, width, (int)Height);
            view.ArrangeMessages([first, second, other, minute, day]);
            var rows = view.entries;
            w.Check(rows[1].Heading == Start.Day && rows[1].Author.Alpha == 1 && rows[1].TimeLabel.Alpha == 1 &&
                rows[2].Heading == Start.Continuation && rows[2].Author.Alpha == 0 && rows[2].TimeLabel.Alpha == 0 &&
                rows[1].Shaded == rows[2].Shaded, "连续消息合并时间和署名，保留独立正文");
            w.Check(rows[3].Author.Alpha == 1 && rows[3].TimeLabel.Alpha == 0 && rows[3].Shaded != rows[2].Shaded,
                "同名成员换人只省略时间");
            w.Check(rows[4].Heading == Start.Minute && rows[4].TimeLabel.Alpha == 1 && rows[4].Author.Alpha == 1 &&
                rows[5].Heading == Start.Day, "跨自然分钟重显时间与署名，午夜增加日期分隔");
            var history = Enumerable.Range(1, 101).Select(i => first with { Serial = i, Sent = midnight + i }).ToArray();
            view.ArrangeMessages(history[..100]);
            var retained = view.entries[50];
            view.ArrangeMessages(history[1..]);
            w.Check(view.entries.Count == 100 && view.entries[2].Heading == Start.Day && view.entries[2].Author.Alpha == 1 &&
                view.entries[3].Heading == Start.Continuation && view.entries[50] == retained, "第 101 条裁剪后补回首条署名并复用未变的记录");
        }

        public void CheckVisibleLinks(WindowChecks w)
        {
            var visible = entries.Values.Where(r => r.Link != null).ToArray();
            w.Check(visible.Length == 3 && visible[0].Heading == Start.Day &&
                visible[1].Heading != Start.Continuation && visible[1].Author.Alpha == 1 &&
                visible[1].Link != visible[2].Link, "链接筛选重算消息组，连续两张卡片独立可点");
        }

        public bool CrossLevel(long id) => entries.TryGetValue(id, out var row) &&
            row.Link?.Title.Text.ToString().StartsWith("切至 ") == true;
        public bool HasExactTime(long id) => entries.TryGetValue(id, out var row) &&
            row.TimeLabel.Alpha == 1 && row.TimeLabel.Text.ToString().Length == 8;
        public void ScrollIntoGroup()
        {
            var middle = entries.Values.First(r => r.Heading == Start.Continuation);
            scroll.ScrollTo(middle.Y + 24, false);
        }

        public bool ReadingGroup => leading?.Heading == Start.Continuation && leading.Author.Alpha == 1 && leading.TimeLabel.Alpha == 1 &&
            leading.Author.Y + leading.Y >= scroll.Current;
    }

    // 使用本进程两个真实 TLS 客户端，一次以房主、一次以成员身份进入框架界面。
    void RoomSmoke()
    {
        var w = new WindowChecks(this, "rooms");
        var temp = Directory.CreateTempSubdirectory("MaiEditor-Window-");
        string path = Path.Combine(temp.FullName, "maidata.txt");
        string music = DemoTrack.Create(temp.FullName);
        string bg = Path.Combine(temp.FullName, "bg.png");
        string? pv = args.SkipWhile(a => a != "--room-video").Skip(1).FirstOrDefault();
#if LINUX
        LinuxRaster.TestImage(bg);
#else
        using (var bitmap = new D.Bitmap(128, 128))
        {
            using var graphics = D.Graphics.FromImage(bitmap);
            graphics.Clear(D.Color.FromArgb(46, 91, 102));
            graphics.FillEllipse(D.Brushes.Coral, 20, 20, 75, 75);
            bitmap.Save(bg, D.Imaging.ImageFormat.Png);
        }
#endif
        string chartSource = Document.Set(Document.Empty, "inote_5", "\n(120){4},,1/1/3h[4:2]/5-1[4:2],,E2,4,,,,E");
        chartSource = Document.Set(Document.Set(chartSource, "title", "Mint Tea"), "inote_4", "(150){4}8,1,2,E");
        var source = new Document(chartSource);
        source.Save(path);
        var self = new Document();
        RoomClient guest = null!, local = null!;
        RoomHost host = null!;
        NoteLink link = null!;
        long selectedId = 0;
        Task? leaving = null;
        Task<RoomHost>? guestRoom = null;
        cfg.Master = cfg.Sfx = 0;
        w.Do(() => ShowHome(false, false));
        w.Do(() => w.Click(new(597, 43)), 420);
        w.Until("起始页点击加入协作", () => modal && dialogs.Peek().Card.Children.OfType<DialogField>().Count() == 2);
        w.Shot("join");
        w.Do(() =>
        {
            dialogs.Peek().Close();
            StartDocument(source, music, 1);
            SetBackdrop(false, bg);
            Seek(740);
        });
        w.Do(() => w.Click(new(373, 21)), 450);
        w.Until("编辑器顶栏点击协作", () => modal && dialogs.Peek().Card.Children.OfType<DialogField>().Count() == 2);
        w.Shot("host");
        w.Do(() =>
        {
            using var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var fields = dialogs.Peek().Card.Children.OfType<DialogField>().ToArray();
            fields[0].Text = "小喵";
            fields[1].Text = ((IPEndPoint)probe.LocalEndpoint).Port.ToString();
            probe.Stop();
            w.InDialog(147, 376);
            w.InDialog(435, 376);
            dialogs.Peek().Submit!();
        });
        w.Until("桌面端通过创建面板开房", () => roomClient?.Online == true && roomHost != null && modal);
        w.Do(() =>
        {
            host = roomHost!;
            local = roomClient!;
            w.Check(host.Address.StartsWith("127.0.0.1:") && local.Lobby!.Media.Length == 2 &&
                local.Lobby.Media.All(a => a.Shared), "默认只监听本机，允许分享音乐与背景");
            guest = new RoomClient(host.Invite(RoomRole.Editor), "薄荷");
        });
        w.Until("房主看到审批申请", () => host.Pending.Length == 1);
        w.Shot("approve");
        w.Do(() => w.InDialog(451, 151));
        w.Until("成员取得谱面，音乐未匹配只读", () => guest.Online && !guest.CanWrite);
        w.Do(() =>
        {
            guest.ConfirmMusic(guest.Lobby!.Media.First(m => m.Slot == MediaSlot.Music), music);
            dialogs.Peek().Close();
            guest.Move(new(5, 1000, CursorSurface.Disc, .44, -.52));
        });
        w.Until("音乐匹配并收到圆盘位置", () => guest.CanWrite && local.Lobby!.Members.Any(m => m.Cursor?.Surface == CursorSurface.Disc));
        w.Do(() =>
        {
            var cursor = local.Lobby!.Members.First(m => m.Id == guest.Id).Cursor!;
            w.Check(Vector2.Distance(RemotePoint(cursor)!.Value, centre + new Vector2(.44f, -.52f) * R) < .01f, "圆盘指针按半径还原");
            guest.Say("副歌这里需要再加一条 Slide 吗？");
        });
        w.Until("房主收到第一条消息", () => local.Messages.Count == 1);
        w.Do(() =>
        {
            var note = chart.Notes[1];
            selectedId = KeyAtIndex(1).Id;
            ObjectMenu(new Vector2(340, 235), new Target(note, "move"), []);
            w.Check(menuItems.Any(i => i.Title == "分享至聊天"), "右键菜单有分享入口");
            RunMenuRow(menuItems.FindIndex(i => i.Title == "分享至聊天"));
        });
        w.Until("聊天中出现可以点击的物件", () => ChatVisible && local.Messages.Count == 2 && guest.Messages.Count == 2);
        w.Do(() =>
        {
            link = guest.Messages.Single(m => m.Link != null).Link!;
            w.Check(link.Id == selectedId && link.Level == 5 && link.Time == 1000, "重叠的第二个 Tap 有独立的链接");
            w.Check(page == 1 && !compact, "展开聊天保留当前页面和属性栏");
        });
        w.Until("聊天框获得键盘焦点", () => ChatTyping && chatDrawer!.Y < 1);
        w.Do(() =>
        {
            w.Check(Math.Abs(chatDrawer!.Height - H * .4f) < 1, "默认高度为窗口四成");
            chatInput!.Text = "临时文字";
            w.Press(Key.F8);
        });
        w.Until("F8 收起并保留草稿", () => !ChatVisible && !ChatTyping && chatDraft == "临时文字" && chatDrawer!.Alpha < .01f);
        w.Do(() => w.Click(new(W - 415, H - 23)));
        w.Until("点击底栏重新展开并恢复输入", () => ChatTyping && chatInput!.Text == chatDraft && chatDrawer!.Y < 1);
        w.Do(() =>
        {
            var start = new Vector2(W / 2, H - 50 - chatDrawer!.Height + 20);
            w.Drag(start, start - new Vector2(0, 75));
        });
        w.Until("拖动顶部改变聊天高度", () => cfg.ChatHeight > .45f);
        w.Do(() =>
        {
            chatInput!.Text = "试一下第二个音";
            w.Press(Key.Space);
            w.Press(Key.Enter);
            w.Check(!Playing && chart.Notes.Count == 6, "输入时没有触发播放和放置快捷键");
        });
        w.Until("回车发送中文聊天", () => guest.Messages.Any(m => m.Text == "试一下第二个音"));
        w.Do(() =>
        {
            w.Press(Key.Escape);
            guest.Say("好的，我来试。");
            guest.Say("这颗星星晚半拍起滑怎么样？", 5, guest.Current!.Map(5).Keys[3].Id);
            guest.Say("这里的长押也保留吗？", 5, guest.Current.Map(5).Keys[2].Id);
            var key = guest.Current.Map(5).Keys[2];
            guest.Acquire(new(Guid.NewGuid(), 5, 0, 0, [key]));
        });
        w.Until("可见物件占用", () => local.Lobby!.Locks.Length == 1 && local.Messages.Count == 6);
        w.Until("关闭后底栏提示未读", () => !ChatVisible && lastUnread == 3 && chatDrawer!.Alpha < .01f);
        w.Shot("chat-disc");
        w.Do(() =>
        {
            w.Check(RoomPickHint(chart.Notes[2]).Contains("薄荷"), "重叠提示显示成员名");
            var p = new Collaboration.Pointer(5, 400, CursorSurface.Timeline, 1500, 3.5);
            guest.Move(p);
            w.Check(Math.Abs(RemotePoint(p)!.Value.Y - NoteTracks.Centre(4)) < .01, "时间轴光标定位到第 4 轨");
            zoom = targetZoom = startZoom = 4000;
            w.Check(Math.Abs(RemotePoint(p)!.Value.X - Tx(1500)) < .01, "缩放后时间轴光标跟随时间坐标");
            var occupied = chart.Notes[2];
            selected.Clear();
            selected.Add(occupied);
            bool denied = false;
            try { Reserve(selected); } catch (InvalidOperationException) { denied = true; }
            w.Check(denied, "同一物件不允许重复拖拽");
        });
        w.Shot("chat-track");
        w.Do(() =>
        {
            var map = guest.Current!.Map(5);
            // 切换角色会撤销原有占用。
            host.Moderate(guest.Id, RoomRole.Viewer);
            host.Moderate(guest.Id, RoomRole.Editor);
            guest.Send(new(Guid.NewGuid(), 5, map.Epoch, 0, 0, EditKind.Notes,
                [new(selectedId, map.Keys[1].Version, "2", 1500)]));
        });
        w.Until("另一位成员移动物件", () => roomSheet!.Revision == 1);
        w.Do(() =>
        {
            Switch(4);
            w.Press(Key.F8);
        });
        w.Until("展开后已读", () => ChatTyping && lastUnread == 0 && chatDrawer!.Y < 1);
        w.Do(() =>
        {
            w.Move(new(W - 104, H - 36));
            dockChat!.CheckGrouping(w);
        });
        w.Shot("drawer");
        w.Do(() =>
        {
            chatInput!.Text = "我再听一下这里的长按";
            w.Click(new(W - 251, H - 50 - chatDrawer!.Height + 20));
        });
        w.Until("右侧停靠且保留底栏", () => ChatDocked && chatDrawer!.Width == 360 &&
            chatDrawer.Height == workHeight && chatArea!.Height == H - 50 && chatInput!.Text == "我再听一下这里的长按");
        w.Until("其他难度的链接提示切换", () => dockChat!.CrossLevel(local.Messages[^1].Serial));
        w.Shot("docked");
        w.Do(() => w.Click(dockChat!.LinkPosition(local.Messages[^1].Serial)));
        w.Until("停靠时点击物件跳转但保留聊天", () => ChatDocked && focus?.Raw == "3h[4:2]" && chatInput!.Width > 150 &&
            !dockChat!.CrossLevel(local.Messages[^1].Serial));
        w.Do(() => w.Click(new(W - 318, NoteTracks.Bottom + 20)));
        w.Until("点击属性返回编辑", () => !ChatVisible && chatDrawer!.Alpha < .01f);
        w.Do(() => w.Click(new(W - 80, NoteTracks.Bottom + 23)));
        w.Until("属性栏可直接恢复聊天", () => ChatDocked && ChatTyping && chatDrawer!.Y < 1);
        w.Do(() => w.Click(new(W - 55, NoteTracks.Bottom + 19)));
        w.Until("切回抽屉后草稿和消息仍可用", () => ChatVisible && !ChatDocked && chatDrawer!.Width == W && chatInput!.Text == "我再听一下这里的长按");
        w.Do(() => { chatInput!.Text = ""; Switch(4); });
        w.Until("等待抽屉布局复原", () => doc.Level == 4 && dockChat!.AtBottom);
        w.Do(() => w.Move(dockChat!.LinkPosition(local.Messages[^1].Serial)));
        w.Until("悬停卡片显示该条消息的秒数", () => dockChat!.HasExactTime(local.Messages[^1].Serial));
        w.Do(() => w.Move(new(51, H - 50 - chatDrawer!.Height + 32)));
        w.Until("移开光标恢复分钟分组", () => !dockChat!.HasExactTime(local.Messages[^1].Serial));
        w.Do(() => w.Click(new(79, H - 50 - chatDrawer!.Height + 111)));
        w.Shot("links");
        w.Do(() =>
        {
            dockChat!.CheckVisibleLinks(w);
            w.Click(dockChat.LinkPosition(local.Messages[^1].Serial));
        });
        w.Until("合并组第二张卡片跳到 Hold", () => !ChatVisible && focus?.Raw == "3h[4:2]");
        w.Do(() => w.Press(Key.F8));
        w.Until("重开后保留链接筛选", () => ChatTyping && chatDrawer!.Y < 1);
        w.Do(() => w.Click(dockChat!.LinkPosition(local.Messages[^2].Serial)));
        w.Until("合并组第一张卡片跳到 Slide", () => !ChatVisible && focus?.Raw == "5-1[4:2]");
        w.Do(() =>
        {
            Switch(4);
            w.Press(Key.F8);
        });
        w.Until("切换难度后继续浏览链接", () => ChatTyping && chatDrawer!.Y < 1);
        w.Do(() =>
        {
            w.Click(dockChat!.LinkPosition(local.Messages.Single(m => m.Link?.Id == selectedId).Serial));
        });
        w.Until("点击链接跨难度跳转到移动后的时刻", () => !ChatVisible && doc.Level == 5 && focus?.Raw == "2" && Math.Abs(Time - 1500) < 8);
        w.Do(() =>
        {
            w.Check(NoteId(focus!) == selectedId && selected.Count == 1, "跳转精确选中原物件");
            Transform(_ => "");
        });
        w.Until("提交删除同步到成员", () => roomSheet!.Revision == 2 && guest.Current!.Revision == 2);
        w.Do(() => OpenNoteLink(link));
        w.Until("删除后回到分享时刻，不误选同拍 Tap", () => focus == null && Math.Abs(Time - link.Time) < 8);
        w.Do(() => UndoEdit(false));
        w.Until("个人撤销恢复物件编号", () => roomSheet!.Revision == 3 && notesById.ContainsKey(selectedId));
        w.Do(() => { OpenNoteLink(link); Duplicate(); });
        w.Until("原位复制保留原物件和新副本", () => roomSheet!.Revision == 4 && focus != null && NoteId(focus) != selectedId);
        w.Do(() => { chatOpen = false; StartSlideEdit(chart.Notes.First(n => n.Slides.Count != 0)); });
        w.Until("Slide 占用整条物件", () => local.HasLease(reservation) && guest.Lobby!.Locks.Any(l => l.Targets.Length == 1));
        w.Do(() => { session!.ReplaceRaw("5p1[4:3]"); EndSlideEdit(true); });
        w.Until("确认 Slide 只提交一次", () => roomSheet!.Revision == 5 && body.Contains("5p1[4:3]"));
        w.Do(ShowEditor);
        w.Until("打开 Simai 不占用难度", () => roomScript != null && reservation == default && local.Lobby!.Locks.All(l => l.Member != local.Id));
        w.Do(() =>
        {
            var d = dialogs.Peek();
            var fields = d.Card.Children.OfType<DialogField>().ToArray();
            fields[0].Text = "E2";
            fields[1].Text = "B7";
            w.InDialog(839, 114);
        });
        w.Do(() => w.Check(chart.Notes.Any(n => n.Raw == "B7") && !doc.Text.Contains("B7") &&
            !guest.Current!.Source.Contains("B7"), "正文输入先在本机预览"));
        w.Until("不点提交也会同步文本", () => roomSheet!.Revision == 6 && body.Contains("B7"));
        w.Until("对端可见最新谱面", () => guest.Current!.Revision == 6);
        w.Do(() => dialogs.Peek().Close());
        w.Do(() =>
        {
            var reply = new ReviewReply(Guid.NewGuid(), "拾光", "已经调整。", 0);
            var mark = new ReviewMark(Guid.NewGuid(), 5, 1000, 1, "1", "薄荷", "这里改成双押？", Replies: [reply]);
            guest.ShareReview(new(chartSource, guest.Current!.Source, [mark], 5, 850));
            RoomPanel();
        });
        w.Until("房间收到审阅快照链接", () => meetingChat != null && local.Messages.Any(m => m.Review != null));
        w.Shot("lobby");
        w.Do(() => w.Click(meetingChat!.LinkPosition(local.Messages.Single(m => m.Review != null).Serial)));
        w.Until("点击链接提示只读原稿", () => modal && dialogs.Peek().Submit != null && meetingChat == null);
        w.Shot("receive");
        w.Do(() => dialogs.Peek().Submit!());
        w.Until("共享审阅只改变本地对照", () => Reviewing && !modal && review!.Baseline == chartSource &&
            review.Marks.Single().Replies?.Single().Text == "已经调整。" && doc.Text == guest.Current!.Source && roomSheet!.Revision == 6);
        w.Do(ShareReviewDialog);
        w.Do(() => dialogs.Peek().Submit!());
        w.Until("本地确认分享后对端收到引用", () => !modal && guest.Messages.Count(m => m.Review != null) == 2);
        long originalSlide = 0, addedSlide = 0;
        w.Do(() =>
        {
            originalSlide = NoteId(chart.Notes.Single(n => n.Raw == "5p1[4:3]"));
            Put("5-3[8:1]", 1000);
        });
        w.Until("Both peers receive a shared head", () => roomSheet!.Revision == 7 && guest.Current!.Revision == 7);
        w.Do(() =>
        {
            w.Check(body.Contains("5p1[4:3]*-3[8:1]") && guest.Current!.Source == doc.Text && focus?.Raw == "5-3[8:1]",
                "Room insert merges without losing the new path selection");
            addedSlide = NoteId(focus!);
            w.Check(addedSlide != originalSlide && notesById[originalSlide].Raw == "5p1[4:3]", "Shared paths keep separate IDs");
            Paste(1125, selected, true);
        });
        w.Until("Detach one path", () => roomSheet!.Revision == 8 && guest.Current!.Revision == 8);
        w.Do(() =>
        {
            w.Check(notesById[originalSlide].Time == 1000 && notesById[addedSlide].Time == 1125 &&
                focus == notesById[addedSlide] && guest.Current!.Source == doc.Text, "Only the selected path moved");
            UndoEdit(false);
        });
        w.Until("Undo reattaches the same ID", () => roomSheet!.Revision == 9 && guest.Current!.Revision == 9 &&
            notesById[addedSlide].Time == 1000 && body.Contains("5p1[4:3]*-3[8:1]"));
        w.Do(() => StartSlideEdit(notesById[addedSlide]));
        w.Until("Workspace reserves both paths", () => local.HasLease(reservation) && guest.Lobby!.Locks.Any(l =>
            l.Targets.Contains(originalSlide) && l.Targets.Contains(addedSlide)));
        w.Do(() => { session!.ReplaceRaw("5p1[4:3]*-2[8:1]"); EndSlideEdit(true); });
        w.Until("Workspace keeps both identities", () => roomSheet!.Revision == 10 && guest.Current!.Revision == 10 &&
            notesById[originalSlide].Raw == "5p1[4:3]" && notesById[addedSlide].Raw == "5-2[8:1]");
        w.Do(() => SendNote(notesById[addedSlide], "Second branch"));
        w.Until("Guest receives the branch link", () => guest.Messages.Last().Link is { Raw: "5-2[8:1]" } branch && branch.Id == addedSlide);
        w.Do(() => StartSlideEdit(notesById[originalSlide]));
        w.Until("Acquire group before removing its first path", () => local.HasLease(reservation));
        w.Do(() => { session!.DeleteBranch(); EndSlideEdit(true); });
        w.Until("Surviving branch keeps its ID", () => roomSheet!.Revision == 11 && guest.Current!.Revision == 11 &&
            !notesById.ContainsKey(originalSlide) && notesById[addedSlide].Raw == "5-2[8:1]");
        w.Do(() => { OpenNoteLink(guest.Messages.Last().Link!); StartSlideEdit(focus!); });
        w.Until("Link opens the surviving branch", () => local.HasLease(reservation) && session?.Current.Raw == "5-2[8:1]");
        w.Do(() => { session!.ReplaceRaw("5-2[8:1]*-7[4:1]"); EndSlideEdit(true); });
        w.Until("Workspace adds a new branch under the existing lease", () => roomSheet!.Revision == 12 && guest.Current!.Revision == 12 &&
            notesById[addedSlide].Raw == "5-2[8:1]" && body.Contains("5-2[8:1]*-7[4:1]") && guest.Current.Source == doc.Text);
        CodeView ScriptView() => (CodeView)simaiPane!.InitialFocus!;
        void TypeChange(string old, string next)
        {
            var view = ScriptView();
            w.Check(view.TestBuffer.ReplaceAll(old, next) == 1, "定位草稿中的 " + old);
            view.Changed();
            view.Reveal();
        }
        void GuestChanges(string old, string next)
        {
            var sheet = guest.Current!;
            var notes = Edits.Expand(new Document(sheet.Source) { Level = 5 }.Read().Notes);
            int index = Enumerable.Range(0, notes.Count).Single(i => notes[i].Raw == old);
            var map = sheet.Map(5);
            var key = map.Keys[index];
            guest.Send(new(Guid.NewGuid(), 5, map.Epoch, sheet.Revision, 0, EditKind.Notes,
                [new(key.Id, key.Version, next, notes[index].Time)]));
        }
        w.Do(() => ChooseEditorMode(true));
        w.Until("同难度打开分屏，正文与房间一致", () => simaiPane != null && roomScript != null && ScriptView().TestBuffer.Text == body.ReplaceLineEndings("\n"));
        w.Do(() => guest.Move(new(5, 0, CursorSurface.Script, 1000, 4)));
        w.Until("正文光标可投影到时间轴", () => roomScript!.PeerCarets().Any(c => c.Offset == 4) &&
            RemotePoint(new(5, 0, CursorSurface.Script, Time, 4)) != null);
        w.Do(() =>
        {
            showOthers = false;
            w.Check(!roomScript!.PeerCarets().Any(), "关闭共享光标显示后隐藏同伴编辑位置");
            showOthers = true;
        });
        w.Do(() =>
        {
            TypeChange("B7", "7-");
            var buffer = ScriptView().TestBuffer;
            buffer.Move(buffer.Text.IndexOf("7-", StringComparison.Ordinal));
            buffer.Move(buffer.Caret + 2, true);
            GuestChanges("3h[4:2]", "3bh[4:2]");
        });
        w.Until("VM 提交到达时保留未写完的 Slide 和选区", () => roomSheet!.Revision == 13 &&
            ScriptView().TestBuffer.Text.Contains("3bh[4:2]") && ScriptView().TestBuffer.Selection == "7-" &&
            !roomScript!.Conflict && chart.Notes.Any(n => n.Raw == "B7"));
        w.Do(() =>
        {
            TypeChange("7-", "A7");
            w.Check(chart.Notes.Any(n => n.Raw == "A7") && body.Contains("B7"), "分屏在同步前使用草稿预览");
            Preview();
        });
        w.Until("F5 使用本地有效草稿", () => full && chart.Notes.Any(n => n.Raw == "A7"));
        w.Do(() => { Preview(); if (Playing) Toggle(); });
        w.Until("分屏自动同步，双端保留 VM 和 Simai 两份修改", () => roomSheet!.Revision == 14 &&
            guest.Current!.Source == doc.Text && body.Contains("A7") && body.Contains("3bh[4:2]") && !roomScript!.Dirty);
        w.Do(() =>
        {
            TypeChange("A7", "A5");
            roomScript!.Synchronize();
            TypeChange("A5", "A6");
        });
        w.Until("回执不能覆盖继续输入的文字", () => roomSheet!.Revision == 16 && guest.Current!.Source == doc.Text &&
            body.Contains("A6") && ScriptView().TestBuffer.Text.Contains("A6") && !roomScript!.Dirty);
        w.Do(() =>
        {
            TypeChange("A6", "6-");
            GuestChanges("A6", "B6");
        });
        w.Until("同一处冲突暂停同步并保留草稿", () => roomSheet!.Revision == 17 && roomScript!.Conflict &&
            ScriptView().TestBuffer.Text.Contains("6-") && body.Contains("B6"));
        w.Do(() => roomScript!.Synchronize());
        w.Until("可取最新并从房间设置找回冲突草稿", () => !roomScript!.Dirty && backupDraft!.Contains("6-") &&
            ScriptView().TestBuffer.Text.Contains("B6") && !roomScript.Conflict);
        w.Do(() => ChooseEditorMode(false));
        w.Until("返回 VM 使用已确认物件编号", () => simaiPane == null && roomScript == null && notesById[addedSlide].Raw == "5-2[8:1]");
        w.Do(() =>
        {
            SaveRoom(path);
            w.Check(Document.Open(path).Read().Notes.Count == chart.Notes.Count, "按房主确认版本保存并回读");
            File.AppendAllText(path, "\n&external=1");
            bool denied = false;
            try { SaveRoom(path); } catch (IOException) { denied = true; }
            w.Check(denied && File.ReadAllText(path).EndsWith("&external=1"), "阻止覆盖外部修改");
            leaving = guest.DisposeAsync().AsTask();
            LeaveRoom();
        });
        w.Until("本机房间释放端口", () => stoppingRoom.IsCompletedSuccessfully && leaving!.IsCompleted);
        w.Do(() =>
        {
            StartDocument(self, null, 1);
            review = new(doc.Text, doc.Text) { Draft = "待补充的本机批注", Writing = true };
            var bundle = PrepareMedia(new(music, bg, pv, 2, true, pv != null, 0), default);
            guestRoom = RoomHost.StartAsync(new RoomBoard(chartSource), bundle, IPAddress.Loopback, 0);
        });
        w.Until("新测试房间可用", () => guestRoom!.IsCompletedSuccessfully);
        w.Do(() =>
        {
            host = guestRoom!.Result;
            local = host.Local("拾光");
            JoinDialog();
            var fields = dialogs.Peek().Card.Children.OfType<DialogField>().ToArray();
            fields[0].Text = "麦芽";
            fields[1].Text = host.Invite(RoomRole.Editor).CopyText();
            dialogs.Peek().Submit!();
        });
        w.Until("桌面通过加入面板申请", () => host.Pending.Length == 1);
        w.Do(() => host.Approve(host.Pending[0].Id, false));
        w.Until("申请被拒后可在原窗口重试", () => !InRoom && modal && dialogs.Peek().Submit != null && stoppingRoom.IsCompletedSuccessfully);
        w.Do(() =>
        {
            var fields = dialogs.Peek().Card.Children.OfType<DialogField>().ToArray();
            w.Check(fields[0].Text == "麦芽" && fields[1].Text == "", "重试保留昵称并清空失效邀请");
            fields[1].Text = host.Invite(RoomRole.Editor).CopyText();
            dialogs.Peek().Submit!();
        });
        w.Until("重新提交新邀请", () => host.Pending.Length == 1);
        w.Do(() => host.Approve(host.Pending[0].Id, true));
        w.Until("成员首次加入需同意接收", () => InRoom && modal && received.Count == (pv == null ? 2 : 3) && !roomClient!.CanWrite);
        w.Shot("media");
        w.Do(() =>
        {
            w.InDialog(810, 176);
            w.InDialog(810, 298);
        });
        w.Until("成员下载音乐并加载背景", () => roomClient!.CanWrite && audioFile != "" && backdrop != null);
        if (pv != null)
        {
            w.Do(() => w.InDialog(810, 420));
            w.Until("房间同时加载 BG 和 PV，视频优先", () => showingVideo && backdrop != null && artwork.Alpha == 0);
            w.Shot("both");
            w.Do(() => w.InDialog(810, 420));
            w.Until("停用房间 PV 后显示 BG，保留视频缓存", () =>
                video == null && artwork.Alpha == 1 && received[MediaSlot.Video].Local != null);
            w.Do(() => w.InDialog(810, 420));
            w.Until("重新启用缓存的房间 PV", () => showingVideo);
            ChartVideo? decoder = null;
            w.Do(() => { decoder = video; w.InDialog(810, 298); });
            w.Until("停用房间 BG 不影响 PV", () => backdrop == null && showingVideo && video == decoder);
            w.Do(() => w.InDialog(810, 298));
            w.Until("重新启用房间 BG 不重启 PV", () => backdrop != null && showingVideo && video == decoder);
        }
        w.Do(() =>
        {
            w.Check(backdrop!.Width == 128 && track.Length > 0 && roomClient!.Lobby!.Media.All(a => a.Shared), "合成音乐可解码，背景像素尺寸一致");
            dialogs.Peek().Close();
            var pending = chart.Notes.Count;
            Put("A3", 500);
            w.Check(pending == chart.Notes.Count, "回执前不提前改动谱面");
        });
        w.Until("成员编辑同步给房主", () => local.Current!.Revision == 1 && roomSheet!.Revision == 1 && focus?.Raw == "A3");
        w.Do(() =>
        {
            Preview();
            local.Send(new(Guid.NewGuid(), 5, 0, 1, 0, EditKind.Notes, [new(0, 0, "6b", 3500)]));
        });
        w.Until("全屏演示期间收到新版", () => roomClient!.Current!.Revision == 2);
        w.Do(() => { w.Check(roomSheet!.Revision == 1, "演示期间保持当前版本"); Preview(); });
        w.Until("退出演示后追到最新版", () => roomSheet!.Revision == 2 && body.Contains("6b"));
        int beforeSlides = 0;
        w.Do(() =>
        {
            beforeSlides = chart.Notes.Count;
            SetSlideMode(SlideMode.Sensors);
            StartNewSlide(1, 2500);
        });
        w.Do(() => w.Click(OnDisc(Sensor.All.Single(s => s.Name == "A5").Centre)));
        w.Until("房间内用触摸区绘出一条 Slide", () => pending.Complete);
        w.Do(() => w.Click(centre, MouseButton.Right));
        w.Until("房主确认右键提交", () => local.Current!.Revision >= 3 && sentEdit == default && !roomClient!.Busy);
        w.Do(() => w.Press(Key.Enter));
        w.Until("再次按回车后没有待确认操作", () => sentEdit == default && !roomClient!.Busy);
        w.Do(() =>
        {
            w.Check(!EditingGesture && PickingZones && touchRoute == null && priorRoutes.Count == 0 && local.Current!.Revision == 3 &&
                roomSheet!.Revision == 3 && chart.Notes.Count == beforeSlides + 1,
                $"右键结束后按回车不能再提交，房主 r{local.Current!.Revision}，本机 r{roomSheet!.Revision}，绘制中 {pending.Active}");
            UndoEdit(false);
        });
        w.Until("右键绘制可一次撤销", () => roomSheet!.Revision == 4 && chart.Notes.Count == beforeSlides);
        w.Do(() =>
        {
            SetSlideMode(SlideMode.Points);
            StartNewSlide(2, 2500);
        });
        w.Do(() => w.Click(KeyAt(6)));
        w.Until("逐点绘制就绪", () => pending.Complete);
        w.Do(() =>
        {
            w.KeyState(Key.Enter, true);
            w.Check(!pending.Active && sentEdit != default && chart.Notes.Count == beforeSlides, "按下回车立即结束绘制，等待房主回执再更改谱面");
            w.Click(KeyAt(2));
            w.Check(!pending.Active, "等待回执时误点不能锁住下一份草稿");
        });
        w.Do(() => w.KeyState(Key.Enter, false), 700);
        w.Until("长按回车只生成一条 Slide", () => local.Current!.Revision == 5 && roomSheet!.Revision == 5 && !EditingGesture &&
            chart.Notes.Count == beforeSlides + 1 && chart.Notes.Count(n => n.Lane == 2 && n.Slides.Count > 0) == 1);
        w.Do(() => { w.Press(Key.KeypadEnter); UndoEdit(false); });
        w.Until("回车完成的 Slide 一次撤销", () => roomSheet!.Revision == 6 && chart.Notes.Count == beforeSlides);
        w.Do(() =>
        {
            var tap = chart.Notes.First(n => n.Raw == "6b");
            StartNewSlide(6, tap.Time);
            converting = tap;
            conversionModifiers = new() { Head = "b" };
            Place(KeyAt(2));
            w.Press(Key.KeypadEnter);
        });
        w.Until("转换物件提交后解除草稿并恢复选择工具", () => roomSheet!.Revision == 7 && !EditingGesture && tool == 0 &&
            chart.Notes.Count == beforeSlides && focus is { Lane: 6, Slides.Count: 1 });
        w.Do(() => UndoEdit(false));
        w.Until("转换撤销回到 Tap", () => roomSheet!.Revision == 8 && chart.Notes.Any(n => n.Raw == "6b"));
        w.Do(() =>
        {
            for (int i = 0; i < 5; i++)
                local.Say($"第 {i + 1} 段  " + string.Concat(Enumerable.Repeat("试着把这一段的两个折返换成单手轻触，间奏处留一点空白。", 10)));
        });
        w.Until("首次打开前已有长消息", () => lastUnread == 5);
        w.Do(() => w.Press(Key.F8));
        w.Until("首次展开长记录滚至末尾", () => ChatTyping && chatDrawer!.Y < 1 && dockChat!.MessageOffset > 80 && dockChat.AtBottom && lastUnread == 0);
        w.Do(() => w.Wheel(new(W / 2, H - 168), 5));
        w.Until("向上翻看历史聊天记录", () => !dockChat!.AtBottom);
        w.Do(() => local.Say("收到，稍后再试听。"));
        w.Until("阅读历史时保留未读且不跳到底部", () => lastUnread == 1 && !dockChat!.AtBottom);
        w.Do(() => dockChat!.ScrollIntoGroup());
        w.Until("阅读合并长记录的中段仍显示发言人和时间", () => dockChat!.ReadingGroup);
        w.Shot("history");
        w.Do(() => w.Click(new(W - 84, H - 141)));
        w.Until("点击最新消息返回底部并标记已读", () => lastUnread == 0 && dockChat!.AtBottom);
        w.Do(() => w.Press(Key.Escape));
        w.Until("收起历史记录", () => !ChatVisible);
        w.Do(() => review = new(doc.Text, doc.Text) { Changed = true });
        w.Do(() => host.Moderate(roomClient!.Id, RoomRole.Viewer));
        w.Until("界面识别旁观者", () => roomClient!.Self?.Role == RoomRole.Viewer);
        w.Do(() =>
        {
            bool refused = false;
            try { Put("1", 0); } catch (InvalidOperationException) { refused = true; }
            w.Check(refused && roomSheet!.Revision == 8, "旁观者不能放置物件");
            StartNewSlide(2, 2500);
            Place(KeyAt(6));
            refused = false;
            try { FinishSlide(); } catch (InvalidOperationException) { refused = true; }
            w.Check(refused && pending.Complete && roomSheet?.Revision == 8, "发送失败时保留可重试的 Slide 草稿");
            CancelDrawing();
            refused = false;
            try { ExportPackageDialog(); } catch (InvalidOperationException) { refused = true; }
            w.Check(refused && !modal, "旁观者不能从谱面包导出房间内容");
            w.Check(ReviewDirty && ReviewReadOnly, "降为旁观者后仍提示本机未保存的审阅");
            LeaveRoomDialog(exit: true);
            dialogs.Peek().Submit!();
            w.Check(modal && !exitConfirmed && ReviewDirty && review?.Draft == "待补充的本机批注", "关闭程序时再次保护入房前的本机审阅");
            dialogs.Peek().Close();
            w.Check(doc == self && audioFile == "" && backdrop == null && imagePath == null && video == null && moviePath == null,
                "离房后恢复原项目，不残留房间 BG 或 PV");
            leaving = StopServices(local, host);
        });
        w.Until("两端安全断开", () => stoppingRoom.IsCompletedSuccessfully && leaving!.IsCompletedSuccessfully);
        w.Run(() =>
        {
            if (InRoom) LeaveRoom();
            if (host != null) _ = host.DisposeAsync();
            if (local != null) _ = local.DisposeAsync();
            if (guest != null) _ = guest.DisposeAsync();
            foreach (var file in temp.EnumerateFiles()) file.Delete();
            temp.Delete();
        });
    }
}
#endif
