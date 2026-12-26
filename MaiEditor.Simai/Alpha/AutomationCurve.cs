namespace MaiEditor;

// 控制点以起点 (0,0)、终点 (1,1) 归一化。横轴是实际时间，不能直接把时间当作贝塞尔参数。
public readonly record struct AutomationCurve(double X1, double Y1, double X2, double Y2)
{
    public static readonly AutomationCurve Linear = new(1d / 3, 1d / 3, 2d / 3, 2d / 3);
    public static readonly AutomationCurve In = new(.42, 0, 1, 1);
    public static readonly AutomationCurve Out = new(0, 0, .58, 1);
    public static readonly AutomationCurve InOut = new(.42, 0, .58, 1);

    public bool Valid => X1 is >= 0 and <= 1 && X2 is >= 0 and <= 1 &&
        Y1 is >= 0 and <= 1 && Y2 is >= 0 and <= 1;

    static double Cubic(double t, double a, double b)
    {
        double u = 1 - t;
        return 3 * u * u * t * a + 3 * u * t * t * b + t * t * t;
    }

    public double Evaluate(double time)
    {
        if (time <= 0) return 0;
        if (time >= 1) return 1;
        if (X1 == Y1 && X2 == Y2) return time;
        double low = 0, high = 1;
        for (int i = 0; i < 24; i++)
        {
            double t = (low + high) / 2;
            if (Cubic(t, X1, X2) < time) low = t;
            else high = t;
        }
        return Cubic((low + high) / 2, Y1, Y2);
    }

    // 以 60 帧预览限制短曲线的采样密度。原生过渡只需拟合曲率，离散参数逐帧取样。
    internal int EstimateSteps(double durationMs, bool interpolated)
    {
        int limit = Math.Min((int)durationMs, Math.Clamp((int)Math.Ceiling(durationMs * .06), 2, AlphaAutomation.MaxSteps));
        if (!interpolated) return limit;
        if (X1 == Y1 && X2 == Y2) return 1;
        // 优先采用容易落在拍格上的等分数，同时保持指令可无注释识别。
        ReadOnlySpan<int> choices = [1, 2, 4, 8, 12, 16, 24, 32, 48];
        foreach (int n in choices)
        {
            if (n >= limit) break;
            double a = 0;
            bool fits = true;
            for (int i = 0; i < n && fits; i++)
            {
                double b = Evaluate((i + 1d) / n);
                // 缓入缓出在正中间可能恰好经过直线，同时检查两侧四分点。
                for (int j = 1; j <= 3; j++)
                {
                    double t = j * .25;
                    if (Math.Abs(Evaluate((i + t) / n) - (a + (b - a) * t)) <= .0025) continue;
                    fits = false;
                    break;
                }
                a = b;
            }
            if (fits) return n;
        }
        return limit;
    }

    // 仅在打开已折叠曲线时求近似。先试预设，再细化控制点，原始指令不参与改写。
    public static AutomationCurve Fit(IReadOnlyList<double> samples)
    {
        if (samples.Count < 3 || Math.Abs(samples[^1] - samples[0]) < 1e-9) return Linear;
        double Error(AutomationCurve trial)
        {
            double sum = 0;
            for (int i = 1; i < samples.Count - 1; i++)
            {
                double actual = (samples[i] - samples[0]) / (samples[^1] - samples[0]);
                double diff = trial.Evaluate((double)i / (samples.Count - 1)) - actual;
                sum += diff * diff;
            }
            return sum;
        }

        var best = Linear;
        double error = Error(best);
        void Try(AutomationCurve trial)
        {
            if (!trial.Valid) return;
            double value = Error(trial);
            if (value < error) (best, error) = (trial, value);
        }

        Try(In);
        Try(Out);
        Try(InOut);
        if (error < 1e-9) return best;
        for (double step = .25; step >= .0005; step /= 2)
        {
            for (int pass = 0; pass < 12; pass++)
            {
                var before = best;
                foreach (double d in new[] { step, -step })
                {
                    Try(best with { X1 = best.X1 + d });
                    Try(best with { Y1 = best.Y1 + d });
                    Try(best with { X2 = best.X2 + d });
                    Try(best with { Y2 = best.Y2 + d });
                    Try(best with { X1 = best.X1 + d, Y1 = best.Y1 + d });
                    Try(best with { X2 = best.X2 + d, Y2 = best.Y2 + d });
                }
                if (best == before) break;
            }
        }
        return best;
    }
}
