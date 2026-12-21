namespace MaiEditor;

public partial class Studio
{
    NoiseFrame noiseFrame = NoiseFrame.Empty;
#if !WEB
    float warningDepth;
#endif

    void DrawNoise(Chart map, AlphaPlayback sampler, double ms)
    {
        if (sampler.NoiseNotes.Count == 0) return;
        var view = alphaViews.GetOrCreateValue(map);
        if (view.FieldSource != sampler || view.Field == null)
        {
            view.FieldSource = sampler;
            view.Field = new(sampler, map == streamMap ? EditStream : null);
        }
        var frame = view.Field.Sample(ms);
        if (frame == NoiseFrame.Empty) return;
#if WEB
        if (onAlphaSurface) noiseFrame = frame;
        else
#else
        if (ui == alphaDisc) noiseFrame = frame;

        // 双盘审阅没有独立的全屏后处理，保留各自可选的范围线，不扭曲批注和旁边的圆盘。
        if (ui != alphaDisc)
#endif
        {
            foreach (var patch in frame.Borders.Concat(frame.Active))
            {
                var last = patch.Points[^1];
                foreach (var p in patch.Points)
                {
                    Line(OnDisc(last / NoiseField.Radius), OnDisc(p / NoiseField.Radius),
                        Math.Max(1.5f, .022f * R / NoiseField.Radius), "FF5454", patch.Color.W);
                    last = p;
                }
            }
        }

        int previous = -1;
        foreach (var patch in frame.Warnings.Concat(frame.Active))
        {
            if (previous == patch.Sensor || patch.Color.W <= 0) continue;
            previous = patch.Sensor;
            var pos = OnDisc(NoiseField.Centre(patch.Sensor) / NoiseField.Radius);
            targets.Add((pos, patch.Note));
            if (!full && selected.Contains(patch.Note)) Ring(pos.X, pos.Y, R * .12f, bright, 12);
        }
    }
}
