#if !ANDROID
using osuTK.Input;

namespace MaiEditor;

public partial class Studio
{
    sealed partial class CodeView
    {
        public SimaiBuffer TestBuffer => buffer;
        public Vector2 TestOption(int row) => suggestions.ToSpaceOfOtherDrawable(new Vector2(42, 14 + itemHeight * row), dialog.Card);
        public void TestTyping(string value) => Type(value);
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
        w.Do(() => View().TestTyping("<AL"));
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
