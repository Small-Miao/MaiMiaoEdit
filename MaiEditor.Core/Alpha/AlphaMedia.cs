using MajdataEdit;

namespace MaiEditor;

public readonly record struct AlphaMediaFrame(MediaChange? Audio, MediaChange? Previous, MediaChange? Overlay, float Blend)
{
    public float Coverage { get; init; }
    public float OverlayOpacity { get; init; }
    public float PreviousOpacity { get; init; }
    public static double LocalTime(MediaChange item, double ms) => Math.Max(0, ms - item.time * 1000) + item.sourceOffset * 1000;
}

// 根据播放时间直接还原前一张和当前画面，拖动进度条、倒退与循环使用相同的采样方法。
public sealed class AlphaMedia
{
    readonly MediaChange[] audio, video;
    readonly record struct Start(MediaChange? Previous, float Coverage, float PreviousOpacity);
    readonly Start[] starts;
    public AlphaMedia(IEnumerable<MediaChange> changes)
    {
        audio = changes.Where(t => t.kind == "audio").OrderBy(t => t.time).ToArray();
        video = changes.Where(t => t.kind == "pvOverlay").OrderBy(t => t.time).ToArray();
        starts = new Start[video.Length];
        // 过渡尚未走完就换片或关闭时，从该时刻的实际亮度接续。
        for (int i = 1; i < video.Length; i++)
        {
            var before = VideoAt(i - 1, video[i].time);
            starts[i] = new(before.Overlay ?? before.Previous, before.Coverage,
                before.Overlay != null ? before.OverlayOpacity : before.PreviousOpacity);
        }
    }
    static int At(MediaChange[] changes, double time)
    {
        int low = 0, high = changes.Length;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (changes[middle].time <= time + .00000001) low = middle + 1;
            else high = middle;
        }
        return low - 1;
    }

    public AlphaMediaFrame Sample(double audioMs, double visualMs)
    {
        int a = At(audio, audioMs / 1000), v = At(video, visualMs / 1000);
        var background = a >= 0 && audio[a].enabled ? audio[a] : null;
        return VideoAt(v, visualMs / 1000) with { Audio = background };
    }

    AlphaMediaFrame VideoAt(int index, double seconds)
    {
        if (index < 0) return default;
        var start = starts[index];
        var current = video[index];
        float progress = current.transition <= 0 ? 1 : (float)Math.Clamp((seconds - current.time) / current.transition, 0, 1);
        float coverage = float.Lerp(start.Coverage, current.enabled ? 1 : 0, progress);
        var previous = progress < 1 ? start.Previous : null;
        return new(null, previous, current.enabled ? current : null, progress)
        {
            Coverage = coverage,
            OverlayOpacity = current.enabled ? coverage * (previous == null ? 1 : progress) : 0,
            PreviousOpacity = current.enabled ? start.PreviousOpacity * (1 - progress) : coverage
        };
    }
}
