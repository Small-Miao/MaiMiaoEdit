using System.Runtime.InteropServices.JavaScript;

namespace MaiEditor;

public partial class Studio
{
    // 所有界面过渡使用单调的界面时钟。暂停、变速、跳转和导出预览均不改变动画进度。
    bool reducedMotion, animating, drawingOverlay;
    int motionPage = int.MinValue;
    double pageStarted;
    readonly Dictionary<(D.RectangleF Bounds, int Layer), Fade> fades = [];
    D.RectangleF? pressed;
    double pressStarted, released = double.NegativeInfinity;

    [JSExport]
    public static void ReduceMotion(bool reduce)
    {
        var app = Instance;
        app.reducedMotion = reduce;
        app.fades.Clear();
        app.pressed = null;
        app.outgoing = null;
    }

    float Progress(double start, double duration)
    {
        if (reducedMotion) return 1;
        float t = (float)Math.Clamp((Clock.CurrentTime - start) / duration, 0, 1);
        if (t < 1) animating = true;
        return t;
    }
    static float OutQuint(float t) => 1 - MathF.Pow(1 - t, 5);
    static float Elastic(float t) => t is 0 or 1 ? t : 1 - MathF.Pow(2, -10 * t) * MathF.Cos(t * MathF.Tau / .3f);

    readonly record struct Fade(float Start, bool Target, double Time, int Duration)
    {
        public float Value(float progress) => Start + ((Target ? 1 : 0) - Start) * OutQuint(progress);
    }

    // 只为正在悬停、激活或淡出的控件保留状态。控件隐藏或窗口尺寸变化后不保留其操作委托。
    float Emphasis(D.RectangleF bounds, bool on, int enter, int leave, int layer = 0)
    {
        if (reducedMotion) return on ? 1 : 0;
        var key = (bounds, layer);
        if (!fades.TryGetValue(key, out var fade))
        {
            if (!on) return 0;
            fade = fades[key] = new(0, true, Clock.CurrentTime, enter);
        }
        if (fade.Target != on)
        {
            float current = fade.Value((float)Math.Clamp((Clock.CurrentTime - fade.Time) / fade.Duration, 0, 1));
            fade = fades[key] = new(current, on, Clock.CurrentTime, on ? enter : leave);
        }
        float t = Progress(fade.Time, fade.Duration);
        if (t == 1 && !on) fades.Remove(key);
        return fade.Value(t);
    }

    void MixLast(string target, float amount)
    {
        if (amount <= 0) return;
        var item = pool[used - 1];
        var a = item.Colour;
        var b = Col(target);
        item.Colour = new(a.R + (b.R - a.R) * amount, a.G + (b.G - a.G) * amount, a.B + (b.B - a.B) * amount, a.A);
    }

    float Hover(float x, float y, float w, float h, int enter = 70, int leave = 240)
    {
        var bounds = new D.RectangleF(x + shiftX, y + shiftY, w, h);
        bool enabled = drawingOverlay || (!modal && popup == null);
        return Emphasis(bounds, enabled && bounds.Contains(mouse.X, mouse.Y), enter, leave);
    }

    void ButtonFeedback(int first, float x, float y, float w, float h, float radius, float hover)
    {
        var bounds = new D.RectangleF(x + shiftX, y + shiftY, w, h);
        bool down = pressed == bounds && !reducedMotion;
        float scale = 1, light = hover;
        if (down)
        {
            float t = Progress(pressStarted, 800);
            light += .28f * (1 - OutQuint(t));
            if (released < pressStarted) scale = 1 - .03f * OutQuint(Progress(pressStarted, 400));
            else
            {
                float release = Progress(released, 800);
                scale = 1 - .02f * (1 - Elastic(release));
                if (release == 1) pressed = null;
            }
        }
        if (light > 0) Box(x, y, w, h, bright, light, radius);
        if (scale == 1) return;
        // 只缩放绘制命令，点击区域保持不动。
        var centre = new Vector2(bounds.X + w / 2, bounds.Y + h / 2);
        for (int i = first; i < used; i++)
        {
            var item = pool[i];
            item.Position = centre + (item.Position - centre) * scale;
            item.Size *= scale;
        }
    }

    float dialogScale = 1;
    object? shownOverlay;
    int overlayStart, overlayCount;
    double overlayStarted, closeStarted;
    bool closingDialog;
    AlphaSprite[]? outgoing;

    void BeginMotion()
    {
        animating = false;
        dialogScale = 1;
        int view = welcome != null ? -1 : full ? -2 : page;
        if (view != motionPage)
        {
            pageStarted = Clock.CurrentTime;
            if (motionPage < 0 || view < 0) fades.Clear();
            motionPage = view;
            pressed = null;
        }
        if (fades.Count > 128) fades.Clear();
        if (shownOverlay != null && popup == null && !modal && overlayCount > 0 && !reducedMotion && !full)
        {
            // 退出动画只复制上一帧弹层的绘制指令，不重放表单回调，也不保留旧命中区。
            closeStarted = Clock.CurrentTime;
            closingDialog = shownOverlay is EditorDialog;
            outgoing = new AlphaSprite[overlayCount];
            for (int i = 0; i < overlayCount; i++) outgoing[i] = pool[overlayStart + i].Copy();
        }
    }

    void DrawOverlays()
    {
        overlayStart = used;
        drawingOverlay = true;
        UpdatePopup();
        if (modal) dialogs.Peek().Render();
        drawingOverlay = false;
        overlayCount = used - overlayStart;
        object? current = modal ? dialogs.Peek() : popup;
        if (current != shownOverlay)
        {
            shownOverlay = current;
            overlayStarted = Clock.CurrentTime;
        }
        if (current != null)
        {
            outgoing = null;
            float opacity = OutQuint(Progress(overlayStarted, modal ? 150 : 95));
            if (opacity < 1)
                for (int i = overlayStart; i < used; i++) pool[i].Alpha *= opacity;
        }
        else if (outgoing != null)
        {
            float t = Progress(closeStarted, closingDialog ? 90 : 80);
            if (t >= 1 || full) { outgoing = null; return; }
            float opacity = 1 - (closingDialog ? OutQuint(t) : t);
            foreach (var item in outgoing)
            {
                var copy = item.Copy();
                copy.Alpha *= opacity;
                if (used == pool.Count) pool.Add(copy);
                else pool[used] = copy;
                used++;
            }
        }
    }
}
