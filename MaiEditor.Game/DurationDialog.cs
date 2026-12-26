using System.Globalization;
namespace MaiEditor;

public partial class Studio
{
    string slideLength = "4:1";
    static double ReadMilliseconds(string text)
    {
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) || !double.IsFinite(n) || n < 0)
            throw new FormatException(Ui.Tr("请输入非负数"));
        return n;
    }
    void StarPreviewDialog()
    {
        var d = Popup(Ui.Tr("星星后置   /   预览"), 670, 365);
        d.Caption(Ui.Tr("滑过后保留箭头   ms"), 30, 118, 17, bright);
        d.Caption(Ui.Tr("终点停留   ms"), 30, 181, 17, bright);
        DialogField tail = null!, end = null!;
        d.InitialFocus = tail = d.Field(Number(cfg.StarTrail), 322, 96, 318, () => d.Focus(end));
        end = d.Field(Number(cfg.StarLinger), 322, 159, 318, Apply);
        d.Caption(Ui.Tr("0 立即消失，最大 3000 ms。仅影响预览，不改变谱面和打击音。"), 30, 242, 16);
        d.Actions(Ui.Tr("应用"), Apply);
        void Apply()
        {
            var trail = ReadMilliseconds(tail.Text);
            var linger = ReadMilliseconds(end.Text);
            if (trail > 3000 || linger > 3000)
                throw new FormatException(Ui.Tr("请输入 0 至 3000 毫秒"));
            cfg.StarTrail = trail;
            cfg.StarLinger = linger;
            saveAt = Clock.CurrentTime + 200;
            d.Close();
        }
    }
    void DurationDialog(Note? target, bool slide, Action<string>? update = null, int spanIndex = 0)
    {
        double time = target?.Time ?? (DrawingExtension ? extensionTime : pending.Active ? pending.Time : Snap(Time));
        double beat = GridFor(target).At(time).Beat;
        double step = beat / divisor;
        string raw = target?.Raw ?? (slide ? $"1-5[{slideLength}]" : $"1h[{length}]");
        var note = Codec.ParseNote(raw, 0, time, beat);
        var rows = new List<(int branch, int section)>();
        for (int b = 0; b < note.Slides.Count; b++)
            for (int k = 0; k < (note.Slides[b].Shared ? 1 : note.Slides[b].Parts.Count); k++)
                rows.Add((b, k));
        if (!slide)
            rows.Add((0, 0));
        var d = Popup(slide ? Ui.Tr("Slide   /   时长属性") : Ui.Tr("Hold   /   时长属性"), 740, 512);
        var caption = d.Caption("", 30, 110, 19, bright, true);
        int index = Math.Clamp(spanIndex, 0, rows.Count - 1);
        bool grid = true, br = false;
        DialogField wait = null!, duration = null!;
        var hint = d.Caption("", 320, 377, 16, muted);
        var durationInfo = d.Caption("", 320, 410, 16, cyan, true);
        bool unitChanged = false;
        d.Check(Ui.Tr("按节拍吸附"), 30, 145, 206, () => grid, _ => ToggleUnits());
        d.Caption(Ui.F($"{Number(Math.Round(60000 / beat, 3))} BPM    ·    每格 1 / {divisor} 拍    ·    {step:0.###} ms"), 266, 166);

        if (slide)
        {
            d.Caption(Ui.Tr("起滑等待"), 30, 242, 19, bright);
            wait = d.Field("", 232, 220, 206, () => d.Focus(duration));
            AddSteps(wait, 220, 0);
            if (target != null)
                d.Check(Ui.Tr("轨迹 Break"), 544, 90, 166, () => br, next => { br = next; Refresh(); });
        }
        else
            d.Caption(Ui.Tr("按当前节拍细分设置持续时间，或切换到毫秒。"), 30, 242);
        d.Caption(slide ? Ui.Tr("滑动时长") : Ui.Tr("持续时间"), 30, 306, 19, bright);
        duration = d.Field("", 232, 284, 206, Apply);
        AddSteps(duration, 284, 1);
        d.InitialFocus = duration;
        if (rows.Count > 1)
        {
            d.Button(Ui.Tr("上一段"), 30, 358, 125, 40, () => Navigate(-1));
            d.Button(Ui.Tr("下一段"), 167, 358, 125, 40, () => Navigate(1));
        }

        d.Actions(Ui.Tr("应用"), Apply);
        LoadRow();
        duration.Current.BindValueChanged(_ => PreviewTime(), true);
        if (slide)
            wait.Current.BindValueChanged(_ => PreviewTime());
        void PreviewTime()
        {
            try
            {
                double ms = Value(duration), before = slide ? Value(wait) : 0;
                durationInfo.Text = Ui.F($"{ms / beat:0.###} 拍    ·    {ms:0.###} ms") + (slide ? Ui.F($"    ·    含等待 {before + ms:0.###} ms") : "");
            }
            catch (FormatException) { durationInfo.Text = ""; }
        }
        void Refresh()
        {
            var (branch, section) = rows[index];
            var active = slide ? note.Slides[branch] : null;
            caption.Text = slide ? Ui.F($"分支 {branch + 1} / {note.Slides.Count}    ·    ") + (active!.Shared ? Ui.Tr("整条共用") : Ui.F($"第 {section + 1} / {active.Parts.Count} 段")) + (br ? "    ·    BREAK" : "") : "Hold";
            hint.Text = grid ? Ui.Tr("输入格数，应用时吸附到最近一格") : Ui.Tr("输入毫秒，保留精确时间");
        }
        string Format(double ms) => Number(grid ? Math.Round(ms / step, 6) : ms);
        double Value(DialogField f)
        {
            var val = ReadMilliseconds(f.Text);
            return grid ? Math.Round(val, MidpointRounding.AwayFromZero) * step : val;
        }
        void ToggleUnits()
        {
            double w = slide ? Value(wait) : 0;
            double t = Value(duration);
            grid = !grid;
            unitChanged = true;
            if (slide)
                wait.Text = Format(w);
            duration.Text = Format(t);
            Refresh();
            PreviewTime();
        }
        void AddSteps(DialogField field, int y, int min)
        {
            void Move(int delta)
            {
                var amount = ReadMilliseconds(field.Text);
                field.Text = Number(Math.Max(min, (grid ? Math.Round(amount) : amount) + delta));
            }
            d.Button("−", 157, y, 60, 44, () => Move(-1));
            d.Button("+", 453, y, 60, 44, () => Move(1));
            d.Button(Ui.Tr("一拍"), 528, y, 87, 44, () => field.Text = Format(beat));
            d.Button(min == 0 ? Ui.Tr("立即") : Ui.Tr("半拍"), 626, y, 84, 44, () => field.Text = Format(min == 0 ? 0 : Math.Max(grid ? step : 1, beat / 2)));
        }
        void LoadRow()
        {
            double w = 0, t = note.Hold;
            if (slide)
            {
                var (branch, section) = rows[index];
                var s = note.Slides[branch];
                w = s.Delay;
                br = s.Break;
                t = s.Shared ? s.Duration : s.Parts[section].Duration;
            }
            bool Aligned(double ms) => Math.Abs(ms / step - Math.Round(ms / step)) < .000001;
            unitChanged = false;
            grid = Aligned(t) && Aligned(w) && t >= step;
            if (slide)
                wait.Text = Format(w);
            duration.Text = Format(t);
            Refresh();
        }
        void UpdateRow()
        {
            double t = Value(duration);
            if (t <= 0)
                throw new FormatException(Ui.Tr("持续时间必须大于零"));
            if (slide)
            {
                var (branch, section) = rows[index];
                var s = note.Slides[branch];
                double w = Value(wait);
                if (!unitChanged && Math.Abs(s.Delay - w) < .00001 && Math.Abs((s.Shared ? s.Duration : s.Parts[section].Duration) - t) < .00001 && br == s.Break)
                    return;
                raw = SlideTiming.Change(note, branch, section, w, t, beat, divisor, grid, br);
            }
            else
                raw = AlphaNodes.HoldSpan(note.Raw, grid ? SlideTiming.Span(t, beat, divisor) : "#" + Number(t / 1000));
            note = Codec.ParseNote(raw, 0, time, beat);
        }
        void Navigate(int delta)
        {
            UpdateRow();
            index = (index + delta + rows.Count) % rows.Count;
            LoadRow();
        }
        void Apply()
        {
            UpdateRow();
            if (update != null)
                update(raw);
            else if (target != null)
            {
                if (target.Raw != raw)
                    ReplaceOne(target, raw);
            }
            else if (slide)
                slideLength = raw[(raw.IndexOf('[') + 1)..raw.IndexOf(']')];
            else
                length = raw[(raw.IndexOf('[') + 1)..raw.IndexOf(']')];
            d.Close();
        }
    }
}
