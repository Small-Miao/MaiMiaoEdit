using System.Globalization;

namespace MaiEditor;

// 只在构造界面文案时调用。文件名、聊天正文、用户输入和 Alpha 语法键均保留原文。
public static class Ui
{
    static readonly Lazy<Dictionary<string, (string En, string Ja)>> entries = new(Read);
    static int language;
    public static int Language
    {
        get => Volatile.Read(ref language);
        set
        {
            int selected = Math.Clamp(value, 0, 2);
            MajdataCore.ParserMessageLocale.PreferChinese = selected == 0;
            Volatile.Write(ref language, selected);
        }
    }

    public static string Catalog()
    {
        using var input = typeof(Ui).Assembly.GetManifestResourceStream("MaiEditor.Locale.tsv")
            ?? throw new InvalidDataException("Missing embedded locale catalog");
        using var reader = new StreamReader(input);
        return reader.ReadToEnd();
    }

    static Dictionary<string, (string En, string Ja)> Read()
    {
        var table = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
        using var reader = new StringReader(Catalog());
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            if (line.Split('\t') is not [string key, string en, string ja] || en.Length == 0 || ja.Length == 0)
                throw new InvalidDataException("Invalid locale entry " + line);
            table.Add(key.Replace("\\n", "\n"), (en.Replace("\\n", "\n"), ja.Replace("\\n", "\n")));
        }
        return table;
    }

    public static string Tr(string source)
    {
        int language = Language;
        if (language == 0 || source.Length == 0) return source;
        if (entries.Value.TryGetValue(source, out var exact)) return language == 1 ? exact.En : exact.Ja;
        var key = source.Trim();
        if (key.Length == source.Length || !entries.Value.TryGetValue(key, out var entry)) return source;
        int left = source.Length - source.TrimStart().Length;
        return string.Concat(source.AsSpan(0, left), language == 1 ? entry.En : entry.Ja, source.AsSpan(left + key.Length));
    }

    public static string F(FormattableString source) =>
        string.Format(CultureInfo.CurrentCulture, Tr(source.Format), source.GetArguments());
}
