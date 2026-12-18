namespace MaiEditor;

/// <summary>根据等间隔波形帧的起音周期估算主速度。没有稳定节拍时返回空值。</summary>
public static class BpmAnalyzer
{
    public const int FrameMs = 5;
    public const int MinimumMs = 4000;
    public readonly record struct Frame(float Peak, float Bass, float Treble);

    public static double? Estimate(ReadOnlySpan<Frame> frames, CancellationToken cancellation = default)
    {
        if (frames.Length < MinimumMs / FrameMs)
            return null;

        // 比较相邻的 15 ms 窗口。只取上升沿，避免持续音和鼓声衰减重复计拍。
        var onset = new float[frames.Length];
        for (int i = 5; i < frames.Length; i++)
        {
            var current = Envelope(frames, i);
            var previous = Envelope(frames, i - 3);
            onset[i] = Rise(current.Peak, previous.Peak)
                + .6f * Rise(current.Bass, previous.Bass)
                + .3f * Rise(current.Treble, previous.Treble);
        }
        // 平滑帧边界的抖动，防止整帧对齐的二拍、三拍间距盖过单拍。
        for (int i = onset.Length - 1; i >= 2; i--)
            onset[i] = (onset[i] + 2 * onset[i - 1] + onset[i - 2]) / 4;
        // 至少要有四处独立的起音，避免把孤立的两声响动解释成整曲节拍。
        float threshold = onset.Max() * .15f;
        int attacks = 0;
        for (int i = 0; i < onset.Length; i++)
        {
            if (onset[i] <= threshold)
                continue;
            attacks++;
            i += 200 / FrameMs - 1;
        }
        if (attacks < 4)
            return null;

        float mean = onset.Average();
        double energy = 0;
        for (int i = 0; i < onset.Length; i++)
        {
            onset[i] -= mean;
            energy += onset[i] * onset[i];
        }
        if (energy < 1e-6)
            return null;

        // 60–240 BPM。用同一分母归一化，只有极少数重叠拍的长周期不能占优。
        const int minute = 60000 / FrameMs;
        const int shortest = minute / 240, longest = minute / 60;
        var correlation = new double?[longest * 16 + 4];

        double Correlate(int lag)
        {
            if (correlation[lag] is double cached)
                return cached;
            cancellation.ThrowIfCancellationRequested();
            double sum = 0;
            for (int i = lag; i < onset.Length; i++)
                sum += onset[i] * onset[i - lag];
            correlation[lag] = sum / energy;
            return sum / energy;
        }

        double At(double lag)
        {
            int i = (int)lag;
            double left = Correlate(i);
            return left + (Correlate(i + 1) - left) * (lag - i);
        }

        // 同时检查连续四拍，弱拍和切分音不应只凭单次间距决定速度。
        double period = 0, best = 0;
        for (double lag = shortest; lag <= longest; lag += .25)
        {
            double score = .45 * At(lag) + .25 * At(2 * lag) + .15 * At(3 * lag) + .15 * At(4 * lag);
            // 周期及其倍数同样清晰时，优先保留更短的基本周期。
            score *= 1 - .15 * Math.Log2(lag / shortest);
            if (score > best)
            {
                best = score;
                period = lag;
            }
        }
        if (best < .12)
            return null;

        // 在多拍距离上拟合相关峰的位置，降低 5 ms 量化对小数 BPM 的影响。
        double weightedSum = 0, weight = 0;
        for (int beats = 1; beats <= 16 && beats * period < onset.Length * .8; beats++)
        {
            int centre = (int)Math.Round(beats * period);
            int peak = centre;
            for (int i = centre - 2; i <= centre + 2; i++)
                if (Correlate(i) > Correlate(peak))
                    peak = i;
            double left = Correlate(peak - 1), mid = Correlate(peak), right = Correlate(peak + 1);
            if (mid < .08 || mid <= left || mid <= right)
                continue;
            double offset = .5 * (right - left) / (2 * mid - left - right);
            weightedSum += mid * beats * (peak + offset);
            weight += mid * beats * beats;
        }
        if (weight > 0)
            period = weightedSum / weight;
        double bpm = minute / Math.Clamp(period, shortest, longest);
        return Math.Abs(bpm - Math.Round(bpm)) < .08 ? Math.Round(bpm) : Math.Round(bpm, 2);
    }

    static Frame Envelope(ReadOnlySpan<Frame> frames, int i)
    {
        var a = frames[i - 2];
        var b = frames[i - 1];
        var c = frames[i];
        return new(Math.Max(a.Peak, Math.Max(b.Peak, c.Peak)),
            (a.Bass + b.Bass + c.Bass) / 3, (a.Treble + b.Treble + c.Treble) / 3);
    }

    static float Rise(float value, float previous) => MathF.Sqrt(Math.Max(0, value - 1.05f * previous - .001f));
}
