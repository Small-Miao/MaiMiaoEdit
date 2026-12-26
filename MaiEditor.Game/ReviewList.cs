// 只创建视口内的卡片。完整谱面有几万处差异时仍可连续滚动，不为屏外物件分配控件。
#if !ANDROID
using MaiEditor.Collaboration;
using osu.Framework.Input.Events;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using Fill = osu.Framework.Graphics.Shapes.Box;
namespace MaiEditor;

public partial class Studio
{
    const int reviewSide = 416, reviewRowHeight = 79;
    int ReviewLeft => W - reviewSide;
    int ReviewListTop => NoteTracks.Bottom + 124;
    ReviewDock? reviewDock;
    bool ReviewTyping => Reviewing && reviewDock?.Topic?.Input?.HasFocus == true;

    void SyncReviewDock()
    {
        if (!Reviewing || full)
        {
            if (reviewDock != null)
            {
                if (reviewDock.Topic?.Input?.HasFocus == true) GetContainingFocusManager()?.ChangeFocus(null);
                stage.Remove(reviewDock, true);
                reviewDock = null;
            }
            if (!Reviewing) heldOriginal = false;
            return;
        }
        if (reviewDock == null) stage.Add(reviewDock = new ReviewDock(this));
        reviewDock.Refresh(review!);
        reviewDock.X = ReviewLeft + DrawerOffset(ReviewLeft);
    }

    // 框架默认用 PageUp / PageDown 滚动悬停的列表。审阅中交还给可配置的导航命令。
    sealed partial class ReviewScroll(Studio app) : OsuScrollContainer
    {
        protected override bool OnKeyDown(KeyDownEvent e) => app.MatchKey(Chord(e)) == null && base.OnKeyDown(e);
    }

    sealed partial class ReviewDock : Container
    {
        readonly Studio app;
        readonly Container listing = new() { RelativeSizeAxes = Axes.Both };
        readonly Container virtualList = new() { RelativeSizeAxes = Axes.X };
        public readonly OsuScrollContainer Scroll;
        readonly List<ChangeCard> visible = [];
        readonly OsuSpriteText title, detail, counter, emptyHeading, emptyDetail;
        readonly QuietAction[] categories = new QuietAction[3];
        readonly QuietAction filter, previous, next, save, compare;
        readonly Container empty;
        public DiscussionPanel? Topic;
        ReviewState? bound;
        ReviewRow[]? rows;
        int navigation = -1;
        int target = -1;

        public ReviewDock(Studio app)
        {
            this.app = app;
            Width = reviewSide;
            Depth = -4;
            Masking = true;
            Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = Col(EditorTheme.Base) });
            Add(listing);
            listing.Add(Block(0, 0, reviewSide, 65, EditorTheme.Heading));
            listing.Add(title = UiText(Ui.Tr("审阅"), 21, 33, 25, bright, true));
            listing.Add(detail = UiText("", 106, 33, 15, muted, false, 127));
            listing.Add(save = new QuietAction(Ui.Tr("保存"), 237, 12, 108, 41, () => Run(app.SaveReviewDialog),
                FontAwesome.Solid.Save, cyan, 17) { Active = true });
            listing.Add(new QuietAction("", 352, 12, 49, 41, () => Run(app.ReviewOptions), FontAwesome.Solid.EllipsisH, bright));
            for (int i = 0; i < categories.Length; i++)
            {
                int k = i;
                listing.Add(categories[i] = new QuietAction("", 12 + 114 * k, 74, 109, 39, () => Run(() =>
                    app.FilterReview((ReviewFilter)k)), null, k == 2 ? gold : cyan, 16, true));
            }
            listing.Add(filter = new QuietAction("", 357, 74, 46, 39, () => Run(app.FilterMenu), FontAwesome.Solid.Filter, muted));
            Scroll = new ReviewScroll(app) { RelativeSizeAxes = Axes.Both, ScrollbarOverlapsContent = true };
            listing.Add(new Container
            {
                RelativeSizeAxes = Axes.Both, Padding = new MarginPadding { Top = 124, Bottom = 65 }, Child = Scroll
            });
            Scroll.Add(virtualList);
            listing.Add(empty = new Container { Anchor = Anchor.Centre, Origin = Anchor.Centre, Size = new(reviewSide, 213) });
            empty.Add(Glyph(FontAwesome.Regular.CheckCircle, reviewSide / 2, 26, 42, cyan));
            empty.Add(emptyHeading = UiText("", reviewSide / 2, 84, 20, bright, true));
            empty.Add(emptyDetail = UiText("", reviewSide / 2, 117, 16, muted));
            emptyHeading.Origin = emptyDetail.Origin = Anchor.Centre;
            empty.Add(compare = new QuietAction(Ui.Tr("选择原稿"), 124, 155, 168, 44, () => Run(app.PickBaseline),
                FontAwesome.Solid.FolderOpen, cyan, 17) { Active = true });
            var footer = new Container { Anchor = Anchor.BottomLeft, Origin = Anchor.BottomLeft, Size = new(reviewSide, 65) };
            listing.Add(footer);
            footer.Add(Block(0, 0, reviewSide, 1, line));
            footer.Add(previous = new QuietAction(Ui.Tr("上一处"), 12, 11, 123, 43, () => Run(() => app.ReviewStep(-1)),
                FontAwesome.Solid.ChevronUp, cyan));
            footer.Add(counter = UiText("", reviewSide / 2, 32, 15, muted, true));
            counter.Origin = Anchor.Centre;
            footer.Add(next = new QuietAction(Ui.Tr("下一处"), reviewSide - 126, 11, 114, 43, () => Run(() => app.ReviewStep(1)),
                FontAwesome.Solid.ChevronDown, cyan));
        }

        void Run(Action work)
        {
            if (!app.Reviewing || app.modal || app.full || app.settings != null || app.EditingGesture || app.ChatVisible) return;
            app.Safe(work);
        }
        public void Refresh(ReviewState state)
        {
            Position = new(app.ReviewLeft, NoteTracks.Bottom);
            Height = app.workHeight;
            var marker = state.Conversation;
            if (Topic != null && (state != bound || !ReferenceEquals(Topic.Root, marker) ||
                Topic.IsEditing != state.Editing || Topic.ViewerMode != app.ReviewReadOnly))
            {
                if (Topic.Input?.HasFocus == true) GetContainingFocusManager()?.ChangeFocus(null);
                Remove(Topic, true);
                Topic = null;
            }
            bound = state;
            listing.Alpha = marker == null ? 1 : 0;
            if (marker != null)
            {
                if (Topic == null)
                {
                    Add(Topic = new DiscussionPanel(app, state, marker));
                    Topic.FadeInFromZero(150, Easing.OutQuint);
                }
                return;
            }
            bool viewer = app.ReviewReadOnly;
            title.Text = app.ReviewDirty ? Ui.Tr("审阅  *") : Ui.Tr("审阅");
            save.Alpha = viewer ? 0 : 1;
            save.Active = app.ReviewDirty;
            save.Title.Colour = Col(app.ReviewDirty ? cyan : muted);
            if (rows != state.Rows || navigation != state.Navigation)
            {
                bool listChanged = rows != state.Rows;
                rows = state.Rows;
                navigation = state.Navigation;
                target = state.Index >= 0 ? state.Index : listChanged ? 0 : -1;
                counter.Text = state.Index < 0 ? Ui.F($"共 {rows.Length} 项") : $"{state.Index + 1}  /  {rows.Length}";
                previous.Alpha = next.Alpha = rows.Length == 0 ? .35f : 1;
                detail.Text = Ui.F($"{state.Threads.Count(m => !m.Resolved)} 条待解决");
                categories[0].Title.Text = Ui.Tr("全部");
                categories[1].Title.Text = state.Filter == ReviewFilter.Deleted ? Ui.F($"删除  {rows.Length}") : Ui.F($"改动  {state.Changes.Length}");
                categories[2].Title.Text = state.Filter == ReviewFilter.Unresolved ? Ui.F($"待解决  {rows.Length}") : Ui.F($"讨论  {state.Threads.Length}");
                int selected = state.Filter switch { ReviewFilter.Unresolved => 2, ReviewFilter.Deleted => 1, _ => (int)state.Filter };
                for (int i = 0; i < 3; i++) categories[i].Active = selected == i;
                filter.Active = state.Filter is ReviewFilter.Unresolved or ReviewFilter.Deleted;
                empty.Alpha = rows.Length == 0 ? 1 : 0;
                bool comments = selected == 2;
                emptyHeading.Text = state.Filter switch
                {
                    ReviewFilter.Unresolved => Ui.Tr("全部讨论已解决"),
                    ReviewFilter.Deleted => Ui.Tr("没有删除的物件"),
                    ReviewFilter.Discussions => Ui.Tr("还没有批注"),
                    _ => Ui.Tr("当前难度没有改动")
                };
                emptyDetail.Text = comments ? Ui.Tr("在谱面上右键或点「写批注」") : Ui.Tr("直接编辑新版，或选择另一张谱面对照");
                compare.Alpha = comments || viewer || filter.Active ? 0 : 1;
            }
        }

        protected override void UpdateAfterChildren()
        {
            base.UpdateAfterChildren();
            if (Topic != null || rows == null || bound == null || Scroll.DrawHeight < 1) return;
            if (virtualList.Height != rows.Length * reviewRowHeight)
                virtualList.Height = rows.Length * reviewRowHeight;
            if (target >= 0 && Scroll.ScrollableExtent + Scroll.DrawHeight + 1 >= virtualList.Height)
            {
                int top = target * reviewRowHeight;
                if (top < Scroll.Current || top + reviewRowHeight > Scroll.Current + Scroll.DrawHeight)
                    Scroll.ScrollTo(Math.Clamp(top - 1.5 * reviewRowHeight, 0, Scroll.ScrollableExtent), false);
                target = -1;
            }
            int first = Math.Max(0, (int)(Scroll.Current / reviewRowHeight) - 1);
            int count = Math.Min(rows.Length - first, (int)Math.Ceiling(Scroll.DrawHeight / reviewRowHeight) + 3);
            for (int i = 0; i < count; i++)
            {
                if (i == visible.Count)
                {
                    var card = new ChangeCard(r => Run(() => app.OpenReviewRow(r)));
                    visible.Add(card);
                    virtualList.Add(card);
                }
                visible[i].Bind(rows[first + i], first + i, first + i == bound.Index);
            }
            for (int i = Math.Max(0, count); i < visible.Count; i++) visible[i].Alpha = 0;
        }
        protected override bool OnMouseDown(MouseDownEvent e) => true;
        protected override bool OnScroll(ScrollEvent e) => true;
    }

    sealed partial class ChangeCard : OsuClickableContainer
    {
        readonly Fill emphasis, stripe;
        readonly OsuSpriteText badge, time, lane, caption;
        readonly SpriteIcon type;
        ReviewRow? row;
        bool chosen;
        public ChangeCard(Action<ReviewRow> select)
        {
            Size = new(reviewSide - 34, reviewRowHeight - 6);
            X = 14;
            Masking = true;
            CornerRadius = 7;
            Action = () => { if (row != null && Alpha > 0) select(row); };
            Add(emphasis = Block(0, 0, Width, Height, bright, .05f));
            Add(stripe = Block(0, 0, 4, Height, bright));
            Add(type = Glyph(FontAwesome.Solid.Plus, 23, 21, 14));
            Add(badge = UiText("", 39, 21, 16, bright, true));
            Add(time = UiText("", 112, 21, 17, bright, true));
            Add(lane = UiText("", Width - 17, 21, 15, muted, false, 131));
            lane.Origin = Anchor.CentreRight;
            Add(caption = UiText("", 17, 50, 17, bright, false, Width - 35));
        }

        public void Bind(ReviewRow item, int index, bool selected)
        {
            Alpha = 1;
            Y = index * reviewRowHeight;
            if (ReferenceEquals(row, item) && selected == chosen) return;
            row = item;
            chosen = selected;
            var colour = Col(item.Tint);
            stripe.Colour = badge.Colour = type.Colour = colour;
            stripe.Alpha = selected ? 1 : 0;
            emphasis.Colour = selected ? colour : Col(bright);
            emphasis.ClearTransforms();
            emphasis.Alpha = selected ? .14f : IsHovered ? .095f : .043f;
            badge.Text = item.Title;
            time.Text = Stamp(item.Time);
            lane.Text = item.Lane == 0 ? "" : Ui.F($"第 {item.Lane} 轨");
            if (item.Mark is { } mark)
            {
                type.Icon = mark.Resolved ? FontAwesome.Solid.Check : FontAwesome.Solid.Comment;
                lane.Text = mark.Author;
                caption.Text = mark.Replies?.Length > 0 ? Ui.F($"[{mark.Replies.Length} 条回复]   {mark.Text}") : mark.Text;
                return;
            }
            var change = item.Change!;
            type.Icon = change.Kind switch
            {
                ChangeKind.Removed => FontAwesome.Solid.Minus,
                ChangeKind.Added => FontAwesome.Solid.Plus,
                ChangeKind.Moved => FontAwesome.Solid.ArrowsAltH,
                ChangeKind.Timing => FontAwesome.Solid.Music,
                ChangeKind.Field => FontAwesome.Solid.InfoCircle,
                _ => FontAwesome.Solid.PencilAlt
            };
            static string Abbreviate(ChartPoint? point, int length) => ShortReviewText(point?.Raw ?? "", length);
            caption.Text = change.Before == null ? Abbreviate(change.After, 40) :
                change.After == null ? Abbreviate(change.Before, 40) :
                change.Kind == ChangeKind.Moved ? $"{Abbreviate(change.Before, 11)}   {Stamp(change.Before.Time)}   →   {Stamp(change.After.Time)}" :
                $"{Abbreviate(change.Before, 16)}   →   {Abbreviate(change.After, 16)}";
        }
        protected override bool OnHover(HoverEvent e)
        {
            emphasis.FadeTo(chosen ? .2f : .1f, 80, Easing.OutQuint);
            return base.OnHover(e);
        }
        protected override void OnHoverLost(HoverLostEvent e)
        {
            emphasis.FadeTo(chosen ? .14f : .043f, 180, Easing.OutQuint);
            base.OnHoverLost(e);
        }
    }
}
#endif
