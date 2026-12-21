// 与 sh_AlphaScreen.fs 的九组 vec4 一一对应，WebGL 和桌面渲染器共用同一次采样。
using System.Runtime.InteropServices;

namespace MaiEditor;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal readonly record struct AlphaFilters(Vector4 Clock, Vector4 Optics, Vector4 Tone, Vector4 Shift,
    Vector4 Extra, Vector4 Glass, Vector4 Tint, Vector4 Palette, Vector4 Display)
{
    public bool Active => Optics != default || Tone != default || Shift != default || Extra != default ||
        Glass.X != 0 || Glass.Y != 0 || Glass.Z != 0 || Tint.W != 0 || Palette != default ||
        Display.X != 0 || Display.Z != 0 || Display.W != 0;

    public static AlphaFilters Sample(AlphaScreen screen, float aspect)
    {
        float t = (float)screen.Time;
        float Get(string name) => screen.Value(name);
        float Unit(string name) => Math.Clamp(Get(name), 0, 1);
        float Since(string name) => t - (float)(screen[name].Event?.time ?? screen.Time);
        var tint = AlphaStyle.ParseColor(screen["Tint"].Event?.color);
        float trail = Unit("Trail");
        return new(
            new(t, aspect, Since("Ripple"), Since("Shatter")),
            new(Get("Gaussian"), Get("Neon"), trail > .001f ? trail : 0, Math.Clamp(Get("Flash"), -1, 1)),
            new(Get("Brightness"), Unit("Saturation"), Get("Contrast"), Unit("Rainbow")),
            new(screen.ShakeOffset.X, screen.ShakeOffset.Y, Unit("Glitch"), Unit("TVNoise")),
            new(Unit("RadialBlur"), Unit("Ripple"), Unit("Pixelate"), Math.Clamp(Get("LensDistort"), -1, 1)),
            new(Unit("Shatter"), Unit("Split"), Unit("KaleidoscopeBlend"), float.DegreesToRadians(Get("Kaleidoscope"))),
            new(tint.X, tint.Y, tint.Z, tint == default ? 0 : Unit("Tint")),
            new(Math.Clamp(Get("Bloom"), 0, 4), Unit("Invert"), Unit("Posterize"), float.DegreesToRadians(Get("Hue"))),
            new(Unit("Vignette"), screen["Vignette"].Event?.gradient == true ? 1 : 0,
                screen.ScreenMirrorAxis.X, screen.ScreenMirrorAxis.Y));
    }
}
