using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using MaiEditor.Collaboration;

namespace MaiEditor;

public partial class Studio
{
    [JSImport("signal", "studio")]
    private static partial void Signal(string name, string value);

    int serial, project;
    bool toy, canProfile, canShare, hasRecovery, hasProject;
    internal static bool PackageOnly => Instance.toy;
    [JSExport]
    public static void ToyCapabilities(bool profile, bool share)
    {
        Instance.canProfile = profile;
        Instance.canShare = share;
    }
    int recentOffset;
    bool? welcome = true;
    readonly Dictionary<int, Action<string>> replies = [];
    BrowserRecent[] recent = [];
    readonly List<(double Due, Action Action)> timers = [];

    void Request(string kind, TextRequest? data, Action<string> receive)
    {
        int id = ++serial;
        replies.Add(id, receive);
        Signal(kind, JsonSerializer.Serialize(new BrowserRequest(id, data), WebJson.Default.BrowserRequest));
    }

    [JSExport]
    public static bool Reply(int id, string? result)
    {
        if (!Instance.replies.Remove(id, out var action) || result == null) return false;
        bool applied = false;
        Instance.Safe(() =>
        {
            action(result);
            applied = true;
        });
        return applied;
    }
    [JSExport]
    public static void Notice(string text) => Instance.Msg(text);
    [JSExport]
    public static void Initialise(string preferences, bool hasToy)
    {
        var app = Instance;
        app.toy = hasToy;
        app.Reload();
        Preferences(preferences);
        if (app.cfg.EditorMode is not (1 or 2)) app.ModeWizard();
    }
    [JSExport]
    public static void Preferences(string value)
    {
        var app = Instance;
        var next = string.IsNullOrEmpty(value) ? new Settings() : JsonSerializer.Deserialize(value, WebJson.Default.Settings) ?? new();
        next.Shortcuts ??= [];
        next.Volumes ??= [];
        next.Scale = Math.Clamp(next.Scale, .3f, 2);
        next.Speed = Math.Clamp(next.Speed, 1, 20);
        next.TouchSpeed = Math.Clamp(next.TouchSpeed, 1, 20);
        next.HoldSpeed = Math.Clamp(next.HoldSpeed, 0, 20);
        next.SpeedVersion = 1;
        next.GlobalOffset = Math.Clamp(next.GlobalOffset, -1000, 1000);
        next.CursorSize = Math.Clamp(next.CursorSize, .4f, 1.6f);
        next.Language = Math.Clamp(next.Language, 0, 2);
        next.HoverDelay = Math.Clamp(next.HoverDelay, 0, 2000);
        next.PerformanceMonitor = Math.Clamp(next.PerformanceMonitor, 0, 2);
        // 更新监视器或显示设置时保留正在播放的音效及其调度位置。
        bool offsetChanged = app.cfg.GlobalOffset != next.GlobalOffset;
        bool previewChanged = app.cfg.Background != next.Background || app.cfg.VideoBackground != next.VideoBackground;
        bool languageChanged = app.cfg.Language != next.Language;
        Ui.Language = next.Language;
        app.cfg = next;
        if (languageChanged)
        {
            app.messageUntil = 0;
            app.designReady = false;
            app.designShelf?.SelectEffect(false);
        }
        if (previewChanged) app.SyncWebBackground();
        if (offsetChanged) app.BuildSounds();
        Signal("preferences", JsonSerializer.Serialize(next, WebJson.Default.Settings));
    }
    [JSExport]
    public static string LocaleCatalog() => Ui.Catalog();
    [JSExport]
    public static string DefaultPreferences() => JsonSerializer.Serialize(new Settings(), WebJson.Default.Settings);
    [JSExport]
    public static string GetPreferences() => JsonSerializer.Serialize(Instance.cfg, WebJson.Default.Settings);
    [JSExport]
    public static double ManagedBytes() => GC.GetTotalMemory(false);
    [JSExport]
    public static void SetRecent(string json, bool recoveryFound)
    {
        Instance.recent = JsonSerializer.Deserialize(json, WebJson.Default.BrowserRecentArray) ?? [];
        Instance.ScrollRecent(Instance.recentOffset);
        Instance.hasRecovery = recoveryFound;
    }

    // 解包和媒体解码之间只保留一个候选。取消、超时或切换谱面后不能套用旧难度。
    (int Level, PackageChart Source)? pendingImport;
    PackageChart? importedSource;
    internal static int FallbackMeter => Instance.meter;
    internal static PackageChart? ImportedSource => Instance.importedSource;
    int importRevision;
    internal static void StageImport(int level, PackageChart source)
    {
        var app = Instance;
        int revision = ++app.importRevision;
        app.pendingImport = (level, source);
        app.Schedule(() =>
        {
            if (app.importRevision == revision) app.pendingImport = null;
        }, 60000);
    }

    internal static Chart? CurrentChart(string text, int level) =>
        Instance.hasProject && Instance.doc.Level == level && Instance.doc.Text == text ? Instance.chart : null;

    void StartDocument(string text, int level, double position, int target, bool dirty, string? baseline = null)
    {
        EndProjectField();
        if (text.Length > 8 * 1024 * 1024) throw new FormatException(Ui.Tr("谱面文本超过 8 MiB"));
        var next = dirty ? Document.Recover(text, baseline ?? Document.Empty) : new Document(text);
        if (level is >= 1 and <= 7) next.Level = level;
        var prepared = pendingImport;
        pendingImport = null;
        var source = prepared is { } loaded && loaded.Level == next.Level && loaded.Source.Text == text ? loaded.Source : null;
        var map = source?.Selected ?? next.Read();
        // 换曲释放上一份校验结果，编辑期间无需再保留一份大型叠加流。
        importedSource = source == null ? null : source with { Selected = null };
        CancelGesture();
        CloseExtensions();
        ClosePopup();
        ClearReview();
        reviewEnd = 0;
        snippetEnd = -1;
        heldOriginal = false;
        replies.Clear();
        project++;
        tool = 0;
        timingIndex = -1;
        session = null;
        alphaDesk = designShelf = null;
        ClearEffects();
        pointScroll = 0;
        browsingPoints = eventsTab = compact = full = false;
        loopA = loopB = -1;
        if (Playing) Toggle();
        track.IsRunning = false;
        audioLength = 0;
        audioRevision++;
        ResetTiming();
        audioFile = "";
        imagePath = moviePath = null;
        extensionSkin = "";
        userTextures.Clear();
        timers.Clear();
        welcome = null;
        hasProject = true;
        page = PreferredPage(target);
        doc = next;
        chart = new();
        ReloadChart(map);
        Seek(position);
        messageUntil = 0;
    }

    [JSExport]
    public static void OpenProject(string text, int level, double position, string reviewJson, string? baseline)
    {
        var record = string.IsNullOrEmpty(reviewJson) ? null : JsonSerializer.Deserialize(reviewJson, ArchiveJson.Strict.ReviewData);
        record?.Validate();
        if (record != null && record.After != text) throw new FormatException(Ui.Tr("审阅新版与谱面内容不一致"));
        Instance.StartDocument(text, level, position, 1, baseline != null, baseline);
        if (record != null) Instance.EnterReview(record);
    }

    [JSExport]
    public static void RestorePage(bool reviewing, bool reviewDirty)
    {
        if (Instance.review != null)
        {
            Instance.review.Changed = reviewDirty;
            Instance.page = reviewing ? reviewPage : 1;
        }
    }

    [JSExport]
    public static string Snapshot(bool export)
    {
        var a = Instance;
        if (export && a.chart.Errors.Count != 0)
            throw new FormatException(Ui.Tr("请先在 Simai 文本中修复错误"));
        var result = new BrowserSnapshot(a.project, a.title, a.doc.Get("artist"), export ? a.doc.ExportText(a.meter) : a.doc.Text,
            a.doc.Level, a.Time, a.UnsavedWork, a.CurrentReview(), a.Reviewing, a.ReviewDirty, a.doc.Dirty,
            !export && a.doc.Dirty ? a.doc.SavedText : null, a.welcome != null, a.hasProject, a.page, a.full, a.tool, a.message, a.doc.LevelMask);
        return JsonSerializer.Serialize(result, WebJson.Default.BrowserSnapshot);
    }

    [JSExport]
    public static bool CanSave() => Instance.ReadyToSave();

    internal static bool OfferRepair(int projectId, string source, ChartSyntaxException fault)
    {
        var app = Instance;
        if (projectId != app.project || source != app.doc.Text || app.welcome != null || app.modal) return false;
        app.ShowSyntaxProblem(fault);
        return true;
    }

    [JSExport]
    public static bool HasChanges() => Instance.UnsavedWork || Instance.session?.Changed == true;

    [JSExport]
    public static void Saved(int project, string text, bool review)
    {
        var a = Instance;
        if (project != a.project) return;
        if (review) { a.MarkReviewSaved(text); return; }
        if (a.doc.ExportText(a.meter) != text) return;
        var original = a.doc.Text;
        a.doc.AcceptExport(text, a.meter);
        if (original != text) a.Reload();
        if (a.page == simaiPage) Signal("script-saved", "");
    }

    void Store()
    {
        Signal("preferences", GetPreferences());
        if (hasProject) Signal("recover", Snapshot(false));
        saveAt = 0;
    }
    void OpenDialog(int type = 0)
    {
        if (type == 0) Discard(() => Signal("open", "project"));
        else Signal("open", type == 1 ? "music" : type == MovieFile ? "video" : "background");
    }
    void SaveDialog(bool copy = false)
    {
        if (toy) Signal("save", copy ? "package" : "current");
        else Signal("save", copy ? "as" : Reviewing ? "review" : "current");
    }
    void ExportPackageDialog() => Signal("save", "package");
    void SaveReviewDialog() => Signal("save", toy ? "current" : "review");
    void Recover() => Discard(() => Signal("restore", ""));
    void WindowModeToggle() => Signal("fullscreen", "");
    void ShowEditor() => ShowEditorAt(focus?.Position ?? 0);
    void ShowEditorAt(int offset)
    {
        if (Playing) Toggle();
        var original = doc;
        Request("text", new(body, offset, doc.Level, title, doc.Text, levels[doc.Level] + "   " + level), value =>
        {
            if (original != doc) throw new InvalidOperationException(Ui.Tr("工程已改变，请重新打开文本编辑器"));
            var source = SetBody(doc.Text, doc.Level, value);
            var candidate = new Document(source) { Level = doc.Level };
            var map = candidate.Read();
            if (map.Errors.Count != 0) throw new FormatException(map.Errors[0].DisplayMessage);
            if (source != doc.Text) ApplySource(source, parsed: map);
        });
    }
    void ShortcutDialog() => Signal("shortcuts", JsonSerializer.Serialize(commands.Where(c => c.Id != Cmd.Chat)
        .Select(c => new ShortcutItem(c.Id.ToString(), toy ? c.Id switch
        {
            Cmd.Open => Ui.Tr("打开 .maiz 谱面包"),
            Cmd.Save => Ui.Tr("保存本机副本"),
            Cmd.SaveAs or Cmd.ExportPackage => Ui.Tr("导出 .maiz 谱面包"),
            _ => c.Name
        } : c.Name, c.Default, Ui.Tr(shortcutGroups[c.Group]))).ToArray(), WebJson.Default.ShortcutItemArray));
    void OpenSettings() => Signal("settings", GetPreferences());
    void Home()
    {
        if (!hasProject || welcome != null) return;
        ClosePopup();
        if (!CanNavigate()) return;
        if (Playing) Toggle();
        Signal("return-home", project.ToString(CultureInfo.InvariantCulture));
    }

    [JSExport]
    public static bool HasReviewDraft() => Instance.review?.HasDraft == true;

    [JSExport]
    public static bool CompleteHome(int id, bool discard)
    {
        var a = Instance;
        if (a.project != id || !a.hasProject || a.welcome != null || !a.CanNavigate() || !discard && a.UnsavedWork)
            return false;
        if (discard)
        {
            // 释放编辑状态、撤销栈和媒体引用，避免从起始页再次进入已放弃的版本。
            a.StartDocument(Document.Empty, 5, 0, 0, false);
            a.hasProject = false;
        }
        a.welcome = true;
        a.recentOffset = 0;
        a.Store();
        Signal("recent", "");
        return true;
    }
    void UseChart(Chart view)
    {
        shapes.Clear();
        RefreshPreview(view);
        chartEnd = view.End;
        if (view.Notes.Any(n => n.Noise)) Signal("noise-init", "");
        PrepareStream();
    }
    void Schedule(Action action, int delay) => timers.Add((Clock.CurrentTime + delay, action));

    [JSExport]
    public static void RenderPreview()
    {
        var app = Instance;
        if (!app.hasProject || app.welcome != null || app.pending.Active || app.DrawingExtension || app.session != null
            || app.designDrag != null || app.designShelf?.Adjusting == true)
            throw new InvalidOperationException(Ui.Tr("请先完成当前编辑，再生成预览"));
        var state = (app.full, app.page, app.shiftX, app.shiftY, app.designShelf, app.centre, app.R, app.localMatrix, app.movePivot);
        var view = (app.discMatrix, app.hitMatrix, app.filtering, app.filterEpoch);
        var captions = app.captionHits.ToArray();
        var hits = app.targets.ToArray();
        try
        {
            // 单独绘制预览。编辑工具、标题、文件路径、通知与审阅讨论均不进入分享画布。
            app.full = true;
            app.page = 1;
            app.shiftX = app.shiftY = app.used = 0;
            app.SyncScene();
            app.Box(0, 0, app.W, app.H, "000000");
            app.DrawDiscScene();
            app.DrawPreviewStats(sharing: true);
            app.Finish();
        }
        finally
        {
            (app.full, app.page, app.shiftX, app.shiftY, app.designShelf, app.centre, app.R, app.localMatrix, app.movePivot) = state;
            (app.discMatrix, app.hitMatrix, app.filtering, app.filterEpoch) = view;
            app.captionHits.Clear();
            app.captionHits.AddRange(captions);
            app.targets.Clear();
            app.targets.AddRange(hits);
            app.SyncScene();
        }
    }

    [JSExport]
    public static void Frame(double elapsed, double width, double height, double time, bool running)
    {
        var app = Instance;
        Clock.CurrentTime = elapsed;
        var scale = Math.Max(.01, Math.Min(width / 1440, height / layoutHeight));
        app.W = (int)Math.Ceiling(width / scale);
        app.H = (int)Math.Ceiling(height / scale);
        app.stage.Scale = new((float)scale);
        app.Time = time;
        app.track.IsRunning = running;
        app.Frame();
    }
    bool previewIdle;
    void Frame()
    {
        for (int i = timers.Count - 1; i >= 0; i--)
        {
            if (timers[i].Due > Clock.CurrentTime) continue;
            var action = timers[i].Action;
            timers.RemoveAt(i);
            Safe(action);
        }
        if (saveAt > 0 && Clock.CurrentTime >= saveAt) Safe(Store);
        BeginMotion();
        UpdateWorkspaceMotion();
        used = 0;
        shiftX = shiftY = 0;
        clicks.Clear();
        Box(0, 0, W, H, full ? "000000" : EditorTheme.Input);
        if (!full && welcome == null && ShowingDisc)
            Box(DiscLeft, NoteTracks.Bottom, DiscWidth, workHeight, PlainDisc ? EditorTheme.Canvas : "000000");
        if (welcome != null)
        {
            SyncAlphaMedia(true);
            DrawHome();
        }
        else
        {
            SyncStreamSurface();
            if (Reviewing) { RefreshReview(); SyncReviewSelection(review!); }
            UpdateReviewSounds();
            TickAudio();
            timelineTime = TimelinePosition();
            SyncScene();
            if (!full)
            {
                DrawShell();
                Chrome();
                if (session == null) DrawPlayback();
            }
            if (Reviewing) DrawReview();
            else
            {
                if (ShowingDisc) DrawDiscScene();
                if (PreviewIndicatorsVisible) DrawPreviewStats();
                if (!full) DrawWorkspace();
            }
            shiftX = shiftY = 0;
            SyncReviewTools();
            if (full) DrawPreviewBar();
            else if (SelectingNotes) DrawNoteBox();
            else NavigationHint();
        }
        bool idle = full && PreviewOpacity == 0 && welcome == null;
        if (idle != previewIdle)
        {
            previewIdle = idle;
            Signal("preview-idle", idle ? "1" : "0");
        }
        SyncSimaiPage();
        DrawOverlays();
        if (!full && messageUntil > Clock.CurrentTime && !ReviewFooterMessage)
        {
            float x = scriptWidth > 0 ? centre.X : W / 2f;
            float y = pending.Active ? NoteTracks.Bottom + 31 : H - 86;
            Box(x - 318, y - 18, 636, 36, ink, .96f, 8);
            Label(message, x, y, 15, gold, true, true, 613);
        }
        Finish();
    }
}
