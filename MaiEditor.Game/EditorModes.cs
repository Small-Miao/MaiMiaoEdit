namespace MaiEditor;

public partial class Studio
{
    const int simaiPage = 5;
    int lastVmPage = 1;
    int? repairOffset;
    SimaiPlayhead scriptPlayhead = null!;
    double? scriptCaretTime;

    void IndexScript(Chart parsed)
    {
        body = Body;
        scriptCaretTime = null;
        scriptPlayhead = new(parsed);
        lines = body.Split('\n');
        offsets = new int[lines.Length];
        for (int i = 1; i < lines.Length; i++)
            offsets[i] = offsets[i - 1] + lines[i - 1].Length + 1;
    }

    int ScriptPosition(int row, int column) => (uint)row < offsets.Length
        ? Math.Min(body.Length, offsets[row] + Math.Max(0, column)) : body.Length;

    SimaiHighlight ScriptHighlight() => Playing && !full && chart.Errors.Count == 0
        ? scriptPlayhead.At(timelineTime - cfg.GlobalOffset, body, offsets) : default;

    bool ReadyToSave()
    {
#if !WEB
        scriptFlush?.Invoke();
#endif
        if (chart.Errors.FirstOrDefault() is not { } issue) return true;
        ShowSyntaxProblem(new ChartSyntaxException(doc.Level, body, issue.Position, issue.DisplayMessage));
        return false;
    }

    void ShowSyntaxProblem(ChartSyntaxException issue, Action? locateDraft = null)
    {
        var original = doc;
        string source = doc.Text;
        var d = Popup(Ui.Tr("谱面有语法错误"), 788, 298);
        d.Caption(issue.Message, 30, 114, 17, EditorTheme.Danger, true).MaxWidth = 724;
        d.Caption(Ui.F($"请检查 {levels[issue.Level]} 的 Simai 正文。原文和已有文件均已保留。"), 30, 164, 16);
        d.Actions(Ui.Tr("跳转并修复"), () =>
        {
            d.Close();
            if (locateDraft != null) { locateDraft(); return; }
            if (doc != original || doc.Text != source) { Msg(Ui.Tr("谱面已有更新，请重新检查")); return; }
            if (Playing) Toggle();
            if (page != simaiPage) ChooseEditorMode(true);
            if (page != simaiPage) return;
            if (doc.Level != issue.Level) Switch(issue.Level);
            repairOffset = issue.Position;
        });
    }

    int scriptWidth => page == simaiPage && !full ? W / 2 : 0;
    bool ShowingDisc => full || page is 1 or 3 or simaiPage || alphaDesk != null;
    // 仅提亮无媒体的普通编排和分屏，演出、滤镜与全屏仍以黑色为合成底。
    bool PlainDisc => !full && page is 1 or simaiPage && chart.Alpha == null &&
        !InRoom && !BackgroundEnabled;
    bool WideDisc => full || page == 1 && compact;
    int DiscLeft => WideDisc ? 0 : scriptWidth > 0 ? scriptWidth : 240;
    int DiscWidth => WideDisc ? W : W - (scriptWidth > 0 ? scriptWidth : 600);

    int PreferredPage(int suggested)
    {
        if (suggested is 0 or 1 && cfg.EditorMode == 2)
        {
            lastVmPage = suggested;
            return simaiPage;
        }
        return suggested;
    }

    void ChooseEditorMode(bool simai)
    {
        if (modal || session != null || full || designDrag != null) return;
        if (pending.Active || ObjectDrag || DrawingExtension || alphaDesk != null)
        {
            Msg(Ui.Tr("完成当前绘制或按 Esc 取消后即可切换"));
            return;
        }
#if !ANDROID
        if (Reviewing && !ReviewEditing) { Msg(Ui.Tr("请先退出只读审阅")); return; }
#endif
#if !WEB
        scriptFlush?.Invoke();
#endif
        ClosePopup();
        if (simai && page != simaiPage)
        {
            lastVmPage = page;
            CloseExtensions();
            compact = false;
            ResetPicks();
            page = simaiPage;
        }
        else if (!simai && page == simaiPage)
            page = lastVmPage;
        cfg.EditorMode = simai ? 2 : 1;
        saveAt = Clock.CurrentTime + 100;
    }

    // 保留最后一次可播放的谱面，同时让错误和恢复副本指向正在输入的原文。
    void ApplyScriptSnapshot(Chart parsed)
    {
        if (parsed.Errors.Count == 0)
        {
            ReloadChart(parsed);
            return;
        }
        IndexScript(parsed);
        chart.Errors.Clear();
        chart.Errors.AddRange(parsed.Errors);
        saveAt = Clock.CurrentTime + 1000;
    }

    // 两端共用向导的内容、步骤与选项。示意图只使用编辑器自身的基本图形。
    void ModeWizard(int chosen = 0)
    {
        if (modal) return;
#if !WEB
        scriptFlush?.Invoke();
#endif
        bool first = cfg.EditorMode is not (1 or 2);
        bool script = chosen == 2;
#if !WEB && !ANDROID
        bool autoUpdate = cfg.AutoUpdate;
#endif
        string heading = chosen == 0 ? Ui.Tr("欢迎使用 MaiEditor") : script ? Ui.Tr("开始使用 Simai") : Ui.Tr("开始使用 VM 可视化");
        const int width = 944, height = 612;
        var d = Popup(heading, width, height);
        void Bar(int x, int y, int w, int h, string color)
        {
#if WEB
            d.Decorate(() => Box(x, y, w, h, color));
#else
            d.Card.Add(Block(x, y, w, h, color));
#endif
        }
        void Next(int mode)
        {
            d.Close();
            ModeWizard(mode);
        }
        void Finish()
        {
            d.Close();
            cfg.EditorMode = chosen;
            if (welcome == null) ChooseEditorMode(script);
#if !WEB && !ANDROID
            cfg.AutoUpdate = autoUpdate;
            if (first && !smoke) StartAutoUpdate();
#endif
            Store();
        }
        void Back()
        {
            if (chosen != 0) Next(0);
            else if (!first) d.Close();
            else d.Status.Text = Ui.Tr("请选择一种编辑模式，之后可以随时切换。");
        }
        d.Back = Back;
        void DefaultAction()
        {
            if (chosen == 0) Next(cfg.EditorMode == 2 ? 2 : 1);
            else Finish();
        }
#if WEB
        d.Accept = DefaultAction;
#else
        d.Submit = DefaultAction;
        if (first) d.Card.Children.OfType<QuietAction>().First().Hide();
#endif
        d.Caption(chosen == 0 ? "01   /   02" : "02   /   02", 750, 36, 16, cyan, true);
        Bar(840, 30, 21, 5, cyan);
        Bar(865, 30, 21, 5, chosen == 0 ? EditorTheme.Hover : cyan);
        if (chosen == 0)
        {
            d.Caption(Ui.Tr("选择你的编辑方式"), 35, 118, 26, bright, true);
            d.Caption(Ui.Tr("两种模式共用同一份谱面。可在编辑器顶部切换，或按 F6。"), 36, 158, 17);
            void Card(int x, bool text)
            {
                string color = text ? EditorTheme.Simai : cyan;
                Bar(x, 193, 426, 311, EditorTheme.Base);
                Bar(x, 193, 426, 3, color);
                Bar(x + 19, 215, 388, 110, EditorTheme.Input);
                if (!text)
                {
                    for (int i = 0; i < 6; i++)
                    {
                        Bar(x + 33, 232 + i * 15, 359, 1, EditorTheme.Button);
                        Bar(x + 47 + i * 57, 228 + (i * 5 % 6) * 15, i == 2 ? 91 : 13, 9, i == 2 ? gold : color);
                    }
                    Bar(x + 235, 215, 2, 110, bright);
                }
                else
                {
                    d.Caption("(150){8}", x + 34, 239, 17, color, true);
                    d.Caption("1,2,3/4,5h[8:1],", x + 34, 268, 16, bright);
                    d.Caption("6-2[4:1],7,8,E", x + 34, 297, 16, cyan);
                    Bar(x + 209, 224, 1, 92, EditorTheme.Hover);
                    for (int i = 0; i < 8; i++)
                    {
                        double angle = (i - .5) * Math.PI / 4;
                        Bar(x + 304 + (int)(38 * Math.Cos(angle)), 266 + (int)(38 * Math.Sin(angle)), 8, 8, i == 2 ? gold : color);
                    }
                    Bar(x + 302, 264, 12, 12, cyan);
                }
                d.Caption(text ? Ui.Tr("Simai 文本") : Ui.Tr("VM 可视化"), x + 21, 359, 22, bright, true);
                d.Caption(text ? Ui.Tr("左侧输入谱面，右侧实时预览圆盘。") : Ui.Tr("在圆盘和时间轴上放置、拖动和选择物件。"), x + 21, 401, 16);
                d.Button(text ? Ui.Tr("使用 Simai") : Ui.Tr("使用 VM 可视化"), x + 20, 435, 386, 48,
                    () => Next(text ? 2 : 1), true, color);
            }
            Card(35, false);
            Card(483, true);
            d.Caption(Ui.Tr("选择会保存在本机，之后仍可重新打开向导。"), 36, 538, 15, muted);
            if (!first) d.Button(Ui.Tr("取消"), 768, 539, 141, 43, d.Close);
            return;
        }
        d.Caption(Ui.Tr("记住这三个操作"), 36, 122, 26, bright, true);
        void Tip(int row, string key, string description)
        {
            int y = 174 + 78 * row;
            Bar(36, y, 873, 64, EditorTheme.Base);
            Bar(36, y, 4, 64, script ? EditorTheme.Simai : cyan);
            d.Caption(key, 61, y + 32, 18, cyan, true);
            d.Caption(description, 333, y + 32, 17, bright);
        }
        Tip(0, script ? Ui.Tr("Ctrl + 空格") : Ui.Tr("Compose   /   编排"), script ? Ui.Tr("输入指令时打开补全列表。") : Ui.Tr("在圆盘放置物件，拖动时间轴上的音符调整位置。"));
        Tip(1, script ? "Ctrl + Enter" : Ui.Tr("Design   /   设计"), script ? Ui.Tr("从光标所在物件开始试听，再按一次暂停。") : Ui.Tr("从左侧选择效果，在右侧调节参数并预览。"));
        Tip(2, script ? "F8" : "F5", script ? Ui.Tr("定位下一个语法错误，Shift + F8 返回上一个。") : Ui.Tr("打开全屏预览，按 Esc 返回编排。"));
#if !WEB && !ANDROID
        d.Check(Ui.Tr("启动时检查 GitHub 并自动下载更新包"), 36, 424, 650, () => autoUpdate, value => autoUpdate = value);
        d.Caption(Ui.Tr("下载完成后会询问何时重启，未保存的谱面不会被自动关闭。"), 38, 492, 16);
#else
        d.Caption(Ui.Tr("使用顶部按钮或按 F6，即可切回另一种编辑方式。"), 38, 468, 17);
#endif
        d.Button(Ui.Tr("上一步"), 36, 539, 152, 46, Back);
        d.Button(Ui.Tr("开始使用"), 719, 539, 190, 46, Finish, true);
    }
}
