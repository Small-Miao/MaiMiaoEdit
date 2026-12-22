// 所有工作区共用一条导航。页码仍沿用工程与快捷键原有的编号。
namespace MaiEditor;

public partial class Studio
{
    static readonly (int Index, string Title, string Name)[] workspaces =
    [
        (0, "项目", "Setup"), (2, "对拍", "Timing"), (1, "编排", "Compose"),
        (3, "演出", "Design"), (4, "校验", "Verify"),
#if !ANDROID
        (reviewPage, "审阅", "Review")
#endif
    ];
#if !ANDROID && !WEB
    string roomBadge = "本机";
#endif
    int menuEnd =>
#if WEB
        404;
#else
        cfg.Language == 1 ? 490 : 416;
#endif
    int modeLeft => W - 296;
    // 先为难度与曲名保留 10 个汉字的空间。英文界面的菜单较长，页签保留单语。
    int tabWidth => Math.Min(109, (modeLeft - menuEnd - (cfg.Language == 1 ? 298 : 372)) / workspaces.Length);
    int tabLeft => modeLeft - 12 - tabWidth * workspaces.Length;
    int levelLeft => tabLeft - 156;
    Vector2 TabCentre(int target) => new(tabLeft + (Array.FindIndex(workspaces, t => t.Index == target) + .5f) * tabWidth, 20);

    bool EditingGesture => projectMove != null || DrawingExtension || session != null || pending.Active || connection != null || converting != null ||
        designDrag != null || drag != "" || splitting || popup != null;

    bool CanNavigate()
    {
        if (modal || full || session != null) return false;
#if !WEB
        if (designShelf?.Scrubbing == true) return false;
#endif
        if (EditingGesture || alphaDesk != null)
        {
            Msg("请先完成当前操作，或按 Esc 取消");
            return false;
        }
#if !WEB
        scriptFlush?.Invoke();
#endif
        if (doc.HasConflict || doc.ProjectWarning != null) { ShowCompanionChoice(); return false; }
        return CheckProjectDraft();
    }

    void Navigate(int target)
    {
        if (target == 1 && cfg.EditorMode == 2) target = simaiPage;
        SwitchDrawers(target, SwitchKind.Page);
    }

    void OpenWorkspace(int target)
    {
#if !ANDROID
        if (target == reviewPage) { EnterReview(); return; }
#endif
        CloseExtensions();
        ResetPicks();
        timingIndex = -1;
        compact = false;
        ResetDrawing();
        page = target;
    }

    void ChangeDifficulty(int id)
    {
        if (!CanNavigate() || id == doc.Level) return;
#if !ANDROID
        if (Reviewing) { ReviewLevel(id); return; }
#endif
        if (doc.Get("inote_" + id) == "")
        {
            Confirm("新建难度", $"当前项目还没有 {levels[id]}，要创建空白谱面吗？", "新建", () => Switch(id), accent: cyan);
            return;
        }
        Switch(id);
    }

    void DifficultyMenu()
    {
        if (!CanNavigate()) return;
        IEnumerable<int> available = Enumerable.Range(1, 7);
#if !ANDROID
        if (Reviewing) available = ReviewLevels();
#endif
        ShowPopup("切换难度", available.Select(id =>
        {
            bool exists = doc.Get("inote_" + id) != "";
            string hint = id == doc.Level ? "当前" : exists ? doc.Get("lv_" + id, "—") : "新建";
#if !ANDROID
            if (Reviewing && !exists && id != doc.Level) hint = "原稿";
#endif
            return new Option(levels[id], () => ChangeDifficulty(id), hint, Tint: colours[id]);
        }), new(levelLeft, 40));
    }

    static string ShortTitle(string value, int limit)
    {
        if (value.Length <= limit) return value;
        if (char.IsHighSurrogate(value[limit - 1])) limit--;
        return value[..limit] + "…";
    }

    int hoveringWorkspace = -1;
    double hoverBegan;

    void NavigationHint()
    {
        if (full || modal || session != null || popup != null || hoveringWorkspace < 0 || Clock.CurrentTime - hoverBegan < 330) return;
        var (id, label, name) = workspaces[hoveringWorkspace];
        string caption = cfg.Language == 1 ? label : name;
        caption = id switch
        {
            0 => Caption(caption, Cmd.Setup),
            1 => Caption(caption, Cmd.Compose),
            2 => Caption(caption, Cmd.Timing),
            3 => Caption(caption, Cmd.Design),
            _ => caption
        };
        float x = tabLeft + (hoveringWorkspace + .5f) * tabWidth;
        Box(x - 82, 46, 164, 33, line, 1, 7);
        Box(x - 81, 47, 162, 31, ink, 1, 6);
        Label(caption, x, 62, 14, bright, true, true, 150);
    }

    void Navigation()
    {
        bool Enabled(float left, float width) => !modal && popup == null && Over(left, 0, width, 40);
        Box(menuEnd, 0, W - menuEnd, 40, EditorTheme.Menu);
        float nameWidth = levelLeft - menuEnd - 34;
        if (DocumentDirty) Dot(menuEnd + 13, 20, 4, gold);
        Label(ShortTitle(title + StreamSuffix, Math.Max(8, (int)(nameWidth / 8))), menuEnd + 24, 20, 15, bright, true, false, nameWidth);
        Box(levelLeft, 5, 145, 30, Enabled(levelLeft, 145) ? EditorTheme.Hover : panel, 1, 15);
        Dot(levelLeft + 14, 20, 5, colours[doc.Level]);
        Label(levels[doc.Level] + "  " + level, levelLeft + 25, 20, 13, bright, true, false, 94);
        for (int row = 0; row < 4; row++) Box(levelLeft + 126 + row, 18 + row, 8 - row * 2, 1.2f, muted);
        Hit(levelLeft, 0, 145, 40, DifficultyMenu);
        Box(tabLeft - 5, 8, 1, 24, line);
        int hover = tabWidth < 96 && Enabled(tabLeft, tabWidth * workspaces.Length)
            ? (int)(mouse.X - tabLeft) / tabWidth : -1;
        if (hoveringWorkspace != hover)
        {
            hoveringWorkspace = hover;
            hoverBegan = Clock.CurrentTime;
        }
        float tabPosition = navTab.Position(this, WorkspaceIndex);
        for (int i = 0; i < workspaces.Length; i++)
        {
            var (id, label, name) = workspaces[i];
            int x = tabLeft + tabWidth * i;
            bool current = TargetPage == id || TargetPage == simaiPage && id == 1;
#if WEB
            float glow = Math.Max(Emphasis(new(x, 0, tabWidth, 40), current, 240, 180, 1), Hover(x, 0, tabWidth, 40) * .64f);
#else
            float glow = current ? 1 : Enabled(x, tabWidth) ? .64f : 0;
#endif
            if (glow > 0) Box(x + 1, 0, tabWidth - 2, 40, cyan, .095f * glow);
            var text = cfg.Language == 1 ? name : tabWidth < 96 ? label : label + " " + name;
            Label(text, x + tabWidth / 2f, 20, tabWidth < 96 ? 16 : 14, current ? cyan : Enabled(x, tabWidth) ? bright : muted, true, true, tabWidth - 9);
            Hit(x, 0, tabWidth, 40, () => Navigate(id));
        }

        Box(tabLeft + tabWidth * tabPosition + 9, 37, tabWidth - 18, 3, cyan);

        bool split = TargetPage == simaiPage;
        float mode = modeTab.Position(this, split ? 1 : 0);
        Box(modeLeft, 4, 199, 32, EditorTheme.Input, 1, 16);
        Box(modeLeft + 3 + 75 * mode, 6, 73 + 45 * mode, 28, split ? violet : cyan, .2f, 14);
        void Mode(int x, int width, string caption, bool active, bool simai)
        {
            string tint = simai ? violet : cyan;
            if (!active && Enabled(x, width)) Box(x + 1, 6, width - 2, 28, tint, .08f, 14);
            Label(caption, x + width / 2f, 20, 14, active ? tint : muted, true, true, width - 9);
            Hit(x, 0, width, 40, () => SwitchEditorMode(simai));
        }
        Mode(modeLeft + 2, 75, "可视化", !split, false);
        Mode(modeLeft + 77, 120, "Simai 分屏  " + Shortcut(Cmd.Simai), split, true);
#if WEB
        string status = toy ? "Toy" : "本机";
        void OpenStatus() { if (toy) Signal("cloud", ""); else BrowseReview(); }
#elif ANDROID
        string status = "本机";
        void OpenStatus() => OpenSettings();
#else
        string status = roomBadge;
        void OpenStatus() => RoomPanel();
#endif
        Box(W - 90, 5, 81, 30, Enabled(W - 90, 81) ? EditorTheme.Hover : panel, 1, 15);
        Dot(W - 76, 20, 4, InRoom ? EditorTheme.Collab : muted);
        Label(status, W - 65, 20, 13, Enabled(W - 90, 81) ? bright : InRoom ? EditorTheme.Collab : muted, true, false, 50);
        Hit(W - 90, 0, 81, 40, OpenStatus);
    }
}
