using MajdataCore;
#if !WEB
using osu.Framework.Graphics.Rendering;
using SixLabors.ImageSharp.PixelFormats;
#endif

namespace MaiEditor;

public partial class Studio
{
    double alphaStopAt = -1;

    void PlayAlphaClip()
    {
        if (chart.Alpha is not { ClipStart: double from, ClipEnd: double to } || to <= from)
            throw new FormatException(Ui.Tr("请先设置有效的 @start 和 @end"));
        if (Playing) Toggle();
        Seek(from + cfg.GlobalOffset);
        alphaStopAt = Math.Min(to + cfg.GlobalOffset, Duration - 1);
        Toggle();
    }

    // 按语法表固定顺序分配色相。相邻事件尽量分开，时间、文档顺序和进程随机种子均不影响颜色。
    static readonly Dictionary<string, string> eventColours = AlphaCommandGrammar.Commands.Select(c => c.name)
        .Concat(["Meter", "ClipStart", "ClipEnd", "SectionReset", "叠加流"])
        .Select((name, i) => (name, color: TrackHue(i))).ToDictionary(x => x.name, x => x.color, StringComparer.OrdinalIgnoreCase);

    static string TrackHue(int index)
    {
        double hue = (index * 137.507764 + 162) % 360 / 60;
        int sector = (int)hue;
        int top = 255, low = index % 3 == 0 ? 102 : index % 3 == 1 ? 139 : 119;
        int mid = (int)Math.Round(low + (top - low) * (1 - Math.Abs(hue % 2 - 1)));
        var (r, g, b) = sector switch
        {
            0 => (top, mid, low), 1 => (mid, top, low), 2 => (low, top, mid),
            3 => (low, mid, top), 4 => (mid, low, top), _ => (top, low, mid)
        };
        return $"{r:X2}{g:X2}{b:X2}";
    }

    static string EventTint(string name) => eventColours.GetValueOrDefault(name, cyan);
    static string EventColour(AlphaToken item) => item.Directive.kind == EditorDirectiveKind.SectionColor
        ? item.Directive.color : EventTint(item.Name);

    // 只有上方标尺合并相邻命中区。同拍的普通事件与叠加流仍能分别操作。
    readonly record struct MarkerGroup(float X, AlphaToken[][] Source, int First, int End,
        AlphaToken? Event, int Events, AlphaToken? Stream, int Streams, bool Active)
    {
        public AlphaToken[] StreamItems() => Source[First..End].SelectMany(set => set)
            .Where(t => t.Name == "叠加流").ToArray();
    }

    IEnumerable<MarkerGroup> GroupMarkers()
    {
        if (LayerTimeline is not { Markers.Length: > 0 } alpha) yield break;
        var marks = alpha.Markers;
        // 从窗口左边界开始，避免播放到曲尾时逐帧扫描前面的几万个时间点。
        int start = 0, end = marks.Length;
        while (start < end)
        {
            int mid = (start + end) / 2;
            if (Tx(marks[mid][0].Time) < trackGutter) start = mid + 1;
            else end = mid;
        }
        for (int i = start; i < marks.Length;)
        {
            float x = Tx(marks[i][0].Time);
            if (x > timelineW) yield break;
            int first = i, events = 0, streams = 0;
            AlphaToken? ordinary = null, stream = null;
            bool active = false;
            do
            {
                foreach (var token in marks[i++])
                {
                    if (token.Name == "叠加流")
                    {
                        if (stream == null || !IncludesEvent(stream.Stream) && IncludesEvent(token.Stream))
                            stream = token;
                        streams++;
                        active |= EventStream == token.Stream;
                    }
                    else if (page != 3 && (AlphaClip.IsMarker(token) || page == 1 && AlphaWorkbench.GroupOf(token.Name) != 6))
                    {
                        if (ordinary == null || !IncludesEvent(ordinary.Stream) && IncludesEvent(token.Stream))
                            ordinary = token;
                        events++;
                    }
                }
            }
            while (i < marks.Length && Tx(marks[i][0].Time) - x < (streams > 0 && events > 0 ? 28 : 14));
            if (events != 0 || streams != 0)
                yield return new(x, marks, first, i, ordinary, events, stream, streams, active);
        }
    }

    bool CanPickMarker => !modal && !full && popup == null && alphaDesk == null && !pending.Active &&
        !ObjectDrag && session == null && !DrawingExtension && designDrag == null
#if !ANDROID
        && !Reviewing
#endif
        ;

    void StreamMarker(MarkerGroup group, float y)
    {
        float x = group.X;
        const float half = 7, top = NoteTracks.MenuHeight, height = NoteTracks.RulerHeight;
        bool enabled = CanPickMarker && page is 1 or 2 or 3;
        bool hover = enabled && Over(x - half, top, half * 2, height);
        bool current = IncludesEvent(group.Stream!.Stream);
        string colour = current ? group.Active ? bright : cyan : referenceGrey;
        float opacity = current ? 1 : .44f;
        float side = hover || group.Active ? 10 : 8;
        Draw(renderer.WhitePixel, x, y, side + 2, side + 2, ink, opacity, 45);
        Draw(renderer.WhitePixel, x, y, side, side, colour, (hover || group.Active ? 1 : .86f) * opacity, 45);
        if (group.Streams > 1) Dot(x, y, 2, ink, opacity);
        if (!enabled) return;
        Hit(x - half, top, half * 2, height, () =>
        {
            if (group.Streams == 1) ChooseStream(group.Stream!.Stream, true);
            else OpenStreamBrowser(group.StreamItems(), new(x, y));
        });
        if (!hover) return;
        string title = group.Streams == 1 ? LayerName(group.Stream!.Stream) : Ui.F($"{group.Streams} 条叠加流");
        float left = x + 202 < timelineW ? x + 36 : x - 168;
        float labelY = NoteTracks.Top + 2;
        Box(left, labelY, 160, 28, ink, .98f, 5);
        Label(title, left + 12, labelY + 14, 15, colour, true, false, 136);
    }

    // 同一张贴图的首行保存事件，后续每行对应一条可见的叠加流色带。播放头与循环标记单独覆盖。
    static void PaintSummaryTicks<T>(List<AlphaToken> tokens, double duration, Span<T> pixels,
        int width, List<StreamBand> bands, Func<string, T> colour, int streamId)
    {
        pixels.Clear();
        var faint = colour(referenceGrey + "70");
        foreach (var token in tokens)
        {
            if (token.Name == "叠加流" || !(token.Time >= 0 && token.Time <= duration)) continue;
            int x = Math.Min(width - 1, (int)(token.Time / duration * width));
            // 同一像素永远由当前流覆盖参照，不依赖各流在原文中的先后。
            if (streamId == allStreams || token.Stream == streamId)
                pixels[x] = colour(EventColour(token));
            else if (EqualityComparer<T>.Default.Equals(pixels[x], default))
                pixels[x] = faint;
        }
        foreach (var band in bands)
        {
            int index = (1 + band.Row) * width + band.Left;
            string tint = LayerColour(band.Stream);
            pixels.Slice(index, band.Right - band.Left).Fill(colour(tint + "99"));
            pixels[index] = colour(tint);
        }
    }

#if !WEB
    static void PaintSummaryTicks(List<AlphaToken> tokens, double duration, Span<Rgba32> pixels,
        int width, List<StreamBand> bands, int streamId = allStreams) =>
        PaintSummaryTicks(tokens, duration, pixels, width, bands, static value => Rgba32.ParseHex(value), streamId);

    Texture? summaryTicks;
    int SummaryLimit => renderer.MaxTextureSize;

    void UploadSummary(AlphaTimeline alpha, double duration, int width, int height, List<StreamBand> bands)
    {
        if (summaryTicks == null || summaryTicks.Width != width || summaryTicks.Height != height)
        {
            summaryTicks?.Dispose();
            summaryTicks = renderer.CreateTexture(width, height, true, TextureFilteringMode.Nearest);
            eventTicks = summaryTicks.Crop(new(0, 0, width, 1));
            streamTicks = height > 1 ? summaryTicks.Crop(new(0, 1, width, height - 1)) : null;
        }
        var upload = new ArrayPoolTextureUpload(width, height);
        PaintSummaryTicks(alpha.Tokens, duration, upload.RawData[..(height * width)], width, bands, summaryStream);
        summaryTicks.SetData(upload);
    }
#endif

    Texture? eventTicks, streamTicks;
    AlphaToken[][]? summarySource;
    double summaryDuration;
    int summaryStream = allStreams;

    void AlphaSummary()
    {
        if (summaryW < 1 || LayerTimeline is not { Tokens.Count: > 0 } alpha)
        {
            summarySource = null;
            return;
        }

        // 大谱有数万条事件。只在谱面、音轨时长或实际显示宽度改变时重新上传。
        int width = Math.Clamp((int)MathF.Round(summaryW * stage.Scale.X), 1, SummaryLimit);
        double duration = Duration;
        int stream = EventStream;
        if (summarySource != alpha.Markers || summaryDuration != duration || eventTicks?.Width != width || summaryStream != stream)
        {
            summaryStream = stream;
            List<StreamBand> bands = stream == allStreams ? StreamOverview.Project(chart, alpha.Streams, duration, width) : [];
            int height = bands.Count == 0 ? 1 : 2 + bands.Max(b => b.Row);
            UploadSummary(alpha, duration, width, height, bands);
            summarySource = alpha.Markers;
            summaryDuration = duration;
        }
        float centreX = 150 + summaryW / 2f;
        Draw(eventTicks!, centreX, H - 36, summaryW, 16, bright, .85f);
        if (streamTicks != null)
        {
            Draw(streamTicks, centreX, H - 13, summaryW, 20, bright, .95f);
            for (int row = 1; row < streamTicks.Height; row++)
                Box(150, H - 23 + row * 20 / streamTicks.Height, summaryW, 1, ink, .8f);
        }
    }
    readonly List<MarkerGroup> rulerMarks = [];

    // 起点、BPM 和小节号共用 16 像素高的标尺，给同拍的菱形与圆点留出空间。
    float RulerTextX(float x)
    {
        float left = x + 5;
        foreach (var mark in rulerMarks)
        {
            if (mark.X > x + 7) break;
            if (mark.Event == null && mark.Stream == null) continue;
            bool pair = mark.Stream != null && mark.Event != null && mark.X + 21 < timelineW;
            left = Math.Max(left, mark.X + (pair ? 23 : 10));
        }
        return left;
    }

    void AlphaMarks()
    {
        foreach (var mark in rulerMarks)
        {
            float y = NoteTracks.MenuHeight + NoteTracks.RulerHeight / 2f;
            float x = mark.X;
            if (mark.Stream != null)
            {
                StreamMarker(mark, y);
                x += x + 21 < timelineW ? 14 : -14;
            }
            if (mark.Event is not { } item) continue;
            bool current = IncludesEvent(item.Stream);
            string colour = current ? EventColour(item) : referenceGrey;
            float opacity = current ? 1 : .44f;
            bool enabled = CanPickMarker && page is 1 or 2 && LayerEditable(item.Stream);
            bool hover = enabled && Over(x - 7, y - 8, 14, 16);
            Box(x - 5, y - 6, 10, 12, ink, .98f * opacity, 3);
            Dot(x, y, hover ? 7 : 5, colour, opacity);
            if (mark.Events > 1) Dot(x, y, 2.5f, ink, opacity);
            if (!enabled) continue;
            Hit(x - 7, y - 8, 14, 16, () => ShowAlpha(item));
            if (!hover) continue;
            var desc = mark.Events > 1 ? $"{item.Name}   +{mark.Events - 1}" : item.Name;
            if (page == 1 && chart.Alpha?.Streams.Length > 0) desc += " · " + LayerName(item.Stream);
            float left = x + 212 < timelineW ? x + 36 : x - 176;
            Box(left, 58, 168, 28, ink, .97f, 4);
            Label(desc, left + 10, 72, 14, colour, true, false, 150);
        }
    }

    void AlphaSections()
    {
        if (LayerTimeline is not { } alpha) return;
        for (int i = 0; i < alpha.Sections.Length; i++)
        {
            var token = alpha.Sections[i];
            if (token.Directive.kind != EditorDirectiveKind.SectionColor) continue;
            float x = Math.Max(trackGutter, Tx(token.Time));
            float end = i + 1 == alpha.Sections.Length ? timelineW : Math.Min(timelineW, Tx(alpha.Sections[i + 1].Time));
            if (end > x) Box(x, NoteTracks.Top, end - x, NoteTracks.Bottom - NoteTracks.Top,
                IncludesStream(token.Stream) ? token.Directive.color : referenceGrey, IncludesStream(token.Stream) ? .11f : .045f);
        }
    }
}
