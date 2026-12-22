using MajdataCore;
using System.Globalization;

namespace MaiEditor;

public partial class Studio
{
    Action<string>? easeChosen;
    string easeName="";
    bool easeStep;
    int chosenTarget;

    void EasingPicker(string easing,Action<string> change,bool step=false)
    {
        easeName=easing;
        easeChosen=change;
        easeStep=step;
    }

    void DrawEasingPicker()
    {
        if (easeChosen is not { } choose) return;
        const float w=692,h=478;
        float left=DiscLeft+(DiscWidth-w)/2, top=NoteTracks.Bottom+(workHeight-h)/2;
        Box(DiscLeft,NoteTracks.Bottom,DiscWidth,workHeight,"000000",.54f);
        Hit(DiscLeft,NoteTracks.Bottom,DiscWidth,workHeight,() => easeChosen=null);
        Box(left,top,w,h,ink,1,12);
        Label("缓动曲线",left+18,top+26,20,bright,true);
        Label(easeName,left+130,top+26,15,cyan,true);
        void Choose(string name) { easeChosen=null; choose(name); }
        if (easeStep) TrackButton("阶跃  step",left+w-192,top+12,112,() => Choose("step"),easeName=="step");
        TrackButton("关闭",left+w-72,top+12,56,() => easeChosen=null);
        for (int i=0;i<NoteValueTransition.Functions.Length;i++)
        {
            string name=NoteValueTransition.Functions[i];
            float x=left+14+i%4*167,y=top+53+i/4*69;
            bool hot=Over(x,y,162,64);
            bool current=name==easeName;
            string tint=current || hot ? cyan : i<10 ? muted : i<16 ? EditorTheme.Collab : violet;
            Box(x,y,162,64,current ? EditorTheme.Selected : hot ? panel : EditorTheme.Input,1,6);
            Box(x+14,y+36,134,1,line,.5f);
            Box(x+14,y+10,134,1,line,.5f);
            var prev=new Vector2(x+14,y+36);
            var curve=new NoteValueTransition { easing=name,duration=1,parameter=2 };
            for (int k=1;k<=36;k++)
            {
                var point=new Vector2(x+14+134*k/36f,y+36-curve.Progress(k/36d)*26);
                Line(prev,point,current ? 2.3f : 1.6f,tint);
                prev=point;
            }
            Label(name,x+81,y+52,14,tint,true,true);
            Hit(x,y,162,64,() => Choose(name));
        }
    }

    void ChangeEffect(AlphaToken token,string raw)
    {
        if (token.Raw==raw) return;
        if (!body.AsSpan(token.Position).StartsWith(token.Raw)) throw new FormatException("事件已经更新");
        CommitDesign(body.Remove(token.Position,token.Raw.Length).Insert(token.Position,raw),[(raw,token.Time,token.Stream)]);
    }

    void SwitchClip(AlphaClip clip,string mode)
    {
        var token=clip.Token;
        string text=clip.ChangeMode(body,chart,ProjectFirst,mode,divisor);
        var result=new Codec().Parse(text,ProjectFirst);
        var item=result.Alpha?.Tokens.FirstOrDefault(e=>e.Name==token.Name && e.Stream==token.Stream &&
            Math.Abs(e.Time-token.Time)<.01) ?? throw new FormatException("未找到转换后的事件");
        CommitDesign(text,[(item.Raw,item.Time,item.Stream)]);
    }

    void DrawChannelTools()
    {
        if (designSelection.Count!=1 || designDrag!=null || Playing) return;
        var token=designSelection[0];
        var clip=selectedClip ??= designClips.FirstOrDefault(c=>c.Token==token);
        if (clip==null || token.Command==null) return;
        float x=DiscLeft+12,y=H-87;
        void Chip(string label,int width,Action click,bool active=false)
        {
            TrackButton(label,x,y,width-4,click,active);
            x+=width;
        }
        if (token.Command.forms.Any(f=>f.kind==AlphaArgumentFormKind.StateOn))
        {
            bool instant=token.Raw.Contains("Instant",StringComparison.OrdinalIgnoreCase);
            Chip("区间持续",92,() => SwitchClip(clip,"Span"),clip.Paired);
            if (token.Command.forms.Any(f=>f.kind==AlphaArgumentFormKind.Instant))
                Chip("瞬时脉冲",92,() => SwitchClip(clip,"Instant"),instant);
            Chip("单点设定",92,() => SwitchClip(clip,"Step"),!instant && !clip.Paired && AlphaClip.State(token)==true);
            if (clip.Paired) Label($"区间  {Stamp(clip.Start)} — {Stamp(clip.End)}",x+14,y+15,14,muted,true);
        }
        if (token.Command.scalar==null) return;
        var channel=new AlphaChannel(token.Raw);
        if (channel.Targets.Length==0) return;
        int i=chosenTarget=Math.Clamp(chosenTarget,0,channel.Targets.Length-1);
        void Apply(string raw) => ChangeEffect(token,raw);
        if (channel.HasLive) Chip(channel.Live ? "按实时 V" : "按出生",86,() => Apply(channel.ToggleLive()),channel.Live);
        if (channel.Allowed.Length>0)
        {
            int from=Math.Clamp(i-1,0,Math.Max(0,channel.Targets.Length-3));
            for (int j=from;j<Math.Min(from+3,channel.Targets.Length);j++)
            {
                int at=j;
                string target=channel.Targets[j];
                Chip(target.Length==0 ? "全局" : target,86,() =>
                {
                    if (chosenTarget!=at) { chosenTarget=at; return; }
                    List<Option> rows=[new("改为全局",() => Apply(channel.SetTarget(at,"")))];
                    if (target.Length!=0) rows.Add(new("删除此目标",() => Apply(channel.Remove(at))));
                    rows.AddRange(channel.Targets.Select((t,n)=>new Option(t=="" ? "全局" : t,() => chosenTarget=n)));
                    ShowPopup("作用对象",rows,mouse);
                },at==i);
            }
            Chip("＋",38,() => ShowPopup("添加合法目标",channel.Allowed.Except(channel.Targets,StringComparer.OrdinalIgnoreCase)
                .Select(t=>new Option(t,() => { Apply(channel.SetTarget(i,t,true)); chosenTarget=channel.Targets[0]=="" ? 0 : channel.Targets.Length; })),mouse));
        }
        if (!channel.CanAnimate) return;
        var curve=channel.Curve(i);
        Chip(curve.Length==0 ? "∿ 过渡" : "静态值",78,() => Apply(channel.ToggleCurve(i)),curve.Length!=0);
        if (curve.Length<4) return;
        Chip(curve[3]+" ▾",130,() => EasingPicker(curve[3],name => Apply(channel.Ease(i,name))),true);
        if (curve[3] is "easein" or "easeout" or "easeinout")
            QuickScrub("easePower","幂次",curve.ElementAtOrDefault(4)??"2",(int)x,(int)y,.03,.1,100,
                value=>Apply(channel.Ease(i,curve[3],double.Parse(value,CultureInfo.InvariantCulture))));
    }
}
