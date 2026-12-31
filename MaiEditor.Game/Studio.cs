// 桌面编辑器生命周期、文档事务及控制点。
using System.Text.Json;
using System.Globalization;
#if !WEB
using osu.Framework.Configuration;
using osu.Framework.Graphics.Performance;
using SixLabors.ImageSharp;
#endif
namespace MaiEditor;

public class Settings
{
    // 0 表示尚未完成首次引导，1 为可视化，2 为 Simai 分屏。
    public int EditorMode { get; set; }
    public bool AutoUpdate { get; set; } = true;
    public float Wave { get; set; } = .25f;
    public float Dim { get; set; } = .25f;
    public float Sfx { get; set; } = .65f;
    public float Volume { get; set; } = .7f;
    public float Master { get; set; } = 1;
    public bool Muted
    {
        get; set;
    }
    public int SpeedVersion
    {
        get; set;
    }
    public float Speed { get; set; } = 7.5f;
    public float TouchSpeed { get; set; } = 7.5f;
    public float HoldSpeed
    {
        get; set;
    }
    public double StarTrail
    {
        get; set;
    }
    public double StarLinger
    {
        get; set;
    }
    public float StarScale { get; set; } = 1;
    public float Scale { get; set; } = 1;
    public int GlobalOffset
    {
        get; set;
    }
    public int Offset
    {
        get; set;
    }
    public bool AutoSeek { get; set; } = true;
    public bool FollowSimai { get; set; } = true;
    public bool Each { get; set; } = true;
    public bool Effects { get; set; } = true;
    public bool OsuCursor { get; set; } = true;
    public float CursorSize { get; set; } = .8f;
    public float ChatHeight { get; set; } = .4f;
    public bool DockChat { get; set; }
    public bool Spin { get; set; } = true;
    public bool Paths { get; set; } = true;
    public bool Sensors { get; set; } = true;
    public bool Numbers { get; set; } = true;
    public bool Adjust { get; set; } = true;
    public float RingBrightness { get; set; } = .75f;
    public float RingThickness { get; set; } = 1.5f;
    public bool DragTimecode { get; set; }
    public bool FollowNoteSpeed
    {
        get; set;
    }
    public bool RhythmLines { get; set; } = true;
    public bool Ticks { get; set; } = true;
    public bool Markers { get; set; } = true;
    public bool NoteGuides { get; set; } = true;
    public bool ComposeEffects { get; set; } = true;
    public MuriOptions Muri { get; set => field = value ?? MuriOptions.Default; } = MuriOptions.Default;
    public bool DesignStats { get; set; }
    public bool ShowJudgeInfo { get; set; } = true;
    public bool ShowComboInfo { get; set; } = true;
    public bool ShowJudgeText { get; set; } = true;
    public bool DxSkin { get; set; }
    public MajdataEdit.EditorComboIndicator ComboDisplay { get; set; } = MajdataEdit.EditorComboIndicator.Combo;
    public bool Timing { get; set; } = true;
    public bool Breaks { get; set; } = true;
    public bool FillVideo
    {
        get; set;
    }
    public bool VideoBackground { get; set; } = true;
#if !ANDROID && !WEB
    public string MovieWipe { get; set; } = "";
#endif
    public bool Background { get; set; } = true;
    public int Language
    {
        get; set;
    }
    public Dictionary<string, float> Volumes { get; set; } = [];
    public Dictionary<string, string> Shortcuts { get; set; } = [];
    public int HoverDelay { get; set; } = 300;
    public int PerformanceMonitor { get; set; }
    public bool InvertWheel { get; set; }
}
public partial class Studio
{
    readonly string[] args;
    public Studio(string[] args) => this.args = args;
    Document doc = new();
    Chart chart = new();
    double[] timingChanges = [];
    Settings cfg = new();
#if !WEB
    static readonly string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MaiEditor");
    static readonly string config = Path.Combine(data, "studio.json"), recovery = Path.Combine(data, "recovery.txt");
#endif
    string Body => doc.Get(doc.Key);
    string title = "", level = "", message = "", body = "";
    string[] lines = [];
    int[] offsets = [];
    int page = 1, tool, timingIndex = -1, meter = 4;
    double messageUntil, saveAt;
    bool full, compact;
    readonly HashSet<Note> selected = [];
    Note? focus => selected.LastOrDefault();
    const int PictureFile = 2, MovieFile = 3;
    internal const float VideoWidthPerRadius = 10.8f * 1.1626f / 4.8f;
    bool showingVideo;
    string? imagePath, moviePath;
    bool PreviewEnabled(bool movie)
    {
#if !ANDROID && !WEB
        if (InRoom && roomHost == null) return movie ? roomVideo : roomBackdrop;
#endif
        return movie ? cfg.VideoBackground : cfg.Background;
    }
    bool PreviewPicture => imagePath != null && PreviewEnabled(false);
    bool PreviewMovie => moviePath != null && PreviewEnabled(true);
    bool BackgroundEnabled => PreviewPicture || PreviewMovie;

    void SetPreview(bool movie, bool show)
    {
#if !ANDROID && !WEB
        if (InRoom && roomHost == null)
        {
            if (movie) roomVideo = show;
            else roomBackdrop = show;
            return;
        }
#endif
        if (movie) cfg.VideoBackground = show;
        else cfg.Background = show;
        saveAt = Clock.CurrentTime + 500;
#if WEB
        SyncWebBackground();
#endif
    }

    void RemoveBackdrop(bool movie)
    {
#if !ANDROID && !WEB
        if (InRoom)
        {
            if (roomHost == null || hostFiles is not { } files) MediaDialog();
            else HostMediaDialog(movie ? files with { Video = null, SendVideo = false }
                : files with { Background = null, SendPicture = false });
            return;
        }
#endif
#if WEB
        Signal("remove-media", movie ? "video" : "background");
#else
        SetBackdrop(movie, null);
#endif
    }
    Tempo Point => timingIndex >= 0 && timingIndex < chart.Tempos.Count ? chart.Tempos[timingIndex] : chart.At(Time);
#if !WEB
    Texture? backdrop;
    // 导出时只移动这两组预览图层，保留编辑器控件原有的深度和输入顺序。
    readonly Container sceneSlot = new() { RelativeSizeAxes = Axes.Both };
    readonly Container notesSlot = new() { RelativeSizeAxes = Axes.Both };
    readonly osu.Framework.Graphics.Shapes.Box discBackdrop = new();
    readonly Container backgroundArea = new() { Masking = true };
    readonly Sprite artwork = new() { RelativeSizeAxes = Axes.Both, Anchor = Anchor.Centre, Origin = Anchor.Centre, FillMode = FillMode.Fill };
    ChartVideo? video;
    [osu.Framework.Allocation.Resolved] private FrameworkConfigManager frameworkConfig { get; set; } = null!;
    void WindowModeToggle()
    {
#if ANDROID
        compact = !compact;
#else
        var mode = frameworkConfig.Get<WindowMode>(FrameworkSetting.WindowMode);
        frameworkConfig.SetValue(FrameworkSetting.WindowMode, mode == WindowMode.Windowed ? WindowMode.Borderless : WindowMode.Windowed);
#endif
    }
    bool smoke => args.Contains("--smoke");
    protected override void LoadComplete()
    {
        base.LoadComplete();
        Directory.CreateDirectory(data);
        if (!smoke && File.Exists(config))
            try
            {
                cfg = JsonSerializer.Deserialize<Settings>(File.ReadAllText(config)) ?? new();
            }
            catch (JsonException) { Msg(Ui.Tr("设置无效，已加载默认值")); }
        Ui.Language = cfg.Language = Math.Clamp(cfg.Language, 0, 2);
        if (cfg.SpeedVersion == 0)
        {
            cfg.Speed = cfg.TouchSpeed = 7.5f;
            cfg.HoldSpeed = 0;
            cfg.SpeedVersion = 1;
        }
        cfg.GlobalOffset = Math.Clamp(cfg.GlobalOffset, -1000, 1000);
        cfg.CursorSize = Math.Clamp(cfg.CursorSize, .4f, 1.6f);
        cfg.ChatHeight = Math.Clamp(cfg.ChatHeight, .28f, .78f);
        cfg.Shortcuts ??= [];
        cfg.HoverDelay = Math.Clamp(cfg.HoverDelay, 0, 2000);
        cfg.PerformanceMonitor = Math.Clamp(cfg.PerformanceMonitor, 0, 2);
        FrameStatistics.Value = (FrameStatisticsMode)cfg.PerformanceMonitor;
        FrameStatistics.BindValueChanged(change =>
        {
            // 同时记录框架快捷键切换的档位。
            cfg.PerformanceMonitor = (int)change.NewValue;
            saveAt = Clock.CurrentTime + 500;
        });
        music.Value = cfg.Volume;
#if !ANDROID
        if (!smoke || args.Contains("--screen"))
            frameworkConfig.SetValue(FrameworkSetting.WindowMode, WindowMode.Borderless);
        else if (args.Contains("--window"))
        {
            frameworkConfig.SetValue(FrameworkSetting.WindowedSize, new D.Size(1280, 800));
            frameworkConfig.SetValue(FrameworkSetting.WindowMode, WindowMode.Windowed);
        }
        Window.Title = "MaiEditor";
#endif
        Add(stage);
        stage.Add(new osu.Framework.Graphics.Shapes.Box { RelativeSizeAxes = Axes.Both, Colour = Col(EditorTheme.Input) });
        stage.Add(sceneSlot);
        sceneSlot.Add(discBackdrop);
        PrepareAlpha();
        backgroundArea.Add(artwork);
        InitialiseWelcome();
        InitialisePlayback();
        stage.Add(panels);
        stage.Add(notesSlot);
        notesSlot.Add(ui);
        ui.Add(beatLayer);
        PrepareComboFont();
        comboLayer.Add(captionEdge);
        comboLayer.Add(numberEdge);
        comboLayer.Add(comboCaption);
        comboLayer.Add(comboNumber);
        ui.Add(comboLayer);
        ui.Add(eachLayer);
        stage.Add(native);
        PrepareControls();
        stage.Add(popupLayer = new PopupInput(this) { Depth = -20, RelativeSizeAxes = Axes.Both });
        Reload();
#if !ANDROID
        InitialisePointer();
        dropWindow = Window;
        dropWindow.DragDrop += QueueFileDrop;
        if (smoke && args.Contains("--layer-audit"))
        {
            LayerSmoke();
            return;
        }
        if (smoke && args.Contains("--stream-effect-audit"))
        {
            StreamEffectSmoke();
            return;
        }
        if (smoke && args.Contains("--home-audit"))
        {
            HomeReturnSmoke();
            return;
        }
        if (smoke && args.Contains("--movie-audit"))
        {
            MovieExportSmoke();
            return;
        }
        if (smoke && args.Contains("--mode-audit"))
        {
            ModeSmoke();
            return;
        }
        if (smoke && args.Contains("--noise-frames"))
        {
            NoiseFrames();
            return;
        }
        if (smoke && args.Contains("--perf-audit"))
        {
            PerformanceSmoke();
            return;
        }
        if (smoke && args.Contains("--alpha-audit"))
        {
            AlphaSmoke();
            return;
        }
        if (smoke && args.Contains("--selection-audit"))
        {
            SelectionSmoke();
            return;
        }
        if (smoke && args.Contains("--source-audit"))
        {
            SourceSmoke();
            return;
        }
        if (smoke && args.Contains("--package-audit"))
        {
            PackageSmoke();
            return;
        }
        if (smoke && args.Contains("--settings-audit"))
        {
            SettingsSmoke();
            return;
        }
        if (smoke && args.Contains("--review-audit"))
        {
            ReviewSmoke();
            return;
        }
        if (smoke && args.Contains("--room-audit"))
        {
            RoomSmoke();
            return;
        }
#endif
        if (smoke && args.Contains("--edit-audit"))
        {
            EditingSmoke();
            return;
        }
#if !ANDROID
        if (smoke && args.Contains("--audio-audit"))
        {
            AudioProjectSmoke();
            return;
        }
#endif
        if (smoke && args.Contains("--zone-audit"))
        {
            ZoneAudit();
            return;
        }
        if (smoke && args.Contains("--changelog-audit"))
        {
            ChangelogSmoke();
            return;
        }
        if (smoke && args.Contains("--star-audit"))
        {
            StarAudit();
            return;
        }
        if (smoke && args.Contains("--slide-audit"))
        {
            SlideSmoke();
            return;
        }
        if (smoke && args.Contains("--welcome"))
        {
            WelcomeSmoke();
            return;
        }
        if (args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal)) is { } path)
        {
            if (smoke)
            {
                if (!File.Exists(path))
                    throw new FileNotFoundException(Ui.Tr("测试谱面不存在"), path);
                Open(path);
            }
            else
            {
                try
                {
                    Open(path);
                }
                catch (Exception ex) { ShowHome(false, false); Msg(ex.Message); }
            }
        }
        else if (smoke && args.Contains("--boundary"))
            StartDocument(new Document(), null, 1);
        else if (smoke)
            OpenSmokeExample();
        else
            ShowHome(cfg.EditorMode is 1 or 2, false);
        if (!smoke && cfg.EditorMode is not (1 or 2)) ShowFirstRun();
#if !ANDROID
        else if (!smoke) StartAutoUpdate();
#endif
        if (smoke)
        {
            if (args.Contains("--bpm-audit"))
            {
                BpmAudit();
                return;
            }
            if (args.Contains("--offset-audit"))
            {
                OffsetAudit();
                return;
            }
            if (args.Contains("--video-audit"))
            {
                VideoAudit();
                return;
            }
            if (args.Contains("--boundary"))
            {
                CheckTrackBoundary();
                return;
            }
            if (doc.Path != null)
            {
                var slide = chart.Notes.FirstOrDefault(n => n.Slides.Count > 0 && n.Time > 45000);
                Scheduler.AddDelayed(() => Seek(slide?.Time ?? 30000), 650);
            }
            ScheduleSmoke();
        }
        else if (File.Exists(recovery))
            Msg(Ui.Tr("发现恢复副本，按 Ctrl + R 打开"));
#if !ANDROID
        Updates.DesktopUpdate.ReportReady();
#endif
    }
    void ShowFirstRun()
    {
        // 命令行打开谱面包时，导入确认可能先占用窗口。
        if (modal) Scheduler.AddDelayed(ShowFirstRun, 150);
        else if (cfg.EditorMode is not (1 or 2)) ModeWizard();
    }
    // 复现音符从右边界进入第六轨的现场，测试对象只存在于当前进程。
    void CheckTrackBoundary()
    {
        const double eventTime = 17021.73913043482;
        var probe = Codec.ParseNote("6", 0, eventTime, 500);
        trackLayout = NoteTracks.Layout([probe]);
        music.Value = cfg.Sfx = 0;
        Scheduler.AddDelayed(() =>
        {
            Seek(eventTime - zoom / 2 - 500);
            Toggle();
        }, 650);
        bool outside = false;
        int frames = 0;
        Scheduler.AddDelayed(() =>
        {
            if (!Playing)
                return;
            if (timelineTime + zoom / 2 < eventTime)
                outside = true;
            foreach (var h in timelineHits)
            {
                if (h.Note == probe && PickTimeline(new Vector2(h.X, h.Y)) == probe && NoteTracks.At(h.Y) == 6)
                    frames++;
            }
        }, 16, true);
        Scheduler.AddDelayed(() =>
        {
            if (!outside || frames == 0)
                throw new InvalidOperationException(Ui.Tr("第六轨边界验证未通过"));
            string dir = Path.GetFullPath("MaiEditor.VisualTests");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "boundary.txt"), $"time={eventTime:R}, lane=6, outside={outside}, insideChecks={frames}");
            Exit();
        }, 2600);
    }

    void ScheduleSmoke()
    {
        if (args.Contains("--audit"))
        {
            string dir = Path.GetFullPath(args.Contains("--window") ? "MaiEditor.VisualTests/window" : "MaiEditor.VisualTests");
            Directory.CreateDirectory(dir);
            var views = new[] { "compose", "zones", "properties", "slide", "touch", "rings", "each", "timing", "setup", "design", "verify", "audio", "preview", "input", "browse", "save", "overwrite", "return", "text", "discard" };
            int step = 0;
            void Next()
            {
                if (step == views.Length)
                {
                    if (dialogs.Count != 1 || !doc.Dirty)
                        throw new InvalidOperationException(Ui.Tr("取消前的文档状态错误"));
                    dialogs.Peek().Close();
                    if (modal || !doc.Dirty)
                        throw new InvalidOperationException(Ui.Tr("取消确认后丢失修改"));
                    doc.Undo();
                    File.WriteAllText(Path.Combine(dir, "result.txt"), $"notes={chart.Notes.Count} cues={events.Count} samples={sounds.Count} triggered={played} peaks={waveSamples} metronome={metronome.HasSamples} size={DrawWidth}x{DrawHeight}");
                    Exit();
                    return;
                }
                string name = views[step++];
                full = name == "preview";
                page = name switch
                {
                    "setup" => 0,
                    "timing" => 2,
                    "design" => 3,
                    "verify" => 4,
                    _ => 1
                };
                if (name == "audio") OpenSettings();
                if (name == "preview") CloseSettings();
                if (name == "zones")
                {
                    foreach (var h in timelineHits)
                        if (PickTimeline(new Vector2(h.X, h.Y)) != h.Note)
                            throw new InvalidOperationException(Ui.Tr("轨道与命中位置不一致"));
                    tool = 4;
                    Seek(0);
                    mouse = KeyAt(1, "A");
                    messageUntil = 0;
                }
                if (name == "properties")
                {
                    messageUntil = 0;
                    tool = 3;
                    var note = chart.Notes.FirstOrDefault(x => x.Slides.Count > 0 && x.Time > 45000);
                    if (note != null)
                        Select(note);
                }
                if (PickTimeline(new Vector2(-100, -100)) != null || PickDisc(new Vector2(-100, -100)) != null)
                    throw new InvalidOperationException(Ui.Tr("空白处不应命中物件"));
                if (name is "browse" or "save" or "overwrite" or "text" or "discard")
                {
                    if (dialogs.Peek().InitialFocus is { HasFocus: false })
                        throw new InvalidOperationException(Ui.Tr("弹窗焦点缺失 ") + name);
                }
                if (name == "each")
                {
                    var pair = chart.Notes.Where(n => n.Each && !n.Touch && !n.Hidden).GroupBy(n => n.Time)
                        .FirstOrDefault(g => g.Count() == 2 && Math.Abs(g.First().Lane - g.Last().Lane) is 2 or 6);
                    if (pair != null)
                        Seek(pair.Key - 145);
                }
                if (name == "return" && dialogs.Count == 2)
                    dialogs.Peek().Close();
                if (name is not ("overwrite" or "return"))
                    while (modal)
                        dialogs.Peek().Close();
                if (name == "input")
                    EditLength();
                if (name == "browse")
                    OpenDialog();
                if (name == "save")
                    SaveDialog(true);
                if (name == "overwrite")
                {
                    if (doc.Path != null && File.Exists(doc.Path))
                        dialogs.Peek().Submit!();
                    if (doc.Path != null && dialogs.Count != 2)
                        throw new InvalidOperationException(Ui.Tr("覆盖确认层缺失"));
                }
                if (name == "text")
                    ShowEditor();
                if (name == "discard")
                {
                    doc.Set("title", "测试");
                    Discard(() => throw new InvalidOperationException(Ui.Tr("测试不允许丢弃修改")));
                    if (!modal)
                        throw new InvalidOperationException(Ui.Tr("未保存更改保护缺失"));
                }
                if (name == "touch")
                {
                    string original = doc.Text;
                    cfg.Sfx = 0;
                    FinishSlide();
                    if (doc.Text == original || focus?.Raw != "1-4q6[4:1]")
                        throw new InvalidOperationException(Ui.Tr("多点绘制失败，当前物件为 ") + focus?.Raw);
                    doc.Undo();
                    Reload();
                    if (doc.Text != original)
                        throw new InvalidOperationException(Ui.Tr("绘制撤销失败"));
                    cfg.Sfx = .65f;
                    tool = 5;
                    var touch = chart.Notes.FirstOrDefault(x => x.Touch && x.IsHold && x.Hold > 200);
                    if (touch != null)
                        Seek(touch.Time + touch.Hold * .55);
                }
                if (name == "rings")
                {
                    tool = 0;
                    Seek(chart.At(50000).Time + chart.At(50000).Beat * 1.64);
                }
                if (name == "timing")
                    Seek(49095);
                if (name == "slide")
                {
                    SetSlideMode(SlideMode.Points);
                    selected.Clear();
                    route = 0;
                    Place(KeyAt(1));
                    Place(KeyAt(4));
                    var control = bends.Single(x => x.Shape == "q");
                    Place(BendPoint(4, control.Angle, control.Radius));
                    Place(KeyAt(6));
                    if (pending.Build("", "4:1") != "1-4q6[4:1]")
                        throw new InvalidOperationException(Ui.Tr("盘内折线检查失败"));
                }
                if (name == "timing")
                {
                    music.Value = 0;
                    cfg.Sfx = 0;
                    Toggle();
                }
                if (name == "setup")
                {
                    if (Playing)
                        Toggle();
                    music.Value = .7;
                    cfg.Sfx = .65f;
                }
                if (name == "preview")
                {
                    var hold = chart.Notes.FirstOrDefault(x => x.IsHold && x.Hold > 300);
                    if (hold != null)
                        Seek(hold.Time + 100);
                }
                Scheduler.AddDelayed(async () =>
                {
                    try
                    {
                        using var shot = await Host.TakeScreenshotAsync();
                        await shot.SaveAsPngAsync(Path.Combine(dir, name + ".png"));
                        Scheduler.Add(Next);
                    }
                    catch (Exception e) { File.WriteAllText(Path.Combine(dir, "error.log"), e.ToString()); Scheduler.Add(Exit); }
                }, name == "timing" ? 1600 : 580);
            }
            Scheduler.AddDelayed(Next, 1480);
            return;
        }
        Scheduler.AddDelayed(Exit, 2500);
    }
#endif
    void Safe(Action a)
    {
        try
        {
            a();
        }
        catch (Exception ex) { Msg(ex.Message); }
    }
    void Msg(string s)
    {
        message = s;
        messageUntil = Clock.CurrentTime + 4200;
    }
    void Reload() => ReloadChart(null);
    void ReloadChart(Chart? parsed)
    {
        designDrag = null;
        if (page != 3) designOffset = 0;
        alphaDesk?.Discard();
        alphaStopAt = -1;
        ClosePopup();
        ResetPicks();
        if (ObjectDrag)
            ClearObjectDrag();
        var fresh = parsed ?? doc.Read();
#if !WEB
        if (alphaFolder != SongRoot)
        {
            ClearMedia();
            ClearAlphaImages();
            alphaFolder = SongRoot;
        }
#endif
        IndexScript(fresh);
        title = doc.Get("title", "Untitled").Trim();
        level = doc.Get("lv_" + doc.Level, "—").Trim();
        selected.Clear();
        shapes.Clear();
        pending.Clear();
        ResetDrawing();
        activeNode = null;
        route = 0;

        RestoreStream(fresh);
        UseChart(fresh);
        saveAt = Clock.CurrentTime + 1600;
#if !WEB
        if (track != null && audioFile == "" && track.IsLoaded && chart.End + 1000 > Duration)
        {
            var pos = Time;
            ChangeTrack(null);
            Seek(pos);
        }
#endif
    }
#if !WEB
    void Open(string path)
    {
        if (ProjectInput(path))
        {
            FromSource(Path.GetFileName(path), _ => File.OpenRead(path));
            return;
        }
#if !ANDROID
        if (path.EndsWith(Collaboration.ChartPackage.Extension, StringComparison.OrdinalIgnoreCase))
        {
            OpenChartPackage(path);
            return;
        }
        if (path.EndsWith(Collaboration.ReviewFile.Extension, StringComparison.OrdinalIgnoreCase))
        {
            OpenReviewFile(path);
            return;
        }
#endif
        Open(history.Resolve(path));
    }

    void Open(ProjectSource source)
    {
        RequireOffline();
        if (source.ChartFile == null)
        {
            string path = source.AudioFile ?? throw new FormatException(Ui.Tr("未选择音乐"));
            if (welcome != null || doc.Path == null && !doc.Dirty && doc.Text == Document.Empty)
            {
                var blank = new Document();
                blank.Set("title", Path.GetFileNameWithoutExtension(path));
                ChangeTrack(path);
                ClearReview();
#if ANDROID
                doc = blank;
#else
                doc = ProjectFolder.Create(importRoot, blank);
#endif
                timingIndex = -1;
                Reload();
                ClearBackdrops();
                page = 0;
                EnterEditor();
                Remember();
            }
            else
                ChangeTrack(path);
            return;
        }
        var next = Document.Open(source.ChartFile);
        string dir = Path.GetDirectoryName(source.ChartFile)!;
        ClearReview();
        doc = next;
        chart = new();
        timingIndex = -1;
        Reload();
        if (welcome != null || cfg.EditorMode == 2)
        {
            page = PreferredPage(1);
            compact = full = false;
            tool = 0;
        }
        EnterEditor();
        Msg(Ui.Tr("已打开  ") + title);
        try
        {
            ChangeTrack(source.AudioFile);
        }
        catch (Exception ex) { ChangeTrack(null); Msg(Ui.Tr("音乐打开失败  ") + ex.Message); }
        LoadBackground(dir);
        Remember();
#if !ANDROID
        CheckImportedReview(dir);
#endif
    }

    static readonly string[] videoTypes = ProjectBackdrop.Movies;
    static bool IsVideo(string path) => videoTypes.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    void LoadBackground(string dir) =>
        LoadBackgroundFiles(ProjectBackdrop.Find(dir, false), ProjectBackdrop.Find(dir, true));

    void LoadBackgroundFiles(string? image, string? movie)
    {
        // 独立保留原始引用。即使当前平台无法预览，也可以将有效原文件交给其他端。
        ClearBackdrops();
        bool pictureFailed = false, videoFailed = false;
        if (image != null)
        {
            try { SetBackdrop(false, image); }
            catch (Exception) { imagePath = image; pictureFailed = true; }
        }
        if (movie != null)
        {
            try { SetBackdrop(true, movie); }
            catch (Exception) { moviePath = movie; videoFailed = true; }
        }
        if (videoFailed || pictureFailed)
            Msg(videoFailed && pictureFailed ? Ui.Tr("BG 和 PV 无法预览，已保留原文件") :
                videoFailed ? VideoFallback : Ui.Tr("BG 无法预览，已保留原文件"));
    }

    string VideoFallback => PreviewPicture && backdrop != null
        ? Ui.Tr("PV 无法解码，已显示 BG 并保留视频文件") : Ui.Tr("PV 无法解码，已保留视频文件");

    void SyncBackground()
    {
        bool visible = ShowingDisc && (SceneTimeline != null || cfg.Dim < 1);
#if !ANDROID
        if (Reviewing) visible = false;
#endif
        showingVideo = false;
        if (video != null)
        {
            if (video.Failed)
            {
                // 解码器与导出引用分离。释放失败的解码器，保留已载入的底图。
                ReleaseMovie();
                Msg(VideoFallback);
            }
            else
            {
                if (visible && PreviewMovie)
                {
                    video.Sync(timelineTime, Clock.CurrentTime);
                    showingVideo = video.Ready(timelineTime);
                }
                video.Alpha = showingVideo ? 1 : 0;
            }
        }
        // 只对主背景合成一次暗度与 Alpha 淡出，避免图片透过视频或叠加变暗。
        bool picture = !showingVideo && PreviewPicture && backdrop != null;
        artwork.Alpha = picture ? 1 : 0;
        backgroundArea.Alpha = visible && (picture || showingVideo) ? SceneTimeline == null ? 1 - cfg.Dim : 1 : 0;
    }

    void ClearBackdrops()
    {
        SetBackdrop(true, null);
        SetBackdrop(false, null);
    }

    void ReleaseMovie()
    {
        showingVideo = false;
        if (video != null) backgroundArea.Remove(video, true);
        video = null;
    }

    void SetBackdrop(bool movie, string? path)
    {
        if (movie)
        {
            // 先打开替换文件。若失败，旧的可用视频和 BG 都不能被破坏。
            var next = path == null ? null : new ChartVideo(renderer, path) { Alpha = 0 };
            ReleaseMovie();
            moviePath = path;
            video = next;
            if (video != null) backgroundArea.Add(video);
            return;
        }

        Texture? picture = null;
#if !ANDROID
        if (path != null && Path.GetExtension(path) == ".mbg")
            picture = LoadRoomPixels(path);
        else
#endif
        if (path != null)
        {
#if ANDROID
            picture = MobileBackground(path);
#elif LINUX
            using var image = LinuxRaster.Background(path);
            picture = UploadPixels(image, cover: true);
#else
            using var image = D.Image.FromFile(path);
            if (image.Width > 16384 || image.Height > 16384)
                throw new FormatException(Ui.Tr("背景图片尺寸过大"));
            double ratio = Math.Min(1, 4096d / Math.Max(image.Width, image.Height));
            using var bitmap = new D.Bitmap(image, Math.Max(1, (int)(image.Width * ratio)), Math.Max(1, (int)(image.Height * ratio)));
            using var encoded = new MemoryStream();
            bitmap.Save(encoded, D.Imaging.ImageFormat.Png);
            encoded.Position = 0;
            picture = Load(encoded, cover: true);
#endif
        }
        artwork.Texture = picture;
        backdrop?.Dispose();
        backdrop = picture;
        imagePath = path;
        if (path == null) recentCover = null;
    }
#endif
    void Commit(string newBody, string? source = null)
    {
        if (chart.Errors.Count > 0)
            throw new FormatException(Ui.Tr("请先在 Simai 文本中修复错误"));
        string next = Document.Set(source ?? doc.Text, doc.Key, newBody);
        var draft = new Document(next) { Level = doc.Level };
        var parsed = draft.Read();
        if (parsed.Errors.Count > 0)
            throw new FormatException(parsed.Errors[0].DisplayMessage);
#if !ANDROID && !WEB
        if (InRoom && (source == null || source == doc.Text))
        {
            if (roomHost == null) throw new InvalidOperationException(Ui.Tr("只有房主可以修改 Timing"));
            SendRoom(Collaboration.EditKind.Level, text: newBody);
            return;
        }
#endif
        ApplySource(next, parsed: parsed);
    }
    void SetTempo(double bpm, double delta, Tempo? target = null)
    {
        var p = target ?? Point;
        var next = Edits.Timing(body, chart, p, bpm, delta, cfg.Adjust);
        var src = doc.Text;
        if (p == chart.Tempos[0] && delta != 0)
        {
            var first = double.Parse(doc.Get("first_" + doc.Level, doc.Get("first", "0")), CultureInfo.InvariantCulture);
            src = Document.Set(src, "first_" + doc.Level, Number(first + delta / 1000));
        }
        Commit(next, src);
    }
#if !WEB
    void Save(string path)
    {
#if !ANDROID
        if (InRoom)
        {
            SaveRoom(path);
            return;
        }
#endif
        if (chart.Errors.Count > 0)
            throw new FormatException(Ui.Tr("请修复语法错误后再保存"));
        string original = doc.Text;
        // 恢复副本在第一次保存前还没有项目目录，选过的素材随这次保存一起落盘。
        string folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        using var bg = doc.Path == null && imagePath != null ? ProjectBackdrop.Prepare(folder, false, imagePath) : null;
        using var pv = doc.Path == null && moviePath != null ? ProjectBackdrop.Prepare(folder, true, moviePath) : null;
        bg?.Publish();
        pv?.Publish();
        doc.Save(path, meter);
        if (bg != null) { bg.Keep(); imagePath = bg.Target; }
        if (pv != null) { pv.Keep(); moviePath = pv.Target; }
        if (doc.Text != original) Reload();
        Remember();
        ClearActiveRecovery();
        Msg(Ui.Tr("已保存  ") + Path.GetFileName(path));
    }
    void Store()
    {
        if (smoke)
            return;
        cfg.Volume = (float)music.Value;
        File.WriteAllText(config, JsonSerializer.Serialize(cfg));
        if (!InRoom && doc.Dirty) WriteRecovery(recovery);
        saveAt = 0;
    }
    protected override void Update()
    {
        base.Update();
#if !ANDROID
        if (measureFrame != null)
        {
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            UpdateEditor();
            measureFrame(System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMicroseconds,
                GC.GetAllocatedBytesForCurrentThread() - bytes);
            return;
        }
#endif
        UpdateEditor();
    }

    void UpdateEditor()
    {
        if (track == null)
            return;
#if !ANDROID
        if (movieExport != null)
        {
            UpdateMovieExport(movieExport);
            return;
        }
#endif
        FlushSeek();
        float scale = Math.Max(.01f, Math.Min(DrawWidth / 1440, DrawHeight / layoutHeight));
        W = (int)Math.Ceiling(DrawWidth / scale);
        H = (int)Math.Ceiling(DrawHeight / scale);
        stage.Size = new(W, H);
        stage.Scale = new(scale);
        SyncExtensions();
        UpdateWorkspaceMotion();
#if !ANDROID
        UpdatePointer();
        UpdateRoom();
#endif
        if (welcome != null)
        {
            CloseDesign();
            SyncSimaiPage();
            if (alphaAudioSource != null || incoming.Path != null || outgoing.Path != null) ClearMedia();
            if (saveAt > 0 && Clock.CurrentTime >= saveAt)
                Safe(Store);
            return;
        }
        LayoutShell();
        SyncStreamSurface();
#if !ANDROID
        if (Reviewing)
        {
            RefreshReview();
            SyncReviewSelection(review!);
        }
        if (heldOriginal && GetContainingInputManager()?.CurrentState.Keyboard.Keys.IsPressed(compareKey) != true) heldOriginal = false;
        UpdateReviewSounds();
        SyncReviewDock();
        SyncReviewTools();
#endif
        SyncDesign();
        alphaDesk?.Layout();
        TickAudio();
        timelineTime = TimelinePosition();
        UpdateWave();
        if (saveAt > 0 && Clock.CurrentTime >= saveAt)
            Safe(Store);
        SyncSimaiPage();
        backgroundArea.Position = new(DiscLeft, full ? 0 : NoteTracks.Bottom);
        backgroundArea.Size = new(DiscWidth, full ? H : workHeight);
        discBackdrop.Position = backgroundArea.Position;
        discBackdrop.Size = backgroundArea.Size;
        discBackdrop.Alpha = ShowingDisc ? 1 : 0;
        discBackdrop.Colour = PlainDisc ? Col(EditorTheme.Canvas) : Color4.Black;
        SyncBackground();
        SyncAlpha();
        SyncMedia();
        used = 0;
        beatLayer.Alpha = eachLayer.Alpha = 0;
        clicks.Clear();
        BeginControls();
        if (!PreviewIndicatorsVisible) comboLayer.Alpha = 0;
        if (!full)
            Chrome();
        else
            ShellFrame();
#if !ANDROID
        if (Reviewing)
            DrawReview();
        else
#endif
        {
            if (ShowingDisc) DrawDiscScene();
            if (PreviewIndicatorsVisible) DrawPreviewStats();
            if (!full) DrawWorkspace();
        }
        shiftX = shiftY = 0;
        if (full) DrawPreviewBar();
        else if (SelectingNotes) DrawNoteBox();
        else NavigationHint();
#if !ANDROID
        if (!full && InRoom) DrawRoomPointers();
#endif
        UpdatePopup();
        bool showNotice = !full && messageUntil > Clock.CurrentTime;
#if !ANDROID
        showNotice &= !ReviewFooterMessage;
#endif
        if (showNotice)
        {
            float x = scriptWidth > 0 || page is 1 or 3 && !compact ? centre.X : W / 2f;
            float y = pending.Active ? NoteTracks.Bottom + 31 : H - 76;
            Box(x - 236, y - 18, 472, 36, ink, .96f, 8);
            Label(message, x, y, 15, gold, true, true, 452);
        }
        Finish();
        EndControls();
    }
#endif
}
