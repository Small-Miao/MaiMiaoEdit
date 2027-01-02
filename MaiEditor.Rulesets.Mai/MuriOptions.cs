// 参考 MiaCode 的 1080 px 判定区与静态撞尾阈值。配置、预览和判定共用相同档位。
namespace MaiEditor;

public sealed record MuriOptions
{
    public static readonly MuriOptions Default = new();
    public const int RadiusMin = 0, RadiusMax = 200, RadiusStep = 10;
    public const int ThresholdMin = 150, ThresholdMax = 250, ThresholdStep = 5;
    public const int WifiRadiusPx = 100;
    public const int PadRadiusA = 100;
    public int HandRadiusPercent { get; init => field = Snap(value, RadiusMin, RadiusMax, RadiusStep); } = 100;
    public int TapOnSlideMs { get; init => field = Snap(value, ThresholdMin, ThresholdMax, ThresholdStep); } = 200;

    public int HandRadiusPx() => HandRadiusPercent * 3 / 10;
    public int EarlyMs() => TapOnSlideMs - ThresholdMin;

    static int Snap(int value, int min, int max, int step) =>
        (Math.Clamp(value, min, max) + step / 2) / step * step;
}
