using osuTK.Input;

namespace MaiEditor;

public partial class Studio
{
    void SwitchPage(int target)
    {
        if (pending.Active) CancelDrawing();
        CloseExtensions();
        alphaDesk = null;
        timingIndex = -1;
        if (target == reviewPage) { EnterReview(); return; }
        page = target;
        compact = false;
        ResetDrawing();
    }

    void DrawShell()
    {
        Box(0, 0, W, 40, "384640");
        if (cfg.Wave > 0 && audioLength > 0)
        {
            var wave = Add(Primitive.Wave, trackGutter, NoteTracks.Top, trackWidth, NoteTracks.LaneHeight * NoteTracks.Count, bright, cfg.Wave);
            wave.Value = (float)(timelineTime + waveOffset);
            wave.Detail = (float)zoom;
        }
        if (session != null) return;
        Box(0, 0, 114, 40, "142723");
        Draw(logo, 21, 20, 26, 26);
        Label("MaiEditor", 48, 20, 12, bright, false, false, 58);
        Hit(0, 0, 114, 40, Home);
        void Menu(int index, string text, Action open)
        {
            int x = 114 + 58 * index;
            Box(x, 0, 58, 40, "43554D");
            MixLast("566C62", Hover(x, 0, 58, 40, 80, 80));
            Label(text, x + 29, 20, 12, muted, false, true, 56);
            Hit(x, 0, 58, 40, open);
        }
        Menu(0, T("文件", "File", "ファイル"), () => ShowPopup("文件", toy ? [
            new("返回起始页", Home), CommandOption(Cmd.New),
            CommandOption(Cmd.Open, "打开 .maiz 谱面包"), CommandOption(Cmd.Save, "保存本机副本"),
            CommandOption(Cmd.ExportPackage, "导出 .maiz 谱面包"), CommandOption(Cmd.Recover)
        ] : [
            new("返回起始页", Home), CommandOption(Cmd.New), CommandOption(Cmd.Open),
            new("打开项目目录", () => Discard(() => Signal("open", "directory"))),
            CommandOption(Cmd.Save), CommandOption(Cmd.SaveAs), CommandOption(Cmd.ExportPackage),
            new("导出 maidata.txt", () => Signal("save", "text")), new("复制谱面文本", () => Signal("save", "copy")), CommandOption(Cmd.Recover)
        ], new(114, 40)));
        Menu(1, T("编辑", "Edit", "編集"), () => ShowPopup("编辑", [
            CommandOption(Cmd.Undo), CommandOption(Cmd.Redo), CommandOption(Cmd.Cut), CommandOption(Cmd.Copy),
            CommandOption(Cmd.Paste), CommandOption(Cmd.Duplicate), CommandOption(Cmd.All), CommandOption(Cmd.Text),
            CommandOption(Cmd.Keys), new("编辑模式向导", () => ModeWizard())
        ], new(172, 40)));
        Menu(2, T("播放", "Play", "再生"), () => ShowPopup("播放", [
            CommandOption(Cmd.Play), CommandOption(Cmd.LoopStart), CommandOption(Cmd.LoopEnd),
            CommandOption(Cmd.LoopClear), CommandOption(Cmd.Preview), CommandOption(Cmd.Window)
        ], new(230, 40)));
        Menu(3, T("设置", "Settings", "設定"), OpenSettings);
        Menu(4, toy ? "Toy" : "协作", () =>
        {
            List<Option> items = toy ? [
                new("对照 .maiz 原稿", PickBaseline), new("导出含审阅的谱面包", ExportPackageDialog, ".maiz")
            ] : [
                new("打开审阅", BrowseReview), new("对照原稿", PickBaseline), new("保存审阅记录", SaveReviewDialog)
            ];
            if (toy)
            {
                items.Insert(0, new("云存档与项目同步", () => Signal("cloud", "")));
                if (canShare) items.Insert(1, new("分享编辑器或预览", () => Signal("share", "")));
            }
            ShowPopup(toy ? "Bilibili Toy" : "离线审阅", items, new(346, 40));
        });
        Btn("VM 可视化", W - 590, 3, 95, () => ChooseEditorMode(false), page != simaiPage, 34, cyan, 15);
        Btn("Simai", W - 494, 3, 72, () => ChooseEditorMode(true), page == simaiPage, 34, cyan, 15);
        if (page == simaiPage) return;
        int[] order = [0, 1, 3, 2, 4, reviewPage];
        int[] widths = [55, 78, 62, 61, 59, 59];
        float left = W - widths.Sum() - 10;
        for (int i = 0; i < order.Length; i++)
        {
            int index = order[i];
            bool active = page == index;
            float selected = Emphasis(new(left, 0, widths[i], 40), active, 500, 500, 1);
            float hover = Hover(left, 0, widths[i], 40, 500, 500);
            float amount = Math.Max(selected, hover * .5f);
            if (amount > 0) Box(left, 0, widths[i], 40, "596F68", amount);
            Label(index == reviewPage ? "Review" : pages[index], left + widths[i] / 2f, 20, 12, muted, active, true);
            MixLast(bright, Math.Max(selected, hover));
            Hit(left, 0, widths[i], 40, () => SwitchPage(index));
            left += widths[i];
        }
    }

    void DrawPlayback()
    {
        for (int i = 0; i < 2; i++)
        {
            float y = 40 + NoteTracks.Height * i / 2f;
            float factor = i == 0 ? 1 / 1.3f : 1.3f;
            Icon(i == 0 ? 0xf00e : 0xf010, timelineW + 12, y + NoteTracks.Height / 4, 17, "607C73");
            MixLast(bright, Hover(timelineW, y, 25, NoteTracks.Height / 2f));
            Hit(timelineW, y, 25, NoteTracks.Height / 2f, () => SetZoom(targetZoom * factor));
        }
        Label(Stamp(Time), 15, H - 32, 21, bright);
        Label($"{Time / Duration:0.00%}", 15, H - 14, 12, "8C66FF", true);
        Label($"{EditMap.At(Time).Bpm:0.##} BPM", 86, H - 14, 12, gold, true, false, 62);
        Box(W - 340, H - 50, 220, 50, "2E3834");
        Icon(Playing ? 0xf28b : 0xf144, W - 306, H - 25, 25);
        MixLast(cyan, Hover(W - 340, H - 50, 57, 50));
        Hit(W - 340, H - 50, 57, 50, Toggle);
        Label("Playback Speed", W - 279, H - 32, 14, page == 2 ? muted : bright);
        for (int i = 0; i < tempos.Length; i++)
        {
            var value = tempos[i];
            int x = W - 282 + i * 37;
            Label($"{value:0%}", x + 17, H - 16, 10, muted, rate == value, true);
            float active = Emphasis(new(x, H - 28, 37, 28), rate == value, 200, 200, 1);
            MixLast(bright, Math.Max(active, Hover(x, H - 28, 37, 28, 200, 200)));
            if (page == 2) pool[used - 1].Alpha = .5f;
            else Hit(x, H - 28, 37, 28, () => SetRate(value));
        }
        Box(W - 120, H - 50, 120, 50, gold);
        MixLast("FFE9A6", Hover(W - 120, H - 50, 120, 50, 500, 300));
        Label("Test", W - 60, H - 25, 22, ink, false, true);
        pool[used - 1].Value = 3;
        Hit(W - 120, H - 50, 120, 50, Preview);
        foreach (double t in new[] { loopA, loopB })
            if (t >= 0) Box(150 + (float)(summaryW * t / Duration), H - 50, 2, 50, gold);
    }

    const int SummaryLimit = 16384;
    void UploadSummary(AlphaTimeline alpha, double duration, int width)
    {
        var pixels = new string[width * 2];
        PaintSummaryTicks(alpha.Tokens, duration, pixels.AsSpan(), static value => value);
        SetSummaryTexture(pixels);
        eventTicks = new("summary-ticks", width, 1);
        streamTicks = new("summary-ticks", width, 1, 0, 1);
    }

    sealed record Menu(float X, float Y, float Width, float Height);
    Menu? popup;
    bool chooser, menuExtend;
    Vector2 popupAnchor, menuMouse;
    Option[] menuItems = [];
    int menuIndex, menuOffset;
    string menuTitle = "";
    int PageRows => Math.Min(19, (H - 88) / 32);
    bool InPopup(Vector2 p) => popup != null && p.X >= popup.X && p.Y >= popup.Y && p.X < popup.X + popup.Width && p.Y < popup.Y + popup.Height;
    void ClosePopup()
    {
        if (popup == null) return;
        popup = null;
        menuIndex = -1;
        menuItems = [];
        chooser = false;
        previewEffect = null;
        designHoverSince = hoverStarted = Clock.CurrentTime;
        ClearPreview();
    }
    void ShowPopup(string title, IEnumerable<Option> items, Vector2 at, bool hover = false)
    {
        ClosePopup();
        if (Playing) Toggle();
        chooser = hover;
        menuExtend = false;
        popupAnchor = at;
        menuMouse = mouse;
        menuTitle = title;
        menuOffset = 0;
        menuIndex = -1;
        menuItems = items.ToArray();
        float height = Math.Min(menuItems.Length, PageRows) * 32 + 44;
        popup = new(Math.Clamp(at.X + (hover ? 14 : 0), 4, W - 274), Math.Clamp(at.Y, 4, H - height - 4), 270, height);
    }
    void ScrollPopup(int delta) => menuOffset = Math.Clamp(menuOffset + delta, 0, Math.Max(0, menuItems.Length - PageRows));
    int RowAtMouse() => popup != null && InPopup(mouse) && mouse.Y >= popup.Y + 38 && mouse.Y < popup.Y + popup.Height - 6
        ? menuOffset + (int)((mouse.Y - popup.Y - 38) / 32) : -1;
    void RunRow(int i)
    {
        if (i < 0 || i >= menuItems.Length || menuItems[i].Run is not { } action) return;
        ClosePopup();
        action();
    }
    void PopupDown(MouseButton button, bool extend)
    {
        menuExtend = extend;
        int i = RowAtMouse();
        if (button == MouseButton.Left && i >= 0) RunRow(i);
        else ClosePopup();
    }
    bool PopupKey(Key key)
    {
        if (popup == null) return false;
        if (key == Key.Escape) { ClosePopup(); ResetPicks(); return true; }
        if (key is Key.Enter or Key.KeypadEnter) { RunRow(menuIndex); return true; }
        if (key is not (Key.Up or Key.Down) || menuItems.Length == 0) return !chooser;
        menuIndex = (Math.Max(key == Key.Up ? 0 : -1, menuIndex) + (key == Key.Up ? -1 : 1) + menuItems.Length) % menuItems.Length;
        menuOffset = Math.Clamp(menuOffset, Math.Max(0, menuIndex - PageRows + 1), menuIndex);
        return true;
    }
    void UpdatePopup()
    {
        if (full || modal || welcome != null) { ClosePopup(); return; }
        if (page == 3 && (popup == null || chooser)) UpdateDesignPicks();
        else if (ComposeSurface && (popup == null || chooser)) UpdatePicks();
        if (popup is not { } p) return;
        if (mouse != menuMouse)
        {
            menuMouse = mouse;
            var next = RowAtMouse();
            if (next != menuIndex)
            {
                menuIndex = next;
                previewEffect = null;
                ClearPreview();
                if (next >= 0) menuItems[next].Preview?.Invoke();
            }
        }
        Box(p.X, p.Y, p.Width, p.Height, "24352F", 1, 10);
        Label(menuTitle, p.X + 13, p.Y + 19, 14, cyan, true, false, 235);
        for (int i = menuOffset; i < Math.Min(menuItems.Length, menuOffset + PageRows); i++)
        {
            var row = menuItems[i];
            float y = p.Y + 38 + (i - menuOffset) * 32;
            float amount = Emphasis(new(p.X + 4, y, p.Width - 8, 31), i == menuIndex, 70, 70, 2);
            if (amount > 0) Box(p.X + 4, y, p.Width - 8, 31, "425F54", amount, 5);
            Label(row.Title, p.X + 13, y + 16, 14, row.Run == null ? "798D84" : row.Danger ? "FF888A" : bright, false, false, row.Hint == "" ? 243 : 151);
            Label(row.Hint, p.X + 211, y + 16, 12, muted, false, true, 90);
        }
    }
}
