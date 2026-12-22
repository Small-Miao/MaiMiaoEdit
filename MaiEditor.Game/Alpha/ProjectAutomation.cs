using MajdataCore;
using System.Globalization;

namespace MaiEditor;

public partial class Studio
{
    Automation? selectedLane;
    AlphaBuild? laneBuild;
    ProjectClock? laneClock;
    CurveKey[]? previewKeys;
    int laneAxis, lanePoint=-1;
    double lastLaneClick=double.NegativeInfinity;
    Vector2 laneClick;
    double? rangeStart, rangeEnd;
    const float laneTop=NoteTracks.Bottom-88, plotTop=laneTop+7, plotBottom=NoteTracks.Bottom-8;
    (double Low,double High,double Default) LaneBounds => selectedLane?.Command switch
    {
        "ALPHA" or "COLOR" => (0,1,1), "ANGLE" => (-360,360,0),
        "SPAWN" => (-6,8,1.225), "DESTROY" => (-6,8,4.8), "SIZE" => (-2,4,1), _ => (-2,4,1)
    };
    void ToggleAutomation()
    {
        if (automationOpen) { automationOpen=false; UpdateTracks(); return; }
        InProject(() =>
        {
            automationOpen=true;
            laneBuild=null;
            lanePoint=-1;
            selectedLane=null;
            SyncLane();
            UpdateTracks();
        });
    }

    void SyncLane()
    {
        if (!doc.IsProject || InRoom) { automationOpen=false; return; }
        var build=doc.Reference!;
        if (build==laneBuild) return;
        laneBuild=build;
        laneClock=new(build.Chart,ProjectFirst);
        var d=build.Difficulty;
        var last=selectedLane;
        var token=designSelection.FirstOrDefault();
        var layer=d.Layers.FirstOrDefault(l=>l.Id==designLayer) ?? d.Layers[0];
        var origin=token==null ? null : build.Map.ToSource(token.Position);
        selectedLane=last!=null ?
            d.Automations.Where(a=>a.LayerId==last.LayerId && a.Command==last.Command && a.Target==last.Target && a.Live==last.Live)
                .MinBy(a=>Math.Abs(a.Source-last.Source)) :
            d.Automations.FirstOrDefault(a=>origin!=null && a.Source<=origin.Value.Source.Start &&
                origin.Value.Source.Start<=a.Source+a.Length);
        selectedLane??=d.Automations.FirstOrDefault(a=>a.LayerId==layer.Id && a.Command=="SV") ??
            new("",layer.Id,last?.Command??"SV",last?.Target??"",last?.Live??false,[],-1,0);
        lanePoint=Math.Min(lanePoint,selectedLane.Points.Length-1);
        laneAxis=Math.Clamp(laneAxis,0,AutomationEditing.Components(selectedLane.Command)-1);
    }

    void ChooseLane(Automation lane)
    {
        selectedLane=lane;
        laneAxis=0;
        lanePoint=-1;
        previewKeys=null;
        rangeStart=rangeEnd=null;
    }
    void SelectChannel(string cmd,string target="",bool live=false,bool fresh=false)
    {
        var d=laneBuild!.Difficulty;
        string layer=d.Layers.FirstOrDefault(l=>l.Id==designLayer)?.Id ?? "main";
        var matching=d.Automations.Where(l=>l.LayerId==layer && l.Command==cmd && l.Target==target && l.Live==live);
        double beat=laneClock!.Beat(Time);
        var nearest=matching.MinBy(l=>l.Points.Min(k=>Math.Abs(k.Beat-beat)));
        ChooseLane(!fresh && nearest!=null ? nearest : new("",layer,cmd,target,live,[],-1,0));
    }

    static string LaneName(Automation l) => l.Command+(l.Live ? "V" : "")+(l.Target!="" ? " · "+l.Target : "");
    void LanePicker()
    {
        var d=laneBuild!.Difficulty;
        List<Option> choices=[];
        foreach (var cmd in AutomationSource.Channels)
            choices.Add(new(cmd,()=>SelectChannel(cmd),"编辑"));
        if (selectedLane!=null && AlphaCommandGrammar.TryFind(selectedLane.Command,out var spec) && spec!.SupportsTargets)
            choices.Add(new("定向目标…",() => ShowPopup("作用对象",spec.targets.Select(t=>
                new Option(t,()=>SelectChannel(selectedLane.Command,t,selectedLane.Live))),mouse)));
        if (selectedLane?.Command is "SIZE" or "COLOR" or "ANGLE" or "ALPHA")
            choices.Add(new(selectedLane.Live ? "按出生" : "按实时 V",() => SelectChannel(selectedLane.Command,
                selectedLane.Target,!selectedLane.Live)));
        if (d.Automations.Length>0)
            choices.Add(new("已有轨道…",() => OpenLanes(d,0),d.Automations.Length.ToString()));
        ShowPopup("自动化通道",choices,mouse);
    }
    void OpenLanes(AlphaDifficulty d,int offset)
    {
        const int size=12;
        List<Option> items=[];
        if (offset>=size) items.Add(new("上一页",()=>OpenLanes(d,offset-size)));
        foreach (var lane in d.Automations.Skip(offset).Take(size))
        {
            string name=d.Layers.First(l=>l.Id==lane.LayerId).Name;
            items.Add(new(name+" · "+LaneName(lane),() =>
            {
                ChooseLane(lane);
                Seek(laneClock!.Time(lane.Points[0].Beat));
            },Number(Math.Round(lane.Points[0].Beat,3))+" b"));
        }
        if (offset+size<d.Automations.Length) items.Add(new("下一页",()=>OpenLanes(d,offset+size)));
        ShowPopup($"自动化 · {offset+1} / {d.Automations.Length}",items,mouse);
    }

    void SaveKeys(CurveKey[] keys)
    {
        if (selectedLane==null || laneBuild==null) return;
        ApplyPlus(AutomationEditing.Save(laneBuild,selectedLane,keys,ProjectFirst));
        SyncLane();
    }
    void SetWave(string name)
    {
        string cmd=name=="渐隐渐现" ? "ALPHA" : "SV";
        if (selectedLane?.Command!=cmd) SelectChannel(cmd);
        double a=rangeStart??Math.Max(0,laneClock!.Beat(Snap(Time)));
        double b=rangeEnd??a+4;
        if (a>b) (a,b)=(b,a);
        var wave=AutomationEditing.Wave(name,a,b);
        var keys=selectedLane!.Points.Where(k=>k.Beat<a-1e-8 || k.Beat>b+1e-8).Concat(wave).OrderBy(k=>k.Beat);
        SaveKeys([..keys]);
        rangeStart=rangeEnd=null;
    }

    double LaneNumber(CurveKey key)=>AutomationEditing.Read(selectedLane!.Command,key.Value,laneAxis);
    float LaneY(double v)
    {
        var (lo,hi,_)=LaneBounds;
        return plotBottom-(float)Math.Clamp((v-lo)/(hi-lo),0,1)*(plotBottom-plotTop);
    }
    Vector2 LanePosition(CurveKey key)=>new(Tx(laneClock!.Time(key.Beat)),LaneY(LaneNumber(key)));
    CurveKey PointAt(Vector2 at,bool free,CurveKey? old=null)
    {
        double ms=Ms(Math.Clamp(at.X,trackGutter,timelineW));
        double beat=Math.Max(0,laneClock!.Beat(free ? ms : Snap(ms)));
        var (lo,hi,fallback)=LaneBounds;
        double value=hi-Math.Clamp((at.Y-plotTop)/(plotBottom-plotTop),0,1)*(hi-lo);
        if (!free) value=Math.Round(value,2);
        var cmd=selectedLane!.Command;
        var point=old??new CurveKey(beat,cmd=="COLOR"?"FFFFFF":Number(fallback),cmd is "SPAWN" or "DESTROY" ? "step" : "linear");
        return point with {Beat=beat, Value=AutomationEditing.Set(cmd,point.Value,laneAxis,value)};
    }

    void KeyOptions(int index,bool segment=false)
    {
        var lane=selectedLane!;
        if (index<0 || index>=lane.Points.Length) return;
        var point=lane.Points[index];
        void Apply(CurveKey key) { var keys=lane.Points.ToArray(); keys[index]=key; SaveKeys(keys); }
        void Ease() => EasingPicker(point.Easing,name=>Apply(point with {Easing=name}),true);
        bool curve=index<lane.Points.Length-1 && lane.Command is not ("SPAWN" or "DESTROY");
        if (segment && curve) { Ease(); return; }
        var options=new List<Option>();
        if (curve) options.Add(new("缓动曲线",Ease,point.Easing));
        if (point.Easing is "easein" or "easeout" or "easeinout")
            options.Add(new("幂次",()=>NumberDialog("缓动幂次",point.Power,p=>Apply(point with { Power=(float)p }))));
        options.Add(new("精确值",()=>Input("关键帧值",point.Value,v=>Apply(point with {Value=v})),point.Value));
        options.Add(new("删除关键帧",()=>SaveKeys([..lane.Points.Where((_,i)=>i!=index)])));
        ShowPopup("关键帧 · "+Number(Math.Round(point.Beat,3))+" b",options,mouse);
    }

    float CurveLevel(CurveKey key,CurveKey next,double elapsed)
    {
        if (elapsed>=1) return LaneY(LaneNumber(next));
        double a=LaneNumber(key),b=LaneNumber(next);
        return LaneY(a+(b-a)*AutomationSource.Progress(key.Easing,Math.Clamp(elapsed,0,1),key.Power));
    }
    void LaneDown(bool right=false)
    {
        var lane=selectedLane!;
        var keys=lane.Points;
        var origin=mouse;
        if (Playing) Toggle();
        int index=Array.FindIndex(keys,k=>Vector2.Distance(origin,LanePosition(k))<10);
        if (index>=0)
        {
            lanePoint=index;
            if (right) { KeyOptions(index); return; }
            Chart initial=chart;
            AlphaBuild? preview=null;
            string? error=null;
            void Clear()
            {
                previewKeys=null;
                if (chart!=initial) UseChart(initial);
            }
            ProjectCapture((pos,_,free)=>
            {
                if ((pos-origin).Length<3 && previewKeys==null) return;
                var changed=PointAt(pos,free,keys[index]);
                double lo=index==0 ? 0 : keys[index-1].Beat+.00001;
                double hi=index==keys.Length-1 ? 10_000_000 : keys[index+1].Beat-.00001;
                if (hi<lo) return;
                changed=changed with {Beat=Math.Clamp(changed.Beat,lo,hi)};
                if (previewKeys?[index]==changed) return;
                previewKeys=keys.ToArray();
                previewKeys[index]=changed;
                // 大工程拖动中保留节点和数值跟手，停下或释放时再编译。
                preview=null;
                error=null;
                if (laneBuild!.Text.Length>180000) return;
                try
                {
                    string next=AutomationEditing.Save(laneBuild,lane,previewKeys,ProjectFirst);
                    preview=AlphaCompiler.Expand(next,ProjectFirst,laneBuild.Difficulty,doc.Project!.Presets);
                    UseChart(preview.Chart);
                }
                catch (FormatException e) { error=e.Message; }
            },()=>
            {
                var changed=previewKeys;
                Clear();
                if (error!=null) { Msg(error); return; }
                if (changed==null) return;
                if (preview==null) SaveKeys(changed);
                else
                {
                    doc.ApplyProjectSource(preview);
                    ReloadChart(preview.Chart);
                    ClearEffects();
                    SyncLane();
                }
            },Clear);
            return;
        }
        if (right) { LanePicker(); return; }
        for (int i=0;i+1<keys.Length;i++)
        {
            float a=LanePosition(keys[i]).X,b=LanePosition(keys[i+1]).X;
            if (origin.X<=a || origin.X>=b) continue;
            if (Math.Abs(origin.Y-CurveLevel(keys[i],keys[i+1],(origin.X-a)/(b-a)))<6)
            { KeyOptions(i,true); return; }
        }
        if (Clock.CurrentTime-lastLaneClick<=365 && Vector2.Distance(origin,laneClick)<10)
        {
            lastLaneClick=double.NegativeInfinity;
            var inserted=PointAt(origin,false);
            var changed=keys.Where(k=>Math.Abs(k.Beat-inserted.Beat)>1e-8).Append(inserted).OrderBy(k=>k.Beat).ToArray();
            SaveKeys(changed);
            lanePoint=Array.IndexOf(changed,inserted);
            return;
        }
        lanePoint=-1;
        lastLaneClick=Clock.CurrentTime;
        laneClick=origin;
        rangeStart=rangeEnd=null;
        ProjectCapture((point,_,free)=>
        {
            if (Math.Abs(point.X-origin.X)<5) return;
            rangeStart=PointAt(origin,free).Beat;
            rangeEnd=PointAt(point,free).Beat;
        },() => { if (rangeStart==rangeEnd) rangeStart=rangeEnd=null; },()=>rangeStart=rangeEnd=null);
    }

    void DrawAutomation()
    {
        SyncLane();
        if (!automationOpen || selectedLane is not { } lane) return;
        Box(0,laneTop,timelineW,88,EditorTheme.Input,.92f);
        Hit(trackGutter,laneTop,trackWidth,88,()=>LaneDown());
        if (rangeStart is { } from && rangeEnd is { } to)
        {
            float left=Math.Clamp(Tx(laneClock!.Time(Math.Min(from,to))),trackGutter,timelineW);
            float right=Math.Clamp(Tx(laneClock.Time(Math.Max(from,to))),trackGutter,timelineW);
            Box(left,laneTop,right-left,88,cyan,.12f);
        }
        void Guide(double value,string tint)
        {
            float y=LaneY(value);
            for (int i=trackGutter;i<timelineW-5;i+=10) Box(i,y,5,1,tint,.5f);
        }
        Guide(0,EditorTheme.Danger);
        Guide(LaneBounds.Default,cyan);
        TrackButton("▾ "+LaneName(lane),4,laneTop+3,103,LanePicker);
        TrackButton("预设波形",4,laneTop+34,103,() =>
            ShowPopup("拖选拍段 · 默认四拍",new[] {"变速呼吸","骤停启动","渐隐渐现"}.Select(name=>
                new Option(name,()=>SetWave(name))),mouse));
        Label(Number(LaneBounds.Low)+" … "+Number(LaneBounds.High),9,laneTop+76,12,muted,true);
        int components=AutomationEditing.Components(lane.Command);
        if (components>1)
        {
            string axis=components==3 ? "RGB"[laneAxis].ToString() : "XY"[laneAxis].ToString();
            TrackButton(axis,74,laneTop+60,32,()=>laneAxis=(laneAxis+1)%components,true);
        }
        var points=previewKeys??lane.Points;
        if (points.Length==0)
            Label("双击添加关键帧    ·    拖选范围后应用波形    ·    Alt 自由移动",trackGutter+25,laneTop+42,16,muted);
        for (int i=0;i<points.Length;i++)
        {
            var key=points[i];
            Vector2 p=LanePosition(key);
            if (i<points.Length-1)
            {
                var next=points[i+1];
                Vector2 q=LanePosition(next);
                if (q.X<trackGutter || p.X>timelineW || q.X-p.X<.01f) continue;
                float left=Math.Max(trackGutter,p.X),right=Math.Min(timelineW,q.X);
                Vector2 last=new(left,CurveLevel(key,next,(left-p.X)/(q.X-p.X)));
                int steps=key.Easing is "step" or "linear" ? 1 : Math.Clamp((int)((right-left)/4),4,96);
                for (int j=1;j<=steps;j++)
                {
                    float x=left+(right-left)*j/steps;
                    float y=key.Easing=="step" ? p.Y : CurveLevel(key,next,(x-p.X)/(q.X-p.X));
                    Line(last,new(x,y),2.3f,cyan);
                    last=new(x,y);
                }
                if (key.Easing=="step" && right==q.X) Line(last,q,2,cyan);
            }
            if (p.X<trackGutter || p.X>timelineW) continue;
            bool hot=Vector2.Distance(p,mouse)<10 || i==lanePoint;
            Dot(p.X,p.Y,hot?7:5,hot ? gold : bright);
            Dot(p.X,p.Y,3,ink);
            if (hot)
            {
                float x=Math.Clamp(p.X+9,trackGutter,timelineW-166);
                float y=Math.Clamp(p.Y-30,laneTop+2,laneTop+60);
                Box(x,y,164,25,ink,.95f,5);
                Label(Number(Math.Round(key.Beat,3))+" b   ·   "+key.Value,x+7,y+12,14,gold,true,false,151);
            }
        }
    }
}
