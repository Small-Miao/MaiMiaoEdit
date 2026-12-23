namespace MaiEditor;

public partial class Studio
{
    const int MotionRow = 32;
    int MotionBottom => H-50;
    int MotionTracks => MotionBottom-6*MotionRow;
    int MotionTop => MotionTracks-76;
    int laneOffset;
    bool insideSource;
    readonly HashSet<int> frozenRows=[];
    double motionStart;
    float MotionX(double time) => trackGutter+(float)((time-motionStart)/zoom*trackWidth);
    double MotionTime(float x) => motionStart+(x-trackGutter)*zoom/trackWidth;

    void SeekMotion()
    {
        double time=MotionTime(Math.Clamp(mouse.X,trackGutter,timelineW));
        Seek(ShiftDown ? Snap(time) : Math.Clamp(time,0,Duration));
    }

    void ScrollComposition(int delta)
    {
        if (insideSource) laneOffset=Math.Max(0,laneOffset+delta);
        else firstRow=Math.Clamp(firstRow+delta,0,253);
    }

    void AdvancedTimeline()
    {
        UpdateCues();
        var level=doc.ProjectLevel;
        var use=level!=null && selectedMotion>=0 && selectedMotion<level.Instances.Length
            ? level.Instances[selectedMotion] : null;
        if(use==null)insideSource=false;
        if(carry==null && drag!="motion-seek")
        {
            if(timelineTime<motionStart || timelineTime>=motionStart+zoom)
                motionStart=Math.Max(0,timelineTime-zoom*.18);
            motionStart=Math.Clamp(motionStart,0,Math.Max(0,Duration-zoom));
        }

        int top=MotionTop;
        Box(0,top,W,MotionBottom-top,"181D20");
        Box(0,top,W,42,"242B2E");
        Box(0,top,W,2,"0D1012");
        MotionButton("主合成",10,top+6,100,()=>insideSource=false,!insideSource);
        if(use!=null)
        {
            Label("›",120,top+22,19,muted,true,true);
            MotionButton("源合成  /  "+use.Name,135,top+6,228,()=>
            {
                insideSource=true;
                laneOffset=0;
            },insideSource);
        }
        else Label("选中片段后可展开源合成",132,top+22,14,muted);
        Label(Stamp(Time),393,top+22,17,"82CCFF",true);
        MotionButton("上一组",W-596,top+6,78,()=>ScrollComposition(insideSource?-6:-3));
        MotionButton("下一组",W-510,top+6,78,()=>ScrollComposition(insideSource?6:3));
        MotionButton("定位片段",W-415,top+6,92,()=>
        {
            if(level is not {Instances.Length:>0})return;
            selectedMotion=(selectedMotion+1)%level.Instances.Length;
            selectedKey=laneOffset=0;
            selectedCue=null;
            var target=level.Instances[selectedMotion];
            firstRow=Math.Min(253,target.Row/3*3);
            Seek(BeatClock.Time(target.Beat));
        });
        MotionButton("吸附   1 / "+divisor,W-307,top+6,124,()=>divisor=snaps[(Array.IndexOf(snaps,divisor)+1)%snaps.Length]);
        MotionButton("自定",W-175,top+6,58,CustomSnap);
        MotionButton("−",W-102,top+6,42,()=>SetZoom(targetZoom*1.3));
        MotionButton("＋",W-52,top+6,42,()=>SetZoom(targetZoom/1.3));

        Box(0,top+42,W,34,"202628");
        Label(insideSource?"源合成   /   叠加流":"图层   /   名称",16,top+59,14,muted,true);
        if(!insideSource)Label("移动",trackGutter-48,top+59,13,muted);
        for(int i=0;i<6;i++)
        {
            int y=MotionTracks+MotionRow*i;
            Box(0,y,W,MotionRow,i%2==0?"242A2D":"202528");
            Box(0,y,W,1,"111417");
            if(insideSource)continue;
            if(i<3)
            {
                int row=firstRow+i;
                bool selected=use?.Row==row;
                if(selected)Box(0,y,trackGutter,MotionRow,"485259",.9f);
                Box(12,y+9,12,14,(row%3) switch {0=>cyan,1=>"C3ACFF",_=>gold},1,2);
                var clips=level?.Instances.Where(c=>c.Row==row).ToArray()??[];
                string label=clips.Length==0?"空图层":clips[0].Name+(clips.Length>1?$"  +{clips.Length-1}":"");
                Label($"{row+1:00}    {label}",34,y+16,14,selected?bright:muted,true,false,180);
                Hit(0,y,213,MotionRow,()=>
                {
                    if(level==null || clips.Length==0)return;
                    selectedMotion=Array.IndexOf(level.Instances,clips[0]);
                    selectedCue=null;
                    selectedKey=0;
                });
                bool frozen=frozenRows.Contains(row);
                Label(frozen?"锁定":"可移",trackGutter-49,y+16,13,frozen?gold:muted);
                Hit(trackGutter-58,y,58,MotionRow,()=>{if(!frozenRows.Remove(row))frozenRows.Add(row);});
            }
            else if (i!=5 || use==null) Label(i switch {3=>"视觉物件    /    入画至落点",4=>"噪域    /    持续时间",_=>"判定音符    /    只读"},
                16,y+16,14,muted);
        }

        // 按实际 BPM 分段采样，尺上的数字始终是主合成拍号。
        double begin=BeatClock.Beat(motionStart),end=BeatClock.Beat(motionStart+zoom);
        double step=1d/divisor;
        while((end-begin)/step>trackWidth/11d)step*=2;
        int drawn=0;
        for(double beat=Math.Max(0,Math.Ceiling(begin/step)*step);beat<end && drawn++<trackWidth;beat+=step)
        {
            float x=MotionX(BeatClock.Time(beat));
            bool major=Math.Abs(beat-Math.Round(beat))<.0001;
            bool label=major && Math.Round(beat)%Math.Max(4,Math.Ceiling(step*4))==0;
            Box(x,MotionTracks-(label?18:6),1,MotionBottom-MotionTracks+(label?18:6),major?"81919B":"61717A",label?.51f:major?.26f:.13f);
            if(label && x<timelineW-43)Label(Chart.Number(Math.Round(beat)+1),x+5,MotionTracks-16,13,muted);
        }
        Hit(trackGutter,top+42,trackWidth,MotionBottom-top-42,()=>
        {
            if(Playing)Toggle();
            drag="motion-seek";
            SeekMotion();
        });

        if(insideSource && use!=null && level!=null)
        {
            var source=level.Motions.First(m=>m.Name==use.Name);
            var lanes=source.Keys.Select(k=>k.Lane).Distinct().Order().ToArray();
            laneOffset=Math.Clamp(laneOffset,0,Math.Max(0,lanes.Length-6));
            for(int i=0;i<6 && i+laneOffset<lanes.Length;i++)
                MotionKeys(source,use,MotionTracks+MotionRow*i+MotionRow/2,lanes[i+laneOffset]);
        }
        else CompositionTimeline();
        Box(trackGutter-1,top+42,1,MotionBottom-top-42,"657079",.6f);
        float head=MotionX(timelineTime);
        if(head>=trackGutter && head<=timelineW)
        {
            Box(head-1,top+47,2,MotionBottom-top-47,"58B7FF");
            Box(head-6,top+44,12,12,"58B7FF",1,2);
            for(int j=0;j<6;j++)Box(head-6+j,top+56+j,12-2*j,1.2f,"58B7FF");
        }
    }
}
