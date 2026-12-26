// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// 适配 Osu_Miao 的 ChatOverlay。保留拖动高度和出入动画，支持停靠到右侧属性栏，频道只取本机房间。
#if !ANDROID
using MaiEditor.Collaboration;
using osu.Framework.Input.Events;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;

namespace MaiEditor;

public partial class Studio
{
    sealed partial class ChatDrawer : Container
    {
        const float sidebar = 190, header = 40;
        const int transition = 500;
        readonly Studio app;
        readonly RoomClient client;
        readonly QuietAction all, links, dockButton, dockLinks, dockTitle;
        readonly Container dockHeader, bottomHeader;
        readonly OsuSpriteText caption, status;
        readonly OsuSpriteText[] people = new OsuSpriteText[8];
        readonly Container list;
        readonly Container handle;
        public readonly ConversationView Chat;
        bool showing, capture, wantFocus;
        float initial;

        public ChatDrawer(Studio app, RoomClient client)
        {
            this.app = app;
            this.client = client;
            var theme = new OverlayColourProvider(OverlayColourScheme.Aquamarine);
            string accent = PaletteHex(theme.Highlight1), light = PaletteHex(theme.Light1);
            Anchor = Origin = Anchor.BottomRight;
            Masking = true;
            CornerRadius = 7;
            Size = new(app.W, app.H * app.cfg.ChatHeight);
            Y = Height;
            Alpha = 0;
            Add(new osu.Framework.Graphics.Shapes.Box { RelativeSizeAxes = Axes.Both, Colour = theme.Background4 });
            Add(new osu.Framework.Graphics.Shapes.Box { RelativeSizeAxes = Axes.X, Height = header, Colour = theme.Background3 });
            Add(bottomHeader = new Container { RelativeSizeAxes = Axes.X, Height = header });
            bottomHeader.Add(Glyph(FontAwesome.Solid.Comments, 25, 20, 21, accent));
            bottomHeader.Add(UiText(Ui.Tr("聊天"), 47, 20, 21, bright, true));
            bottomHeader.Add(Glyph(FontAwesome.Solid.Hashtag, sidebar + 22, 20, 15, accent));
            bottomHeader.Add(caption = UiText("", sidebar + 42, 20, 17, light, true, 375));
            bottomHeader.Add(handle = new Container { Anchor = Anchor.TopCentre, Origin = Anchor.TopCentre, Size = new(196, header) });
            handle.Add(Block(46, 15, 104, 2, light, .6f));
            handle.Add(Block(46, 22, 104, 2, light, .6f));
            bottomHeader.Add(new QuietAction(Ui.Tr("房间"), -168, 2, 106, 36, () => app.Safe(app.RoomPanel), FontAwesome.Solid.Users, light)
                { Anchor = Anchor.TopRight });
            bottomHeader.Add(new QuietAction("", -56, 2, 48, 36, app.CloseChat, FontAwesome.Solid.ChevronDown, bright) { Anchor = Anchor.TopRight });
            bottomHeader.Add(dockButton = new QuietAction(Ui.Tr("停靠到右侧"), -330, 2, 156, 36, () => app.Safe(() => app.DockChat(true)),
                FontAwesome.Solid.Columns, accent) { Anchor = Anchor.TopRight });
            Add(dockHeader = new Container { RelativeSizeAxes = Axes.X, Height = header });
            dockHeader.Add(new QuietAction(Ui.Tr("属性"), 6, 2, 70, 36, app.CloseChat, null, light, 16, true));
            dockHeader.Add(dockTitle = new QuietAction(Ui.Tr("聊天"), 80, 2, 100, 36, () => Filter(false), null, accent, 16, true) { Active = true });
            dockHeader.Add(dockLinks = new QuietAction(Ui.Tr("链接"), 184, 2, 76, 36, () => Filter(true), null, light, 16, true));
            dockHeader.Add(Block(264, 8, 1, 24, light, .28f));
            dockHeader.Add(new QuietAction(Ui.Tr("底部"), 270, 2, 84, 36, () => app.Safe(() => app.DockChat(false)),
                FontAwesome.Solid.ChevronDown, light, 15) { TooltipText = Ui.Tr("切换到底部抽屉") });
            Add(list = new Container { Position = new(0, header), Width = sidebar, Masking = true });
            list.Add(new osu.Framework.Graphics.Shapes.Box { RelativeSizeAxes = Axes.Both, Colour = theme.Background5 });
            list.Add(all = new QuietAction(Ui.Tr("全部消息"), 9, 10, 172, 40, () => Filter(false), FontAwesome.Solid.Hashtag, accent) { Active = true });
            list.Add(links = new QuietAction(Ui.Tr("谱面链接"), 9, 53, 172, 40, () => Filter(true), FontAwesome.Solid.Link, light));
            list.Add(Block(18, 104, 154, 1, light, .23f));
            list.Add(status = UiText("", 20, 127, 15, light, true));
            for (int i = 0; i < people.Length; i++)
                list.Add(people[i] = UiText("", 22, 153 + i * 25, 16, bright, true, 153));
            Add(Chat = new ConversationView(app, client, app.W - (int)sidebar, (int)(Height - header)) { Position = new(sidebar, header) });
        }

        public void Filter(bool onlyLinks)
        {
            all.Active = dockTitle.Active = !onlyLinks;
            links.Active = dockLinks.Active = onlyLinks;
            Chat.Filter(onlyLinks);
        }

        public void Display(bool show)
        {
            bool docked = app.cfg.DockChat && app.CanDockChat;
            Width = docked ? 360 : app.W;
            Height = docked ? app.workHeight : Math.Max(334, app.H * app.cfg.ChatHeight);
            list.Height = Height - header;
            list.Alpha = bottomHeader.Alpha = docked ? 0 : 1;
            dockHeader.Alpha = docked ? 1 : 0;
            dockButton.Alpha = app.CanDockChat ? 1 : 0;
            Chat.X = docked ? 0 : sidebar;
            Chat.ResizeToArea((int)(Width - Chat.X), (int)list.Height);
            if (show == showing) return;
            showing = wantFocus = show;
            if (show)
                this.MoveToY(0, transition, Easing.OutQuint).FadeIn(transition, Easing.OutQuint);
            else
            {
                if (Chat.Input.HasFocus) GetContainingFocusManager()?.ChangeFocus(null);
                this.MoveToY(Height, transition, Easing.InSine).FadeOut(transition, Easing.InSine);
            }
        }

        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();
            if (!showing || app.modal || app.settings != null) return;
            if (wantFocus && Alpha > .2f && Chat.Input.IsLoaded)
            {
                GetContainingFocusManager()?.ChangeFocus(Chat.Input);
                wantFocus = !Chat.Input.HasFocus;
            }
            if (dockHeader.Alpha > 0)
            {
                dockTitle.Title.Text = app.lastUnread > 0 ? Ui.F($"聊天 ({app.lastUnread})") : Ui.Tr("聊天");
                return;
            }
            caption.Text = app.title;
            var members = client.Lobby?.Members ?? [];
            status.Text = client.Online ? Ui.F($"在线成员    {members.Length} / 8") : Ui.Tr("正在重连…");
            for (int i = 0; i < people.Length; i++)
            {
                var tag = people[i];
                if (i >= members.Length) { tag.Alpha = 0; continue; }
                var member = members[i];
                tag.Y = 153 + i * Math.Clamp((list.Height - 166) / 7, 18, 25);
                tag.Alpha = member.Cursor == null ? .82f : 1;
                tag.Text = (member.Id == client.Id ? Ui.Tr("我   ") : "") + member.Name;
                tag.Colour = Col(app.MemberColour(member.Id));
            }
        }
        protected override bool OnMouseDown(MouseDownEvent e)
        {
            var p = ToLocalSpace(e.ScreenSpaceMousePosition);
            capture = bottomHeader.Alpha > 0 && e.Button == osuTK.Input.MouseButton.Left && p.Y <= header && Math.Abs(p.X - Width / 2) <= handle.Width / 2;
            return true;
        }
        protected override bool OnDragStart(DragStartEvent e)
        {
            initial = app.cfg.ChatHeight;
            return capture;
        }
        protected override void OnDrag(DragEvent e)
        {
            if (!capture || !showing) return;
            float distance = app.stage.ToLocalSpace(e.ScreenSpaceMousePosition).Y - app.stage.ToLocalSpace(e.ScreenSpaceMouseDownPosition).Y;
            app.cfg.ChatHeight = Math.Clamp(initial - distance / app.H, Math.Max(.28f, 334f / app.H), .78f);
            app.saveAt = app.Clock.CurrentTime + 650;
        }
        protected override void OnDragEnd(DragEndEvent e) => capture = false;
        protected override bool OnScroll(ScrollEvent e) => true;
    }
}
#endif
