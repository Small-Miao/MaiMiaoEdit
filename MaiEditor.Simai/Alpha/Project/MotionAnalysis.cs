namespace MaiEditor;

public sealed record VisualCue(double Start,double Hit,double End,Note[] Objects,string Signature)
{
    public int Copies { get; internal set; }
}

public static class MotionAnalysis
{
    public static VisualCue[] Read(Chart map,double speed,double touch,CancellationToken cancel = default)
    {
        if (map.Alpha==null) return [];
        var playback = new AlphaPlayback(map,(float)speed,(float)touch);
        var cues = new List<VisualCue>();
        foreach (var batch in map.Notes.Where(n=>n.VisualOnly).GroupBy(n=>(n.Time,n.Kind)))
        {
            cancel.ThrowIfCancellationRequested();
            var notes = batch.ToArray();
            double start = notes.Min(n=>n.Noise ? n.Time : playback.Appearance(n));
            if (!double.IsFinite(start)) start = batch.Key.Time;
            cues.Add(new(Math.Min(start,batch.Key.Time),batch.Key.Time,notes.Max(n=>n.End),notes,
                string.Join('/',notes.Select(n=>n.Raw).Order(StringComparer.Ordinal))));
        }
        foreach (var group in cues.GroupBy(c=>c.Signature))
        {
            int count = group.Count();
            foreach (var cue in group) cue.Copies = count;
        }
        return cues.OrderBy(c=>c.Hit).ToArray();
    }

    // 复制视觉物件及各自流的局部状态。判定物件、全局滤镜和其他拍的物件不随选区迁移。
    public static MotionSource Extract(Chart chart,VisualCue cue,ProjectClock clock,string name)
    {
        var keys = new List<MotionKey>();
        int lane = 0;
        var channels = chart.Alpha!.Tokens.Where(t=>t.Command!=null && !ScoreNotation.Global(t)).ToLookup(t=>t.Stream);
        foreach (var group in cue.Objects.GroupBy(n=>n.Stream))
        {
            var states = channels[group.Key].Where(t=>t.Time<=cue.End).OrderBy(t=>t.Time).ThenBy(t=>t.Position).ToArray();
            double origin = Math.Max(clock.First,cue.Start);
            var prior = states.Where(t=>t.Time<origin).GroupBy(t=>t.Name).Select(g=>g.Last()).OrderBy(t=>t.Position);
            var active = states.Where(t=>t.Time>=origin);
            double Relative(double ms) => clock.Beat(ms)-clock.Beat(cue.Hit);
            foreach (var token in prior.Concat(active))
            {
                if (token.Raw.Contains('\n')) throw new FormatException("暂不能提取跨行指令");
                keys.Add(new(lane,Relative(Math.Max(origin,token.Time)),token.Raw));
            }
            if (!group.All(n=>n.Noise)) keys.Add(new(lane,0,"<FAKE*True>"));
            keys.Add(new(lane,0,string.Join('/',group.Select(n=>n.Raw))));
            lane++;
        }
        return new(name,[..keys]);
    }
}
