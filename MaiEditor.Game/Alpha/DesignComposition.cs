namespace MaiEditor;

public partial class Studio
{
    bool composition, independent, collapsedShelf, collapsedInspector;
    bool MotionMode => !full && page == 3 && composition && alphaDesk == null && !InRoom;
    readonly MotionSource[] stock = MotionSource.Library;
    int firstRow, sourcePage, selectedMotion = -1, selectedKey;
    VisualCue? selectedCue;
    Document? motionOwner;
    int ownerLevel;
    Chart? motionMap;
    VisualCue[] cues = [];
    readonly PreviewQueue<VisualCue[]> analysis = new();
    (float Speed,float Touch) motionSpeeds;
    ProjectClock? motionClock;
    double MotionFirst => (double)doc.FirstMilliseconds(doc.Level);
    ProjectClock BeatClock => motionClock ??= new(chart,MotionFirst);
    sealed record Carry(MotionSource Source,int Index,Vector2 Origin,double Offset,string Text,int Key=-1);
    Carry? carry;

    void MotionButton(string title,float x,float y,float w,Action click,bool active=false)
    {
        bool hover = Over(x,y,w,32);
        Box(x,y,w,32,active?cyan:hover?EditorTheme.Elevated:EditorTheme.Input,1,5);
        Label(title,x+w/2,y+16,14,active?ink:hover?cyan:bright,true,true,w-8);
        Hit(x,y,w,32,click);
    }

    void ToggleComposition()
    {
        RequireOffline();
        composition=!composition;
        ClearEffects();
        carry=null;
        if (!composition) return;
        if (!doc.IsProject) ImportMotion();
    }

    void UpdateCues()
    {
        var speeds=(cfg.Speed,cfg.TouchSpeed);
        if (motionOwner!=doc || ownerLevel!=doc.Level)
        {
            motionOwner=doc;
            ownerLevel=doc.Level;
            selectedMotion=-1;
            firstRow=sourcePage=0;
            motionStart=0;
            frozenRows.Clear();
            insideSource=false;
        }
        if (motionMap!=(originalMap??chart) || motionSpeeds!=speeds)
        {
            motionClock=null;
            motionMap=originalMap??chart;
            motionSpeeds=speeds;
            selectedCue=null;
            cues=[];
            var snapshot=motionMap;
            analysis.Request(()=>MotionAnalysis.Read(snapshot,speeds.Speed,speeds.TouchSpeed));
        }
        analysis.Poll(result=>cues=result,e=>Msg(e.Message));
    }

    (double Beat,int Row) Drop(Carry c)
    {
        var position=Snap(MotionTime(Math.Clamp(mouse.X,trackGutter,timelineW)));
        double beat=BeatClock.Beat(position)-c.Offset;
        return (Math.Max(0,beat),firstRow+Math.Clamp((int)((mouse.Y-MotionTracks)/MotionRow),0,2));
    }

    void CompositionTimeline()
    {
        designHits.Clear();
        designOutlines.Clear();
        float Y(int row)=>MotionTracks+row*MotionRow+MotionRow/2f;
        void Draw(MotionSource src,MotionInstance use,int index)
        {
            if(use.Row<firstRow || use.Row>=firstRow+3)return;
            double anchor=use.Beat;
            double start=anchor+src.Keys.Min(k=>k.Beat)/use.Rate, end=anchor+src.Keys.Max(k=>k.Beat)/use.Rate;
            float x=MotionX(BeatClock.Time(anchor)), l=Math.Max(trackGutter,MotionX(BeatClock.Time(start)));
            float r=Math.Min(timelineW,Math.Max(MotionX(BeatClock.Time(Math.Max(end,use.TailBeat))),MotionX(BeatClock.Time(start))+36));
            if (r<=l) return;
            float y=Y(use.Row-firstRow),w=r-l;
            string tint=use.Muted?muted:(use.Row%3) switch {0=>cyan,1=>"C3ACFF",_=>gold};
            Box(l,y-11,w,22,tint,index<0?.55f:selectedMotion==index?.83f:.37f,4);
            if (x>=trackGutter && x<timelineW) Box(x-1,y-12,2,24,bright,.9f);
            if(w>44) Label(use.Name,l+6,y,13,selectedMotion==index?ink:bright,true,false,w-10);
            if(index<0)return;
            Hit(l,y-12,w,24,()=>
            {
                selectedMotion=index; selectedCue=null; selectedKey=0;
                if(editorJob==null && !frozenRows.Contains(use.Row)) carry=new(src,index,mouse,BeatClock.Beat(Snap(MotionTime(mouse.X)))-anchor,doc.Text);
            });
        }
        foreach(var cue in cues)
        {
            bool zone=cue.Objects[0].Noise;
            float l=Math.Max(trackGutter,MotionX(cue.Start)), r=Math.Min(timelineW,Math.Max(MotionX(cue.End),MotionX(cue.Start)+6));
            if(r<=l)continue;
            float y=Y(zone?4:3);
            Box(l,y-9,r-l,18,zone?"BEA4FF":cyan,cue==selectedCue?.92f:.34f,3);
            float x=MotionX(cue.Hit);
            if(x>=trackGutter && x<timelineW) Box(x-1,y-10,2,20,bright,.8f);
            if(r-l>48)Label(cue.Objects[0].Kind+" ×"+cue.Objects.Length,l+4,y,12,bright,true,false,r-l-6);
            Hit(l,y-10,r-l,20,()=>{selectedCue=cue;selectedMotion=-1;});
        }
        if(doc.ProjectLevel is not {} active || selectedMotion<0 || selectedMotion>=active.Instances.Length)
        {
            foreach (var n in chart.Notes)
            {
                if(!n.PlayableHead)continue;
                float x=MotionX(n.Time);
                if(x>=trackGutter && x<timelineW) Box(x-1,Y(5)-7,3,14,gold,.9f);
            }
        }
        if(doc.ProjectLevel is not {} level)return;
        var sources=level.Motions.ToDictionary(m=>m.Name);
        for(int i=0;i<level.Instances.Length;i++)
        {
            var use=level.Instances[i];
            if(sources.TryGetValue(use.Name,out var src))Draw(src,use,i);
        }
        if(selectedMotion>=0 && selectedMotion<level.Instances.Length)
        {
            var current=level.Instances[selectedMotion];
            MotionKeys(sources[current.Name],current,Y(5));
        }
        if(carry is {Key:<0} c && mouse.Y<MotionBottom)
        {
            var at=Drop(c);
            var ghost=c.Index<0?new MotionInstance(c.Source.Name,at.Beat):level.Instances[c.Index];
            ghost=ghost with {TailBeat=ghost.TailBeat+at.Beat-ghost.Beat};
            Draw(c.Source,ghost with {Beat=at.Beat,Row=at.Row},-1);
        }
    }

    void DropMotion()
    {
        var c=carry;
        carry=null;
        ClearMotionPreview();
        if(c==null || !MotionMode || c.Text!=doc.Text || doc.ProjectLevel is not {} d ||
            editorJob!=null || (mouse-c.Origin).Length<4 || mouse.Y<MotionTracks ||
            mouse.Y>=MotionBottom || mouse.X<trackGutter || mouse.X>timelineW)return;
        var (beat,row)=Drop(c);
        if(c.Key<0 && (insideSource || frozenRows.Contains(row) || mouse.Y>=MotionTracks+3*MotionRow))return;
        if(c.Index<0) InsertMotion(c.Source,beat,row);
        else if(c.Index<d.Instances.Length)
            EditMotion(ShiftSource(d,c,beat,row));
    }

    static string FreeName(AlphaDifficulty level,string prefix)
    {
        var taken=level.Motions.Select(m=>m.Name).ToHashSet();
        for(int i=1;;i++)
            if(!taken.Contains(prefix+"_"+i))return prefix+"_"+i;
    }

    void InsertMotion(MotionSource source,double beat,int row)
    {
        if(doc.ProjectLevel is not {} d)return;
        if(editorJob!=null)return;
        if(frozenRows.Contains(row))throw new InvalidOperationException("此轨已锁定移动");
        insideSource=false;
        string text=d.Source;
        selectedKey=0;
        if (independent) source=source with {Name=FreeName(d,source.Name+"_副本")};
        if(!d.Motions.Any(m=>m.Name==source.Name))text=ProjectEditing.Append(text,source.Definition);
        var use=new MotionInstance(source.Name,beat,row);
        selectedMotion=d.Instances.Length;
        selectedCue=null;
        EditMotion(ProjectEditing.Append(text,use.Command));
    }

    void ChangeMotion(MotionInstance use,string? replacement=null)
    {
        if(doc.ProjectLevel is not {} d)return;
        if (use.Color.Length is not (0 or 6) || !use.Color.All(char.IsAsciiHexDigit))
            throw new FormatException("请输入六位十六进制色值");
        EditMotion(new Patch(use.Start,use.Length,replacement??use.Command).Apply(d.Source));
    }

    void CompositionPanels()
    {
        AdvancedTimeline();
        float top=46,x=W-344;
        int panelHeight=MotionTop-40;
        Box(0,40,W,40,EditorTheme.Heading);
        Label(insideSource?"合成   /   源合成":"合成   /   主合成",DiscLeft+(collapsedShelf?125:18),60,16,bright,true);
        Label("高级模式    ·    "+Stamp(Time),DiscLeft+DiscWidth/2,60,14,"82CCFF",true,true);
        MotionButton("返回事件轨道",W-(collapsedInspector?242:502),44,132,ToggleComposition);
        var d=doc.ProjectLevel;
        if(!collapsedShelf)Box(0,40,240,panelHeight,EditorTheme.Base);
        if(!collapsedInspector)Box(W-360,40,360,panelHeight,EditorTheme.Base);
        MotionButton(collapsedShelf?"展开库":"片段库  ‹",12,top,94,()=>collapsedShelf=!collapsedShelf);
        MotionButton(collapsedInspector?"展开属性":"属性  ›",W-106,top,94,()=>collapsedInspector=!collapsedInspector);
        if(d==null)
        {
            if(editorJob==null)MotionButton("反编译为 Alpha+",12,top+48,209,ImportMotion,true);
            return;
        }
        if(!collapsedShelf)
        {
            MotionButton(independent?"独立副本":"引用模式",115,top,110,()=>independent=!independent,independent);
            float y=top+51;
            var library=d.Motions.Concat(stock).DistinctBy(m=>m.Name).ToArray();
            int limit=Math.Max(2,(panelHeight-142)/62);
            sourcePage=Math.Clamp(sourcePage,0,(library.Length-1)/limit);
            foreach(var m in library.Skip(limit*sourcePage).Take(limit))
            {
                Box(12,y,213,56,Over(12,y,213,56)?EditorTheme.Elevated:EditorTheme.Input,1,5);
                Box(12,y+5,3,46,m.Start>=0?cyan:gold,1,1);
                Label(m.Name,23,y+16,15,bright,true,false,150);
                Label($"{m.Keys.DistinctBy(k=>k.Lane).Count()} 流   ·   {(m.Start>=0?"工程":"内置")}",23,y+39,13,muted);
                Hit(12,y,164,56,()=>{if(editorJob==null)carry=new(m,-1,mouse,0,doc.Text);});
                MotionButton("＋",178,y+12,38,()=>
                {
                    double anchor=BeatClock.Beat(Snap(Time));
                    int row=Enumerable.Range(firstRow,3).MinBy(r=>d.Instances.Count(i=>i.Row==r && Math.Abs(i.Beat-anchor)<.001));
                    InsertMotion(m,anchor,row);
                });
                y+=62;
            }
            MotionButton("上一页",12,y+5,98,()=>sourcePage--);
            MotionButton("下一页",119,y+5,105,()=>sourcePage++);
            Label("拖到底部图层 · ＋ 放到播放头",14,y+61,13,muted);
        }
        if(collapsedInspector)return;
        Label("主合成   /   "+d.Instances.Length+" 个片段",x,top+16,16,bright,true,false,218);
        float y0=top+58;
        if(selectedCue is {} cue)
        {
            Label(cue.Objects[0].Kind+" × "+cue.Objects.Length,x,y0,21,cyan,true);
            Label($"入画 {Stamp(cue.Start)}    落点 {Stamp(cue.Hit)}",x,y0+37,14,bright);
            Label($"相似排列 {cue.Copies} 处   ·   {cue.Objects.DistinctBy(n=>n.Stream).Count()} 条流",x,y0+69,15,muted);
            MotionButton("提取至片段库",x,y0+94,155,()=>
            {
                string id=FreeName(d,"图案_"+cue.Objects.Length+"物件");
                var snapshot=chart;
                var clock=BeatClock;
                var presets=doc.Project?.Presets;
                RunJob("提取片段",job=>
                {
                    var src=MotionAnalysis.Extract(snapshot,cue,clock,id);
                    job.Progress("校验片段");
                    var result=AlphaCompiler.Expand(ProjectEditing.Append(d.Source,src.Definition),clock.First,d,presets);
                    return ()=>{sourcePage=d.Motions.Length/Math.Max(2,(panelHeight-142)/62); InstallMotion(result);};
                });
            },true);
            MotionButton("定位入画",x+165,y0+94,154,()=>Seek(cue.Start));
            void NextCue(int step)
            {
                int i=Array.IndexOf(cues,cue);
                selectedCue=cues[(i+step+cues.Length)%cues.Length];
                Seek(selectedCue.Hit);
            }
            MotionButton("上一组",x,y0+138,155,()=>NextCue(-1));
            MotionButton("下一组",x+165,y0+138,154,()=>NextCue(1));
            if(cue.Copies>1)MotionButton("定位下一处相似排列",x,y0+182,319,()=>
            {
                var group=cues.Where(c=>c.Signature==cue.Signature).ToArray();
                selectedCue=group[(Array.IndexOf(group,cue)+1)%group.Length];
                Seek(selectedCue.Hit);
            });
            return;
        }
        if(selectedMotion<0 || selectedMotion>=d.Instances.Length)
        {
            Label("选取入画条，或拖入片段",x,y0,19,cyan,true);
            Label(analysis.Busy?"正在分析真实入画…":$"{cues.Length} 组视觉物件 · {d.Layers.Length} 个图层",x,y0+38,15,muted);
            Label("主合成中编排片段，源合成中调整各流。",x,y0+72,14,bright);
            Label("拖动时间标尺可预览，按住 Shift 吸附。",x,y0+100,14,muted);
            return;
        }
        var use=d.Instances[selectedMotion];
        var srcDef=d.Motions.First(m=>m.Name==use.Name);
        int count=d.Instances.Count(t=>t.Name==use.Name);
        Label(use.Name,x,y0,19,cyan,true,false,220);
        MotionButton("重命名",x+228,y0-15,92,()=>Input("源合成名称 · 同步全部引用",use.Name,name=>
        {
            name=name.Trim();
            if(name==use.Name)return;
            if(name.Length is 0 or >80 || !name.All(c=>char.IsLetterOrDigit(c) || c=='_') || d.Motions.Any(m=>m.Name==name))
                throw new FormatException("请使用未占用的名称，可含中文、字母、数字和下划线");
            var patches=d.Instances.Where(t=>t.Name==use.Name)
                .Select(t=>new Patch(t.Start,t.Length,(t with {Name=name}).Command))
                .Append(new Patch(srcDef.Start,srcDef.Length,(srcDef with {Name=name}).Definition));
            EditMotion(ProjectEditing.Replace(d.Source,patches));
        }));
        Label($"重拍 {Stamp(BeatClock.Time(use.Beat))}   ·   共 {count} 处引用",x,y0+32,14,muted);
        void Pair(float y,string left,Action a,string right,Action b)
        {
            MotionButton(left,x,y,155,a);
            MotionButton(right,x+165,y,155,b);
        }
        Pair(y0+55,"关键帧速度 "+Chart.Number(use.Rate)+"×",()=>Input("关键帧速度倍数",Chart.Number(use.Rate),v=>
            ChangeMotion(use with {Rate=double.Parse(v,System.Globalization.CultureInfo.InvariantCulture)})),
            "旋转 "+(use.Rotation*45)+"°",()=>ChangeMotion(use with {Rotation=(use.Rotation+1)%8}));
        Pair(y0+95,"色彩 "+(use.Color==""?"继承":use.Color),()=>Input("六位色值，留空继承",use.Color,v=>ChangeMotion(use with {Color=v.Trim().TrimStart('#')})),
            use.Muted?"恢复显示":"隐藏片段",()=>ChangeMotion(use with {Muted=!use.Muted}));
        Pair(y0+135,"解除关联",()=>
        {
            var copy=srcDef with {Name=FreeName(d,srcDef.Name+"_副本")};
            ChangeMotion(use,copy.Definition+"\n"+(use with {Name=copy.Name}).Command);
        },"删除片段",()=>ChangeMotion(use,""));
        selectedKey=Math.Clamp(selectedKey,0,srcDef.Keys.Length-1);
        var key=srcDef.Keys[selectedKey];
        Label($"源片段   /   关键点 {selectedKey+1} / {srcDef.Keys.Length}",x,y0+198,15,bright,true);
        Label($"流 {key.Lane}   {Chart.Number(key.Beat)} 拍   {key.Raw}",x,y0+227,14,muted,false,false,313);
        Pair(y0+250,"上一点",()=>selectedKey--,"下一点",()=>selectedKey++);
        Pair(y0+290,"编辑相对拍",()=>Input("相对锚点的拍数",Chart.Number(key.Beat),v=>EditKey(key with {Beat=double.Parse(v,System.Globalization.CultureInfo.InvariantCulture)})),
            $"编辑内容 · 影响 {count} 处",()=>Input("当前关键点的指令与物件",key.Raw,v=>EditKey(key with {Raw=v})));
        void EditKey(MotionKey next) => EditMotion(ReplaceKey(d,srcDef,selectedKey,next));
        if(y0+370<MotionTop)
        {
            if(y0+422<MotionTop)Label("拖动菱形调整时间，源合成可展开各流。",x,y0+403,14,muted);
            Pair(y0+330,"复制到播放头",()=>
            {
                var extra=key with {Beat=(BeatClock.Beat(Snap(Time))-use.Beat)*use.Rate};
                var expanded=srcDef with {Keys=[..srcDef.Keys,extra]};
                EditMotion(new Patch(srcDef.Start,srcDef.Length,expanded.Definition).Apply(d.Source));
            },"删除关键点",()=>
            {
                if(srcDef.Keys.Length==1)throw new InvalidOperationException("片段至少需要一个关键点");
                var reduced=srcDef with {Keys=srcDef.Keys.Where((_,i)=>i!=selectedKey).ToArray()};
                EditMotion(new Patch(srcDef.Start,srcDef.Length,reduced.Definition).Apply(d.Source));
            });
        }
    }
}
