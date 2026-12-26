using MajdataCore;
using MaiEditor;

internal static class SimaiSyntaxTests
{
    public static void Run(Action<bool, string> check)
    {
        Playhead(check);
        var longLine = new SimaiBuffer("12\r\n3456789\n");
        check(longLine.LongestLine == 7 && longLine.At(1, int.MaxValue) == 10, "Simai 横向滚动范围按最长行计算");
        longLine.Move(3);
        longLine.Move(10, true);
        longLine.Insert("4");
        check(longLine.LongestLine == 2, "Simai 删除长行后水平范围收缩");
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
    static void Playhead(Action<bool, string> check)
    {
        static int[] Starts(string source) => Enumerable.Range(0, source.Length + 1)
            .Where(i => i == 0 || source[i - 1] == '\n').ToArray();

        foreach (string newline in new[] { "\n", "\r\n" })
        {
            string body = string.Join(newline, "(120){8}1/5,|| 这里的逗号,不计拍", "  ，(240)3h[4:1],", "4,E");
            var map = new Codec().Parse(body, 100);
            var locator = new SimaiPlayhead(map);
            var starts = Starts(body);
            SimaiHighlight At(double ms) => locator.At(ms, body, starts);
            check(map.Errors.Count == 0 && At(99) == default && At(100) == new SimaiHighlight(0, 8, 3),
                "Simai 试听保留首拍偏移，覆盖完整同押");
            check(At(349.999) == At(100) && At(350) == new SimaiHighlight(1, 2, 1) &&
                locator.Locate(body.IndexOf('，'))?.Time == 350, "Simai 空拍定位到全角逗号，忽略注释");
            check(At(600) == new SimaiHighlight(1, 8, 7) && At(725) == new SimaiHighlight(2, 0, 1),
                "Simai 变速后按原文行列高亮 Hold 和下一格");
            check(At(850) == default && At(200) == At(100) && At(double.NaN) == default,
                "Simai 末格结束清空，回跳立即重新定位");
            check(locator.CaretTime(0) == 100 && locator.CaretTime(body.IndexOf(',')) == 100 &&
                locator.CaretTime(body.IndexOf(',') + 1) == 350 && locator.CaretTime(body.IndexOf("这里", StringComparison.Ordinal)) == 350 &&
                locator.CaretTime(body.IndexOf('，') + 1) == 600 && locator.CaretTime(body.IndexOf('[')) == 600 &&
                locator.CaretTime(body.Length) == 850, "Simai 编辑标记在逗号后进一格，识别注释、变速、换行、尾格和偏移");
            check(locator.Locate(body.IndexOf('，') + 1)?.Time == 600, "在变速前缀点击和打字落在同一拍");
            map.Errors.Add(new(0, "刚刚修改"));
            check(At(100) == default && locator.Locate(9) == null, "Simai 错误草稿不沿用旧坐标");
        }

        const string alpha = "(120){4}\n@{8}7,，8,\n1,2,3,E";
        var overlay = new SimaiPlayhead(new Codec().Parse(alpha));
        var lines = Starts(alpha);
        SimaiHighlight Frame(double ms) => overlay.At(ms, alpha, lines);
        check(Frame(0) == new SimaiHighlight(2, 0, 1) &&
            overlay.Locate(alpha.IndexOf('7'))?.Stream == 1 && Frame(0) == new SimaiHighlight(1, 4, 1),
            "Simai 主谱和叠加流同拍时跟随试听所在流");
        check(overlay.CaretTime(alpha.IndexOf('8', alpha.IndexOf('7'))) == 500 &&
            overlay.CaretTime(alpha.IndexOf("2,3", StringComparison.Ordinal)) == 500 &&
            overlay.CaretTime(alpha.IndexOf('7')) == 0 && Frame(0).Row == 1,
            "Simai 移动编辑指针不切换正在试听的流");
        const string multi = "(120){4}1,\n@*{8}3,,4,*@\n@{16}7,8,\n<COLOR*FF0000>2,,E";
        var cursor = new SimaiPlayhead(new Codec().Parse(multi));
        check(cursor.CaretTime(multi.IndexOf("4,*", StringComparison.Ordinal)) == 1000 &&
            cursor.CaretTime(multi.IndexOf("8,", StringComparison.Ordinal)) == 625 &&
            cursor.CaretTime(multi.IndexOf("COLOR", StringComparison.Ordinal)) == 500 &&
            cursor.CaretTime(multi.Length) == 1500, "Simai 块流、行流与后续主谱各自定位");
        var draft = new SimaiPlayhead(new Codec().Parse("(120){8}1,2,3h["));
        check(draft.CaretTime(15) == 500, "Simai 未完成的当前格使用本次草稿时间");
        check(Frame(250) == new SimaiHighlight(1, 6, 1) && Frame(750) == new SimaiHighlight(2, 2, 1),
            "Simai 叠加流内的空拍和结束后回到主谱");
        check(overlay.Locate(alpha.IndexOf("1,2", StringComparison.Ordinal))?.Stream == 0 &&
            Frame(500) == new SimaiHighlight(2, 2, 1), "Simai 回到主谱不再指向上方的叠加流");
    }
}
