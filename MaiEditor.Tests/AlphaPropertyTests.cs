using MajdataCore;
using MajdataEdit;
using MaiEditor;

internal static class AlphaPropertyTests
{
    public static void Run(Action<bool, string> check)
    {
        var codec = new Codec();
        void Valid(string raw)
        {
            var map = codec.ParseAlpha("(150){8}" + raw + "1,2,E");
            check(map.Errors.Count == 0 && map.Notes.Count == 2, raw + " " + string.Join(" / ", map.Errors.Select(e => e.Message)));
        }
        foreach (var cmd in AlphaCommandGrammar.Commands)
        {
            var list = AlphaCommandExamples.Examples(cmd.name).Split(" / ", StringSplitOptions.RemoveEmptyEntries);
            foreach (string sample in list)
            {
                var props = new AlphaProperties(sample);
                check(props.Fields.Count > 0 && props.Command == cmd, "每类命令提供可视化字段 " + sample);
                foreach (var field in props.Fields)
                {
                    var next = field.Replace(sample, field.Value);
                    Valid(next);
                    if (field.Implicit)
                        check(new AlphaProperties(next).Fields.Any(f => f.Label == field.Label && !f.Implicit),
                            $"可选项独立写入 {field.Label} {sample} → {next}");
                    else check(next == sample, "保留全部既有字段 " + sample);
                    if (field.Resettable) Valid(field.Reset(sample));
                }
                if (cmd.SupportsTargets)
                {
                    foreach (var type in cmd.targets)
                    {
                        string next = props.AddTarget(type);
                        Valid(next);
                        var typed = new AlphaProperties(next, type);
                        check(typed.Target == type && typed.Fields.Count > 0, "切换作用对象 " + next);
                        Valid(typed.RemoveTarget());
                    }
                }
                if (props.CanUseEnvelope)
                    foreach (string key in new[] { "Timed", "Envelope", "True", "False", "Instant" })
                        Valid(props.SwitchForm(key));
            }
        }

        var all = new AlphaProperties("<COLOR*FF8866>");
        var tap = new AlphaProperties(all.AddTarget("tap"), "tap");
        var hold = new AlphaProperties(tap.AddTarget("hold"), "hold");
        check(hold.Raw == "<COLOR*tap=FF8866,hold=FF8866>" && hold.Fields.Single().Label == "颜色",
            "全部切换具体对象，添加对象沿用值");
        var color = new AlphaProperties(hold.Fields[0].Replace(hold.Raw, "88AAFF"), "hold");
        check(color.Raw == "<COLOR*tap=FF8866,hold=88AAFF>" && color.RemoveTarget() == "<COLOR*tap=FF8866>" &&
            color.OnlyTarget("") == "<COLOR*88AAFF>", "颜色多目标独立配置和恢复全部");
        var fade = new AlphaProperties(color.SetTransition(true), "hold");
        check(fade.Raw == "<COLOR*tap=FF8866,hold=(88AAFF,88AAFF,8:1,linear)>" && fade.SetTransition(false) == color.Raw, "仅对选中对象启用过渡");
        var size = new AlphaProperties("<SIZEV*(1,2,8:1,easein)>");
        var split = new AlphaProperties(size.SetSeparateScale(true));
        check(split.SeparateScale && split.SetSeparateScale(false) == size.Raw, "分轴过渡");
        Valid(split.Raw);
        var power = size.Fields.Single(f => f.Label == "幂次");
        check(power.Implicit && power.Replace(size.Raw, "3") == "<SIZEV*(1,2,8:1,easein,3)>", "缺省幂次显式写入");
        var once = new AlphaProperties("<MOVE*(True,0.2,-0.1)>");
        check(once.Fields.Any(f => f.Label == "移动 PV" && f.Implicit) &&
            once.Fields.Any(f => f.Label == "过渡" && f.Implicit), "位移事件显示全部可选配置");
        var shake = new AlphaProperties("<SHAKE*(True,0.8,10)>");
        check(shake.Fields.Single(a => a.Label == "过渡").Replace(shake.Raw, "0.4") == "<SHAKE*(True,0.8,10,,0.4)>",
            "仅设震动过渡时留空方向");
        foreach (string raw in new[] { "<TEXT*(\"示例,a\")>", "<TEXT*(\"示例,a\",x=0.5)>", "<TEXT*(\"示例,a\",,0.1,0.8)>" })
        {
            var p = new AlphaProperties(raw);
            check(p.Fields.Count == 11 && p.Fields.Any(a => a.Label == "文字颜色" && a.Implicit), "短字幕展示适用配置");
            var edited = p.Fields.Single(f => f.Label == "原点").Replace(raw, "Center");
            Valid(edited);
            check(new AlphaProperties(edited).Fields.Single(f => f.Label == "原点").Reset(edited) == raw, "字幕单项恢复默认");
        }
    }
}
