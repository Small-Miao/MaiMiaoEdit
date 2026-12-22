namespace MaiEditor;

public partial class Studio
{
    (double From,double To,float Y,string Label)? patternGhost;
    double ProjectFirst => (double)doc.FirstMilliseconds(doc.Level);

    void InProject(Action run)
    {
        if (InRoom) throw new FormatException("请离开房间后再编辑 Alpha+");
        if (doc.IsProject) { run(); return; }
        Confirm("启用 Alpha+","此功能会在保存时为当前难度创建 maidata.mme，保留标准谱。","启用并继续",
            () => { Upgrade(); run(); },accent:cyan);
    }

    void ApplyPlus(string source)
    {
        if (Playing) Toggle();
        doc.ApplyProjectSource(source);
        ReloadChart(doc.Reference!.Chart);
        ClearEffects();
    }

    void SaveEffectPreset()
    {
        if (designSelection.Count == 0) { Msg("请先选取演出事件"); return; }
        var clock = new ProjectClock(chart,ProjectFirst);
        var selectedEvents = WithMediaEnds(designSelection).OrderBy(e => e.Time).ThenBy(e => e.Position).ToArray();
        double start = clock.Beat(selectedEvents[0].Time);
        var values = selectedEvents.Select(t => new PresetEvent(clock.Beat(t.Time)-start,t.Raw,
            doc.IsProject ? projectLayers[LayerNumber(t.Stream)].Id : "main")).ToArray();
        InProject(() => Input("保存到工程与本机演出宏库","演出宏 "+(doc.Project!.Presets.Length+1),value =>
        {
            string name = ProjectEditing.Name(value);
            var preset = new EffectPreset("fx_"+Guid.NewGuid().ToString("N"),name,values);
            var local = EffectLibrary.Load(cfg.EffectLibraryJson);
            string json = EffectLibrary.Store([.. local,preset]);
            if (json.Length > 2_000_000) throw new FormatException("本机演出宏库超过容量");
            doc.SetPresets([.. doc.Project!.Presets,preset]);
            cfg.EffectLibraryJson = json;
            saveAt = Clock.CurrentTime + 100;
            Msg("已保存 "+name+" · "+values.Length+" 个事件");
        }));
    }

    void MacroLibrary(double time)
    {
        if (Playing) Toggle();
        var saved = doc.Project?.Presets ?? [];
        var local = EffectLibrary.Load(cfg.EffectLibraryJson);
        List<Option> choices = [];
        void Add(EffectPreset preset,string type)
        {
            choices.Add(new(preset.Name,() => InProject(() =>
            {
                if (preset.Events.Any(e => projectLayers.Any(l => l.Locked && l.Id ==
                        (type == "本机" || e.LayerId.Length==0 ? "main" : e.LayerId))))
                    throw new FormatException("请先解锁宏所在图层");
                if (type == "本机")
                {
                    var copy = preset with { Events=preset.Events.Select(e => e with {LayerId="main"}).ToArray() };
                    doc.SetPresets([.. doc.Project!.Presets,copy]);
                }
                double beat = Math.Max(0,new ProjectClock(chart,ProjectFirst).Beat(time));
                ApplyPlus(ProjectEditing.Append(doc.Reference!.Difficulty.Source,EffectLibrary.Call(preset.Id,beat)));
                designOffset=0;
                Msg("已放置 "+preset.Name+"，在宏轨拖动或右键解组");
            }),type+" · "+preset.Events.Length));
        }
        foreach (var p in EffectLibrary.BuiltIn) Add(p,"内置");
        foreach (var p in saved) Add(p,"工程");
        foreach (var p in local.Where(p => saved.All(x => x.Id != p.Id))) Add(p,"本机");
        if (designSelection.Count > 0) choices.Add(new("将选区保存为宏…",SaveEffectPreset));
        ShowPopup("演出宏",choices,mouse);
    }

    void ReadPatternTracks(List<DesignRow> rows)
    {
        if (doc.ProjectLevel is not { Patterns.Length: >0 } || chart.Errors.Count != 0) return;
        var build = doc.Reference!;
        var patterns = build.Difficulty.Patterns.Where(p => p.Raw.StartsWith("@preset")).ToArray();
        if (patterns.Length == 0) return;
        var byCall = designClips.Where(DesignVisible).ToLookup(t => build.Map.ToSource(t.Token.Position)?.Source.Start);
        var clock = new ProjectClock(chart,ProjectFirst);
        var names = doc.Project!.Presets.Concat(EffectLibrary.BuiltIn).DistinctBy(p => p.Id).ToDictionary(p => p.Id,p => p.Name);
        List<AlphaClip> grouped = [];
        foreach (var pattern in patterns)
        {
            var members = byCall[pattern.Source];
            if (!members.Any()) continue;
            double end = Math.Max(clock.Time(pattern.Beat+.25),members.Max(c => c.End+(c.Paired ? c.FadeOut : 0)));
            grouped.Add(new(pattern,names.GetValueOrDefault(pattern.Name,pattern.Name),members.First().Token,end));
        }
        if (grouped.Count>0) rows.Add(new("演出宏",gold,"@preset",[.. grouped.OrderBy(c=>c.Start)]));
    }

    void PatternMenu(AlphaPattern pattern)
    {
        var build = doc.Reference!;
        EffectLibrary.CheckEditable(build,pattern);
        ShowPopup("组合演出宏",[
            new("解组为独立事件",() => ApplyPlus(EffectLibrary.Ungroup(build,pattern,ProjectFirst))),
            new("整体缩放",() => NumberDialog("时长倍率",EffectLibrary.Scale(pattern),
                v => ApplyPlus(EffectLibrary.Retime(build.Difficulty,pattern,pattern.Beat,v)))),
            new("移至播放头",() => ApplyPlus(EffectLibrary.Retime(build.Difficulty,pattern,
                Math.Max(0,new ProjectClock(chart,ProjectFirst).Beat(Snap(Time))),EffectLibrary.Scale(pattern)))),
            new("移除宏片段",() => ApplyPlus(build.Difficulty.Source.Remove(pattern.Source,pattern.Length)))
        ],mouse);
    }

    bool BeginPattern(ClipHit hit,AlphaPattern pattern,Vector2 origin)
    {
        EffectLibrary.CheckEditable(doc.Reference!,pattern);
        bool stretch = hit.EndsHere && origin.X >= hit.Right-10;
        double scale = EffectLibrary.Scale(pattern), nextScale=scale, beat=pattern.Beat;
        var clock = new ProjectClock(chart,ProjectFirst);
        var d = doc.Reference!.Difficulty;
        double length = Math.Max(.001,clock.Beat(hit.Clip.End)-pattern.Beat);
        ProjectCapture((pos,_,free) =>
        {
            if ((pos-origin).Length<3 && patternGhost==null) return;
            double t = (stretch ? hit.Clip.End : hit.Clip.Start)+(pos.X-origin.X)*zoom/trackWidth;
            double at = Math.Max(0,clock.Beat(free ? t : Snap(t)));
            if (stretch) nextScale = Math.Clamp(scale*(at-beat)/length,.01,100);
            else beat = at;
            patternGhost = (clock.Time(beat),clock.Time(beat+length*nextScale/scale),hit.Y,
                stretch ? Number(Math.Round(nextScale,3))+" ×" : Number(Math.Round(beat,3))+" b");
        },() =>
        {
            if (patternGhost == null) { PatternMenu(pattern); return; }
            patternGhost=null;
            ApplyPlus(EffectLibrary.Retime(d,pattern,beat,nextScale));
        },() => patternGhost=null);
        return true;
    }
}
