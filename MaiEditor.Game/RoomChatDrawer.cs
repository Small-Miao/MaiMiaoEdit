// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// 适配 Osu_Miao 的 ChatOverlay。保留底部锚点、拖动高度、粉色主题和出入动画，频道只取本机房间。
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
        readonly QuietAction all, links;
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
            var theme = new OverlayColourProvider(OverlayColourScheme.Pink);
            string accent = PaletteHex(theme.Highlight1), light = PaletteHex(theme.Light1);
            Depth = -40;
            Anchor = Origin = Anchor.BottomCentre;
            Masking = true;
            CornerRadius = 7;
            Size = new(app.W, app.H * app.cfg.ChatHeight);
            Y = Height;
            Alpha = 0;
            Add(new osu.Framework.Graphics.Shapes.Box { RelativeSizeAxes = Axes.Both, Colour = theme.Background4 });
            Add(new osu.Framework.Graphics.Shapes.Box { RelativeSizeAxes = Axes.X, Height = header, Colour = theme.Background3 });
            Add(Glyph(FontAwesome.Solid.Comments, 25, 20, 21, accent));
            Add(UiText("聊天", 47, 20, 21, bright, true));
            Add(Glyph(FontAwesome.Solid.Hashtag, sidebar + 22, 20, 15, accent));
            Add(caption = UiText("", sidebar + 42, 20, 17, light, true, 375));
            Add(handle = new Container { Anchor = Anchor.TopCentre, Origin = Anchor.TopCentre, Size = new(196, header) });
            handle.Add(Block(46, 15, 104, 2, light, .6f));
            handle.Add(Block(46, 22, 104, 2, light, .6f));
            Add(new QuietAction("房间", -168, 2, 106, 36, () => app.Safe(app.RoomPanel), FontAwesome.Solid.Users, light)
                { Anchor = Anchor.TopRight });
            Add(new QuietAction("", -56, 2, 48, 36, app.CloseChat, FontAwesome.Solid.ChevronDown, bright) { Anchor = Anchor.TopRight });
            Add(list = new Container { Position = new(0, header), Width = sidebar, Masking = true });
            list.Add(new osu.Framework.Graphics.Shapes.Box { RelativeSizeAxes = Axes.Both, Colour = theme.Background5 });
            list.Add(all = new QuietAction("全部消息", 9, 10, 172, 40, () => Filter(false), FontAwesome.Solid.Hashtag, accent) { Active = true });
            list.Add(links = new QuietAction("谱面链接", 9, 53, 172, 40, () => Filter(true), FontAwesome.Solid.Link, light));
            list.Add(Block(18, 104, 154, 1, light, .23f));
            list.Add(status = UiText("", 20, 127, 15, light, true));
            for (int i = 0; i < people.Length; i++)
                list.Add(people[i] = UiText("", 22, 153 + i * 25, 16, bright, true, 153));
            Add(Chat = new ConversationView(app, client, app.W - (int)sidebar, (int)(Height - header)) { Position = new(sidebar, header) });
        }

        public void Filter(bool onlyLinks)
        {
            all.Active = !onlyLinks;
            links.Active = onlyLinks;
            Chat.Filter(onlyLinks);
        }

        public void Display(bool show)
        {
            Width = app.W;
            Height = Math.Max(334, app.H * app.cfg.ChatHeight);
            list.Height = Height - header;
            Chat.ResizeToArea((int)(Width - sidebar), (int)list.Height);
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
            caption.Text = app.title;
            var members = client.Lobby?.Members ?? [];
            status.Text = client.Online ? $"在线成员    {members.Length} / 8" : "正在重连…";
            for (int i = 0; i < people.Length; i++)
            {
                var tag = people[i];
                if (i >= members.Length) { tag.Alpha = 0; continue; }
                var member = members[i];
                tag.Y = 153 + i * Math.Clamp((list.Height - 166) / 7, 18, 25);
                tag.Alpha = member.Cursor == null ? .82f : 1;
                tag.Text = (member.Id == client.Id ? "我   " : "") + member.Name;
                tag.Colour = Col(app.MemberColour(member.Id));
            }
        }
        protected override bool OnMouseDown(MouseDownEvent e)
        {
            var p = ToLocalSpace(e.ScreenSpaceMousePosition);
            capture = e.Button == osuTK.Input.MouseButton.Left && p.Y <= header && Math.Abs(p.X - Width / 2) <= handle.Width / 2;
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
