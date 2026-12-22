using System.Globalization;

namespace MaiEditor;

public partial class Studio
{
    void UpdatePattern(AlphaPattern pattern,RepeatPattern next,bool split = false)
    {
        var current = doc.Reference!;
        string raw = next.Apply(current.Difficulty,pattern,split);
        var result = AlphaCompiler.Expand(raw,ProjectFirst,current.Difficulty,doc.Project!.Presets);
        if (previewGesture) { appearancePreview = result.Chart; return; }
        if (split) EquivalenceVerifier.Compare(current.Chart,result.Chart).Require();
        bool keep = focus != null;
        double time = focus?.Time ?? Time;
        doc.ApplyProjectSource(result);
        ReloadChart(result.Chart);
        repeatOffset = split ? -1 : pattern.Source;
        if (keep && !split)
        {
            var candidate = chart.Notes.Where(n => result.Map.ToSource(n.Position)?.Source.Start == pattern.Source)
                .MinBy(n => Math.Abs(n.Time-time));
            if (candidate != null) selected.Add(candidate);
        }
        Msg(split ? "已解组为独立物件" : $"图案已更新    ·    {next.Count} 步    ·    {next.Step}");
    }

    void PatternStep(AlphaPattern pattern,int x,int y)
    {
        var repeat = RepeatPattern.Read(pattern.Raw);
        QuickScrub("spacing","拍距  "+repeat.Units+" /",repeat.Division.ToString(CultureInfo.InvariantCulture),x,y,.25,1,192,
            value =>
            {
                if (!double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out var div) ||
                    !double.IsFinite(div) || div < 1 || div > 192) throw new FormatException("分拍请填写 1 至 192");
                UpdatePattern(pattern,repeat.Retime((int)Math.Round(div),repeat.Units));
            });
    }
    void PatternControls(AlphaPattern pattern)
    {
        var repeat = RepeatPattern.Read(pattern.Raw);
        Label("重复图案    ·    " + repeat.Count + " 步",18,543,17,cyan,true);
        Label(repeat.Body,18,585,16,muted,max:318);
        PatternStep(pattern,18,612);
        Btn("编辑图案",184,612,158,() => EditPattern(pattern),false,32,cyan,15);
        Label("横拖拍距整体调速，解组后可单独编辑。",18,674,14,muted);
        Btn("解组为独立物件",18,710,324,() => UpdatePattern(pattern,repeat,true),false,39,gold,15);
    }

    void EditPattern(AlphaPattern pattern)
    {
        var repeat = RepeatPattern.Read(pattern.Raw);
        var d = Popup("编辑重复图案",668,456);
        d.Caption("重复次数",30,119,17,bright);
        d.Caption("拍距",30,182,17,bright);
        d.Caption(repeat.Rings.Length == 0 ? "每步旋转" : "触区顺序",30,245,17,bright);
        d.Caption("拍距写作分拍数与格数，如 16:1。负数旋转表示逆时针。",30,307,16);
        DialogField count = null!,step = null!,mode = null!;
        d.InitialFocus = count = d.Field(repeat.Count.ToString(),168,97,465,() => d.Focus(step));
        step = d.Field(repeat.Step,168,160,465,() => d.Focus(mode));
        mode = d.Field(repeat.Rings.Length == 0 ? repeat.Rotation.ToString() : repeat.Rings,168,223,465,Apply);
        d.Button("解组",30,392,140,44,() => { UpdatePattern(pattern,repeat,true); d.Close(); });
        d.Actions("应用",Apply);
        void Apply()
        {
            string[] grid = step.Text.Split(':');
            if (!int.TryParse(count.Text,out var times) || times is < 1 or > 16384 || grid.Length != 2 ||
                !int.TryParse(grid[0],out int div) || !int.TryParse(grid[1],out int units))
                throw new FormatException("请检查次数及拍距");
            var next = repeat.Retime(div,units) with { Count=times };
            if (repeat.Rings.Length > 0)
            {
                string rings = mode.Text.Trim().ToUpperInvariant();
                if (rings.Length is < 1 or > 64 || rings.Any(c => c is < 'A' or > 'E'))
                    throw new FormatException("触区顺序只接受 A 至 E");
                next = next with { Rings=rings };
            }
            else if (int.TryParse(mode.Text,out var rotate)) next = next with { Rotation=rotate };
            else throw new FormatException("每步旋转请填写整数");
            UpdatePattern(pattern,next);
            d.Close();
        }
    }
}
