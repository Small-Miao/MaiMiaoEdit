using System.Runtime.InteropServices.JavaScript;

namespace MaiEditor;

public partial class Studio
{
    [JSExport]
    public static string[] AlphaAssetNames(string text)
    {
        int level = Instance.doc.Level;
        return Collaboration.AlphaPackage.References(text, level, CurrentChart(text, level));
    }

    readonly Dictionary<string, Texture> userTextures = new(StringComparer.OrdinalIgnoreCase);
    Texture? LocalImage(string? name)
    {
        if (!RenderChartEffects || string.IsNullOrEmpty(name) || userTextures.Count == 0)
            return null;
        string key = name.Replace('\\', '/');
        if (key.Contains("./", StringComparison.Ordinal))
            key = string.Join('/', key.Split('/').Where(part => part != "."));
        return userTextures.GetValueOrDefault(key);
    }

    [JSExport]
    public static void SetAlphaImages(string[] names, int[] sizes)
    {
        var app = Instance;
        app.userTextures.Clear();
        foreach (var key in app.holdSlices.Keys.Where(k => k.StartsWith("alpha:", StringComparison.Ordinal)).ToArray())
            app.holdSlices.Remove(key);
        for (int i = 0; i < names.Length; i++)
            app.userTextures[names[i]] = new("alpha:" + i, sizes[2 * i], sizes[2 * i + 1]);
    }

    [JSImport("syncMedia", "studio")]
    private static partial int SyncMedia(string? audio, double audioTime, string? previous, double previousTime,
        string? overlay, double overlayTime);

    AlphaMediaFrame mediaFrame;
    int readyLayers;
    bool mediaActive;
    void SyncAlphaMedia(bool home = false)
    {
        var clips = home ? null : LayerTimeline?.Clips;
        if (clips == null && !mediaActive)
            return;
        mediaActive = clips != null;
        double audioTime = Time - cfg.GlobalOffset;
        mediaFrame = clips?.Sample(audioTime, VisualTime) ?? default;
        var sound = mediaFrame.Audio;
        var previous = onAlphaSurface ? mediaFrame.Previous : null;
        var incoming = onAlphaSurface ? mediaFrame.Overlay : null;
        readyLayers = SyncMedia(sound?.path, sound == null ? 0 : AlphaMediaFrame.LocalTime(sound, audioTime),
            previous?.path, previous == null ? 0 : AlphaMediaFrame.LocalTime(previous, VisualTime),
            incoming?.path, incoming == null ? 0 : AlphaMediaFrame.LocalTime(incoming, VisualTime));
    }

    void DrawAlphaMedia()
    {
        void Layer(int slot, float opacity)
        {
            if (opacity <= 0)
                return;
            var media = Plane(Primitive.Media, opacity);
            media.Effect = slot;
            media.Value = cfg.FillVideo ? 1 : 0;
            media.Detail = R * 2.25f;
        }
        // 新画面解码前保留上一层。两层都不可用时主背景保持原亮度。
        if (BackgroundEnabled)
            Layer(0, readyLayers == 0 ? 1 : 1 - mediaFrame.Coverage);
        bool incoming = (readyLayers & 2) != 0;
        if ((readyLayers & 1) != 0)
            Layer(1, mediaFrame.Overlay != null && !incoming ? 1 : mediaFrame.PreviousOpacity);
        if (incoming)
            Layer(2, mediaFrame.OverlayOpacity);
    }
}
