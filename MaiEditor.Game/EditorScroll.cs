#if !WEB
using osu.Framework.Input.Events;
using osuTK.Input;
using Fill = osu.Framework.Graphics.Shapes.Box;
#endif

namespace MaiEditor;

public partial class Studio
{
    // 列表按整行滚动。用同一组尺寸计算可见滑块和反向映射，首末行都能到达。
    readonly record struct RowTrack(int Total, int Rows, float Length)
    {
        public int Last => Math.Max(0, Total - Rows);
        public float Thumb => Last == 0 ? Length : Math.Clamp(Length * Rows / Total, Math.Min(24, Length), Length);
        public float Top(int first) => Last == 0 ? 0 : (Length - Thumb) * Math.Clamp(first, 0, Last) / Last;
        public float Grab(float y, int first)
        {
            float offset = y - Top(first);
            return offset >= 0 && offset <= Thumb ? offset : Thumb / 2;
        }
        public int First(float y, float grab) => Length <= Thumb ? 0 :
            (int)MathF.Round(Math.Clamp((y - grab) / (Length - Thumb), 0, 1) * Last);
    }

    const int railWidth = 16;
    RowTrack activeTrack;
    float trackGrab;
    Action<int>? trackChange;

    // 画布控件只在按下期间持有回调。轨道与列表按钮不重叠，拖出轨道后仍按纵坐标滚动。
    void ListScrollbar(float x, float y, float length, int total, int rows, int first, Action<int> change)
    {
        var track = new RowTrack(total, rows, length);
        if (track.Last == 0) return;
        float origin = y + shiftY;
        bool over = Over(x + shiftX, origin, railWidth, length) && !modal && popup == null;
        Box(x + 6, y, 4, length, line, .36f);
        Box(x + 5, y + track.Top(first), 6, track.Thumb, over ? cyan : muted, over ? 1 : .68f);
        Hit(x, y, railWidth, length, () =>
        {
            drag = "list-scroll";
            activeTrack = track;
            trackGrab = origin + track.Grab(mouse.Y - origin, first);
            trackChange = change;
            change(track.First(mouse.Y, trackGrab));
        });
    }

    void StopListScroll()
    {
        trackChange = null;
        if (drag == "list-scroll") drag = "";
    }

#if !WEB
    sealed partial class RowScrollbar : Container
    {
        readonly Fill rail, thumb;
        readonly bool horizontal;
        readonly Action<int> change;
        readonly Action<bool>? engage;
        RowTrack track;
        int first;
        float grab;
        public bool Held { get; private set; }

        public RowScrollbar(float x, float y, float length, Action<int> change, Action<bool>? engage = null, bool horizontal = false)
        {
            this.change = change;
            this.engage = engage;
            this.horizontal = horizontal;
            Position = new(x, y);
            Size = horizontal ? new(length, railWidth) : new(railWidth, length);
            Alpha = 0;
            Add(rail = horizontal ? Block(0, 6, length, 4, line, .36f) : Block(6, 0, 4, length, line, .36f));
            Add(thumb = horizontal ? Block(0, 5, 1, 6, muted, .68f) : Block(5, 0, 6, 1, muted, .68f));
        }

        public void Sync(int total, int rows, int offset)
        {
            track = new(total, rows, horizontal ? Width : Height);
            first = offset;
            Alpha = track.Last > 0 ? 1 : 0;
            if (track.Last == 0) Release();
            if (horizontal)
            {
                thumb.X = track.Top(first);
                thumb.Width = track.Thumb;
            }
            else
            {
                rail.Height = Height;
                thumb.Y = track.Top(first);
                thumb.Height = track.Thumb;
            }
        }

        void Highlight(bool hot)
        {
            thumb.Colour = Col(hot ? cyan : muted);
            thumb.Alpha = hot ? 1 : .68f;
        }

        protected override bool OnHover(HoverEvent e) { Highlight(true); return true; }
        protected override void OnHoverLost(HoverLostEvent e) { Highlight(Held); base.OnHoverLost(e); }

        float Coordinate(Vector2 screen)
        {
            var p = ToLocalSpace(screen);
            return horizontal ? p.X : p.Y;
        }

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            if (e.Button != MouseButton.Left || track.Last == 0) return true;
            float position = Coordinate(e.ScreenSpaceMousePosition);
            grab = track.Grab(position, first);
            Held = true;
            engage?.Invoke(true);
            Highlight(true);
            MoveThumb(position);
            return true;
        }

        void MoveThumb(float position)
        {
            int next = track.First(position, grab);
            if (Held && next != first) change(next);
        }

        protected override bool OnDragStart(DragStartEvent e) => Held && e.Button == MouseButton.Left;
        protected override void OnDrag(DragEvent e) => MoveThumb(Coordinate(e.ScreenSpaceMousePosition));
        protected override bool OnClick(ClickEvent e) => true;
        protected override void OnMouseUp(MouseUpEvent e)
        {
            if (e.Button == MouseButton.Left) Release();
        }
        protected override void OnDragEnd(DragEndEvent e) => Release();
        void Release()
        {
            if (!Held) return;
            Held = false;
            Highlight(IsHovered);
            engage?.Invoke(false);
        }
    }
#endif
}
