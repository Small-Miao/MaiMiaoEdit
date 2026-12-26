// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// 对应 osu!lazer 的 MatchChatDisplay、DrawableChannel、ChatLine 与 ChatTextBar，频道改为本机房间，不接入 osu! 在线服务。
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
        static readonly OverlayColourProvider chatColours = new(OverlayColourScheme.Aquamarine);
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
        int renderedLevel;
        readonly OsuScrollContainer scroll = new() { RelativeSizeAxes = Axes.Both };
        readonly Container messages = new() { RelativeSizeAxes = Axes.X };
        Dictionary<long, MessageRow> entries = [];
        IReadOnlyList<ChatLine>? rendered;
        MessageRow? leading;
        float lastTop;
        double? restoreScroll;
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
                Add(Block(0, 0, w, header, EditorTheme.Heading));
                Add(Glyph(FontAwesome.Solid.Hashtag, 27, 31, 18, accent));
                Add(UiText(Ui.Tr("房间聊天"), 48, 31, 21, bright, true));
                Add(count = UiText("", 155, 31, 14, light));
                Add(new QuietAction(Ui.Tr("展开聊天"), w - 158, 11, 143, 40, () =>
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
            var welcome = UiText(Ui.Tr("还没有消息"), 0, 18, 20, bright, true);
            welcome.Origin = Anchor.Centre;
            empty.Add(welcome);
            var description = UiText(Ui.Tr("选中物件后，可以把它分享给房间成员"), 0, 51, 15, light);
            description.Origin = Anchor.Centre;
            empty.Add(description);

            bottom = new Container { Size = new(w, footer), Anchor = Anchor.BottomLeft, Origin = Anchor.BottomLeft };
            Add(bottom);
            bottom.Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = chatColours.Background5 });
            bottom.Add(hint = UiText(Ui.Tr("本房间保留最近 100 条消息"), 17, 22, 14, light, false, w - 36));
            bottom.Add(share = new QuietAction(Ui.Tr("分享物件"), 9, 4, w - 18, 37, () => Run(() => Send(true)), FontAwesome.Solid.Link, accent, 15));
            bottom.Add(Input = new DialogField
            {
                Position = new(12, drawer ? 10 : 50), Size = new(w - 84, 45), PlaceholderText = Ui.Tr("输入消息，Enter 发送"),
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
            Add(latest = new QuietAction(Ui.Tr("最新消息"), w - 146, -footer - 44, 126, 35, () => endRequested = true,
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
            if ((h != Height || w != width) && AtBottom) endRequested = true;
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
        // DrawableChannel 每个自然分钟显示一次时间。房间还按成员编号合并同一分钟内的连续发言。
        enum Start { Continuation, Sender, Minute, Day }

        static Start Group(ChatLine? previous, ChatLine current)
        {
            if (previous == null) return Start.Day;
            if (previous.Sent / 60000 != current.Sent / 60000)
                return Local(previous).Date == Local(current).Date ? Start.Minute : Start.Day;
            return previous.Member == current.Member ? Start.Continuation : Start.Sender;
        }

        static DateTime Local(ChatLine line) => DateTimeOffset.FromUnixTimeMilliseconds(line.Sent).LocalDateTime;

        sealed partial class MessageRow : Container
        {
            public readonly ChatLine Line;
            public readonly Start Heading;
            public readonly QuietAction? Link;
            public readonly OsuSpriteText TimeLabel, Author;
            readonly string minute, exact;
            readonly bool narrow;
            readonly float baseline;
            readonly Fill shade;
            bool leading;
            public float ContentY => Y + baseline;
            public bool Shaded
            {
                get => shade.Alpha > 0;
                set => shade.Alpha = value ? .045f : 0;
            }

            public MessageRow(ConversationView view, ChatLine line, Start heading)
            {
                Line = line;
                Heading = heading;
                Width = view.width - 14;
                narrow = view.width < 500;
                int x = narrow ? 17 : view.drawer ? 226 : 191;
                int remaining = view.width - x - 30;
                var sent = Local(line);
                minute = sent.ToString("HH:mm", CultureInfo.InvariantCulture);
                exact = sent.ToString("HH:mm:ss", CultureInfo.InvariantCulture);

                int day = heading == Start.Day ? 28 : 0;
                if (day > 0)
                {
                    int dateEnd = narrow ? (int)Width / 2 + 73 : x;
                    Add(Block(14, 14, dateEnd - 150, 1, light, .28f));
                    var date = UiText(sent.ToString(Ui.Tr("yyyy 年 M 月 d 日"), CultureInfo.InvariantCulture), dateEnd - 14, 14, 14, light, true);
                    date.Origin = Anchor.CentreRight;
                    Add(date);
                    Add(Block(dateEnd, 14, Width - dateEnd - 15, 1, light, .28f));
                }
                Add(shade = Block(6, day, Width - 12, 1, light, 0));
                int top = day + (!narrow && heading == Start.Continuation ? 1 : 5);
                var parts = WrapText(line.Text, (int)(remaining / 9.4));
                baseline = top + (!narrow && parts.Length == 0 ? 18 : 12);
                TimeLabel = UiText(minute, narrow ? Width - 15 : 74, baseline, 15, PaletteHex(chatColours.Foreground1));
                var name = line.Name + (line.Member == view.client.Id ? Ui.Tr("  ·  我") : "");
                Author = UiText(name, narrow ? x : x - 14, baseline, 17, view.app.MemberColour(line.Member), true, narrow ? Width - 125 : x - 97);
                TimeLabel.Origin = Anchor.CentreRight;
                if (narrow) top += 24;
                else Author.Origin = Anchor.CentreRight;
                Add(TimeLabel);
                Add(Author);

                foreach (var part in parts)
                {
                    var text = UiText(part, x, top + 12, 18, bright, max: remaining + 5);
                    text.Font = OsuFont.Inter.With(size: 18);
                    Add(text);
                    top += 24;
                }
                if (line.Link != null || line.Review != null)
                {
                    bool audit = line.Review != null;
                    bool cross = !audit && line.Link!.Level != view.app.doc.Level;
                    string caption = audit ? ReviewCaption(line.Review!) : LinkCaption(line.Link!, cross);
                    Link = new QuietAction(caption, x - 3, top + 1, Math.Min(remaining + 6, 422), 34, () => view.OpenLink(line),
                        audit ? FontAwesome.Solid.CodeBranch : cross ? FontAwesome.Solid.Circle : FontAwesome.Solid.Link,
                        audit ? accent : "88D9FF", narrow ? 15 : 17) { Active = true };
                    if (cross) Link.Symbol!.Colour = Col(colours[line.Link!.Level]);
                    Add(Link);
                    top += 37;
                }
                Height = top + (heading == Start.Continuation ? 1 : 5);
                shade.Height = Height - day;
                SetLeading(false, 0);
            }

            // 翻到一组消息中间时，读者仍能在首个可见行左侧看到署名。
            public void SetLeading(bool visible, float offset)
            {
                if (narrow) return;
                leading = visible;
                TimeLabel.Y = Author.Y = Math.Clamp(offset + 12, baseline, Height - 10);
                Author.Alpha = visible || Heading != Start.Continuation ? 1 : 0;
                TimeLabel.Alpha = IsHovered || ShowTime ? 1 : 0;
            }

            bool ShowTime => narrow || leading || Heading is Start.Minute or Start.Day;

            protected override bool OnHover(HoverEvent e)
            {
                TimeLabel.Text = exact;
                TimeLabel.Alpha = 1;
                return false;
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                TimeLabel.Text = minute;
                TimeLabel.Alpha = ShowTime ? 1 : 0;
                base.OnHoverLost(e);
            }
        }

        void OpenLink(ChatLine line) => Run(() =>
        {
            parent?.Close();
            if (!app.ChatDocked || line.Review != null) app.CloseChat();
            else if (Input.HasFocus) GetContainingFocusManager()?.ChangeFocus(null);
            if (line.Review != null) app.RequestReview(line.Review);
            else if (line.Link != null) app.OpenNoteLink(line.Link);
        });

        void ArrangeMessages(IReadOnlyList<ChatLine> list)
        {
            var last = list.LastOrDefault();
            if (AtBottom || serial == 0 || (last?.Member == client.Id && last.Serial != serial))
                endRequested = true;

            // 以视口中的消息编号为锚。裁去最旧的一条时，新首行会补上日期、时间和署名，不能只减去旧行高度。
            var anchor = endRequested ? null : RowAt(restoreScroll ?? scroll.Current);
            leading?.SetLeading(false, 0);
            leading = null;
            double anchorOffset = (anchor?.ContentY ?? 0) - (restoreScroll ?? scroll.Current);
            restoreScroll = null;
            var next = new Dictionary<long, MessageRow>(list.Count);
            ChatLine? previous = null;
            float y = 5;
            bool shaded = false;
            foreach (var line in list)
            {
                if (onlyLinks && line.Link == null && line.Review == null) continue;
                if (next.ContainsKey(line.Serial)) continue;
                var start = Group(previous, line);
                entries.TryGetValue(line.Serial, out var row);
                if (previous == null) shaded = row?.Shaded ?? false;
                else if (start != Start.Continuation) shaded = !shaded;
                if (reflow || row == null || row.Line != line || row.Heading != start ||
                    (line.Link != null && renderedLevel != app.doc.Level))
                {
                    row = new MessageRow(this, line, start);
                    messages.Add(row);
                }
                else entries.Remove(line.Serial);
                row.Shaded = shaded;
                row.Y = y;
                y += row.Height;
                next[line.Serial] = row;
                previous = line;
            }
            foreach (var stale in entries.Values) messages.Remove(stale, true);
            entries = next;
            if (anchor != null && next.TryGetValue(anchor.Line.Serial, out var retained))
            {
                var target = retained.ContentY - anchorOffset;
                if (Math.Abs(target - scroll.Current) > .5) restoreScroll = target;
            }
            contentHeight = y + 5;
            renderedLevel = app.doc.Level;
            rendered = list;
            serial = last?.Serial ?? 0;
            reflow = false;
        }

        MessageRow? RowAt(double position)
        {
            if (rendered == null) return null;
            for (int i = 0; i < rendered.Count; i++)
                if (entries.TryGetValue(rendered[i].Serial, out var row) && row.Y + row.Height > position)
                    return row;
            return null;
        }

        void UpdateLeadingRow()
        {
            // 视口顶部剩余空间不足一行时，将时间和署名移交给下一条。
            var top = (float)scroll.Current;
            if (leading != null && lastTop == top) return;
            lastTop = top;
            var first = RowAt(top + 20);
            if (leading != first) leading?.SetLeading(false, 0);
            leading = first;
            if (first != null) first.SetLeading(true, top - first.Y);
        }

        protected override void Update()
        {
            base.Update();
            if (app.roomClient != client) return;
            if (Active && !Input.HasFocus && Input.Text != app.chatDraft) Input.Text = app.chatDraft;
            var list = client.Messages;
            if (count != null) count.Text = client.Online ? Ui.F($"{client.Lobby?.Members.Length} 在线") : Ui.Tr("重连中");
            var note = app.focus;
            bool canShare = note != null && client.Online && !app.EditingGesture && app.sentEdit == default;
            share.Alpha = canShare ? 1 : 0;
            hint.Alpha = canShare || drawer ? 0 : 1;
            if (drawer)
            {
                share.Width = width < 500 ? 87 : 238;
                share.X = width - share.Width - 76;
                Input.Width = width - (canShare ? share.Width + 95 : 84);
            }
            hint.Text = client.Online ? Ui.Tr("本房间保留最近 100 条消息") : Ui.Tr("连接中断，草稿已保留");
            if (canShare) share.Title.Text = width < 500 ? Ui.Tr("分享") : Ui.F($"附带 {Ui.Tr(note!.Kind)} 发送    ·    {Stamp(note.Time)}");
            if (reflow || rendered != list || renderedLevel != app.doc.Level) ArrangeMessages(list);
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
            else if (restoreScroll is double target)
                scroll.ScrollTo(Math.Clamp(target, 0, scroll.ScrollableExtent), false);
            restoreScroll = null;
            UpdateLeadingRow();
            if (Active && AtBottom && !onlyLinks) app.chatRead = serial;
            latest.Alpha = !AtBottom && entries.Count > 0 ? 1 : 0;
        }
        protected override bool OnMouseDown(MouseDownEvent e) => true;
        protected override bool OnScroll(ScrollEvent e) => true;
    }
}
#endif
