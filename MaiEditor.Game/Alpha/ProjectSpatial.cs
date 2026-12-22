namespace MaiEditor;

public partial class Studio
{
    Vector2? shakeTip;
    string? spatialHint;
    AlphaToken? spatialToken;
    AlphaSpatial? spatialInfo;
    int spatialTarget;

    static Vector2 Polar(double degrees,float radius)
    {
        var (sin,cos)=Math.SinCos(degrees*Math.PI/180);
        return new((float)cos*radius,-(float)sin*radius);
    }
    static double Degrees(Vector2 point,double snap)
    {
        double degrees=Math.Atan2(-point.Y,point.X)*180/Math.PI;
        return snap>0 ? Math.Round(degrees/snap)*snap : degrees;
    }
    void Dashes(Vector2 a,Vector2 b,string tint)
    {
        int steps=Math.Clamp((int)((b-a).Length/12),1,100);
        for (int i=0;i<steps;i++) Line(a+(b-a)*(i/(float)steps),a+(b-a)*((i+.54f)/steps),2,tint,.84f);
    }
    void DrawSpatial()
    {
        shakeTip=null;
        if (Playing || full || (designDrag?.Current ?? (designSelection.Count==1 ? designSelection[0] : null)) is not { } token) return;
        var clip=designClips.FirstOrDefault(c=>c.Token==token);
        if (clip==null || LayerLocked(token.Stream)) return;
        if (spatialToken!=token || spatialTarget!=chosenTarget)
        {
            spatialToken=token;
            spatialTarget=chosenTarget;
            spatialInfo=AlphaSpatial.Read(token,chosenTarget);
        }

        void Hint(string text,Vector2 pt)
        {
            float x=Math.Clamp(pt.X+16,DiscLeft+4,DiscLeft+DiscWidth-264);
            float y=Math.Clamp(pt.Y-47,NoteTracks.Bottom+42,H-126);
            Box(x,y,258,29,ink,.96f,6);
            Label(text,x+9,y+14,14,bright,true,false,242);
        }
        if (designDrag?.Coordinate!=null && AlphaCoordinate.Read(token) is { } coord)
        {
            double axis=coord.Center ? 0 : .5;
            if (Math.Abs(coord.X-axis)<.00001) Line(centre-new Vector2(0,R),centre+new Vector2(0,R),1.6f,cyan,.7f);
            if (Math.Abs(coord.Y-axis)<.00001) Line(centre-new Vector2(R,0),centre+new Vector2(R,0),1.6f,cyan,.7f);
            Hint($"X {coord.X:0.###}    Y {coord.Y:0.###}"+(coord.Move ? "" : $"    字号 {spatialInfo?.X}"),mouse);
            return;
        }
        if (spatialInfo is not { } g) return;
        string command=token.Name;
        void Handle(Vector2 p,string tint,Func<Vector2,bool,bool,(double X,double Y)> change,int radius=10)
        {
            bool hot=Vector2.Distance(p,mouse)<15;
            Dot(p.X,p.Y,radius+3,ink);
            Dot(p.X,p.Y,radius,hot?bright:tint);
            if (designDrag!=null) return;
            Hit(p.X-13,p.Y-13,26,26,() =>
            {
                var origin=mouse;
                var d=designDrag=new(clip,false,mouse,body,chart,chart);
                void Finish(bool cancel)
                {
                    spatialHint=null;
                    EndDesignDrag(cancel);
                }
                ProjectCapture((v,shift,alt)=>
                {
                    if (!d.Changed && (v-origin).Length<3) return;
                    var (x,y)=change(v,shift,alt);
                    string raw=g.Write(x,y);
                    d.Changed=true;
                    spatialHint=command switch
                    {
                        "ROTATE" or "ANGLE" or "ANGLEV" or "FLIP" => $"角度   {x:0.##}°",
                        "SIZE" or "SIZEV" => $"X  {x:0.###}    Y  {y:0.###}",
                        "SHAKE" => $"振幅  {x:0.##}    方向  {y:0.##}°",
                        "TEXT" => $"字幕字号   {Math.Round(x)} px",
                        _ => command+"    "+Number(Math.Round(x,3))
                    };
                    if (raw==d.LastPlacement) return;
                    d.LastPlacement=raw;
                    PreviewDesignMove(d,d.Time,d.Length,raw);
                },()=>Finish(false),()=>Finish(true));
            });
        }

        switch (command)
        {
            case "TEXT":
                foreach (var h in captionHits.Where(h=>h.Clip.Token==token))
                {
                    var mid=(h.Min+h.Max)*.5f;
                    foreach (float x in new[]{h.Min.X,h.Max.X})
                    foreach (float y in new[]{h.Min.Y,h.Max.Y})
                    {
                        Vector2 corner=new(x,y);
                        float length=Math.Max(1,(corner-mid).Length);
                        Handle(corner,cyan,(p,_,_) => (Math.Clamp(g.X*(p-mid).Length/length,1,320),0),5);
                    }
                }
                break;
            case "ROTATE": case "ANGLE": case "ANGLEV":
            {
                float radius=R*1.09f;
                double angle=g.X%360;
                var last=centre+Polar(0,radius);
                for (int j=1;j<=64;j++)
                {
                    var at=centre+Polar(angle*j/64,radius);
                    Line(last,at,3,cyan,.86f);
                    if (j%3==0) Line(centre,at,1,cyan,.13f);
                    last=at;
                }
                Ring(centre.X,centre.Y,radius,cyan,1,.34f);
                Handle(last,cyan,(p,shift,alt)=>
                {
                    double value=Degrees(p-centre,shift ? alt?45:15 : 0);
                    return (value+Math.Round((g.X-value)/360)*360,0);
                });
                break;
            }
            case "FLIP":
            {
                var axis=Polar(g.X,R*1.08f);
                Dashes(centre-axis,centre+axis,gold);
                foreach (int sign in new[]{1,-1}) Handle(centre+axis*sign,gold,
                    (p,shift,_)=>(Degrees((p-centre)*sign,shift?45:0),0));
                break;
            }
            case "SPAWN": case "DESTROY":
            {
                float r=(float)Math.Clamp(g.X/4.8,-1.10,1.10)*R;
                string tint=command=="SPAWN"?cyan:gold;
                Ring(centre.X,centre.Y,Math.Abs(r),tint,3,.9f);
                var axis=Polar(command=="SPAWN"?25:-25,1);
                Line(centre,centre+axis*r,1.5f,tint);
                Handle(centre+axis*r,tint,(p,shift,_)=>
                {
                    var v=p-centre;
                    double value=Vector2.Dot(v,axis)>=0?1:-1;
                    return (Math.Round(value*v.Length*4.8/R,shift?1:3),0);
                });
                break;
            }
            case "SHAKE":
            {
                var axis=Polar(g.Y,R*(float)Math.Clamp(g.X,.08,1.09));
                var tip=centre+axis;
                shakeTip=tip;
                Dashes(centre,tip,gold);
                foreach (int sign in new[]{-1,1}) Line(tip,tip+Polar(g.Y+180+sign*25,22),3,gold);
                Handle(tip,gold,(p,shift,_) => ((p-centre).Length/R,Degrees(p-centre,shift ? 15 : 0)));
                break;
            }
            case "SIZE": case "SIZEV": case "ZOOM":
            {
                bool zooming=command=="ZOOM";
                double sx=g.X,sy=zooming ? sx : g.Y;
                float unit=R*(float)Math.Min(.65,1.04/Math.Max(1,Math.Max(Math.Abs(sx),Math.Abs(sy))));
                float w=(float)sx*unit,h=(float)sy*unit;
                string tint=sx*sy<0 ? gold:cyan;
                foreach (int u in new[]{1,-1})
                {
                    Dashes(centre+new Vector2(-w,h*u),centre+new Vector2(w,h*u),tint);
                    Dashes(centre+new Vector2(w*u,-h),centre+new Vector2(w*u,h),tint);
                    if (!zooming)
                    {
                        Handle(centre+new Vector2(w*u,0),tint,(p,_,_)=>(u*(p.X-centre.X)/unit,sy),7);
                        Handle(centre+new Vector2(0,h*u),tint,(p,_,_)=>(sx,u*(p.Y-centre.Y)/unit),7);
                    }
                    foreach (int v in new[]{1,-1})
                    {
                        var delta=new Vector2(w*u,h*v);
                        Handle(centre+delta,tint,(p,_,_)=>
                        {
                            double scale=Vector2.Dot(p-centre,delta)/Math.Max(1,delta.LengthSquared);
                            return zooming ? (Math.Clamp(sx*scale,.1,8),0) : (sx*scale,sy*scale);
                        });
                    }
                }
                break;
            }
        }
        if (spatialHint!=null) Hint(spatialHint,mouse);
    }
}
