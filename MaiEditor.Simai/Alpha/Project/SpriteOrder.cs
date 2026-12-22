namespace MaiEditor;

public static partial class EquivalenceVerifier
{
    // 圆盘按时间和原文位置倒序叠画。帧动画常把若干张图挂在同一拍，依次打开实时透明度。
    // 只有证明两个显示区间不相交时才能忽略顺序。含渐变、长尾或复杂轨迹时保守视为可见。
    static AlphaComparison CheckLayers(Chart source,AlphaPlayback original,Chart output,AlphaPlayback compiled,Note[] targets,AlphaComparison result)
    {
        int beats=0, simultaneous=0, disjoint=0;
        var opacity = source.Alpha!.Tokens.Where(t => t.Name=="ALPHAV").ToLookup(t=>t.Stream);
        var rendered = output.Alpha!.Tokens.Where(t => t.Name=="ALPHAV").ToLookup(t=>t.Stream);
        List<(double From,double To)> Intervals(Note n, AlphaPlayback playback, ILookup<int,AlphaToken> valuesByStream)
        {
            double begin=playback.Appearance(n);
            if (!double.IsFinite(begin) || n.Slides.Count>0 || n.Carrier) return [(double.NegativeInfinity,double.PositiveInfinity)];
            begin = Math.Min(begin,n.Time);
            var values = valuesByStream[n.Stream];
            if (values.Any(t=>t.Raw.Contains('('))) return [(begin,n.End)];
            List<(double,double)> parts=[];
            foreach (var end in values.Select(t=>t.Time).Where(t=>t>begin && t<n.End).Order().Append(n.End))
            {
                if (playback.Style(n,(begin+end)/2).Opacity>0) parts.Add((begin,end));
                begin=end;
            }
            if (playback.Style(n,n.End).Opacity>0) parts.Add((n.End,n.End+.00001));
            return parts;
        }

        bool Together(List<(double From,double To)> left,List<(double From,double To)> right)
        {
            for (int x=0,y=0;x<left.Count && y<right.Count;)
            {
                var a=left[x];
                var b=right[y];
                if (Math.Min(a.To,b.To)-Math.Max(a.From,b.From)>.000001) return true;
                if (a.To<=b.To) x++; else y++;
            }
            return false;
        }
        bool Reversed(int i,int j) => targets[i].Time>targets[j].Time ||
            targets[i].Time==targets[j].Time && targets[i].Position>targets[j].Position;
        AlphaComparison Reject(int index) => result with { Equal=false,Source=source.Notes[index].Position,
            Reason=$"同拍可见贴图的遮挡顺序发生变化 · {source.Notes[index].Time:F3} ms" };
        for (int start=0;start<targets.Length;)
        {
            int end=start+1;
            while (end<targets.Length && source.Notes[end].Time-source.Notes[start].Time<.001) end++;
            if (end-start>1)
            {
                int[] group=Enumerable.Range(start,end-start).Where(i=>!source.Notes[i].Noise && !source.Notes[i].Hidden).ToArray();
                var pictures=group.Where(i=>AlphaDecompiler.Texture(source.Notes[i].Raw)!=null).ToHashSet();
                if (pictures.Count>=2) beats++;
                if (pictures.Count>0 && group.Length>1)
                {
                    // 防止病谱构造平方级数量的相交测试。
                    if (group.Length>256)
                    {
                        for (int k=1;k<group.Length;k++) if (Reversed(group[k-1],group[k])) return Reject(group[k]);
                    }
                    else
                    {
                        var windows=group.ToDictionary(i=>i,i=>Intervals(source.Notes[i],original,opacity));
                        Dictionary<int,List<(double From,double To)>> seen=[];
                        List<(double From,double To)> Drawn(int i) => seen.TryGetValue(i,out var list)
                            ? list : seen[i]=Intervals(targets[i],compiled,rendered);
                        for (int a=0;a<group.Length;a++)
                        for (int b=a+1;b<group.Length;b++)
                        {
                            int i=group[a],j=group[b];
                            if (!pictures.Contains(i) && !pictures.Contains(j)) continue;
                            bool reversed=Reversed(i,j);
                            if (Together(windows[i],windows[j]))
                            {
                                simultaneous++;
                                if (reversed) return Reject(i);
                            }
                            else if (reversed)
                            {
                                if (Together(Drawn(i),Drawn(j))) return Reject(i);
                                disjoint++;
                            }
                        }
                    }
                }
            }
            start=end;
        }
        return result with {StackedBeats=beats,ConcurrentImages=simultaneous,InvisibleReorders=disjoint};
    }
}
