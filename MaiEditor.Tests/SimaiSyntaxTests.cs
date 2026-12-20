using MajdataCore;
using MaiEditor;

internal static class SimaiSyntaxTests
{
    public static void Run(Action<bool, string> check)
    {
        static SimaiBuffer AtEnd(string text) => new(text, text.Length);
        static SimaiKind At(SimaiBuffer buffer, string part, int offset = 0) =>
            buffer.Syntax.At(buffer.Text.IndexOf(part, StringComparison.Ordinal) + offset);

        foreach (var cmd in AlphaCommandGrammar.Commands)
        {
            var menu = SimaiCompletion.At(AtEnd("<" + cmd.name + "*"));
            var expected = AlphaCommandExamples.Examples(cmd.name).Split(" / ", StringSplitOptions.RemoveEmptyEntries);
            check(menu != null && menu.Choices.Select(i => i.Example).SequenceEqual(expected), cmd.name + " 使用原始模板");
            foreach (var sample in expected)
            {
                var buffer = AtEnd("(150){8}" + sample + "1,E");
                var syntax = buffer.Syntax.Range(8, sample.Length);
                check(syntax[0] == SimaiSyntax.Category(cmd) && syntax[^1] == syntax[0] &&
                    !syntax.Contains(SimaiKind.Unknown), "指令边界 " + sample);
            }
        }

        var input = AtEnd("""
            @start
            @4/4
            @AB01EF
            (120){4}
            @{8}XD1[4:2],1d,
            @* {4}1~[5-7[4:1]],1B3A5K7[4:1], *@
            <TEXT*("A, > \" || <ALPHA*1> |*",4:1,x=0.5)>A1<<E5[4:1],
            |* <HS*2>
               1~[2-5[4:1]], *@ *|
            <ALPHA*blockarea=0.7>XC[4:1],2!<B8-B7-7m[0##12.2],1@,1x,
            <H2>4, || 1d <MOV*
            <BAD*True>3,
            @end
            E
            """);
        check(At(input, "@start") == SimaiKind.Directive && At(input, "@4/4") == SimaiKind.Directive &&
            At(input, "@AB") == SimaiKind.Directive && At(input, "@end") == SimaiKind.Directive, "剪辑、拍号和段落颜色");
        check(At(input, "@{8}") == SimaiKind.Stream && At(input, "@* ") == SimaiKind.Stream &&
            At(input, "*@") == SimaiKind.Stream && At(input, "XD1") == SimaiKind.Noise &&
            At(input, "1d,") == SimaiKind.DKey && At(input, "1~[5", 1) == SimaiKind.Attachment, "两类流与扩展物件");
        check(At(input, "<ALPHA*1>") == SimaiKind.String && At(input, "> \\") == SimaiKind.String &&
            At(input, "x=0.5") == SimaiKind.Argument && At(input, "A1<<") == SimaiKind.Touch &&
            At(input, "A1<<", 3) == SimaiKind.Route, "引号内转义、逗号、尖括号和注释与轨迹分离");
        check(At(input, "<HS*2>") == SimaiKind.Comment && At(input, "1~[2") == SimaiKind.Comment &&
            At(input, "<MOV*") == SimaiKind.Comment && At(input, "<BAD") == SimaiKind.Unknown &&
            At(input, "blockarea") == SimaiKind.Argument, "跨行注释和未知命令");
        check(At(input, "1@", 1) == SimaiKind.Modifier && At(input, "<B8") == SimaiKind.Route &&
            At(input, "1x", 1) == SimaiKind.Modifier && At(input, "<H2>") == SimaiKind.Beat, "常规修饰、滑轨、旧式流速保留");
        foreach (var note in new[] { "2!<B8", "1<A", "A1<<B", "|| <CO", "|* <HS", "<TEXT*(\"<COL" })
            check(SimaiCompletion.At(AtEnd(note)) == null, "正文中不弹出命令补全 " + note);

        var replace = new SimaiBuffer("<AL*blockarea=0.4>XD1,E", 3);
        SimaiCompletion.At(replace)!.Apply(replace, 0);
        check(replace.Text == "<ALPHA*blockarea=0.4>XD1,E", "修正命令名保留已有参数");
        var target = AtEnd("<ALPHA*bl");
        SimaiCompletion.At(target)!.Apply(target, 0);
        check(target.Text == "<ALPHA*blockarea=", "按命令的合法目标进行补全");
        var beforeNote = new SimaiBuffer("(120){4}<COL1d,E", 12);
        SimaiCompletion.At(beforeNote)!.Apply(beforeNote, 0);
        check(beforeNote.Text == "(120){4}<COLOR*00BBFF>1d,E", "补全不吞掉右侧物件");
        var beforeSlide = new SimaiBuffer("(120){4}<COL1>5[4:1],E", 12);
        SimaiCompletion.At(beforeSlide)!.Apply(beforeSlide, 0);
        check(beforeSlide.Text == "(120){4}<COLOR*00BBFF>1>5[4:1],E", "右侧滑轨方向符不作指令结束符");
        beforeSlide.Restore("(120){4}<COL1>5[4:1],E");
        check(beforeSlide.Caret == 12 && beforeSlide.Syntax.At(13) != SimaiKind.Comment, "撤销恢复补全位置和字形分类");
        var second = AtEnd("<SV*slide=0.5,bl");
        SimaiCompletion.At(second)!.Apply(second, 0);
        check(second.Text == "<SV*slide=0.5,blockarea=", "支持逗号后第二个作用目标");
        var manual = SimaiCompletion.At(AtEnd("(120){4}"), true)!;
        check(manual.Choices.Length == 14 + AlphaCommandGrammar.Commands.Count, "手动菜单提供扩展物件、流和全部指令");
        foreach (var choice in manual.Choices.Take(14))
        {
            string suffix = choice.Kind == SimaiKind.Stream ? "\n1,E" : ",E";
            var parsed = new Codec().Parse("(120){4}" + choice.Example + suffix, 0);
            check(parsed.Errors.Count == 0, "可执行的扩展模板 " + choice.Label);
        }

        input.Move(input.Text.IndexOf("1~[2", StringComparison.Ordinal));
        input.Insert("*| ");
        check(At(input, "1~[2", 1) == SimaiKind.Attachment, "编辑跨行注释后重新计算后续状态");
        input.Reset("<TEXT*(\"多行\n字幕\",4:1)>1,E", 12);
        check(At(input, "字幕") == SimaiKind.String && At(input, "1,E") == SimaiKind.Plain, "跨行引号");
        input.Insert("内");
        check(At(input, "内") == SimaiKind.String, "修改跨行引号内部保留状态");
    }
}
