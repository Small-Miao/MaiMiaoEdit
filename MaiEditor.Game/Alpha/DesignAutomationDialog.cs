using System.Globalization;

namespace MaiEditor;

public partial class Studio
{
    void EditAutomation(AlphaToken token, string target, AutomationRun? run = null)
    {
        if (chart.Errors.Count != 0) throw new FormatException(Ui.Tr("请先修复谱面错误"));
        if (Playing) Toggle();
        var bound = chart;
        string before = body;
        int difficulty = doc.Level;
        double first = (double)doc.FirstMilliseconds(difficulty);
        if (run?.IsPair == true) run = null;
        var model = new AlphaAutomation(bound, token, target, run);
        bool numeric = model.Fields.Count > 0;
        if (!numeric && !model.CanClose) throw new FormatException(Ui.Tr("请先设置具体数值，或切换为开启状态"));
        bool close = model.Stop != null, animate = run != null || !model.CanClose;
        int selectedField = 0;
        var curve = run == null ? AutomationCurve.Linear : AutomationCurve.Fit(run.Values);
        string title = Ui.Tr("自动化  ·  ") + AlphaWorkbench.NameOf(token.Name);
        var d = Popup(title, numeric ? 908 : 674, numeric ? 684 : 342);
        string stream = token.Stream == 0 ? Ui.Tr("主谱") : Ui.F($"叠加流 {token.Stream}");
        d.Caption(Stamp(token.Time) + "   ·   " + stream + (model.Target == "" ? "" : "   ·   " + model.Target),
            30, 103, 16, cyan, true).MaxWidth = 306;
        d.Caption(Ui.Tr("持续时间"), 30, 147, 16, bright, true);
        DialogField duration = null!;
        DialogField? start = null, end = null, steps = null;
        var coords = new List<DialogField>();
        string initialDuration = Number(Math.Round(model.Duration / 1000, 7));
        duration = d.Field(initialDuration, 144, 125, 172, Apply);
        d.Caption(Ui.Tr("单位为秒，也可输入 4:1 表示一拍"), 30, 188, 14).MaxWidth = 304;
        AutomationGraph? graph = null;
        bool syncing = false;
        var refresh = new List<Action>();
        Action<int>? showSegments = null;

        void Refresh()
        {
            int segments = 0;
            if (animate && graph != null)
            {
                try { segments = model.SegmentCount(Request()); }
                catch (FormatException) { } // 输入中的小数、分拍值暂时不完整，应用时显示具体错误。
            }
            graph?.Update(curve, animate, segments);
            showSegments?.Invoke(segments);
            foreach (var update in refresh) update();
        }

        if (model.CanClose)
        {
            d.Check(Ui.Tr("到时关闭"), 30, 210, 286, () => close, v => close = v);
            d.Caption(Ui.Tr("关闭此选项后，需手动添加关闭事件"), numeric ? 30 : 347, numeric ? 269 : 143, 14).MaxWidth = 306;
        }
        else d.Caption(Ui.Tr("曲线结束后保留结束值"), 30, 232, 16, muted);

        if (numeric)
        {
            if (model.CanClose && run == null)
                d.Check(Ui.Tr("数值曲线"), 30, 290, 286, () => animate, v => { animate = v; Refresh(); });
            else d.Caption(Ui.Tr("自动化属性"), 30, 311, 17, bright, true);
            int span = 292 / model.Fields.Count;
            for (int i = 0; i < model.Fields.Count; i++)
            {
                int index = i;
                Option(Ui.Tr(model.Fields[i].Label.Trim()), 30 + i * span, 342, span - 6, () =>
                {
                    if (index != selectedField)
                    {
                        selectedField = index;
                        start!.Text = Number(model.Fields[index].Start);
                        end!.Text = Number(model.Fields[index].End);
                    }
                    Enable();
                }, () => selectedField == index && animate);
            }

            d.Caption(Ui.Tr("开始值"), 30, 407, 16, bright);
            d.Caption(Ui.Tr("结束值"), 180, 407, 16, bright);
            start = d.Field(Number(model.Fields[0].Start), 30, 428, 136, Apply);
            end = d.Field(Number(model.Fields[0].End), 180, 428, 136, Apply);
            steps = d.Field("", 180, 498, 136, Apply, Ui.Tr("手动段数"));
            Option(Ui.Tr("自动分段"), 30, 501, 136, () => { steps.Text = ""; Enable(); },
                () => animate && string.IsNullOrWhiteSpace(steps.Text));
            var estimate = d.Caption("", 30, 562, 16, cyan, true);
            estimate.MaxWidth = 304;
            showSegments = n => estimate.Text = !animate ? "" :
                n > 0 ? Ui.F($"预计生成 {n} 段") : Ui.Tr("请检查数值和时长");
            d.Caption(Ui.Tr("留空自动计算，最多 64 段"), 30, 587, 14).MaxWidth = 305;
            duration.Current.BindValueChanged(_ => Refresh());
            start.Current.BindValueChanged(_ => Enable());
            end.Current.BindValueChanged(_ => Enable());
            steps.Current.BindValueChanged(_ => Enable());

            d.Caption(Ui.Tr("贝塞尔曲线"), 360, 103, 18, bright, true);
            (string Label, AutomationCurve Curve)[] choices = [
                (Ui.Tr("线性"), AutomationCurve.Linear), (Ui.Tr("缓入"), AutomationCurve.In),
                (Ui.Tr("缓出"), AutomationCurve.Out), (Ui.Tr("缓入缓出"), AutomationCurve.InOut)
            ];
            for (int i = 0; i < choices.Length; i++)
            {
                var choice = choices[i];
                Option(choice.Label, 360 + i * 129, 125, 121, () => SetCurve(choice.Curve), () => curve == choice.Curve && animate);
            }

            d.Caption(Ui.Tr("拖动白色控制点，横轴为时间，纵轴从开始值到结束值"), 360, 188, 15).MaxWidth = 510;
            graph = new(this, d, run?.Values, SetCurve);
            graph.Attach();
            for (int i = 0; i < 4; i++)
            {
                int x = 360 + i * 129;
                d.Caption(new[] { "X1", "Y1", "X2", "Y2" }[i], x, 509, 14, muted, true);
                coords.Add(d.Field("", x, 526, 121, Apply));
                coords[i].Current.BindValueChanged(_ =>
                {
                    if (syncing) return;
                    if (TryCurve(out var edited))
                    {
                        curve = edited;
                        Enable();
                    }
                });
            }
            UpdateCoords();
            d.Caption(run == null ? Ui.Tr("控制点坐标范围为 0 到 1") : Ui.Tr("金色为原始点，绿色为拟合曲线，应用后才替换"),
                360, 590, 14, run == null ? muted : gold).MaxWidth = 510;
            Refresh();
        }

        d.Actions(Ui.Tr("应用"), Apply);
        d.InitialFocus = duration;
        return;

        void Option(string name, int x, int y, int width, Action change, Func<bool> active)
        {
#if WEB
            d.Option(name, x, y, width, 38, change, active);
#else
            var button = d.Button(name, x, y, width, 38, change);
            refresh.Add(() =>
            {
                bool enabled = active();
                button.BackgroundColour = Col(enabled ? cyan : EditorTheme.Button);
                button.Set(name, 15, width, enabled);
            });
#endif
        }
        void Enable()
        {
            animate = true;
            Refresh();
        }
        void SetCurve(AutomationCurve next)
        {
            curve = next;
            UpdateCoords();
            Enable();
        }
        void UpdateCoords()
        {
            syncing = true;
            try
            {
                int i = 0;
                foreach (double value in new[] { curve.X1, curve.Y1, curve.X2, curve.Y2 })
                    coords[i++].Text = Number(Math.Round(value, 5));
            }
            finally { syncing = false; }
        }
        static bool Read(DialogField input, out double n) => double.TryParse(input.Text, NumberStyles.Float,
            CultureInfo.InvariantCulture, out n) && double.IsFinite(n);

        bool TryCurve(out AutomationCurve result)
        {
            result = default;
            if (coords.Count != 4 || !Read(coords[0], out var x1) || !Read(coords[1], out var y1) ||
                !Read(coords[2], out var x2) || !Read(coords[3], out var y2)) return false;
            result = new(x1, y1, x2, y2);
            return result.Valid;
        }

        AutomationRequest Request()
        {
            int? count = null;
            AutomationField? parameter = null;
            if (animate)
            {
                if (!Read(start!, out double a) || !Read(end!, out double b))
                    throw new FormatException(Ui.Tr("请输入有效的起止值"));
                if (!string.IsNullOrWhiteSpace(steps!.Text))
                {
                    if (!int.TryParse(steps.Text, out int manual)) throw new FormatException(Ui.Tr("请输入整数分段数"));
                    count = manual;
                }
                if (!TryCurve(out _)) throw new FormatException(Ui.Tr("控制点坐标必须在 0 到 1 之间"));
                parameter = new(model.Fields[selectedField].Label, a, b);
            }
            // 显示精度不参与未修改时长的回写，反复打开曲线也不累积误差。
            double span = duration.Text == initialDuration ? model.Duration : model.ParseDuration(duration.Text);
            return new(span, close, parameter, curve, count);
        }

        void Apply()
        {
            var plan = model.Prepare(Request());
            void Write()
            {
                if (bound != chart || before != body || difficulty != doc.Level || first != (double)doc.FirstMilliseconds(doc.Level))
                    throw new FormatException(Ui.Tr("谱面已更新，请重新选择"));
                string updated = plan.Apply(before, first, confirmed: true);
                var head = plan.Output[0];
                if (automationByPoint.TryGetValue(token.Position, out var prior)) expandedAutomation.Remove(RunKey(prior));
                CommitDesign(updated, [(head.Raw, head.Time, head.Stream)]);
            }
            if (plan.NeedsConfirmation)
            {
                string details = plan.Conflicts.Length > 0
                    ? Ui.F($"范围内另有 {plan.Conflicts.Length} 条同流同类事件。应用将替换这些事件，整次可撤销。")
                    : run != null ? Ui.Tr("将用新曲线替换已识别的原始点，整次可撤销。") :
                        close ? Ui.Tr("将移动已有的关闭事件，整次可撤销。") : Ui.Tr("将移除配对的关闭事件，之后需要手动关闭。");
                Confirm(Ui.Tr("替换已有事件？"), details, Ui.Tr("确认替换"), Write, d.Close);
            }
            else { Write(); d.Close(); }
        }
    }
}
