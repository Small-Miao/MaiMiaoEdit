// 屏幕特效沿用桌面片元着色器和碎裂网格。每帧只传九组向量，不把画布读回 WASM。
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;

namespace MaiEditor;

public partial class Studio
{
    [JSImport("filters", "studio")]
    private static partial void SendFilters([JSMarshalAs<JSType.MemoryView>] Span<byte> uniforms, int epoch, bool prepare);

    [JSExport]
    public static string[] FilterShaders() =>
        [ReadResource("screen.fs"), ReadResource("glass.vs"), ReadResource("glass.fs")];

    [JSExport]
    public static byte[] GlassMesh() => MemoryMarshal.AsBytes(GlassGeometry.Vertices.AsSpan()).ToArray();

    int filterEpoch;
    bool filtering;

    bool BeginFilters()
    {
        if (onAlphaSurface && screen is { HasEffects: true })
        {
            var frame = AlphaFilters.Sample(screen, backgroundArea.Width / Math.Max(1, backgroundArea.Height));
            if (frame.Active || screen.PrepareTrail)
            {
                if (!filtering)
                    filterEpoch++;
                filtering = true;
                SendFilters(MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref frame, 1)), filterEpoch, screen.PrepareTrail);
                Plane(Primitive.BeginFilters);
                return true;
            }
        }
        filtering = false;
        return false;
    }
}
