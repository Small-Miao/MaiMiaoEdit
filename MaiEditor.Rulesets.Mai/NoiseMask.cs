// SPDX-License-Identifier: GPL-3.0-only
// 参考 Jian04/MajdataViewAlpha 的 FillActiveMask 和 PadStyles。左半幅是区域，右半幅是对应的 RGBA。
using System.Numerics;

namespace MaiEditor;

public sealed class NoiseMask(int width, int height)
{
    public int Width => width;
    public int Height => height;
    public byte[] Data { get; } = new byte[checked(width * height * 8)];
    readonly int[] queue = new int[width * height];
    readonly byte[] distance = new byte[width * height];

    Matrix3x2 previousProjection;
    readonly List<(Vector4 Color, Vector2[] Points)> previous = [];
    bool filled;
    public bool Changed { get; private set; }

    // 只有轮廓、颜色或相机投影变化时才重新栅格化与扩散。位移与光晕仍然逐帧采样。
    // 复制坐标快照，避免调用方复用同一组可变顶点时误判缓存命中。
    bool Matches(NoisePatch[] regions, Matrix3x2 projection)
    {
        if (previousProjection != projection || previous.Count != regions.Length) return false;
        for (int i = 0; i < regions.Length; i++)
            if (previous[i].Color != regions[i].Color || !previous[i].Points.AsSpan().SequenceEqual(regions[i].Points))
                return false;
        return true;
    }

    public bool Fill(NoisePatch[] regions, Matrix3x2 worldToViewport)
    {
        Changed = !Matches(regions, worldToViewport);
        if (!Changed) return filled;
        previousProjection = worldToViewport;
        if (previous.Count > regions.Length) previous.RemoveRange(regions.Length, previous.Count - regions.Length);
        for (int i = 0; i < regions.Length; i++)
        {
            if (previous.Count == i) previous.Add((default, []));
            var points = previous[i].Points;
            if (points.Length != regions[i].Points.Length) points = new Vector2[regions[i].Points.Length];
            regions[i].Points.CopyTo(points, 0);
            previous[i] = (regions[i].Color, points);
        }
        Array.Clear(Data);
        Array.Fill(distance, byte.MaxValue);
        var projection = worldToViewport * Matrix3x2.CreateScale(width, height);
        foreach (var patch in regions)
            Rasterize(patch, projection);

        // 光晕外扩时也需要采到最近的样式。只扩散颜色，绝不扩大原始区域。
        int tail = 0;
        for (int i = 0; i < distance.Length; i++)
            if (distance[i] == 0) queue[tail++] = i;
        for (int head = 0; head < tail; head++)
        {
            int source = queue[head];
            if (distance[source] >= 8) continue;
            int x = source % width;
            if (x > 0) Spread(source, source - 1);
            if (x + 1 < width) Spread(source, source + 1);
            if (source >= width) Spread(source, source - width);
            if (source + width < distance.Length) Spread(source, source + width);
        }
        return filled = tail != 0;

        void Spread(int source, int target)
        {
            if (distance[target] != byte.MaxValue) return;
            distance[target] = (byte)(distance[source] + 1);
            Data.AsSpan(Offset(source) + width * 4, 4).CopyTo(Data.AsSpan(Offset(target) + width * 4));
            queue[tail++] = target;
        }
    }

    int Offset(int index) => (index + index / width * width) * 4;

    void Rasterize(NoisePatch patch, Matrix3x2 transform)
    {
        int count = patch.Points.Length;
        if (count < 3) return;
        Span<Vector2> poly = count <= 160 ? stackalloc Vector2[count] : new Vector2[count];
        var min = new Vector2(width, height);
        var max = Vector2.Zero;
        for (int i = 0; i < count; i++)
        {
            var point = Vector2.Transform(patch.Points[i], transform);
            min = Vector2.Min(min, point);
            max = Vector2.Max(max, point);
            poly[i] = point;
        }
        int x0 = Math.Max(0, (int)MathF.Floor(min.X)), x1 = Math.Min(width, (int)MathF.Ceiling(max.X));
        int y0 = Math.Max(0, (int)MathF.Floor(min.Y)), y1 = Math.Min(height, (int)MathF.Ceiling(max.Y));
        var tint = Vector4.Clamp(patch.Color, Vector4.Zero, Vector4.One) * 255f + new Vector4(.5f);
        for (int y = y0; y < y1; y++)
        for (int x = x0; x < x1; x++)
        {
            int index = y * width + x;
            if (distance[index] == 0) continue;
            var p = new Vector2(x + .5f, y + .5f);
            bool positive = false, negative = false;
            var a = poly[^1];
            foreach (var b in poly)
            {
                float cross = (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);
                positive |= cross > .00001f;
                negative |= cross < -.00001f;
                if (positive && negative) break;
                a = b;
            }
            if (positive && negative) continue;
            distance[index] = 0;
            int offset = Offset(index);
            Data[offset] = 255;
            offset += width * 4;
            Data[offset] = (byte)tint.X;
            Data[offset + 1] = (byte)tint.Y;
            Data[offset + 2] = (byte)tint.Z;
            Data[offset + 3] = (byte)tint.W;
        }
    }
}
