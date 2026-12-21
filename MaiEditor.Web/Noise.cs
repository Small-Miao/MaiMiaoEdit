// SPDX-License-Identifier: GPL-3.0-only
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using Matrix = System.Numerics.Matrix3x2;
using NoisePoint = System.Numerics.Vector2;

namespace MaiEditor;

public partial class Studio
{
    [JSImport("noise", "studio")]
    private static partial void SendNoise(int width, int height, double seconds,
        [JSMarshalAs<JSType.MemoryView>] Span<byte> mask, [JSMarshalAs<JSType.MemoryView>] Span<byte> vertices);

    [JSExport]
    public static string[] NoiseShaders()
    {
        static string Read(string name)
        {
            using var file = typeof(Studio).Assembly.GetManifestResourceStream(name)!;
            using var reader = new StreamReader(file);
            return reader.ReadToEnd();
        }
        return [Read("noise.fs"), Read("warning.fs"), string.Join(",", NoisePattern.GlowWeights().Select(f => Number(f)))];
    }

    [JSExport]
    public static byte[] NoisePixels() => NoisePattern.Create();

    readonly List<float> warningMesh = [];
    NoiseMask? noiseMask;
    AlphaSprite? warningPlane;

    AlphaSprite Plane(Primitive kind, float opacity = 1) =>
        Add(kind, backgroundArea.X, backgroundArea.Y, backgroundArea.Width, backgroundArea.Height, bright, opacity);

    void PresentNoise(Matrix transform)
    {
        if (noiseFrame == NoiseFrame.Empty || screen == null) return;
        var area = backgroundArea;
        int w = Math.Max(1, (int)Math.Round(area.Width * stage.Scale.X));
        int h = Math.Max(1, (int)Math.Round(area.Height * stage.Scale.Y));
        int columns = Math.Max(1, w / 8), rows = Math.Max(1, h / 8);
        var projection = Matrix.CreateScale(R / NoiseField.Radius)
            * Matrix.CreateTranslation(centre.X, centre.Y) * transform
            * Matrix.CreateTranslation(-area.X, -area.Y) * Matrix.CreateScale(1 / area.Width, 1 / area.Height);
        warningMesh.Clear();
        void Vertex(NoisePoint p, NoisePatch patch, float flash)
        {
            var at = NoisePoint.Transform(p, projection);
            warningMesh.Add(at.X);
            warningMesh.Add(at.Y);
            warningMesh.Add(patch.Color.X);
            warningMesh.Add(patch.Color.Y);
            warningMesh.Add(patch.Color.Z);
            warningMesh.Add(patch.Color.W);
            warningMesh.Add(flash);
        }
        if (noiseFrame.Warnings.Length > 0 && warningPlane != null)
        {
            warningPlane.Alpha = 1;
            noiseFrame.VisitWarnings((patch, a, b, c, flash) =>
            {
                Vertex(a, patch, flash);
                Vertex(b, patch, flash);
                Vertex(c, patch, flash);
            });
        }

        Span<byte> data = [];
        if (noiseFrame.Active.Length > 0)
        {
            if (noiseMask == null || noiseMask.Width != columns || noiseMask.Height != rows)
                noiseMask = new(columns, rows);
            if (noiseMask.Fill(noiseFrame.Active, projection))
            {
                Plane(Primitive.NoiseActive);
                if (noiseMask.Changed) data = noiseMask.Data;
            }
        }
        SendNoise(w, h, screen.Time, data, MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(warningMesh)));
    }
}
