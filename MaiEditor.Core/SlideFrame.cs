namespace MaiEditor;

public readonly record struct RingSnap(float Radius, double Time)
{
    public static RingSnap? Nearest(IEnumerable<RingSnap> visible, float radius, float tolerance)
    {
        RingSnap? choice = null;
        foreach (var item in visible)
        {
            float delta = Math.Abs(item.Radius - radius);
            if (delta > tolerance)
                continue;
            choice = item;
            tolerance = delta;
        }
        return choice;
    }
}

public readonly record struct SlideFrame(double Elapsed, double Duration, double Trail, double Linger)
{
    public double Progress => Elapsed / Duration;
    public bool Finished => Elapsed > Duration + Math.Max(Trail, Linger);
    public float StarOpacity => Fade(Elapsed - Duration, Linger);
    public float BarOpacity(double fraction) => Fade(Elapsed - fraction * Duration, Trail);
    static float Fade(double age, double ms) => age <= 0 ? 1 : ms <= 0 ? 0 : (float)Math.Clamp(1 - age / ms, 0, 1);
}
