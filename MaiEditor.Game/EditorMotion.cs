namespace MaiEditor;

public partial class Studio
{
    // 先让旧页的两侧控件退出，再把新页从两侧拉回。全程保留舞台、时间轴和播放时钟。
    const int exitDuration = 160, enterDuration = 320, tabDuration = 200;
    enum SwitchKind { Page, Shortcut, Mode, Collapse }
    sealed record DrawerChange(Document Owner, int Source, int Target, SwitchKind Kind);
    DrawerChange? leaving;
    int workspaceView = int.MinValue;
    bool workspaceCompact;
    double slideStarted = double.NegativeInfinity;
    float slideFrom, hiddenFraction;
    SlidingTab navTab, modeTab;

    static float EaseOut(float t) => 1 - (1 - t) * (1 - t) * (1 - t);
    float UiProgress(double started, int duration)
    {
#if WEB
        return Progress(started, duration);
#else
        return (float)Math.Clamp((Clock.CurrentTime - started) / duration, 0, 1);
#endif
    }

    // 保存相对页签下标，窗口缩放时仍然对齐。连续切换从当前显示位置接着走。
    struct SlidingTab
    {
        bool ready;
        int target;
        float from;
        double started;

        public float Position(Studio app, int index, bool snap = false)
        {
            if (!ready || snap)
            {
                ready = true;
                from = target = index;
            }
            float t = from == target ? 1 : app.UiProgress(started, tabDuration);
            float value = from + (target - from) * EaseOut(t);
            if (index != target)
            {
                started = app.UiTime;
                from = value;
                target = index;
                t = app.UiProgress(started, tabDuration);
            }
            if (t < 1) return value;
            return from = target;
        }
    }

    int WorkspaceIndex
    {
        get
        {
            int id = TargetPage == simaiPage ? 1 : TargetPage;
            for (int i = 0; i < workspaces.Length; i++)
                if (workspaces[i].Index == id) return i;
            return 0;
        }
    }

    int TargetPage => leaving?.Target ?? page;
    double UiTime => Clock.CurrentTime;

    void SwitchEditorMode(bool simai) =>
        SwitchDrawers(simai ? simaiPage : page == simaiPage ? lastVmPage : page, SwitchKind.Mode);

    void SwitchDrawers(int target, SwitchKind kind)
    {
        if (!CanNavigate()) return;
        if (target == page && kind != SwitchKind.Collapse)
        {
            if (leaving != null) BeginEntry(UiTime, hiddenFraction);
            else if (kind == SwitchKind.Mode) ChooseEditorMode(target == simaiPage);
            return;
        }

        var change = new DrawerChange(doc, page, target, kind);
        // 连点多个页签只替换目的地，不让旧页返回屏内后重新退场。
        bool retarget = leaving != null;
        leaving = change;
#if WEB
        if (reducedMotion) { FinishExit(change); return; }
#endif
        if (compact && page == 1) { FinishExit(change); return; }
        if (retarget) return;
        slideFrom = hiddenFraction;
        slideStarted = double.NaN; // 空闲的 Web 页面可能很久没有绘制，从下一次界面帧开始计时。
    }

    void FinishExit(DrawerChange change)
    {
        leaving = null;
        if (change.Kind == SwitchKind.Collapse) { compact = true; return; }
        if (change.Kind == SwitchKind.Mode) { ChooseEditorMode(change.Target == simaiPage); return; }
        if (change.Kind == SwitchKind.Shortcut && page == simaiPage)
        {
            ChooseEditorMode(false);
            if (page == simaiPage) return;
        }
        OpenWorkspace(change.Target);
    }

    void BeginEntry(double start, float from)
    {
        leaving = null;
        slideStarted = start;
        slideFrom = from;
    }

    void UpdateWorkspaceMotion()
    {
        double now = UiTime;
        bool overlay = welcome != null || full;
        double enterAt = now;
        if (leaving is { } change)
        {
            if (overlay || page != change.Source || change.Owner != doc || modal || EditingGesture || alphaDesk != null)
                BeginEntry(now, hiddenFraction);
            else
            {
                if (double.IsNaN(slideStarted)) slideStarted = now;
                float progress = UiProgress(slideStarted, exitDuration);
                hiddenFraction = slideFrom + (1 - slideFrom) * progress * progress * progress;
                if (progress < 1) return;
                enterAt = slideStarted + exitDuration;
                FinishExit(change);
                // 目标页可能拒绝进入，例如只读审阅。让原来的面板正常返回。
                BeginEntry(enterAt, 1);
            }
        }

        int view = welcome != null ? -1 : full ? -2 : page;
        if (view != workspaceView || workspaceCompact != compact)
        {
            if (view < 0 || workspaceView < 0)
            {
                navTab = default;
                modeTab = default;
            }
            bool arrive = workspaceView != int.MinValue && view >= 0 && !(page == 1 && compact);
            BeginEntry(enterAt, arrive ? 1 : 0);
            workspaceView = view;
            workspaceCompact = compact;
        }
        if (slideFrom == 0) { hiddenFraction = 0; return; }
        float remaining = 1 - UiProgress(slideStarted, enterDuration);
        hiddenFraction = slideFrom * remaining * remaining * remaining * remaining * remaining;
        if (remaining <= 0) slideFrom = 0;
    }

    // 按实际分栏边界归属控件。对拍左栏与校验左栏均跨过窗口中心。
    (float Left, float Right) DrawerWidths => page switch
    {
        0 => (SetupLeft, W - SetupLeft - 12),
        2 => (W - 512, 500),
        4 => (W - 466, 454),
        simaiPage => (scriptWidth, 0),
#if !ANDROID
        reviewPage => (ReviewLeft, W - ReviewLeft),
#endif
        _ => (240, 360)
    };
    float SetupLeft => MathF.Round((W - 12) * .44f);
    float DrawerOffset(float x)
    {
        if (hiddenFraction <= 0) return 0;
        var (left, right) = DrawerWidths;
        return (x >= W - right ? right : -left) * hiddenFraction;
    }

    // 只处理本帧的工作区控件。时间轴、播放栏、判定圈、视频和滤镜都在这个区间之外。
    void DrawWorkspace()
    {
        int start = used, firstHit = clicks.Count;
#if !WEB
        int firstLabel = labelCount, firstButton = buttonCount;
#endif
        Panels();
#if WEB
        if (page == 1 && !compact && !LayersOpen && session == null && extensionShelf == null) DrawTools();
        if (page == 2 && alphaDesk == null) DrawTiming();
        if (page == 3 || extensionShelf != null || alphaDesk != null) DrawWorkbenches();
#else
        if (simaiPane != null) simaiPane.Card.X = DrawerOffset(0);
        if (hiddenFraction > 0)
        {
            void Move(Drawable item) => item.X += DrawerOffset(item.X);
            for (int i = firstLabel; i < labelCount; i++) Move(labels[i]);
            for (int i = firstButton; i < buttonCount; i++) Move(buttons[i]);
            for (int i = 0; i < panelCount; i++) Move(sidebars[i]);
            for (int i = 0; i < switchIndex; i++) Move(panelSwitches[i]);
            foreach (var slider in panelSliders.Values)
                if (slider.Alpha > 0) Move(slider);
            foreach (var item in toolsUI) Move(item);
            Move(comparison);
            Move(metronome);
            Move(tapButton);
        }
#endif
        MoveWorkspaceItems(start, firstHit);
        if (page == 3 && !compact && designShelf != null && alphaDesk == null && hiddenFraction <= .001f)
        {
            shiftX = shiftY = 0;
            ProjectDesignTools();
        }
    }

    void MoveWorkspaceItems(int start, int firstHit)
    {
        if (hiddenFraction <= 0) return;
        for (int i = start; i < used; i++)
        {
            var item = pool[i];
            var delta = new Vector2(DrawerOffset(item.Position.X), 0);
            item.Position += delta;
#if WEB
            // Web 的直线用 Size 存放终点，而非长宽。
            if (item.Kind == Primitive.Line) item.Size += delta;
#endif
        }
        for (int i = firstHit; i < clicks.Count; i++)
        {
            var (bounds, action) = clicks[i];
            bounds.X += DrawerOffset(bounds.X);
            clicks[i] = (bounds, action);
        }
    }
}
