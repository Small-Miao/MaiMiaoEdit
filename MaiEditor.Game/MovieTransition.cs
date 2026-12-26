// 使用无声的前景和透明度双轨视频，三种转场均按素材原有的 60 FPS 和真实帧数播放。
#if !ANDROID
namespace MaiEditor;

internal sealed record MovieTransition(string Name, int Frames, string Colour)
{
    internal static readonly MovieTransition[] All =
    [
        new("CiRCLE", 149, "FF93CC"),
        new("PRiSM", 150, "72FBE1"),
        new("UNiVERSE", 150, "7BD3FF")
    ];

    internal const int CardFrames = 3 * PreviewEncoder.Fps;
    internal const int Enter = 27, Exit = 40, Samples = Enter + Exit;
    internal int Total => CardFrames + Frames;
    internal string FilePath => Path.Combine(AppContext.BaseDirectory, "Transitions", Name + ".mp4");

    // 入场结束时保持全卡。转场第 33～102 帧完全遮住画面，在第 40 帧换成静止的谱面首帧。
    // 以下三个映射分别供绘制、编码进度和 ETA 使用，均以正文第 0 帧为基准。
    internal static int CardTime(int index) => index + Samples < Enter
        ? index + Samples : CardFrames + index + Exit;
    internal int Encoded(int index) => index >= 0 ? Total + index + 1 :
        index + Samples + 1 == Enter ? CardFrames : CardTime(index) + 1;
    internal int Rendered(int done) =>
        Math.Min(Enter, done) + Math.Clamp(done - CardFrames, 0, Exit) + Math.Max(0, done - Total);

    internal void Compose(List<string> args, bool sound)
    {
        // 输入 0 是编辑器画面。用整数时间基补静帧，不重复回读 GPU，不推进 PV、特效和音频。
        // tools/PrepareTransitions.cs 已分离前景和透明度。只合成这两路，不在谱面或 BG 上做去绿。
        int video = sound ? 2 : 1;
        const int fps = PreviewEncoder.Fps;
        var graph = $"[0:v]format=yuv420p,settb=1/{fps}," +
            $"setpts='N+gte(N,{Enter})*{CardFrames - Enter}+gte(N,{Samples + 1})*{Frames - Exit}',fps={fps}[scene];" +
            $"[{video}:v:1]format=gray[mask];" +
            $"[{video}:v:0][mask]alphamerge,format=yuva420p,settb=1/{fps},setpts=N+{CardFrames}[wipe];" +
            "[scene][wipe]overlay=eof_action=pass:repeatlast=0:format=yuv420[video]";
        args.AddRange(["-protocol_whitelist", "file", "-f", "mov", "-i", FilePath,
            "-filter_complex_threads", "2", "-filter_complex", graph, "-map", "[video]"]);
        if (sound)
        {
            int delay = Total * (PreviewEncoder.SampleRate / fps);
            args.AddRange(["-map", "1:a:0", "-af", $"adelay={delay}S|{delay}S"]);
        }
    }
}
#endif
