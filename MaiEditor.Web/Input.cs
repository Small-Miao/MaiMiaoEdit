global using osuTK;
global using osuTK.Graphics;
global using D = System.Drawing;
global using static MaiEditor.Chart;
global using static MaiEditor.BrowserInput;
global using Raster = MaiEditor.WebRaster;
using osuTK.Input;
using System.Runtime.InteropServices.JavaScript;

namespace MaiEditor;

// 桌面命令只需要逻辑坐标、按键、按钮与修饰键。浏览器在发送时先撤销缩放和平移。
public abstract class BrowserInput
{
    public record InputEvent(int Flags)
    {
        public bool ControlPressed => (Flags & 1) != 0;
        public bool ShiftPressed => (Flags & 2) != 0;
        public bool AltPressed => (Flags & 4) != 0;
    }
    public record KeyDownEvent(Key Key, int Flags, bool Repeat) : InputEvent(Flags);
    public record KeyUpEvent(Key Key, int Flags) : InputEvent(Flags);
    public record MouseEvent(Vector2 ScreenSpaceMousePosition, int Flags) : InputEvent(Flags);
    public record MouseDownEvent(Vector2 P, MouseButton Button, int Flags) : MouseEvent(P, Flags);
    public record MouseUpEvent(Vector2 P, MouseButton Button, int Flags) : MouseEvent(P, Flags);
    public record ClickEvent(Vector2 P, MouseButton Button, int Flags) : MouseEvent(P, Flags);
    public record DoubleClickEvent(Vector2 P, MouseButton Button, int Flags) : MouseEvent(P, Flags);
    public record MouseMoveEvent(Vector2 P, int Flags) : MouseEvent(P, Flags);
    public record ScrollEvent(Vector2 P, Vector2 ScrollDelta, int Flags) : MouseEvent(P, Flags);

    protected abstract bool OnMouseMove(MouseMoveEvent e);
    protected abstract bool OnMouseDown(MouseDownEvent e);
    protected abstract void OnMouseUp(MouseUpEvent e);
    protected abstract bool OnClick(ClickEvent e);
    protected abstract bool OnDoubleClick(DoubleClickEvent e);
    protected abstract bool OnScroll(ScrollEvent e);
    protected abstract bool OnKeyDown(KeyDownEvent e);
    protected virtual void OnKeyUp(KeyUpEvent e) { }
}

public partial class Studio : BrowserInput
{
    sealed record Option(string Title, Action? Run, string Hint = "", Action? Preview = null, bool Danger = false, string? Tint = null);
    public static readonly Studio Instance = new([]);
    readonly Viewport stage = new();
    sealed class Viewport
    {
        public Vector2 Scale = Vector2.One;
        public Vector2 ToLocalSpace(Vector2 coordinates) => coordinates;
    }
    static class Clock { public static double CurrentTime; }
    Vector2 mouse = new(-1);
    bool ShiftDown, usingTouch;
    [JSExport]
    public static void Touch(bool touch) => Instance.usingTouch = touch;
    readonly List<(D.RectangleF bounds, Action action)> clicks = [];
    void Hit(float x, float y, float w, float h, Action action) => clicks.Add((new(x + shiftX, y + shiftY, w, h), action));
    bool Over(float x, float y, float w, float h) => mouse.X >= x && mouse.X < x + w && mouse.Y >= y && mouse.Y < y + h;

    [JSExport]
    public static bool Pointer(string kind, double x, double y, int button, int flags, double delta)
    {
        var app = Instance;
        app.ShiftDown = (flags & 2) != 0;
        var p = new Vector2((float)x, (float)y);
        var b = button == 2 ? MouseButton.Right : button == 1 ? MouseButton.Middle : MouseButton.Left;
        app.mouse = p;
        if (kind is "move" or "up" or "cancel" && app.dialogs.TryPeek(out var dialog) &&
            dialog.DragPoint?.Invoke(kind, p) == true) return true;
        // 触屏先判断滑动方向，竖向拖动检查器时不触发起点下的编辑按钮。
        if (kind == "pan")
        {
            if (app.modal || app.welcome != null || app.popup != null || app.full || app.EditingGesture ||
                app.page != 3 || app.designShelf?.BeginFieldPan() != true) return false;
            app.down = p;
            app.drag = "inspector";
            return true;
        }
        if (app.drag == "beat-snap")
        {
            if (kind is "move" or "up") app.DragBeatSnap(p.X);
            if (kind is "up" or "cancel") app.drag = "";
            return true;
        }
        if (app.drag == "inspector" && kind != "cancel")
        {
            if (kind == "move") app.designShelf?.PanFields(p.Y - app.down.Y);
            if (kind == "up") app.drag = "";
            return true;
        }
        if (app.drag == "list-scroll" && kind == "down") return true;
        if (kind == "cancel") app.pressed = null;
        if (kind == "up" && b == MouseButton.Left) app.released = Clock.CurrentTime;
        if (kind == "cancel")
        {
            app.fastMetronome = false;
            app.tapButton.Reset();
        }
        if (kind == "up" && app.tapButton.PointerDown) app.tapButton.PointerRelease();
        if (app.designShelf is { Adjusting: true } shelf)
        {
            if (kind is "move" or "up" or "cancel" || b == MouseButton.Right)
                app.Safe(() => shelf.Adjust(p.X, kind == "up", kind == "cancel" || b == MouseButton.Right));
            return true;
        }
        if (kind == "wheel" && app.welcome != null)
        {
            float left = (app.W - HomeLayout.Width) / 2f + HomeLayout.PanelX;
            float top = (app.H - HomeLayout.Height) / 2f;
            if (!app.modal && app.drag != "list-scroll" && app.Over(left, top, HomeLayout.PanelWidth, HomeLayout.Height))
                app.ScrollRecent(app.recentOffset + Math.Sign(delta));
            return true;
        }
        if (kind == "wheel" && app.designShelf != null && app.designDrag == null && app.page == 3 &&
            app.welcome == null && app.popup == null && !app.full && !app.modal &&
            y >= NoteTracks.Bottom && y < app.H - 50 && (x < 240 || x >= app.W - 360))
        {
            app.designShelf.ScrollShelf(x < 240, Math.Sign(delta) * 3);
            return true;
        }
        if (kind == "wheel" && app.popup == null && app.Reviewing && !app.full && !app.modal &&
            x >= app.ReviewLeft && y > NoteTracks.Bottom && y < app.H - 50)
        {
            app.ReviewScroll(Math.Sign(delta));
            return true;
        }
        if (kind == "cancel")
        {
            app.CancelGesture();
            return true;
        }
        if (kind == "down" && !app.full && b == MouseButton.Left && app.popup == null && app.designDrag == null)
        {
            var hit = app.clicks.LastOrDefault(c => c.bounds.Contains(p.X, p.Y));
            if (hit.action != null)
            {
                app.pressed = hit.bounds;
                app.pressStarted = Clock.CurrentTime;
                app.released = double.NegativeInfinity;
                app.Safe(hit.action);
                return true;
            }
        }
        switch (kind)
        {
            case "down": return app.OnMouseDown(new(p, b, flags));
            case "up": app.OnMouseUp(new(p, b, flags)); return true;
            case "move": return app.OnMouseMove(new(p, flags));
            case "double": return app.OnClick(new(p, b, flags)) && app.OnDoubleClick(new(p, b, flags));
            case "wheel": return app.OnScroll(new(p, new(0, (float)-delta), flags));
            default: return false;
        }
    }

    void CancelGesture()
    {
        if (designShelf is { Adjusting: true } shelf) shelf.Adjust(0, true, true);
        StopListScroll();
        if (ObjectDrag) ClearObjectDrag();
        if (designDrag != null) EndDesignDrag(true);
        drag = "";
        grabbed = null;
    }

    [JSExport]
    public static bool Keyboard(string name, int flags, bool down, bool repeat)
    {
        Instance.fastMetronome = (flags & 1) != 0;
        if (!Enum.TryParse<Key>(name, out var key)) return false;
        var app = Instance;
        app.ShiftDown = (flags & 2) != 0;
        if (!down) { app.OnKeyUp(new(key, flags)); return true; }
        var e = new KeyDownEvent(key, flags, repeat);
        if (app.designShelf is { Adjusting: true } shelf)
        {
            if (key == Key.Escape) shelf.Adjust(0, true, true);
            return true;
        }
        if (app.modal)
        {
            if (key == Key.Escape)
            {
                var d = app.dialogs.Peek();
                (d.Back ?? d.Close)();
            }
            if (key is Key.Enter or Key.KeypadEnter) app.dialogs.Peek().Submit();
            return true;
        }
        if (app.welcome != null)
        {
            if (app.drag == "list-scroll")
            {
                if (key == Key.Escape) app.StopListScroll();
                return true;
            }
            if (key == Key.Escape && app.hasProject) app.welcome = null;
            if (flags == 0 && key is Key.PageUp or Key.PageDown)
                app.ScrollRecent(app.recentOffset + (key == Key.PageDown ? HomeLayout.Rows : -HomeLayout.Rows));
            if (app.MatchKey(Chord(e)) is Cmd.New or Cmd.Open or Cmd.Recover or Cmd.Keys or Cmd.Window or Cmd.Mute)
                app.Safe(() => app.RunCommand(app.MatchKey(Chord(e))!.Value));
            return true;
        }
        return app.OnKeyDown(e);
    }
}
