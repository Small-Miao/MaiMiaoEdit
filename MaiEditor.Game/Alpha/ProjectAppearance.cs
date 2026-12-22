using System.Globalization;
using MajdataCore;

namespace MaiEditor;

public partial class Studio
{
    bool quickOpen = true, zoneBrush, nodeEdit, zoneRectangle, choosingZones, previewGesture;
    Chart? appearancePreview;
    Vector2 rectangleOrigin,rectangleEdge;
    double previewAt;
    float? scrubNumber;
    readonly Dictionary<Note,AlphaPosition> scrubPositions = new(ReferenceEqualityComparer.Instance);
    int repeatOffset = -1;
    int zoneDivisor = 16;
    string zoneRing = "D", scrubKey = "", scrubPreview = "";
    readonly HashSet<string> paintedZones = [];
    readonly List<(AlphaNode Node,Vector2 Position)> alphaHandles = [];
    Action<Vector2,bool,bool>? projectMove;
    Action? projectEnd, projectCancel;
    string? nodePreview;
    Note? propertyNote;
    AlphaDifficulty? propertySource;
    Dictionary<string,string> propertyValues = [];

    void ProjectCapture(Action<Vector2,bool,bool> move,Action finish,Action? cancel = null)
    {
        projectMove = move;
        projectEnd = finish;
        projectCancel = cancel;
    }

    void ReleaseProject(bool cancel)
    {
        var action = cancel ? projectCancel : projectEnd;
        projectMove = null;
        projectEnd = projectCancel = null;
        try { action?.Invoke(); }
        finally
        {
            nodePreview = null;
            choosingZones = false;
            appearancePreview = null;
            scrubKey = scrubPreview = "";
            scrubNumber = null;
            scrubPositions.Clear();
            paintedZones.Clear();
        }
    }

    void PreviewAppearance(Action apply)
    {
        if (Playing || doc.ProjectLevel?.Source.Length > 150000 || selected.Count > 256 || Clock.CurrentTime < previewAt) return;
        previewAt = Clock.CurrentTime + 32;
        previewGesture = true;
        try { apply(); }
        catch (FormatException) { appearancePreview = null; }
        finally { previewGesture = false; }
    }

    void ApplyAppearance(Action<Dictionary<string,string>>? change = null,Func<Note,string>? replace = null,
        bool duplicate = false)
    {
        if (!doc.IsProject) throw new FormatException("请先使用图层面板升级为 Alpha+ 工程");
        if (selected.Count == 0) return;
        var current = doc.Reference!;
        var notes = selected.OrderBy(n => n.Position).ToArray();
        int removed = 0;
        string TransformNote(Note note)
        {
            string name = replace!(note);
            if (name == "") removed++;
            return name;
        }
        var raw = ProjectEditing.Modify(current,notes,change,replace == null ? null : TransformNote,duplicate);
        if (raw == current.Difficulty.Source) return;
        var next = AlphaCompiler.Expand(raw,(double)doc.FirstMilliseconds(doc.Level),current.Difficulty,doc.Project!.Presets);
        if (previewGesture) { appearancePreview = next.Chart; return; }
        var keep = ProjectEditing.EditedSelection(current,next,notes,duplicate,removed);
        doc.ApplyProjectSource(next);
        ReloadChart(next.Chart);
        foreach (var n in keep) selected.Add(n);
        if (change != null) Msg("已更新 " + notes.Length + " 个物件的 Alpha 属性");
    }

    void Override(string key,string? value) => ApplyAppearance(fields =>
    {
        if (value == null) fields.Remove(key);
        else fields[key] = value;
    });

    static string Decorate(string raw,AlphaPart kind,string value)
    {
        var node = AlphaNodes.Read(raw).FirstOrDefault(p => p.Kind == kind);
        if (node.Value != null)
            return value.Length > 0 ? node.Replace(raw,value) : raw.Remove(node.Start-2,node.Value.Length+3);
        if (value.Length == 0) return raw;
        int end = AlphaNodes.Read(raw).First(p => p.Kind == AlphaPart.Point).End;
        return raw.Insert(end,"~[" + value + "]");
    }

    AlphaStyle ScrubStyle(Note note,AlphaStyle style)
    {
        if (scrubNumber is not { } value || !selected.Contains(note)) return style;
        return scrubKey switch
        {
            "angle" => style with { Angle=value%360 },
            "alpha" => style with { Opacity=value },
            "sx" => style with { Size=new(value,style.Size.Y) },
            "sy" => style with { Size=new(style.Size.X,value) },
            _ => style
        };
    }

    AlphaPosition HeadPosition(AlphaPlayback alpha,Note note,double time)
    {
        if (scrubNumber is not { } value || scrubKey is not ("hs" or "radius" or "spawn" or "destroy") ||
            !selected.Contains(note)) return alpha.Position(note,time);
        if (scrubPositions.TryGetValue(note,out var current)) return current;
        return scrubPositions[note] = scrubKey switch
        {
            "hs" => alpha.PreviewPosition(note,time,rate:value),
            "spawn" => alpha.PreviewPosition(note,time,spawn:value),
            "destroy" => alpha.PreviewPosition(note,time,destroy:value),
            _ when note.Touch => alpha.Position(note,time) with { Radius=value,Tail=value,Judge=value },
            _ => alpha.Position(note,time)
        };
    }

    void QuickScrub(string key,string label,string value,int x,int y,double scale,double min,double max,
        Action<string> apply)
    {
        var name = key == scrubKey ? scrubPreview : value;
        bool hovered = Over(x+shiftX,y+shiftY,158,32);
        Box(x,y,158,32,hovered || key == scrubKey ? EditorTheme.Selected : EditorTheme.Input,1,5);
        Label(label,x+9,y+16,13,muted,true,max:78);
        Label(name,x+116,y+16,14,cyan,true,true,77);
        Hit(x,y,158,32,() =>
        {
            float origin = mouse.X;
            bool moved = false;
            if (!double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out double start)) start = 0;
            scrubKey = key;
            scrubPreview = value;
            ProjectCapture((point,shift,_) =>
            {
                float pixels = point.X-origin;
                if (Math.Abs(pixels) <= 2 && !moved) return;
                moved = true;
                string next = Number(Math.Clamp(Math.Round(start+pixels*scale*(shift ? .1 : 1),3),min,max));
                if (next == scrubPreview) return;
                scrubPreview = next;
                if (page==1 && key is "hs" or "alpha" or "sx" or "sy" or "angle" or "radius" or "spawn" or "destroy" &&
                    (selected.Count>256 || doc.ProjectLevel?.Source.Length>32768))
                {
                    if (Playing) Toggle();
                    scrubPositions.Clear();
                    scrubNumber = float.Parse(next,CultureInfo.InvariantCulture);
                }
                else PreviewAppearance(() => apply(next));
            },() =>
            {
                if (moved) apply(scrubPreview);
                else Input(label + " · 横拖微调，留空清除",value,apply);
            });
        });
    }

    void AppearanceControls(Note note)
    {
        if (propertyNote != note || propertySource != doc.ProjectLevel)
        {
            propertyNote = note;
            propertySource = doc.ProjectLevel;
            propertyValues = ProjectEditing.Properties(doc.Reference!,note);
        }
        if (doc.Reference!.Map.ToSource(note.Position)?.Source is { Kind:"repeat" } span &&
            doc.ProjectLevel!.Patterns.FirstOrDefault(p => p.Source == span.Start) is { } generated)
        {
            PatternControls(generated);
            return;
        }
        string Value(string key,string fallback) => propertyValues.GetValueOrDefault(key,fallback);
        Btn("⌄   Alpha 外观与规则",18,521,209,() => quickOpen=false,true,30,cyan,14);
        Btn("提取到层",234,521,108,ExtractLayer,false,30,cyan,14);
        Btn("假物件",18,558,77,() => Override("fake",note.VisualOnly ? "False" : "True"),note.VisualOnly,29,gold,13);
        Btn("D 键",101,558,68,() => ApplyAppearance(replace:n =>
        {
            if (n.Touch || n.Raw.Length == 0 || !char.IsAsciiDigit(n.Raw[0])) return n.Raw;
            return n.DKey ? n.Raw.Remove(1,1) : n.Raw.Insert(1,"d");
        }),note.DKey,29,cyan,13);
        Btn("借轨",175,558,72,() => Input("借轨 · 例 1-5[4:1]",note.Carrier ? note.Raw[(note.Raw.IndexOf("~[")+2)..^1] : "",
            route => ApplyAppearance(replace:n =>
            {
                int start = n.Raw.IndexOf("~[",StringComparison.Ordinal);
                string head = n.Carrier ? n.Raw[..start] : n.Raw;
                return route.Length > 0 ? head+"~["+route+"]" : head;
            })),note.Carrier,29,cyan,13);
        Btn("贴图",253,558,89,() => Input("贴图相对路径 · 留空移除",AlphaDecompiler.Texture(note.Raw) ?? "",
            path => ApplyAppearance(replace:n => Decorate(n.Raw,AlphaPart.Skin,path.Trim()))),
            AlphaDecompiler.Texture(note.Raw) != null,29,cyan,13);
        string[] palette = ["FF759B","FFAF60","FFE372","8CDD8E","66FFCC","77C8FF","BD9FFF","FFFFFF"];
        for (int i=0; i<palette.Length; i++)
        {
            string color = palette[i];
            int x = 18 + i*31;
            Box(x,596,26,23,color,1,4);
            if (color == Value("color","")) Box(x+6,605,14,4,ink);
            Hit(x,592,29,31,() => Override("color",color));
        }
        Btn("自选",267,594,75,() => Input("颜色 · RRGGBB",Value("color","FFFFFF"),
            s => Override("color",s.Trim().TrimStart('#') is { Length: > 0 } v ? v : null)),false,28,cyan,13);
        void Field(string key,string label,string fallback,bool right,int row,double scale,double min,double max)
            => QuickScrub(key,label,Value(key,fallback),right ? 184 : 18,629+row*39,scale,min,max,
                value => Override(key,string.IsNullOrWhiteSpace(value) ? null : value));
        Field("hs","流速","1",false,0,.02,-999,999);
        Field("alpha","不透明度","1",true,0,.008,0,1);
        string size = Value("size","1");
        void Scale(int axis,string value) => ApplyAppearance(fields =>
        {
            if (value.Length==0) { fields.Remove("size"); return; }
            if (!double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out double n) || !double.IsFinite(n))
                throw new FormatException("请输入有效的缩放数值");
            fields["size"] = AutomationEditing.Set("SIZE",fields.GetValueOrDefault("size","1"),axis,n);
        });
        QuickScrub("sx","缩放 X",Number(AutomationEditing.Read("SIZE",size,0)),18,668,.01,-16,16,v => Scale(0,v));
        QuickScrub("sy","缩放 Y",Number(AutomationEditing.Read("SIZE",size,1)),184,668,.01,-16,16,v => Scale(1,v));
        Field("angle","角度","0",false,2,.5,-3600,3600);
        if (note.Touch && !note.Noise && note.Zone != "C")
            QuickScrub("radius","触摸半径",Number(note.Alpha?.touchRadius ?? 0),184,707,.02,.01,20,
                v => ApplyAppearance(replace:n => n.Touch ? Decorate(n.Raw,AlphaPart.Radius,v) : n.Raw));
        else Field("spawn","出生半径","1.225",true,2,.02,-20,20);
        Field("destroy","终点半径","4.8",false,3,.02,-20,20);
        Btn("清除覆盖",184,746,158,() => ApplyAppearance(fields => fields.Clear()),false,32,cyan,14);
        Label("拖动数值微调    ·    Shift 精调",18,803,13,muted);
    }

    void WriteZonePattern(int direction)
    {
        if (!doc.IsProject) { Msg("请先使用图层面板升级为 Alpha+ 工程"); return; }
        var d = doc.Reference!.Difficulty;
        var clock = new ProjectClock(chart,(double)doc.FirstMilliseconds(doc.Level));
        string at = "@at " + clock.Place(Snap(Time)) + " ";
        string unit = zoneDivisor + ":1";
        string pattern = direction == 0
            ? new RepeatPattern(5,zoneDivisor,1,0,$"XC[{unit}]","CBEAD").Source
            : new RepeatPattern(8,zoneDivisor,1,direction,$"X{zoneRing}1[{unit}]").Source;
        string name = (direction == 0 ? "扩散" : direction > 0 ? "顺时针" : "逆时针") + " " + d.Layers.Length;
        doc.ApplyProjectSource(ProjectEditing.CreateLayer(d.Source,name,at + pattern,"group=\"噪域\", type=blockarea, syncBpm"));
        ReloadChart(doc.Reference?.Chart);
        layerPanel = true;
        repeatOffset = doc.ProjectLevel!.Patterns.LastOrDefault(p => p.Name == "@repeat")?.Source ?? -1;
        Msg("已新增噪域图案 · " + name);
    }

    void ProjectHomeCard()
    {
        Label("Alpha+",18,537,18,EditorTheme.Simai,true);
        Btn("文本   F6",236,521,106,() => RunCommand(Cmd.Simai),false,32,cyan,14);
        if (!doc.IsProject)
        {
            Btn("反编译为 Alpha+ 工程",18,570,324,Upgrade,true,40,cyan,16);
            Label("手动升级后可使用图层、曲线和内联属性。",18,640,14,muted,max:324);
            Label("普通谱保留标准保存格式。",18,670,14,muted);
            Btn("合并兼容叠加流",18,699,324,() => LayerMerge(false,true),false,36,cyan,15);
            return;
        }
        Btn(zoneBrush ? "退出笔刷" : "噪域笔刷",18,566,120,() =>
        {
            if (Playing) Toggle();
            zoneBrush = !zoneBrush || zoneRectangle;
            zoneRectangle = false;
            tool = 0;
        },zoneBrush,37,cyan);
        Btn("框选",144,566,64,() =>
        {
            if (Playing) Toggle();
            zoneRectangle = !zoneRectangle;
            zoneBrush = zoneRectangle;
            tool = 0;
        },zoneBrush && zoneRectangle,37,cyan,14);
        Btn("步长  1/" + zoneDivisor,215,566,127,() => NumberDialog("分拍 · 1 至 192",zoneDivisor,
            n => zoneDivisor = Math.Clamp((int)n,1,192)),false,37,cyan,14);
        Label("整圈写入   /   扫圈起始区域",18,631,14,muted,true);
        foreach (var (ring,i) in new[] {"A","B","D","E"}.Select((s,i) => (s,i)))
            Btn(ring + "1–8",18+i*83,650,75,() =>
            {
                zoneRing = ring;
                ShowPopup(ring + " 区",[
                    new("用作扫圈起始区域",() => zoneRing=ring),
                    new("整圈同拍写入",() => PlaceZones(Enumerable.Range(1,8).Select(j => ring+j)))
                ],mouse);
            },zoneRing == ring,35,cyan,14);
        Btn("顺时针",18,699,99,() => WriteZonePattern(1),false,35,cyan,14);
        Btn("逆时针",124,699,99,() => WriteZonePattern(-1),false,35,cyan,14);
        Btn("中心扩散",230,699,112,() => WriteZonePattern(0),false,35,cyan,14);
        if (repeatOffset >= 0 && !zoneBrush && doc.ProjectLevel?.Patterns.FirstOrDefault(p => p.Source == repeatOffset && p.Name == "@repeat") is { } latest)
        {
            PatternStep(latest,18,743);
            Btn("编辑图案",184,743,158,() => EditPattern(latest),false,32,gold,14);
        }
        else Label(zoneBrush ? $"{(zoneRectangle ? "拖框选触区" : "划过触区 · Shift 框选")}，松开写入  ·  {paintedZones.Count}/33" :
            "选择区域后可扫圈，双击图层名称重命名",18,764,14,zoneBrush ? cyan : muted,max:324);
        Btn("编译选项",18,784,142,LayerOptions,false,34,cyan,14);
        Btn("查看物理流",167,784,175,StreamMenu,false,34,cyan,14);
    }

    void PaintZones(Vector2 point)
    {
        Vector2 p = AlphaLocal(point);
        if ((p-centre).Length <= R*1.04f) paintedZones.Add(SensorAt(p).Name);
    }

    bool ProjectDiscDown()
    {
        if (full || Playing || page != 1 || !doc.IsProject || alphaDesk != null || session != null ||
            extensionShelf != null || pending.Active || (DiscPointer-centre).Length > R*1.22f) return false;
        if (zoneBrush)
        {
            var last = mouse;
            if (ShiftDown || zoneRectangle)
            {
                choosingZones = true;
                rectangleOrigin = rectangleEdge = AlphaLocal(mouse);
                paintedZones.Clear();
                ProjectCapture((point,_,_) =>
                {
                    rectangleEdge = AlphaLocal(point);
                    paintedZones.Clear();
                    float a = Math.Min(rectangleEdge.X,rectangleOrigin.X), b = Math.Min(rectangleEdge.Y,rectangleOrigin.Y);
                    float w = Math.Abs(rectangleEdge.X-rectangleOrigin.X), h = Math.Abs(rectangleEdge.Y-rectangleOrigin.Y);
                    foreach (var zone in Sensor.All)
                    {
                        float x = centre.X + R * zone.Centre.X, y = centre.Y + R * zone.Centre.Y;
                        if (x >= a && x <= a+w && y >= b && y <= b+h) paintedZones.Add(zone.Name);
                    }
                    if (w+h < 6) PaintZones(point);
                },() => PlaceZones(paintedZones));
                return true;
            }
            paintedZones.Clear();
            PaintZones(mouse);
            ProjectCapture((point,_,_) =>
            {
                int count = Math.Clamp((int)(Vector2.Distance(point,last)/Math.Max(1,R*.04f))+1,1,160);
                for (int i=1;i<=count;i++) PaintZones(last+(point-last)*(i/(float)count));
                last = point;
            },() => PlaceZones(paintedZones));
            return true;
        }
        if (focus is not { } note || LayerLocked(note.Stream)) return false;
        foreach (var handle in alphaHandles.OrderBy(t => Vector2.Distance(t.Position,DiscPointer)))
        {
            if (Vector2.Distance(handle.Position,DiscPointer)>20) break;
            var node = handle.Node;
            nodePreview = note.Raw;
            ProjectCapture((point,shift,_) =>
            {
                var p = AlphaLocal(point);
                var r = (p-centre).Length/R;
                var zone = SensorAt(p);
                string value = node.Kind switch
                {
                    AlphaPart.Orbit => r<.18f ? "0" : r>.93f ? "9" : HalfLane(p).ToString(),
                    AlphaPart.CodePoint => Lane(p).ToString(),
                    AlphaPart.Radius => Number(Math.Round(Math.Clamp(r*4.8,.01,20),shift ? 1 : 2)),
                    _ when node.Value.EndsWith('d') => HalfLane(p)+"d",
                    _ when r < .92f || note.Touch && node.Start == 0 => zone.Name,
                    _ => Lane(p).ToString()
                };
                nodePreview = node.Kind == AlphaPart.Radius ? Decorate(note.Raw,AlphaPart.Radius,value) : node.Replace(note.Raw,value);
                PreviewAppearance(() => ApplyAppearance(replace:_ => nodePreview));
            },() => { if (nodePreview != null && nodePreview != note.Raw) ApplyAppearance(replace:_ => nodePreview); });
            return true;
        }
        return false;
    }

    void PlaceZones(IEnumerable<string> zones)
    {
        var cells = zones.Distinct().ToArray();
        if (cells.Length == 0) return;
        if (LayerLocked(EditStream)) throw new FormatException("请先解锁图层");
        string raw = string.Join('/',cells.Select(k => "X" + k + "[" + zoneDivisor + ":1]"));
        string source = doc.Reference!.Difficulty.Source;
        string point = new ProjectClock(chart,(double)doc.FirstMilliseconds(doc.Level)).Place(Snap(Time));
        doc.ApplyProjectSource(ProjectEditing.CreateLayer(source,"笔刷 " + projectLayers.Length,
            "@at " + point + " {" + zoneDivisor + "}" + raw + ",","group=\"噪域\", type=blockarea, syncBpm"));
        composeStream = allStreams;
        activeLayer = soloLayer = -1;
        ReloadChart(doc.Reference?.Chart);
        Msg("同拍写入 " + cells.Length + " 个触区");
    }

    void ProjectGuides()
    {
        alphaHandles.Clear();
        if (Playing || full || page != 1 || !doc.IsProject) return;
        if (zoneBrush)
        {
            if (choosingZones)
            {
                float x = Math.Min(rectangleEdge.X,rectangleOrigin.X), y = Math.Min(rectangleEdge.Y,rectangleOrigin.Y);
                float w = Math.Abs(rectangleEdge.X-rectangleOrigin.X), h = Math.Abs(rectangleEdge.Y-rectangleOrigin.Y);
                Box(x,y,w,h,cyan,.12f);
                Box(x,y,w,2,cyan); Box(x,y+h,w,2,cyan);
                Box(x,y,2,h,cyan); Box(x+w,y,2,h,cyan);
            }
            foreach (string key in paintedZones)
            {
                Vector2 at = key == "C" ? centre : KeyAt(key[1]-'0',key[..1]);
                HighlightSensor(SensorAt(at),cyan,.6f);
            }
            if ((DiscPointer-centre).Length<=R) HighlightSensor(SensorAt(DiscPointer),gold,.6f);
            return;
        }
        if (focus is not { } n || selected.Count != 1 || !quickOpen || LayerLocked(n.Stream)) return;
        string raw = nodePreview ?? n.Raw;
        var nodes = AlphaNodes.Read(raw);
        if (n.Touch && !n.Noise && n.Zone != "C")
        {
            var radius = nodes.FirstOrDefault(p => p.Kind == AlphaPart.Radius);
            var dist = float.TryParse(radius.Value,NumberStyles.Float,CultureInfo.InvariantCulture,out float r)
                ? r/4.8f : (KeyAt(n.Lane,n.Zone)-centre).Length/R;
            Ring(centre.X,centre.Y,R*dist,"67BDFF",2,.75f);
            var pad = centre + Vector2.Normalize(KeyAt(n.Lane,n.Zone)-centre)*R*dist;
            alphaHandles.Add((new(AlphaPart.Radius,0,"",0),pad));
            Dot(pad.X,pad.Y,8,"67BDFF");
        }
        if (!nodeEdit || n.Slides.Count == 0) return;
        foreach (var node in nodes)
        {
            Vector2 p;
            if (node.Kind == AlphaPart.Orbit)
            {
                int id = node.Value[0]-'0';
                p = id is 0 or 9 ? centre : OnDisc(Geometry.Axis(id,true),.53806f);
                Ring(p.X,p.Y,R*(id == 9 ? 1 : id == 0 ? .38268f : .46194f),gold,2,.68f);
            }
            else if (node.Kind == AlphaPart.CodePoint) p = KeyAt(node.Value[0]-'0',"",node.Code=='B' ? .414214f : 1);
            else if (node.Kind == AlphaPart.Point && SlidePathParser.TryReadPosition(node.Value,0,out var loc,out _)) p = OnDisc(Geometry.Pad(loc));
            else continue;
            alphaHandles.Add((node,p));
            Dot(p.X,p.Y,11,ink);
            Ring(p.X,p.Y,11,node.Kind == AlphaPart.Orbit ? gold : cyan,3);
            Dot(p.X,p.Y,4,bright);
        }
    }
}
