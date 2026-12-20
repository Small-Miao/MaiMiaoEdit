using MajdataEdit;

namespace MaiEditor;

public readonly record struct AlphaMediaFrame(MediaChange? Audio, MediaChange? Previous, MediaChange? Overlay, float Blend)
{
    public static double LocalTime(MediaChange item, double ms) => Math.Max(0, ms - item.time * 1000) + item.sourceOffset * 1000;
}

// 根据播放时间直接还原前一张和当前画面，拖动进度条、倒退与循环使用相同的采样方法。
public sealed class AlphaMedia
{
    readonly MediaChange[] audio, video;
    public AlphaMedia(IEnumerable<MediaChange> changes)
    {
        audio = changes.Where(t => t.kind == "audio").OrderBy(t => t.time).ToArray();
        video = changes.Where(t => t.kind == "pvOverlay").OrderBy(t => t.time).ToArray();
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
        if (v < 0) return new(background, null, null, 0);
        var current = video[v];
        float amount = current.transition <= 0 ? 1 : (float)Math.Clamp((visualMs / 1000 - current.time) / current.transition, 0, 1);
        var previous = v > 0 && amount < 1 && video[v - 1].enabled ? video[v - 1] : null;
        return new(background, previous, current.enabled ? current : null, amount);
    }
}
