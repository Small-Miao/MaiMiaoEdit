namespace MaiEditor;

public partial class Studio
{
    // 同一时刻可有多条叠加流，关键帧轨只展开属性面板中选中的流。
    void MotionKeys(MotionSource source, MotionInstance use, float y,int? channel=null)
    {
        selectedKey=Math.Clamp(selectedKey,0,source.Keys.Length-1);
        int lane=channel??source.Keys[selectedKey].Lane;
        Box(0,y-MotionRow/2,trackGutter,MotionRow,EditorTheme.Base);
        Label($"◇    流 {lane}    /    关键帧",15,y,14,source.Keys[selectedKey].Lane==lane?cyan:muted,true,false,218);
        Hit(0,y-15,210,30,()=>selectedKey=Array.FindIndex(source.Keys,k=>k.Lane==lane));
        Box(trackGutter,y,trackWidth,1,muted,.45f);
        for(int i=0;i<source.Keys.Length;i++)
        {
            if(source.Keys[i].Lane!=lane)continue;
            int index=i;
            var key=source.Keys[index];
            bool active=index==selectedKey;
            double beat=use.Beat+key.Beat/use.Rate;
            if(active && carry is {Key:>=0} moving && (mouse-moving.Origin).Length>=4)
                beat=Drop(moving).Beat;
            float x=MotionX(BeatClock.Time(beat));
            if(x<trackGutter || x>=timelineW) continue;
            string tint=active?gold:cyan;
            for(int j=-6;j<=6;j++)
            {
                int radius=6-Math.Abs(j);
                Box(x-radius,y+j,2*radius+1,1.2f,tint);
            }
            Hit(x-7,y-10,14,20,()=>
            {
                selectedKey=index;
                if(editorJob==null && !frozenRows.Contains(use.Row))carry=new(source,selectedMotion,mouse,0,doc.Text,index);
            });
        }
    }

    static string ReplaceKey(AlphaDifficulty level,MotionSource source,int index,MotionKey key)
    {
        if (!double.IsFinite(key.Beat) || key.Raw.IndexOfAny(['\n','\r'])>=0 ||
            key.Raw.Contains('@') || key.Raw.Contains("||"))
            throw new FormatException("关键帧需要有效的拍数和单行内容");
        var keys=source.Keys.ToArray();
        keys[index]=key;
        return new Patch(source.Start,source.Length,(source with {Keys=keys}).Definition).Apply(level.Source);
    }

    static string ShiftSource(AlphaDifficulty level,Carry item,double beat,int row)
    {
        var use=level.Instances[item.Index];
        if(item.Key>=0)
        {
            var key=item.Source.Keys[item.Key] with {Beat=(beat-use.Beat)*use.Rate};
            return ReplaceKey(level,item.Source,item.Key,key);
        }
        return new Patch(use.Start,use.Length,(use with {Beat=beat,Row=row}).Command).Apply(level.Source);
    }

    readonly PreviewQueue<AlphaBuild> motionPreview = new();
    Chart? originalMap;
    (double Beat,int Row)? lastDrop;

    void UpdateMotionPreview()
    {
        if(carry is not {Index:>=0} c || !MotionMode || editorJob!=null || c.Text!=doc.Text ||
            doc.ProjectLevel is not {} level || c.Index>=level.Instances.Length ||
            mouse.Y<MotionTracks || mouse.Y>=MotionBottom || (mouse-c.Origin).Length<4)
        {
            ClearMotionPreview();
            return;
        }
        var at=Drop(c);
        if(lastDrop!=at)
        {
            lastDrop=at;
            originalMap??=chart;
            double first=MotionFirst;
            var presets=doc.Project?.Presets;
            motionPreview.Request(()=>AlphaCompiler.Expand(ShiftSource(level,c,at.Beat,at.Row),first,level,presets));
        }
        motionPreview.Poll(build=>UseChart(build.Chart),_=>UseChart(originalMap!),true);
    }

    void ClearMotionPreview()
    {
        if(originalMap!=null && chart!=originalMap)UseChart(originalMap);
        originalMap=null;
        lastDrop=null;
        motionPreview.Cancel();
        motionPreview.Poll(_=>{},_=>{});
    }
}
