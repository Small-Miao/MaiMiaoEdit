// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// 对应 osu!lazer 的 MatchChatDisplay、ChatLine 与 ChatTextBar，频道改为本机房间，不接入 osu! 在线服务。
#if !ANDROID
using System.Globalization;
using osu.Framework.Allocation;
using osu.Framework.Input.Events;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;
using MaiEditor.Collaboration;
using Fill = osu.Framework.Graphics.Shapes.Box;
namespace MaiEditor;

public partial class Studio
{
    sealed partial class ConversationView : Container
    {
        static readonly OverlayColourProvider chatColours = new(OverlayColourScheme.Pink);
        static readonly string accent = PaletteHex(chatColours.Highlight1);
        static readonly string light = PaletteHex(chatColours.Light1);
        readonly Studio app;
        readonly EditorDialog? parent;
        readonly RoomClient client;
        readonly bool drawer;
        int width;
        bool onlyLinks;
        readonly int header, footer;
        readonly Container bottom;
        readonly QuietAction send;
        bool reflow;
        readonly OsuScrollContainer scroll = new() { RelativeSizeAxes = Axes.Both };
        readonly Container messages = new() { RelativeSizeAxes = Axes.X };
        readonly Dictionary<long, Container> entries = [];
        readonly Dictionary<long, QuietAction> links = [];
        readonly QuietAction latest, share;
        readonly Container empty;
        readonly OsuSpriteText? count;
        readonly OsuSpriteText hint;
        public readonly DialogField Input;
        long serial;
        bool endRequested;
        float contentHeight;
        public double MessageOffset => scroll.Current;
        public bool AtBottom => scroll.Current >= messages.Height - scroll.DrawHeight - 3;


        protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
        {
            var deps = new DependencyContainer(base.CreateChildDependencies(parent));
            deps.Cache(chatColours);
            return deps;
        }

        public ConversationView(Studio app, RoomClient client, int w, int height, EditorDialog? panel = null)
        {
            this.app = app;
            this.client = client;
            parent = panel;
            width = w;
            drawer = panel == null;
            header = drawer ? 0 : 63;
            footer = drawer ? 64 : 113;
            Size = new(w, height);
            Masking = true;
            CornerRadius = drawer ? 0 : 9;
            Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = drawer ? chatColours.Background4 : chatColours.Background6 });
            if (panel != null)
            {
                Add(Block(0, 0, w, header, "3B3234"));
                Add(Glyph(FontAwesome.Solid.Hashtag, 27, 31, 18, accent));
                Add(UiText("房间聊天", 48, 31, 21, bright, true));
                Add(count = UiText("", 155, 31, 14, light));
                Add(new QuietAction("展开聊天", w - 158, 11, 143, 40, () =>
                {
                    panel.Close();
                    app.Safe(app.ChatDialog);
                }, FontAwesome.Solid.ChevronUp, light, 15));
            }
            Add(new Container
            {
                RelativeSizeAxes = Axes.Both, Padding = new MarginPadding { Top = header, Bottom = footer },
                Child = scroll
            });
            scroll.Add(messages);
            Add(empty = new Container { Position = new(w / 2f, drawer ? -8 : -30), Anchor = Anchor.CentreLeft });
            empty.Add(Glyph(FontAwesome.Regular.Comments, 0, -32, 43, light));
            var welcome = UiText("还没有消息", 0, 18, 20, bright, true);
            welcome.Origin = Anchor.Centre;
            empty.Add(welcome);
            var description = UiText("选中物件后，可以把它分享给房间成员", 0, 51, 15, light);
            description.Origin = Anchor.Centre;
            empty.Add(description);

            bottom = new Container { Size = new(w, footer), Anchor = Anchor.BottomLeft, Origin = Anchor.BottomLeft };
            Add(bottom);
            bottom.Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = chatColours.Background5 });
            bottom.Add(hint = UiText("本房间保留最近 100 条消息", 17, 22, 14, light, false, w - 36));
            bottom.Add(share = new QuietAction("分享物件", 9, 4, w - 18, 37, () => Run(() => Send(true)), FontAwesome.Solid.Link, accent, 15));
            bottom.Add(Input = new DialogField
            {
                Position = new(12, drawer ? 10 : 50), Size = new(w - 84, 45), PlaceholderText = "发送到房间…",
                CommitOnFocusLost = false, ReleaseFocusOnCommit = false, SelectAllOnFocus = false,
                LengthLimit = 320, Text = app.chatDraft, Cancel = () => { if (drawer) app.CloseChat(); else GetContainingFocusManager()?.ChangeFocus(null); }
            });
            if (drawer)
            {
                hint.Alpha = 0;
                share.Size = new(238, 42);
                share.Y = 11;
                Input.HandleShortcut = e => app.HandleChatKey(e);
            }
            Input.Current.BindValueChanged(e => { if (Active) app.chatDraft = e.NewValue; });
            Input.OnCommit += (_, _) => Run(() => Send(false));
            bottom.Add(send = new QuietAction("", w - 62, drawer ? 10 : 50, 49, 45, () => Run(() => Send(false)), FontAwesome.Solid.PaperPlane, accent)
            {
                Active = true
            });
            Add(latest = new QuietAction("最新消息", w - 146, -footer - 44, 126, 35, () => endRequested = true,
                FontAwesome.Solid.AngleDoubleDown, bright, 15) { Anchor = Anchor.BottomLeft, Alpha = 0 });
            latest.Add(new Fill { RelativeSizeAxes = Axes.Both, Depth = 2, Colour = chatColours.Dark2 });
        }

        bool Active => app.roomClient == client && (parent?.Current ?? (app.ChatVisible && !app.modal && app.settings == null));
        void Run(Action work)
        {
            if (!Active) return;
            if (parent != null) parent.Run(work);
            else app.Safe(work);
        }
        public void ResizeToArea(int w, int h)
        {
            if (h != Height && AtBottom) endRequested = true;
            Height = h;
            if (width == w) return;
            Width = bottom.Width = width = w;
            send.X = w - 62;
            empty.X = w / 2f;
            latest.X = w - 146;
            reflow = true;
        }
        public void Filter(bool value)
        {
            if (value == onlyLinks) return;
            onlyLinks = value;
            reflow = endRequested = true;
        }

        void Send(bool withNote)
        {
            var text = Input.Text.Trim();
            if (withNote) app.SendNote(app.focus, text);
            else if (text != "") client.Say(text);
            app.chatDraft = Input.Text = "";
            if (drawer && onlyLinks && !withNote) app.chatDrawer?.Filter(false);
            endRequested = true;
        }
        public Vector2 LinkPosition(long id)
        {
            var item = links[id];
            return app.stage.ToLocalSpace(item.ToScreenSpace(item.Size / 2));
        }

        Container Line(ChatLine chat)
        {
            var tint = app.MemberColour(chat.Member);
            var row = new Container { Width = width - 14 };
            var time = DateTimeOffset.FromUnixTimeMilliseconds(chat.Sent).LocalDateTime.ToString("HH:mm", CultureInfo.InvariantCulture);
            row.Add(UiText(time, 15, 15, 14, PaletteHex(chatColours.Foreground1)));
            row.Add(UiText(chat.Name + (chat.Member == client.Id ? "  ·  我" : ""), 68, 15, 16, tint, true, drawer ? 169 : 115));
            int x = drawer ? 252 : 191;
            int remaining = width - x - 30;
            int top = 3;
            var parts = WrapText(chat.Text, (int)(remaining / 9.4));
            foreach (var part in parts)
            {
                var text = UiText(part, x, top + 11, 16, bright);
                text.Font = OsuFont.Inter.With(size: 16);
                row.Add(text);
                top += 24;
            }
            if (chat.Link != null || chat.Review != null)
            {
                bool audit = chat.Review != null;
                string caption = audit ? ReviewCaption(chat.Review!) : LinkCaption(chat.Link!);
                var link = new QuietAction(caption, x - 3, top + 2, remaining + 6, 34, () => Run(() =>
                {
                    parent?.Close();
                    app.CloseChat();
                    if (audit) app.RequestReview(chat.Review!);
                    else app.OpenNoteLink(chat.Link!);
                }), audit ? FontAwesome.Solid.CodeBranch : FontAwesome.Solid.Link, audit ? accent : linkColour, 16);
                link.Active = true;
                row.Add(link);
                links[chat.Serial] = link;
                top += 40;
            }
            row.Height = Math.Max(37, top + 9);
            row.Add(Block(16, row.Height - 1, width - 42, 1, bright, .055f));
            return row;
        }
        const string linkColour = "88D9FF";

        protected override void Update()
        {
            base.Update();
            if (app.roomClient != client) return;
            if (Active && !Input.HasFocus && Input.Text != app.chatDraft) Input.Text = app.chatDraft;
            var list = client.Messages;
            var last = list.LastOrDefault()?.Serial ?? 0;
            if (count != null) count.Text = client.Online ? $"{client.Lobby?.Members.Length} 在线" : "重连中";
            var note = app.focus;
            bool canShare = note != null && client.Online && !app.EditingGesture && app.sentEdit == default;
            share.Alpha = canShare ? 1 : 0;
            hint.Alpha = canShare || drawer ? 0 : 1;
            if (drawer)
            {
                share.X = width - 314;
                Input.Width = width - (canShare ? 333 : 84);
            }
            hint.Text = client.Online ? "本房间保留最近 100 条消息" : "连接中断，草稿已保留";
            if (canShare) share.Title.Text = $"附带 {note!.Kind} 发送    ·    {Stamp(note.Time)}";
            float viewport = DrawHeight - header - footer;
            bool atEnd = scroll.Current > messages.Height - viewport - 16;
            if (reflow)
            {
                messages.Clear();
                links.Clear();
                entries.Clear();
                serial = 0;
                reflow = false;
            }
            if (last != serial)
            {
                if (atEnd || serial == 0 || list.LastOrDefault()?.Member == client.Id) endRequested = true;
                serial = last;
                float removed = 0;
                foreach (var id in entries.Keys.Where(i => list.Count == 0 || i < list[0].Serial).ToArray())
                {
                    removed += entries[id].Height;
                    messages.Remove(entries[id], true);
                    entries.Remove(id);
                    links.Remove(id);
                }
                float y = 10;
                foreach (var m in list)
                {
                    if (onlyLinks && m.Link == null && m.Review == null) continue;
                    if (!entries.TryGetValue(m.Serial, out var row))
                    {
                        entries[m.Serial] = row = Line(m);
                        messages.Add(row);
                    }
                    row.Y = y;
                    y += row.Height;
                }
                contentHeight = y + 5;
                if (!endRequested && removed > 0) scroll.ScrollTo(Math.Max(0, scroll.Current - removed), false);
            }
            empty.Alpha = entries.Count == 0 ? 1 : 0;
        }

        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();
            if (!scroll.IsLoaded || scroll.DrawHeight <= 0) return;
            // 聊天记录可能在首次打开时已经很长，待滚动容器收到了内容尺寸，再定位和标为已读。
            if (messages.Height != contentHeight)
            {
                messages.Height = contentHeight;
                return;
            }
            if (Math.Abs(scroll.ScrollableExtent - Math.Max(0, contentHeight - scroll.DrawHeight)) > 1) return;
            if (endRequested)
            {
                scroll.ScrollTo(scroll.ScrollableExtent, false);
                endRequested = false;
            }
            if (Active && AtBottom && !onlyLinks) app.chatRead = serial;
            latest.Alpha = !AtBottom && entries.Count > 0 ? 1 : 0;
        }
        protected override bool OnMouseDown(MouseDownEvent e) => true;
        protected override bool OnScroll(ScrollEvent e) => true;
    }
}
#endif
