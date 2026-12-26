namespace MaiEditor;

public partial class Studio
{
    const float previewWidth = 786, progressStart = 226, progressWidth = 321;
    float PreviewLeft => (W - previewWidth) / 2;
    float PreviewY =>
#if !ANDROID
        Reviewing ? H - 109 :
#endif
        H - 43;
    // 在默认缩放下，判定线的最外侧与控制条保留 31 个逻辑像素。唤醒时不移动舞台。
    const float barHalfHeight = 33;
    float PreviewRadiusLimit(float y) => Math.Max(32, (PreviewY - barHalfHeight - y - 31) / 1.027f);
    double previewWake = double.NegativeInfinity, previewMotion = double.NegativeInfinity;
    bool SeekingPreview => drag == "preview";

    void Preview()
    {
        full = !full;
        previewMotion = double.NegativeInfinity;
        if (SeekingPreview) drag = "";
        if (full && !Playing) Toggle();
    }

    float PreviewOpacity
    {
        get
        {
            double idle = Clock.CurrentTime - previewMotion;
            if (!full || idle >= 2200 && !SeekingPreview) return 0;
#if WEB
            if (reducedMotion) return SeekingPreview || idle < 2000 ? 1 : 0;
#endif
            double fadeIn = (Clock.CurrentTime - previewWake) / 150;
            double fadeOut = SeekingPreview ? 1 : (2200 - idle) / 200;
            return (float)Math.Clamp(Math.Min(fadeIn, fadeOut), 0, 1);
        }
    }

    void WakePreview()
    {
        float previous = PreviewOpacity;
        if (previous < 1) previewWake = Clock.CurrentTime - previous * 150;
        previewMotion = Clock.CurrentTime;
    }

    double PreviewRate =>
#if WEB
        rate;
#else
        rate.Value;
#endif

    void CyclePreviewRate()
    {
        if (page == 2) return; // 对拍时保持原速。
        var index = Array.IndexOf(tempos, PreviewRate);
        double next = tempos[index <= 0 ? tempos.Length - 1 : index - 1];
#if WEB
        SetRate(next);
#else
        rate.Value = next;
#endif
    }

    void DragPreview() => Seek(Math.Clamp((mouse.X - PreviewLeft - progressStart) / progressWidth, 0, 1) * Duration);

    void PreviewDown(bool leftButton)
    {
        bool visible = PreviewOpacity > 0;
        WakePreview();
        if (!leftButton || !visible || Math.Abs(mouse.Y - PreviewY) > barHalfHeight) return;
        float x = mouse.X - PreviewLeft;
        if (x is >= 10 and <= 98) Toggle();
        else if (x is >= progressStart - 12 and <= progressStart + progressWidth + 12)
        {
            drag = "preview";
            DragPreview();
        }
        else if (x is >= 565 and <= 652) CyclePreviewRate();
        else if (x is >= 663 and <= 774) Preview();
    }

    void DrawPreviewBar()
    {
        float opacity = PreviewOpacity;
        if (opacity <= 0) return;
#if WEB
        if (opacity < 1) animating = true;
#endif
        float x = PreviewLeft, y = PreviewY;
        void Text(string text, float offset, int size, string color, float width)
        {
            Label(text, x + offset, y, size, color, true, true, width);
#if WEB
            pool[used - 1].Alpha = opacity;
#else
            labels[labelCount - 1].Alpha = opacity;
#endif
        }

        void Button(float left, float width, string text, bool primary = false, bool enabled = true)
        {
            bool hover = enabled && Over(x + left, y - 28, width, 56);
            string color = primary ? hover ? "9FF5DB" : cyan : hover ? EditorTheme.Hover : EditorTheme.Button;
            Box(x + left, y - 22, width, 44, color, opacity * (enabled ? 1 : .5f), 22);
            Text(text, left + width / 2, 17, !enabled ? muted : primary ? ink : bright, width - 14);
        }

        Box(x - 1, y - barHalfHeight, previewWidth + 2, barHalfHeight * 2, EditorTheme.Hover, opacity * .8f, barHalfHeight);
        Box(x, y - 32, previewWidth, 64, ink, opacity * .96f, 32);
        string play = Playing ? Ui.Tr("暂停") : Ui.Tr("播放");
        if (Shortcut(Cmd.Play) == "Space") play += Ui.Tr("  空格");
        Button(10, 88, play, true);
        Text(Stamp(Time), 158, 16, bright, 106);
        float value = (float)Math.Clamp(Time / Duration, 0, 1) * progressWidth;
        bool active = SeekingPreview || Over(x + progressStart - 12, y - 30, progressWidth + 24, 60);
        float height = active ? 9 : 6;
        Box(x + progressStart, y - height / 2, progressWidth, height, EditorTheme.Hover, opacity, height / 2);
        if (value > 0)
            Box(x + progressStart, y - height / 2, value, height, cyan, opacity);
        Dot(x + progressStart + value, y, active ? 10 : 7, bright, opacity);
        Button(565, 87, page == 2 ? Ui.Tr("原速") : $"{PreviewRate:0.##}×  ›", enabled: page != 2);
        Button(663, 111, Ui.Tr("退出 Esc"));
    }
}
