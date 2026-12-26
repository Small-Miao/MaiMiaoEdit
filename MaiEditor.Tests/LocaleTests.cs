using MaiEditor;
using System.Text.RegularExpressions;

internal static class LocaleTests
{
    public static void Run(Action<bool, string> check)
    {
        int saved = Ui.Language;
        bool previous = MajdataCore.ParserMessageLocale.PreferChinese;
        try
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            static string Slots(string s) => string.Join("|", Regex.Matches(s, @"\{\d+(?:,[^}:]+)?(?::[^}]+)?\}")
                .Select(m => m.Value).Order(StringComparer.Ordinal));
            foreach (var line in Ui.Catalog().Split('\n'))
            {
                if (string.IsNullOrEmpty(line) || line[0] == '#') continue;
                string[] row = line.TrimEnd('\r').Split('\t');
                check(row.Length == 3 && row.All(s => !string.IsNullOrWhiteSpace(s)) &&
                    keys.Add(row[0]) && Slots(row[0]) == Slots(row[1]) && Slots(row[0]) == Slots(row[2]),
                    "语言表键、占位符和三语列完整 " + row[0]);
            }
            foreach (var version in ReleaseNotes.All.Value)
                foreach (var entry in version.Entries)
                    check((entry.Category.All(char.IsAscii) || keys.Contains(entry.Category)) && keys.Contains(entry.Text),
                        "更新日志包含三语分类和正文 " + version.Version + " " + entry.Category);
            var issue = new Issue(3, Codec.MissingEnd);
            foreach (var (id, text, count) in new[] { (0, "自动化曲线", "叠加流 3"), (1, "Automation curve", "Overlay 3"),
                         (2, "自動化カーブ", "追加 3") })
            {
                Ui.Language = id;
                check(Ui.Tr("  自动化曲线  ") == "  " + text + "  " && Ui.F($"叠加流 {3}") == count,
                    "语言切换、插值与左右留白 " + id);
                check(issue.Message == Codec.MissingEnd && (id == 0) == (issue.DisplayMessage == Codec.MissingEnd),
                    "语法检查保留用于识别缺失 E 的标识 " + id);
                const string bad = "ALPHA*tap=abc";
                check(!MajdataCore.AlphaCommandGrammar.TryValidate(bad, 120, out var diagnostic) &&
                    diagnostic.Contains("<" + bad + ">") && diagnostic.Contains(new[] { "不合法", "INVALID", "正しくありません" }[id]),
                    "Alpha 诊断跟随三语界面并保留参数原文 " + id);
                const string raw = "<TEXT*(\"自动化曲线\",1,x=0.5)>";
                var arg = new AlphaProperties(raw);
                check(arg.Fields.First(a => a.Label == "横坐标").Replace(raw, "0.3") ==
                    "<TEXT*(\"自动化曲线\",1,x=0.3)>", "界面语言不改动字幕用户值与原文参数 " + id);
                var curve = new Codec().Parse("(120){4}<HS*1>,<HS*2>,<HS*3>,E");
                check(AlphaAutomation.Recognize(curve).Single().Label == "倍率", "曲线识别不依赖界面语言 " + id);
            }
        }
        finally
        {
            Ui.Language = saved;
            MajdataCore.ParserMessageLocale.PreferChinese = previous;
        }
    }
}
