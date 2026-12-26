#if !ANDROID
using osu.Framework.Testing.Input;
using osuTK.Input;

namespace MaiEditor;

public partial class Studio
{
    sealed partial class CodeView
    {
        public SimaiBuffer TestBuffer => buffer;
        public SimaiHighlight TestPlayhead => playhead;
        public bool TestPlayheadVisible => playBar.Alpha > 0 && playLine.Alpha > 0;
        public bool TestCaretVisible => caret.Alpha > 0;
        public int TestTop => top;
        public int TestLast => Math.Max(0, buffer.Lines.Length - rows);
        public Vector2 TestRail(float fraction) => new(Width - 8, scrollbar.Y + scrollbar.Height * fraction);
        public Vector2 TestHorizontal(float fraction) => new(horizontal.X + horizontal.Width * fraction, horizontal.Y + 8);
        public int TestLeft => left;
        public int TestLastColumn => lastColumn;
        public bool TestHorizontalVisible => horizontal.Alpha > 0;
        public Vector2 TestCell(int row, int column) => new(margin + (column - left) * cell, 6 + (row - top) * height + height / 2);
        public Vector2 TestOption(int row) => suggestions.ToSpaceOfOtherDrawable(new Vector2(42, 14 + itemHeight * row), dialog.Card);
        public void TestTyping(string value) => Type(value);
        public void TestUseInput(ManualTextInputSource source)
        {
            // 仅在原输入源已经解绑时切换，让下次点击通过正式的焦点和输入事件路径。
            if (HasFocus) throw new InvalidOperationException("请先让正文失焦");
            input = source;
        }
    }

    void SimaiInputSmoke(WindowChecks w)
    {
        const string source = """
            &title=Alpha
            &lv_5=13
            &inote_5=
            (150){8}
            || 预警与灯光
            <TEXT*("夜空, > 星光 ||",4:1,x=0.5,origin=Center)>
            <COLOR*blockarea=55DDFF>XC[4:2],,A1,2d,
            @* {8}B3-E5-A1[4:1],,1~[5-7[4:1]],, *@
            <ROTATE*(Instant,45,4:1,True)>
            @{8}XD1[4:2],,1d-5d[4:1],
            1h[4:2],3/7,1B3A5K7[4:1],2!<B8-B7-7m[0##1],
            ,2d,4d,6d,
            E
            """;

        CodeView View() => (CodeView)dialogs.Peek().InitialFocus!;
        SimaiBuffer Buffer() => View().TestBuffer;
        Vector2 Cell(int row, int column) => View().ToSpaceOfOtherDrawable(View().TestCell(row, column), stage);
        string original = "";
        w.Do(() =>
        {
            StartDocument(new Document(source.ReplaceLineEndings("\r\n")), null, 1);
            original = doc.Text;
            w.Check(chart.Errors.Count == 0, "Simai Alpha 编辑样本可解析 " + string.Join(" ", chart.Errors.Select(x => x.Message)));
            ShowEditorAt(body.IndexOf(",2d,4d", StringComparison.Ordinal));
        });
        w.Until("Ctrl+T 代码视图已取得焦点", () => modal && View().HasFocus);
        w.Shot("syntax");
        int comment = 0;
        w.Do(() =>
        {
            comment = Array.FindIndex(Buffer().Lines, line => line.StartsWith("|| ", StringComparison.Ordinal));
            w.Check(comment >= 0, "找到注释行");
            w.Click(Cell(comment, 3));
        });
        w.Do(() =>
        {
            w.Check(View().HasFocus && View().TestCaretVisible && Buffer().Caret == Buffer().At(comment, 3),
                "松开鼠标后正文保留焦点，光标位于点击的字符前");
            View().TestTyping("测试");
        });
        w.Until("点击后中文输入写在光标处", () => Buffer().Lines[comment] == "|| 测试预警与灯光");
        w.Do(() =>
        {
            w.Press(Key.Z, true);
            w.Check(doc.Text == original, "撤销点击后的输入恢复原文");
            w.Click(Cell(comment, 5));
            w.Click(Cell(comment, 3));
            w.Press(Key.Right);
            w.Check(View().HasFocus && Buffer().Caret == Buffer().At(comment, 4), "连续定位后方向键移动光标");
            w.Drag(Cell(comment, 3), Cell(comment, 5));
        });
        w.Do(() =>
        {
            w.Check(View().HasFocus && Buffer().Selection == "预警", "松开鼠标后保留拖选范围");
            w.Press(Key.Delete);
            w.Check(Buffer().Lines[comment] == "|| 与灯光", "键盘删除选中的文字");
            w.Press(Key.Z, true);
            w.Check(doc.Text == original, "撤销删除恢复原文");
            w.Press(Key.F, true);
        });
        w.Until("查找框能单独取得焦点", () => GetContainingInputManager()?.FocusedDrawable is DialogField && !View().TestCaretVisible);
        var typing = new ManualTextInputSource();
        w.Do(() =>
        {
            View().TestUseInput(typing);
            w.Click(Cell(comment, 3));
        });
        w.Do(() =>
        {
            w.Check(View().HasFocus && View().TestCaretVisible && typing.ActivationQueue.Count == 1,
                "从查找框点击正文后恢复光标和输入焦点");
            typing.TriggerImeComposition("ceshi", 0, 5);
            w.Press(Key.Enter);
            w.Check(doc.Text == original, "输入法确认候选时不向正文插入换行");
            typing.TriggerImeResult("中文");
        });
        w.Until("输入法确认的文字只插入一次", () => Buffer().Lines[comment] == "|| 中文预警与灯光");
        w.Do(() =>
        {
            w.Press(Key.Z, true);
            int row = Array.FindIndex(Buffer().Lines, line => line.StartsWith(",2d,4d", StringComparison.Ordinal));
            w.Check(row >= 0, "找到补全目标行");
            w.Click(Cell(row, 0));
        });
        w.Do(() => typing.Text("<AL"));
        w.Until("按前缀弹出 Alpha 补全", () => View().Suggesting);
        w.Shot("prefix");
        w.Do(() => w.Press(Key.Tab));
        w.Until("Tab 补全后立即同步谱面", () => body.Contains("<ALPHA*0.5>,2d") && chart.Errors.Count == 0 &&
            !View().Suggesting && chart.Alpha!.Opacities.Any(a => a.alpha == .5f));
        w.Do(() => w.Press(Key.Z, true));
        w.Until("撤销只回退补全内容", () => Buffer().Text.Contains("<AL,2d"));
        w.Do(() => w.Press(Key.Z, true));
        w.Until("再次撤销保留原有 CRLF", () => doc.Text == original);
        w.Do(() =>
        {
            Buffer().Move(Buffer().Text.IndexOf(",2d,4d", StringComparison.Ordinal));
            View().Reveal();
            w.Press(Key.Space, true);
        });
        w.Until("Ctrl+空格打开扩展物件和命令列表", () => View().Suggesting);
        w.Shot("choices");
        w.Do(() =>
        {
            var p = View().TestOption(2);
            w.InDialog((int)p.X, (int)p.Y);
        });
        w.Until("鼠标选择 D Slide 后保留右侧物件", () => body.Contains("1d-5d[4:1],2d") &&
            chart.Errors.Count == 0 && !View().Suggesting);
        w.Do(() =>
        {
            w.Check(View().HasFocus, "鼠标确认后保留文本焦点");
            w.Press(Key.Z, true);
            w.Check(doc.Text == original, "鼠标插入后一次撤销恢复原文");
            Buffer().Move(Buffer().Text.IndexOf(",2d,4d", StringComparison.Ordinal));
            View().Reveal();
            View().TestTyping("<COLOR*");
        });
        w.Do(() => w.Check(Buffer().Text.Contains("<COLOR*,2d,4d"), "指令输入保留在目标格"));
        w.Until("星号后列出真实参数示例", () => View().Suggesting);
        w.Shot("examples");
        w.Do(() => w.Press(Key.Escape));
        w.Until("Esc 只收起补全", () => modal && View().HasFocus && !View().Suggesting);
        w.Do(() =>
        {
            w.Press(Key.Z, true);
            Buffer().Move(Buffer().Text.IndexOf(",2d,4d", StringComparison.Ordinal));
            View().Reveal();
            View().TestTyping("<BAD*1>,<TYPO*2>");
        });
        w.Until("不完整输入保留诊断", () => chart.Errors.Count >= 2);
        w.Do(() => w.Press(Key.F8));
        w.Until("F8 跳到第一处错误", () => Buffer().Caret == Buffer().Text.IndexOf("<BAD", StringComparison.Ordinal));
        w.Shot("errors");
        w.Do(() => w.Press(Key.F8));
        w.Until("F8 切换到下一处错误", () => Buffer().Caret == Buffer().Text.IndexOf("<TYPO", StringComparison.Ordinal));
        w.Do(() =>
        {
            w.KeyState(Key.ShiftLeft, true);
            w.Press(Key.F8);
            w.KeyState(Key.ShiftLeft, false);
        });
        w.Until("Shift+F8 返回上一处错误", () => Buffer().Caret == Buffer().Text.IndexOf("<BAD", StringComparison.Ordinal));
        w.Do(() =>
        {
            w.Press(Key.Z, true);
            w.Press(Key.Escape);
        });
        w.Until("编辑完成后恢复原文和全部物件", () => !modal && doc.Text == original && chart.Errors.Count == 0);

        w.Do(() =>
        {
            StartDocument(new Document("&inote_5=(120){4}1,2,3,4,5,6,E"), null, 1);
            ShowEditorAt(0);
        });
        w.Until("按小节排版入口可用", () => modal && View().HasFocus);
        w.Do(() =>
        {
            Buffer().Move(Buffer().Text.IndexOf("5,6", StringComparison.Ordinal));
            w.KeyState(Key.ShiftLeft, true);
            w.Press(Key.F, true);
            w.KeyState(Key.ShiftLeft, false);
        });
        w.Until("Ctrl+Shift+F 格式化且保留光标", () => body == "(120){4}1,2,3,4,\n5,6,E" && Buffer().Row == 1 && Buffer().Column == 0);
        w.Do(() => w.Press(Key.Z, true));
        w.Until("一次撤销恢复排版", () => body == "(120){4}1,2,3,4,5,6,E");
        w.Do(() => w.Press(Key.Escape));
        w.Until("排版检查结束", () => !modal);

        string? file = args.FirstOrDefault(a => a.EndsWith(".txt", StringComparison.OrdinalIgnoreCase));
        string stress = file != null ? File.ReadAllText(file) : "&title=Stress\n&inote_5=(120){4}\n" +
            string.Concat(Enumerable.Repeat("@{4}<ALPHA*0.2>1,2,3,4,\n", 1800)) + "1,2,3,4,E";
        int streamCount = 0;
        w.Do(() =>
        {
            StartDocument(new Document(stress), null, 1);
            streamCount = chart.Alpha!.Streams.Length;
            ShowEditorAt(0);
        });
        w.Until("大谱面文本打开", () => modal && View().HasFocus && Buffer().Text.Length > 32768);
        if (file == null)
        {
            Vector2 Rail(float fraction) => View().ToSpaceOfOtherDrawable(View().TestRail(fraction), stage);
            w.Do(() => w.Drag(Rail(.02f), Rail(1.04f)), 420);
            w.Until("独立正文拖动滑块到末行，不改变光标", () => View().TestTop == View().TestLast && Buffer().Caret == 0);
            w.Do(() => w.Click(Rail(.5f)));
            w.Until("单击空白轨道居中并保留焦点", () => Math.Abs(View().TestTop - View().TestLast / 2) <= 2 && View().HasFocus);
            w.Shot("scroll-middle");
            w.Do(() => w.Drag(Rail(.5f), Rail(-.05f)));
            w.Until("拖出滚动条仍可回到首行", () => View().TestTop == 0 && View().HasFocus && Buffer().Caret == 0 && doc.Text == stress);
        }
        w.Do(() =>
        {
            int i = 0, returns = 0, count = 0, invalid = 0;
            string firstMismatch = "";
            foreach (var token in chart.Alpha!.Tokens.Where(t => t.Command != null).OrderBy(t => t.Position))
            {
                while (i < token.Position)
                    if (body[i++] == '\r') returns++;
                int at = token.Position - returns;
                count++;
                if (Buffer().Syntax.At(at) == SimaiSyntax.Category(token.Command!)) continue;
                if (invalid++ == 0) firstMismatch = $"{token.Name} @ {at}";
            }
            w.Check(count > 0 && invalid == 0, $"文本与解析器核对 {count} 条指令，差异 {invalid}  {firstMismatch}");
            View().TestTyping("|| first\n");
        });
        w.Do(() => View().TestTyping("|| latest\n"), 210);
        w.Until("连续输入仅用最新结果更新预览", () => body.Contains("|| latest") && chart.Alpha?.Streams.Length == streamCount);
        w.Do(() => View().TestTyping("|| closing\n"));
        w.Until("关闭前修改已写入缓冲区", () => Buffer().Text.Contains("|| closing"));
        w.Do(() => w.Press(Key.Escape), 1);
        w.Until("关闭时同步最后一笔，流数量不变", () => !modal && body.Contains("|| closing") &&
            body.Contains("|| first") && body.Contains("|| latest") && chart.Alpha?.Streams.Length == streamCount);
        w.Do(() =>
        {
            w.Check(doc.Text.Contains("|| closing") && (file == null || File.ReadAllText(file) == stress),
                $"大谱面原始文件未改动，{streamCount} 条叠加流");
        }, 500);
    }
}
#endif
