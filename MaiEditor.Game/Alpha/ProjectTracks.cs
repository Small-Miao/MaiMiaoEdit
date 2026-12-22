using MajdataCore;

namespace MaiEditor;

public partial class Studio
{
    int designCategories = 31;
    string? designLayer;
    bool expandedLanes, splitCaptions = true, automationOpen;
    AlphaClip[] designClips = [];
    AlphaClip? selectedClip;

    void ResetProjectDesign()
    {
        laneBuild=null;
        selectedLane=null;
        rangeStart=rangeEnd=null;
        easeChosen=null;
        chosenTarget=0;
        designCategories = 31;
        designOffset = 0;
        designLayer = null;
        expandedLanes = automationOpen = designReady = false;
        splitCaptions = true;
        designClips = [];
        selectedClip = null;
    }

    static int TrackFamily(AlphaToken token) => token.Name == "TEXT" ? 1 : token.Command?.category switch
    {
        AlphaCommandCategory.Media => 0, AlphaCommandCategory.Filter => 2, AlphaCommandCategory.Display => 3, _ => 4
    };

    bool DesignVisible(AlphaClip clip)
    {
        if ((designCategories & (1 << TrackFamily(clip.Token))) == 0) return false;
        if (designLayer == null) return true;
        if (designLayer == "*") return clip.Token.Command!.category != AlphaCommandCategory.Note;
        return projectLayers.ElementAtOrDefault(LayerNumber(clip.Token.Stream))?.Id == designLayer;
    }

    void AddLanes(List<DesignRow> rows,string name,string type,IEnumerable<AlphaClip> values)
    {
        var tint = EventTint(type);
        if (!expandedLanes) { rows.Add(new(name,tint,type,[.. values])); return; }
        // 优先使用最早空闲的子行。片段的关闭点和下一起点可以共用同一拍。
        var tracks = new List<List<AlphaClip>>();
        var free = new PriorityQueue<int,(double End,int Index)>();
        foreach (var clip in values)
        {
            int index;
            if (free.TryPeek(out _,out var first) && first.End <= clip.Start) index = free.Dequeue();
            else { index = tracks.Count; tracks.Add([]); }
            tracks[index].Add(clip);
            free.Enqueue(index,(Math.Max(clip.Start+.001,clip.End),index));
        }
        for (int i=0; i<tracks.Count; i++)
            rows.Add(new(tracks.Count > 1 ? name+"  "+(i+1) : name,tint,type,[.. tracks[i]]));
    }

    void UpdateTracks()
    {
        designReady = false;
        designOffset = 0;
        BuildDesignRows();
        if (designSelection.Count > 0)
        {
            var shown = designRowsCache.SelectMany(row => row.Clips).Select(c => c.Token.Position).ToHashSet();
            SetDesignSelection(designSelection.Where(t => shown.Contains(t.Position)));
        }
    }

    void TrackLayers()
    {
        void Select(string? id) { designLayer=id; selectedLane=null; laneBuild=null; UpdateTracks(); }
        List<Option> rows = [new("全部图层",() => Select(null)),new("仅全局演出",() => Select("*"))];
        foreach (var layer in projectLayers)
            rows.Add(new(layer.Name,() => Select(layer.Id),layer.Group));
        ShowPopup("演出图层",rows,mouse);
    }

    void ResetActiveFilters()
    {
        if (Playing) Toggle();
        double at = Snap(Time);
        var active = new Dictionary<(int Stream,string Name),AlphaToken>();
        foreach (var clip in designClips)
        {
            var token = clip.Token;
            if (token.Time > at+.001) break;
            if (token.Command?.category != AlphaCommandCategory.Filter) continue;
            var key = (token.Stream,token.Name);
            if (AlphaClip.State(token) == true || clip.End > at+.001) active[key] = token;
            if (AlphaClip.State(token) == false || token.Raw.Contains("Default",StringComparison.OrdinalIgnoreCase))
                active.Remove(key);
        }
        if (active.Count == 0) { Msg("当前拍没有活跃滤镜"); return; }
        if (active.Values.Any(t => LayerLocked(t.Stream))) throw new FormatException("请先解锁对应的滤镜图层");
        var text = body;
        var map = chart;
        foreach (var group in active.Values.GroupBy(t => t.Stream).OrderByDescending(g => g.Key))
        {
            string commands = string.Concat(group.Select(t => AlphaModes.Switch(t.Raw,"False")));
            text = AlphaEditing.Write(text,map,at,group.Key,commands);
            map = new Codec().Parse(text,(double)doc.FirstMilliseconds(doc.Level));
        }
        CommitDesign(text,[]);
        Msg("已复位 "+active.Count+" 个滤镜");
    }

    // 按钮统一走画布命中，兼容两端不同的原生侧栏实现。
    void TrackButton(string text,float x,float y,float width,Action click,bool on=false,string tint=cyan)
    {
        bool hot = Over(x,y,width,29);
        Box(x,y,width,29,on ? tint : hot ? EditorTheme.Elevated : EditorTheme.Input,on ? .95f : 1,5);
        Label(text,x+width/2,y+14.5f,14,on ? ink : hot ? tint : bright,true,true,width-6);
        Hit(x,y,width,29,click);
    }

    void ProjectDesignTools()
    {
        DrawSpatial();
        float x=DiscLeft+8, y=NoteTracks.Bottom+6;
        float scale=Math.Min(1,(DiscWidth-12)/826f);
        void Tool(string label,int width,Action click,bool on=false,string tint=cyan)
        {
            TrackButton(label,x,y,width*scale-4,click,on,tint);
            x += width*scale;
        }
        string name = designLayer switch
        {
            null => "全部图层", "*" => "仅全局", _ => projectLayers.FirstOrDefault(l => l.Id==designLayer)?.Name ?? "全部图层"
        };
        Tool(name+"  ▾",108,TrackLayers,designLayer!=null);
        string[] captions = ["媒体","字幕","镜头滤镜","显示判定","外观规则"];
        for (int i=0;i<captions.Length;i++)
        {
            int flag = 1 << i;
            Tool(captions[i],i<2?53:77,() => { designCategories ^= flag; UpdateTracks(); },
                (designCategories & flag) != 0, muted);
        }
        Tool(expandedLanes ? "合并子行" : "展开重叠",80,() => { expandedLanes=!expandedLanes; UpdateTracks(); },expandedLanes);
        Tool(splitCaptions ? "字幕分行" : "合并字幕",80,() => { splitCaptions=!splitCaptions; UpdateTracks(); },splitCaptions);
        Tool("复位滤镜",80,ResetActiveFilters,false,gold);
        Tool("自动化",59,ToggleAutomation,automationOpen);
        Tool("＋ 演出宏",82,() => MacroLibrary(Snap(Time)),false,cyan);
        DrawChannelTools();
        DrawEasingPicker();
    }

    (float Left,float Right) FadeHandles(ClipHit h)
    {
        float mid = (h.Left+h.Right)/2;
        return (Math.Clamp(Tx(h.Clip.Start+h.Clip.FadeIn),h.Left+12,mid-4),
                Math.Clamp(Tx(h.Clip.End-h.Clip.FadeOut),mid+4,h.Right-12));
    }

    void DrawSpan(ClipHit h,string tint,bool active)
    {
        if (h.Right-h.Left < 38) return;
        var (left,right) = FadeHandles(h);
        void Ramp(float edge,float top)
        {
            Line(new(edge,h.Y+8),new(top,h.Y-8),1.7f,tint,.86f);
            for (int i=0;i<6;i++) Box(top-5+i,h.Y-10+i,11-i*2,1,tint,active?1:.74f);
        }
        if (h.Clip.CanFadeIn && Tx(h.Clip.Start) >= trackGutter) Ramp(h.Left+2,left);
        if (h.Clip.CanFadeOut && h.EndsHere) Ramp(h.Right-2,right);
    }

    ClipHandle SpanPart(ClipHit h,Vector2 point)
    {
        float distance = h.Right-h.Left;
        if (h.EndsHere && point.X >= h.Right-Math.Min(h.Clip.Paired?7:11,distance*.45f)) return ClipHandle.Tail;
        if (!h.Clip.Paired) return ClipHandle.Body;
        bool head = Tx(h.Clip.Start)>=trackGutter;
        if (head && point.X < h.Left+Math.Min(7,distance*.3f)) return ClipHandle.Head;
        if (distance >= 38 && point.Y <= h.Y+2)
        {
            var (left,right) = FadeHandles(h);
            if (head && h.Clip.CanFadeIn && Math.Abs(point.X-left)<=6) return ClipHandle.FadeIn;
            if (h.EndsHere && h.Clip.CanFadeOut && Math.Abs(point.X-right)<=6) return ClipHandle.FadeOut;
        }
        return ClipHandle.Body;
    }
}
