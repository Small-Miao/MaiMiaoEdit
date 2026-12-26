#if !ANDROID
using MaiEditor.Collaboration;
using osu.Framework.Input.Events;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osuTK.Input;
namespace MaiEditor;

public partial class Studio
{
    // 讨论与谱面保持同时可见。只有确认删除或丢弃草稿时才打断当前编辑。
    sealed partial class DiscussionPanel : Container
    {
        readonly Studio app;
        readonly ReviewState state;
        public readonly ReviewMark Root;
        public readonly bool IsEditing, ViewerMode;
        public readonly DialogField? Input;
        readonly QuietAction? author;
        readonly OsuScrollContainer log;
        readonly OsuSpriteText? warning;
        bool takeFocus, toEnd;
        const int offset = 18;
        const int inner = reviewSide - 2 * offset;

        public DiscussionPanel(Studio app, ReviewState state, ReviewMark root)
        {
            this.app = app;
            log = new ReviewScroll(app) { RelativeSizeAxes = Axes.Both };
            this.state = state;
            Root = root;
            IsEditing = state.Editing;
            ViewerMode = app.ReviewReadOnly;
            RelativeSizeAxes = Axes.Both;
            bool creating = state.Writing;
            Add(Block(0, 0, reviewSide, 63, EditorTheme.Heading));
            Add(new QuietAction(Ui.Tr("返回列表"), 9, 10, 144, 43, () => app.FinishDiscussion(), FontAwesome.Solid.ChevronLeft, cyan, 17));
            if (!creating && !ViewerMode && !IsEditing)
            {
                Add(new QuietAction(root.Resolved ? Ui.Tr("重新打开") : Ui.Tr("解决"), reviewSide - 189, 11, 128, 41, () =>
                {
                    if (state.HasDraft) { Warn(Ui.Tr("请先发送或清空草稿")); return; }
                    app.Safe(() => app.UpdateMark(state, root with { Resolved = !root.Resolved }));
                }, root.Resolved ? FontAwesome.Solid.Redo : FontAwesome.Solid.Check, root.Resolved ? muted : cyan));
                Add(new QuietAction("", reviewSide - 60, 10, 45, 43,
                    () => app.Safe(() => app.DiscussionOptions(state, root, new(app.W - 272, NoteTracks.Bottom + 55))),
                    FontAwesome.Solid.EllipsisH, muted));
            }
            string lane = root.Lane == 0 ? Ui.Tr("播放位置") : Ui.F($"{root.Lane} 轨");
            string where = $"{levels[root.Level]}   ·   {(root.Old ? Ui.Tr("原稿") : Ui.Tr("新版"))}   ·   {Stamp(root.Time)}   ·   {lane}";
            Add(new QuietAction(where, offset, 79, inner, 41, () => app.Safe(() => app.JumpToMark(root)),
                FontAwesome.Solid.Crosshairs, root.Old ? oldTint : cyan, 16) { Active = true });
            string subject = root.Subject == "" ? Ui.Tr("点击时间返回标注位置") : root.Subject;
            if (root.Occurrence > 0) subject += Ui.F($"   ·   同拍第 {root.Occurrence + 1} 个");
            Add(UiText(subject, offset + 6, 141, 16, muted, false, inner - 10));
            Add(Block(offset, 162, inner, 1, line));
            int footer = ViewerMode ? 60 : 155;
            Add(new Container
            {
                RelativeSizeAxes = Axes.Both, Padding = new MarginPadding { Top = 170, Bottom = footer },
                Child = log
            });
            var flow = new FillFlowContainer
            {
                AutoSizeAxes = Axes.Y, RelativeSizeAxes = Axes.X, Direction = FillDirection.Vertical,
                Padding = new MarginPadding { Horizontal = offset, Vertical = 12 }, Spacing = new(0, 7)
            };
            log.Add(flow);
            if (creating)
            {
                var heading = UiText(Ui.Tr("新批注"), 0, 0, 23, bright, true);
                heading.Origin = Anchor.TopLeft;
                flow.Add(heading);
                flow.Add(Message(Ui.Tr("写下改动建议。你可以留在这里修改新版，讨论会保留当前标注的位置。"), muted));
            }
            else
            {
                AddEntry(flow, root.Author, root.Created, root.Text, root.Resolved ? muted : gold, root.Resolved ? Ui.Tr("已解决") : "");
                foreach (var reply in root.Replies ?? []) AddEntry(flow, reply.Author, reply.Created, reply.Text, cyan, "");
            }
            Add(new osu.Framework.Graphics.Shapes.Box
            {
                Anchor = Anchor.BottomLeft, Origin = Anchor.BottomLeft, RelativeSizeAxes = Axes.X,
                Height = footer, Colour = Col(EditorTheme.Base)
            });
            if (ViewerMode)
            {
                var tip = UiText(Ui.Tr("旁观模式    ·    仅查看"), offset, -30, 16, muted);
                tip.Anchor = Anchor.BottomLeft;
                Add(tip);
                return;
            }
            var bottom = new Container { Width = reviewSide, Height = footer, Anchor = Anchor.BottomLeft, Origin = Anchor.BottomLeft };
            Add(bottom);
            bottom.Add(author = new QuietAction(Ui.Tr("署名"), 10, 7, inner - 110, 36, () =>
            {
                if (!app.InRoom && !IsEditing)
                    app.Input(Ui.Tr("审阅署名"), app.reviewer, value => app.reviewer = Nickname(value));
            }, app.InRoom || IsEditing ? FontAwesome.Solid.User : FontAwesome.Solid.UserEdit, bright));
            bottom.Add(Input = new DialogField
            {
                Position = new(offset, 48), Size = new(inner, 43), Text = state.Draft,
                LengthLimit = 480, PlaceholderText = creating ? Ui.Tr("在这里写下建议…") : IsEditing ? Ui.Tr("修改批注…") : Ui.Tr("回复这条讨论…"),
                SelectAllOnFocus = false, CommitOnFocusLost = false, ReleaseFocusOnCommit = false,
                Cancel = () => GetContainingFocusManager()?.ChangeFocus(null)
            });
            Input.Current.BindValueChanged(e =>
            {
                if (state.Conversation == Root && IsEditing == state.Editing) state.Draft = e.NewValue;
            });
            Input.OnCommit += (_, _) => Send();
            bottom.Add(warning = UiText(Ui.Tr("Enter 发送  ·  仅保存在审阅中"), offset, 121, 14, muted, false, inner - 129));
            bottom.Add(new QuietAction(creating ? Ui.Tr("发布") : IsEditing ? Ui.Tr("完成") : Ui.Tr("回复"), reviewSide - offset - 113, 101, 113, 40,
                Send, IsEditing ? FontAwesome.Solid.Check : FontAwesome.Solid.PaperPlane, cyan, 17) { Active = true });
            takeFocus = creating || IsEditing;
            toEnd = !takeFocus && root.Replies?.Length > 1;
        }

        static TextFlowContainer Message(string text, string tint)
        {
            var words = new TextFlowContainer { RelativeSizeAxes = Axes.X, AutoSizeAxes = Axes.Y, Padding = new MarginPadding { Left = 8, Right = 10 } };
            words.AddText(text, s => { s.Font = OsuFont.GetFont(size: 19); s.Colour = Col(tint); });
            return words;
        }
        static void AddEntry(FillFlowContainer flow, string name, long time, string text, string colour, string tag)
        {
            var header = new Container { RelativeSizeAxes = Axes.X, Height = 47 };
            var avatar = new CircularContainer { Position = new(4, 4), Masking = true, Size = new(38) };
            avatar.Add(Block(0, 0, 38, 38, colour, .19f));
            var initial = UiText(System.Globalization.StringInfo.GetNextTextElement(name), 19, 19, 18, colour, true);
            initial.Origin = Anchor.Centre;
            avatar.Add(initial);
            header.Add(avatar);
            header.Add(UiText(name, 54, 23, 18, colour, true, 154));
            if (time != 0) tag += "  " + DateTimeOffset.FromUnixTimeMilliseconds(time).ToLocalTime().ToString("MM/dd HH:mm");
            var date = UiText(tag.Trim(), -5, 23, 14, muted);
            date.Anchor = Anchor.TopRight;
            date.Origin = Anchor.CentreRight;
            header.Add(date);
            flow.Add(header);
            flow.Add(Message(text, bright));
            flow.Add(new Container { Width = inner, Height = 22, Child = Block(7, 16, inner - 14, 1, line) });
        }

        void Warn(string error)
        {
            if (warning == null) return;
            warning.Text = error;
            warning.Colour = Col(gold);
        }
        void Send()
        {
            if (app.modal || Input == null) return;
            try { app.SubmitDiscussion(state, Root, Input.Text); }
            catch (Exception e) { Warn(e.Message); }
        }
        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();
            if (author != null) author.Title.Text = IsEditing ? Root.Author : app.DiscussionAuthor;
            if (app.modal || app.settings != null || app.ChatVisible) return;
            if (takeFocus && Input is { IsPresent: true, IsLoaded: true })
            {
                GetContainingFocusManager()?.ChangeFocus(Input);
                takeFocus = !Input.HasFocus;
            }
            if (toEnd && log.ScrollableExtent > 0)
            {
                log.ScrollToEnd();
                toEnd = false;
            }
        }
        protected override bool OnMouseDown(MouseDownEvent e) => true;
    }
}
#endif
