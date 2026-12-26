using MaiEditor;
using MaiEditor.Collaboration;

internal static class MeasureFormatTests
{
    public static void Run(Action<bool, string> check)
    {
        var codec = new Codec();
        void Case(string before, string expected, int meter = 4)
        {
            var result = SimaiFormatter.ByMeasure(before, meter);
            check(result == expected, "小节换行 " + result + " 期望 " + expected);
            check(result == SimaiFormatter.ByMeasure(result, meter), "重复排版稳定");
            var a = codec.Parse(before, -730.2);
            var b = codec.Parse(result, -730.2);
            check(a.Errors.Count == 0 && b.Errors.Count == 0, "格式化样本语法 " + string.Join(",", b.Errors));
            check(a.Notes.Select(n => (n.Time, n.Stream, n.Raw, n.End, n.Speed)).SequenceEqual(
                b.Notes.Select(n => (n.Time, n.Stream, n.Raw, n.End, n.Speed))), "物件和时序完全保留");
            static IEnumerable<(double, int, string)> Effects(Chart map) =>
                (map.Alpha?.Tokens ?? []).Where(t => t.Name != "叠加流").Select(t => (t.Time, t.Stream, t.Raw));
            check(Effects(a).SequenceEqual(Effects(b)), "事件与流对应关系不变");
        }
        Case("(120){4}1,\n2,3,4,5,6,7,8,E", "(120){4}1,2,3,4,\n5,6,7,8,E");
        Case("(135){8}1,2,3,4,{4}5,6,7,E", "(135){8}1,2,3,4,{4}5,6,\n7,E");
        Case("(120){4}1,2,(150)3,4,5,6,7,E", "(120){4}1,2,\n(150)3,4,5,6,\n7,E");
        Case("@3/4\r\n(120){4}1,2,3,4,\r\n@6/8\r\n{8}5,6,7,8,1,2,3,E",
             "@3/4\r\n(120){4}1,2,3,\r\n4,\r\n@6/8\r\n{8}5,6,7,8,1,2,\r\n3,E");
        Case("(120){4}1,2,3,4,E", "(120){4}1,2,3,\n4,E", 3);
        Case("(120){4}1，2，3，4，5，E", "(120){4}1，2，3，4，\n5，E");
        Case("(120){4}1,|| 逗号 ,,,\n2,3,4,<TEXT*(\"a,b\",4,0,0,34)>1h[4:1],E",
             "(120){4}1,|| 逗号 ,,,\n2,3,4,\n<TEXT*(\"a,b\",4,0,0,34)>1h[4:1],E");
        Case("(120){4}1,\n@{4}8,7,6,5,4,\n2,3,4,5,E", "(120){4}1,\n@{4}8,7,6,5,4,\n2,3,4,\n5,E");
        Case("(120){4}1,@*{4}8,7,6,5,<SV*2>4,*@2,3,4,5,E", "(120){4}1,@*{4}8,7,6,5,\n<SV*2>4,*@2,3,4,\n5,E");
        Case("(140){12}1,,,,,,,,,,,,2,E", "(140){12}1,,,,,,,,,,,,\n2,E");
        Case("(120){#0.625}1,2,3,4,5,E", "(120){#0.625}1,2,3,4,\n5,E");
        const string invalid = "(120){4}1,2,3,4,Z,E";
        check(SimaiFormatter.ByMeasure(invalid) == invalid, "不重排语法错误的草稿");
        var buffer = new SimaiBuffer("(120){4}1,2,3,4,5,6,E");
        buffer.Move(buffer.Text.IndexOf("5,6", StringComparison.Ordinal));
        buffer.Move(buffer.Caret + 3, true);
        check(buffer.FormatMeasures() && buffer.Selection == "5,6" && buffer.Row == 1 && !buffer.FormatMeasures(),
            "格式化不丢失光标及选择方向");
        string src = "&title=Test\r\n&custom=x,y\r\n&inote_5=(120){4}1,2,3,4,5,E\r\n&inote_6=(105){4}8,,,,7,E\r\n";
        string expected = src.Replace("4,5,E", "4,\r\n5,E").Replace("8,,,,7,E", "8,,,,\r\n7,E");
        var draft = new Document(src);
        check(draft.ExportText() == expected && draft.Text == src && !draft.Dirty, "保留多难度和文件换行");
        var generated = ProjectTemplate.Create("Test", "", [new(0, 500, 4), new(5500, 480, 4)]);
        check(new Document(generated).ExportText() == generated, "生成项目默认排版");
        var temp = Directory.CreateTempSubdirectory("MaiEditor-Map-");
        try
        {
            var root = Path.Combine(temp.FullName, "Map");
            var first = ProjectFolder.Create(root, draft);
            var second = ProjectFolder.Create(root, draft);
            check(first.Path == Path.Combine(root, "Test", "maidata.txt") && second.Path == Path.Combine(root, "Test (2)", "maidata.txt")
                && File.ReadAllText(first.Path) == expected && first.Text == expected && !first.Dirty, "新建同名项目独立存于 Map");
            string package = Path.Combine(temp.FullName, "map.maiz");
            new ChartPackage(src, 5, 0).Write(package);
            var imported = ChartPackage.Import(package, root, ChartPackage.Inspect(package).Digest, false);
            check(imported.File == Path.Combine(root, "Test (3)", "maidata.txt") && File.ReadAllText(imported.File) == expected,
                "导入同名曲包不覆盖旧项目");
            foreach (string name in new[] { "../", "..\\a/b:c", "CON", "nUL.txt", "COM1", "　", ".new-x", new string('a', 63) + "🎵" })
            {
                string safe = ProjectFolder.Name(name);
                check(safe.Length > 0 && !char.IsHighSurrogate(safe[^1]) && !safe.StartsWith('.') && !safe.Contains(':') &&
                    Path.GetDirectoryName(Path.GetFullPath(ProjectFolder.Next(root, name))) == root, "标题不能逃出项目目录 " + name);
            }
            var path = Path.Combine(temp.FullName, "maidata.txt");
            draft.Save(path);
            check(draft.Text == expected && File.ReadAllText(path) == expected, "保存使用相同排版");
            draft.Undo();
            check(draft.Text == src && draft.Dirty, "一次撤销恢复原始格式");
        }
        finally { temp.Delete(true); }
    }
}
