using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using MaiEditor;
using MaiEditor.Collaboration;

static class AlphaProjectTests
{
    public static void Run(Action<bool,string> check)
    {
        var guide = Path.Combine("helloagents","wiki","Alpha-Project.md");
        if (File.Exists(guide))
        {
            var examples = File.ReadAllText(guide).Split("```simai").Skip(1).Select(s => s.Split("```")[0].Trim()).ToArray();
            check(examples.Length >= 5,"工程指南提供可试写示例");
            foreach (var sample in examples)
                check(AlphaCompiler.Compile(sample).Verified,"工程指南示例可编译并通过回读");
        }
        var motionBase = AlphaCompiler.Expand("(120){4}1,2h[4:2],E").Chart;
        var animated = new AlphaPlayback(motionBase);
        var holdHead = motionBase.Notes.Single(n=>n.IsHold);
        var baseline = animated.Position(holdHead,350);
        var dragged = animated.PreviewPosition(holdHead,350,.65f,-1.5f,3.2f);
        var committed = AlphaCompiler.Expand("(120){4}1,2h[4:2]{hs=0.65,spawn=-1.5,destroy=3.2},E").Chart;
        check(dragged == new AlphaPlayback(committed).Position(committed.Notes.Single(n=>n.IsHold),350) &&
            baseline!=dragged && baseline==animated.Position(holdHead,350),"拖动局部预览与提交结果一致且不改入画缓存");
        var original = "(150){4}1,\n@{8}<FAKE*True><ALPHA*tapline=0>3,\n2,,E";
        var imported = AlphaDecompiler.Import(original, 125);
        check(imported.Verified && imported.PhysicalStreams == 1 && imported.Difficulty.Source.Contains("@at") &&
            imported.Difficulty.Source.Contains("{fake,alpha.tapline=0}"), "单音叠加流内联属性往返");
        var inline = AlphaCompiler.Compile("(120){4}1{color=FF4466,hs=0.5,fake}/3{spawn=-4.8,angle=45}/5{alpha=(0,1,4:1,easeout)},E");
        check(inline.Chart.Notes.Count == 3 && inline.Chart.Notes.Count(n => n.Each) >= 2 && inline.PhysicalStreams == 3 &&
            inline.Chart.Notes.Count(n => n.VisualOnly) == 1, "同拍多样式物件有独立属性 " + inline.Text + " " + string.Join(",",inline.Chart.Notes.Select(n => (n.Each,n.VisualOnly))));
        var span = AlphaCompiler.Compile("(120){4}@span [BLOOM(0.8,in=8:1,out=4:1),ZOOM(1.09,in=4:1,out=4:1),MOVE(0.08,0,in=4:1,out=4:1)] {1,2,,}3,E");
        check(span.Difficulty.Clips.Length == 3 && span.Difficulty.Clips.All(c => c.Mode == "Span" && c.EndBeat == 3) &&
            span.Text.Contains("<MOVE*(False,4:1)>"), "区间配对和结束时间");
        const string envelope = "(120){4}<MOVE*(True,0.1,0,True)><BLOOM*(True,0.8,8:1)>1,,(240)2,,<MOVE*(False,True)><BLOOM*(False,4:1)>3,E";
        var map = new Codec().Parse(envelope,0);
        var pairs = AlphaClip.Read(map).Where(c => c.Paired).ToArray();
        check(pairs.Length == 2 && pairs[1] is { Length:1500, FadeIn:250, FadeOut:250 }, "滤镜配对使用开关两处的独立 BPM");
        string fade = pairs[0].Edit(envelope,map,0,ClipHandle.FadeIn,0,250,4);
        string release = pairs[0].Edit(envelope,map,0,ClipHandle.FadeOut,0,250,4);
        check(fade.Contains("0.1,0,8:1,True") && release.Contains("False,4:1,True") &&
            new Codec().Parse(fade,0).Errors.Count == 0 && new Codec().Parse(release,0).Errors.Count == 0, "斜坡手柄保留 PV 标志");
        var cut = new Codec().Parse(pairs[1].Edit(envelope,map,0,ClipHandle.Tail,0,1000,4),0);
        var trim = new Codec().Parse(pairs[1].Edit(envelope,map,0,ClipHandle.Head,500,1000,4),0);
        check(AlphaClip.Read(cut).First(c => c.Token.Name == "BLOOM").End == 1000 &&
            AlphaClip.Read(trim).First(c => c.Token.Name == "BLOOM") is { Start:500, End:1500 }, "拖动任一端保留另一端");
        var layer = AlphaCompiler.Compile("(120){4}1,,,,(240)2,E\n@layer \"高潮噪域\" [group=\"背景演出\", type=blockarea, hs=999, syncBpm] {\n@at 5:1 {16} XC[16:60],\n@at 17:1 {16} XD1[16:1]/XD2[16:1],,}");
        check(layer.Difficulty.Layers.Length == 2 && layer.Chart.Notes.Count == 5 &&
            Math.Abs(layer.Chart.Notes[2].Time - 5000) < .0001, "图层跟随变速和小节拍");
        check(layer.PhysicalStreams == 0 && layer.Text.Contains("<HS*blockarea=999>"), "噪域通过校验再合入主谱 " + layer.Notice);
        var separate = AlphaCompiler.Compile(layer.Difficulty.Source,options:new(TypeLiftNoise:false));
        check(separate.PhysicalStreams == 1, "允许保留噪域轨");
        foreach (var preset in EffectLibrary.BuiltIn)
        {
            var built = AlphaCompiler.Expand("(120){4}1,2,3,4,E\n"+EffectLibrary.Call(preset.Id,2,1.5));
            var pattern = built.Difficulty.Patterns.Single();
            check(EffectLibrary.Scale(pattern)==1.5 && pattern.Beat==2 &&
                built.Chart.Alpha!.Tokens.Count(t => t.Command!=null)==preset.Events.Length, "内置演出宏 "+preset.Name);
            var locked = built with { Difficulty = built.Difficulty with { Layers = [built.Difficulty.Layers[0] with { Locked = true }] } };
            bool blocked = false;
            try { EffectLibrary.Ungroup(locked,pattern,0); } catch (FormatException) { blocked = true; }
            check(blocked,"锁定图层不可从宏轨改写");
            var loose = AlphaCompiler.Expand(EffectLibrary.Ungroup(built,pattern,0));
            check(loose.Text==built.Text && !loose.Difficulty.Source.Contains("@preset"),"宏解组等价 "+preset.Name);
        }
        var custom = EffectLibrary.Load(EffectLibrary.Store([new("intro","开场",[new(0,"<ZOOM*(True,1.2,4:1)>"),new(3,"<ZOOM*(False)>")])]));
        var customChart = AlphaCompiler.Expand("(120){4}1,E\n@preset intro(at=2:1,scale=0.5)",0,null,custom);
        check(customChart.Difficulty.Patterns[0] is { Beat:4,EndBeat:5.5 } && customChart.Text.Contains("1.2,8:1"),
            "用户演出宏整体缩放同时影响事件间距与渐变");
        string stepEvent=pairs[1].ChangeMode(envelope,map,0,"Step",4);
        string instant=pairs[1].ChangeMode(envelope,map,0,"Instant",4);
        check(stepEvent.Contains("<BLOOM*(True,0.8)>") && !stepEvent.Contains("<BLOOM*(False") &&
            instant.Contains("<BLOOM*(Instant,0.8,4:3)>"),"三态互转同时保留强度与时长");
        var spatial = AlphaClip.Read(new Codec().ParseAlpha("(120){4}<SHAKE*(True,0.5,12,,8:1)><SIZEV*tap=((1,1),(1,2),4:1,easein,3)><TEXT*(\"空\",4:1,x=0.25)>1,E",0))
            .Select(c=>AlphaSpatial.Read(c.Token)).ToArray();
        check(spatial[0]!.Write(.7,90)=="<SHAKE*(True,0.7,12,90,8:1)>" && spatial[0]!.Write(.5,0,true).Contains("12,,8:1"),
            "方向手柄保留振动频率和过渡");
        check(spatial[1]!.Write(-1,2).Contains("tap=((1,1),(-1,2),4:1,easein,3)") &&
            spatial[2]!.Write(56).Contains("x=0.25,size=56"),"终点尺寸反转与字幕字号保留位置");
        var automatic=AlphaCompiler.Expand("(120){4}<SV*tap=0.5,slide=1>1,2,<SV*tap=1>3,E");
        var targetLane=automatic.Difficulty.Automations.Single(c=>c.Target=="tap");
        var rebuilt=AlphaCompiler.Expand(AutomationEditing.Save(automatic,targetLane,AutomationEditing.Wave("变速呼吸",0,4),0));
        check(rebuilt.Difficulty.Source.Contains("<SV*slide=1>") && rebuilt.Difficulty.Source.Contains("SV[target=tap]") &&
            rebuilt.Difficulty.Automations.Single(c=>c.Target=="tap").Points.Length==3,"自动化提升保留其它通道");
        var picture=AlphaCompiler.Expand("(120){4}1,E\n@at 4b 1~[a.png]{fake,alphav=[0,1@1b,0@2b]}");
        var fadeLane=picture.Difficulty.Automations.Single();
        var revised=AlphaCompiler.Expand(AutomationEditing.Save(picture,fadeLane,
            AutomationEditing.Wave("渐隐渐现",0,3),0));
        check(revised.Difficulty.Source.Contains("sineinout") && !revised.Difficulty.Source.Contains("@curve") &&
            revised.Chart.Notes.Count==2,"单张贴图曲线写回内联序列");
        check(AutomationEditing.Set("COLOR","FF0000",1,.5)=="FF8000" && AutomationEditing.Set("SIZE","2",1,-1)=="(2,-1)",
            "颜色和尺寸分通道编辑");
        var oldChannel = new AlphaChannel("<ALPHA*tap=0.6,slide=(0.2,0.8,4:1,linear)>");
        var mixed = AlphaArgument.Parse("<ALPHA*tap=0.6,slide=(0.2,0.8,4:1,linear)>");
        check(AlphaChannel.EntryOf(mixed,mixed.Single(a=>a.Label=="缓动"))==1,"首项静态、次项过渡的缓动定位");
        var newChannel = new AlphaChannel(oldChannel.Ease(1,"easein",3));
        check(newChannel.ToggleLive()=="<ALPHAV*tap=0.6,slide=(0.2,0.8,4:1,easein,3)>" &&
            newChannel.ToggleCurve(1)=="<ALPHA*tap=0.6,slide=0.2>", "定向通道的实时、缓动和幂次切换");
        check(new AlphaChannel(oldChannel.ToggleCurve(0)).ToggleCurve(0)=="<ALPHA*tap=0.6,slide=(0.2,0.8,4:1,linear)>" &&
            oldChannel.SetTarget(0,"hold",true).Contains("hold=0.6"),"静态过渡互转保留其它目标");
        var stackA = new Codec().ParseAlpha("(120){4}1~[a.png]/2~[b.png],E",0);
        var stackB = new Codec().ParseAlpha("(120){4}2~[b.png]/1~[a.png],E",0);
        var swapped = EquivalenceVerifier.Compare(stackA,stackB);
        check(!swapped.Equal && swapped.Reason.Contains("遮挡顺序"),"拒绝同时可见的贴图调换层叠顺序");
        var sourceMap = AlphaCompiler.Expand("(120){4}@span [BLOOM(0.5,in=8:1,out=4:1)] {1,2,}3,4,E\n@preset breath(at=8b)");
        var firstSpan = AlphaClip.Read(sourceMap.Chart).First(c => c.Token.Name=="BLOOM");
        string shortened = firstSpan.Edit(sourceMap.Text,sourceMap.Chart,0,ClipHandle.Head,500,500,4);
        var mappedEdit = ProjectEditing.RewriteEvents(sourceMap,new Codec().Parse(shortened,0),0,[]);
        check(mappedEdit != null && mappedEdit.Difficulty.Source.Contains("@preset breath") &&
            mappedEdit.Difficulty.Source.Contains("@event") && !mappedEdit.Difficulty.Source.Contains("@span"),"仅拆开编辑的区间，保留周边宏");
        var curve = AlphaCompiler.Compile("(120){4}1,E\n@curve \"主谱\" SV { @at 16:1 => 1.0 --(expoout)--> @at 18:1 => 0.25\n@at 18:1 => 0.25 --(step)--> @at 20:1 => 1.0 }");
        check(curve.Difficulty.Automations.Single().Points.Length == 3 &&
            curve.Difficulty.Automations[0].Points[1].Beat == 68 && curve.Text.Contains("expoout"), "自动化小节拍、相邻端点与阶跃");
        var macro = AlphaCompiler.Compile("(120){4}@macro drop_hit(amp=1.0) { <ZOOM*(Instant, 1 + 0.12*amp, 8:1)> <BLOOM*(Instant, 1.2*amp, 8:1)> <SHAKE*(Instant, 0.6*amp, 18, 8:1)> }\n@use drop_hit(1.2) 1b/5b,\n@repeat(7, step=16:1, rotate=+1) { XD3[16:1]/XE3[16:1] }\nE");
        check(macro.Difficulty.Patterns.Length == 2 && macro.Text.Contains("1.144") && macro.Chart.Notes.Count == 16 &&
            macro.Chart.Notes[^1].Raw.StartsWith("XE1"),"有限表达式与旋转七圈");
        var expansion = AlphaCompiler.Expand("(120){4}1,E\n@layer \"扩散\" [syncBpm] { @at 2:1 @repeat(5, step=16:1, rings=CBEAD) { XC[16:1] } }");
        var motif=expansion.Difficulty.Patterns.Single();
        var retimed=RepeatPattern.Read(motif.Raw).Retime(8,1);
        var faster=AlphaCompiler.Expand(retimed.Apply(expansion.Difficulty,motif));
        check(faster.Chart.Notes.Count(n=>n.Noise)==33 && faster.Chart.Notes[^1].Time==3000 &&
            faster.Chart.Notes[^1].Raw.Contains("8:1"),"扩散图案覆盖 33 触区，可整体调速");
        var loosePattern=AlphaCompiler.Expand(retimed.Apply(faster.Difficulty,faster.Difficulty.Patterns.Single(),true));
        check(loosePattern.Difficulty.Patterns.Length==0 && EquivalenceVerifier.Compare(faster.Chart,loosePattern.Chart).Equal,
            "重复图案解组保持物件与时间");
        var withAlias=AlphaCompiler.Expand("@sprite star=\"image/a.png\"\n(120){4}1,E\n@at   1b\t2~[$star]{fake}");
        string kept=ProjectEditing.Modify(withAlias,[withAlias.Chart.Notes[^1]],replace:n=>"2d"+n.Raw[1..]);
        check(kept.Contains("2d~[$star]") && AlphaCompiler.Expand(kept).Chart.Notes[^1].DKey,
            "共享贴图物件修改键位不丢别名");
        var originalPicture = withAlias.Chart.Notes[^1];
        var copy = AlphaCompiler.Expand(ProjectEditing.Modify(withAlias,[originalPicture],duplicate:true));
        var copied = ProjectEditing.EditedSelection(withAlias,copy,[originalPicture],true);
        check(copied.Count == 1 && copied[0].Stream != originalPicture.Stream &&
            ProjectEditing.Modify(copy,copied,replace:_=>"").TrimEnd()==withAlias.Difficulty.Source,
            "原位复制保留共享贴图，删除只改新实例");
        var chord = AlphaCompiler.Expand("(120){4}12/3{fake}/4{angle=45},E\n@macro light(){<INVERT*(True,1)>}");
        var simpler = AlphaCompiler.Expand(ProjectEditing.Modify(chord,chord.Chart.Notes.Where(n=>n.Lane is 2 or 3),replace:_=>""));
        check(simpler.Chart.Notes.Count == 2 && simpler.Difficulty.Source.Contains("1/4{angle=45}") &&
            simpler.Difficulty.Source.Contains("@macro light"),"跨选区删除保留邻居内联属性和宏");
        var adjacent = AlphaCompiler.Expand("(120){4}12/3d,4d/56,E");
        var islands = ProjectEditing.Modify(adjacent,adjacent.Chart.Notes.Where(n=>n.Lane is 2 or 5),replace:_=>"");
        check(islands.Contains("1/3d,4d/6"),"连写数字和 D 键相邻时双向保留分隔符");
        check(Edits.Replace(adjacent.Text,adjacent.Chart.Notes.First(n=>n.Lane==2),"").Contains("1/3d"),
            "单次删除也保留连写数字和 D 键的分隔符");
        const string manyIcons = "(120){4}1~[sky/cloud.png],2~[sky/cloud.png],\n"+
            "@{8}3~[sky/cloud.png],4~[sea/cloud.png],\n|| 9~[sky/cloud.png]\n5,E";
        var icons = AlphaDecompiler.Import(manyIcons);
        check(icons.SpritePaths.Count == 1 && icons.Difficulty.Source.Split("~[$img1]").Length == 4 &&
            icons.Difficulty.Source.Contains("|| 9~[sky/cloud.png]") && icons.Text.Contains("4~[sea/cloud.png]"),
            "主谱与多物件叠加流共用单个贴图定义，保留其他路径与注释 " + icons.Difficulty.Source);
        var icon = icons.Chart.Notes.Single(n=>n.Lane==3);
        var third = AlphaCompiler.Expand(ProjectEditing.Modify(icons,[icon],replace:n=>"3d"+n.Raw[1..]));
        check(third.Difficulty.Source.Contains("3d~[$img1]") && third.Chart.Notes.Count==5,
            "主谱和具名层中的别名长度不影响反向定位");
        var changedIcons = AlphaCompiler.Expand(ProjectEditing.ReplaceSprite(third,"sky/cloud.png","sky/circle.jpg"));
        check(changedIcons.Difficulty.Source.Split("~[$img1]").Length == 4 &&
            changedIcons.Chart.Notes.Count(n=>AlphaDecompiler.Texture(n.Raw)=="sky/circle.jpg")==3 &&
            changedIcons.Difficulty.Source.Contains("|| 9~[sky/cloud.png]"),"统一更换贴图只替换对应路径");
        var literal = AlphaCompiler.Expand("(120){4}1~[$letter.png],E");
        check(literal.Text.Contains("~[$letter.png]"),"文件名允许以美元符开头");
        var expanded = AlphaCompiler.Expand(macro.Difficulty.Source);
        var preview = new ProjectScriptView(expanded,macro);
        var editView = new ProjectScriptView(expanded);
        var repeated = macro.Chart.Notes[^1];
        var mapped = preview.Locate(repeated.Position);
        check(mapped.HasValue && Math.Abs(mapped.Value.Time-repeated.Time) < .001 &&
            preview.Position(mapped.Value)==repeated.Position, "F6 按时间和物件区分同一图案的不同迭代");
        var sourcePos = editView.Position(mapped!.Value);
        check(editView.Locate(sourcePos) == mapped && editView.At(repeated.Time+.01).Length > 0,
            "F6 切换视图保留迭代并高亮源码");
        check(ProjectScriptView.NativeOffset("1\r\n2,\r\n3",5)==7,"双视图换行定位");
        var suggestion = new SimaiBuffer("@lay",4);
        var option = SimaiCompletion.At(suggestion,plus:true);
        check(option?.Choices[0].Label == "@layer" && SimaiCompletion.At(suggestion) == null, "Alpha+ 补全隔离普通谱");
        option!.Apply(suggestion,0);
        check(suggestion.Syntax.At(1)==SimaiKind.Stream && AlphaCompiler.Expand(suggestion.Text).Chart.Notes.Count==1,
            "图层补全示例可直接编译");
        check(SimaiCompletion.At(new SimaiBuffer("1{ang",5),plus:true)?.Choices.First().Example=="angle=45","行内外观补全");
        var clock = new ProjectClock(curve.Chart);
        check(clock.Parse("1:1") == 0 && clock.Parse("5:1") == clock.Parse("16b") &&
            clock.Parse("1:2.5") == 750, "从第一小节第一拍和绝对零拍计数");
        var plain = AlphaCompiler.Compile("(120){4}1,\n@{4}2h[4:1],\n@{4}3h[4:1],\nE");
        check(plain.PhysicalStreams == 0 && plain.Chart.Notes.Count == 3, "普通叠加流收回主谱 " + plain.Notice);
        var baseMap = AlphaCompiler.Expand("(120){4}<COLOR*FF0000>1/2,3,E");
        var extracted = ProjectEditing.Extract(baseMap.Text,0,[baseMap.Chart.Notes[0]]);
        check(extracted.Contains("@*") && extracted.Split("<COLOR*FF0000>").Length == 3, "选区提取继承原有外观");
        var edited = AlphaCompiler.Compile(ProjectEditing.Modify(baseMap,[baseMap.Chart.Notes[0]],attrs => attrs["angle"] = "20"));
        check(edited.Chart.Notes.Count == 3 && edited.Text.Contains("<ANGLE*20>"),"选中单音写回增强语法");
        var editor = new Document("&inote_5=(120){4}1,E");
        editor.UpgradeProject();
        const string firstLayer = "@layer \"灯光\" [group=\"后场\"] { @at 2b 3, }";
        const string secondLayer = "@layer \"字幕\" [syncBpm] { @at 3b 4, }";
        editor.ApplyProjectSource("(120){4}1,E\n"+firstLayer+"\n"+secondLayer);
        var lights = editor.ProjectLevel!.Layers[1];
        editor.ChangeLayer(lights.Id, l => l with { Locked = true, Color="A1B2C3" });
        editor.GroupLayers([lights.Id],"前场");
        editor.CollapseGroup("前场",true);
        check(editor.ProjectLevel!.Layers[1].Collapsed,"图层分组折叠");
        editor.Undo();
        check(!editor.ProjectLevel!.Layers[1].Collapsed,"折叠状态可撤销");
        editor.Undo(true);
        string labels = editor.ProjectLevel!.Source;
        check(labels.Contains("group=\"前场\"") && labels.Contains("labelcolor=A1B2C3"),"面板分组与色标回写增强源码");
        string header = labels.Split('\n')[1];
        editor.ApplyProjectSource("(120){4}1,E\n"+secondLayer+"\n@layer \"新增\" { 5, }\n"+header);
        var moved = editor.ProjectLevel!.Layers;
        check(moved[3].Id==lights.Id && moved[3].Locked && moved[3].Collapsed && moved[3].Group=="前场" && !moved[1].Locked &&
            moved.Select(l=>l.Id).Distinct().Count()==4,"调序和插入后保留原图层标识与锁定状态");
        editor.ApplyProjectSource(editor.ProjectLevel.Source.Replace("前场","侧翼").Replace("A1B2C3","BBDD22"));
        var reloaded = new Document(editor.PlayerText);
        reloaded.AttachProject(editor.PrepareSave().Companion!);
        check(reloaded.ProjectLevel!.Layers.Single(l=>l.Id==lights.Id) is { Name:"灯光",Color:"BBDD22",Group:"侧翼",Locked:true,Collapsed:false },
            "手改增强源码的图层属性可跨保存恢复");
        var shifted = AlphaCompiler.Expand(ProjectEditing.OffsetLayers(layer.Difficulty,[layer.Difficulty.Layers[1].Id],2));
        check(shifted.Chart.Notes[2].Time == 5500,"按拍移动整层");
        var color = AlphaCompiler.Compile("(120){4}1,\n@{4}<COLOR*FF0000>3,\n,,,,,,\n@{4}<HS*2>5,\nE");
        check(color.PhysicalStreams == 1 && color.Text.Contains("<COLOR*NULL>") && !color.Text.Contains("<ALPHA*NULL>"),
            "不同生命周期复用并只复位脏通道 " + color.Notice);
        var simultaneous = AlphaCompiler.Compile("(120){4}1,\n@{4}<HS*each=2>3,\n@{4}<HS*each=2>5,\nE");
        check(simultaneous.PhysicalStreams == 2, "流内 Each 守卫");
        var states = AlphaCompiler.Expand("(120){4}<FAKE*True><FAKE*tap=False>1,\n" +
            "@{4}<FAKE*True>2,<FAKE*False>3,\n" +
            "<FAKE*tap=True>4,<FAKE*tap=False><FAKE*tap=True>5,<FAKE*tap=False>6,E");
        check(states.Chart.Notes.OrderBy(n=>n.Position).Select(n=>n.VisualOnly).SequenceEqual([false,true,false,true,true,false]),
            "假物件按时间、流和目标索引，同拍后写生效且显式 False 可覆盖全局 True");
        var duplicate = AlphaCompiler.Expand("(120){4}<ALPHAV*0.5><ANGLEV*15>1,\n@{4}<ALPHAV*0.5><ANGLEV*15>2,\nE").Chart.Alpha!;
        check(duplicate.Opacities.Count==2 && duplicate.Angles.Count==2 &&
            duplicate.Opacities[0].time==0 && duplicate.Opacities[1].time==.5 &&
            duplicate.Angles[0].streamIndex==0 && duplicate.Angles[1].streamIndex==1 &&
            duplicate.Angles[0].sourcePosition!=duplicate.Angles[1].sourcePosition,"常量复用仍有独立时间、流和位置");
        var fake = AlphaCompiler.Compile("(120){4}1,\n@{4}<FAKE*tap=True>3,\n,,,,,,,,\n@{4}<FAKE*True>4~[same.png],\nE");
        check(fake.Chart.Notes.Count(n => n.VisualOnly) == 2 && fake.Notice.Length == 0, "定向 FAKE 复位不能覆盖后续贴图的假物件标记");
        // 按 573 的 16 分音符 D/E 扫圈构造 26 条独立噪域流，不引入曲包资源。
        var sweep = new StringBuilder("(120){16}1,\n");
        for (int i=0;i<26;i++)
            sweep.Append($"@{{16}}<HS*999>XD{1+i%8}[16:1]/XE{1+i%8}[16:1],\n,");
        var noise = AlphaCompiler.Compile(sweep.Append('E').ToString());
        check(noise.Verified && noise.PhysicalStreams == 0 && noise.Chart.Notes.Count == 53 &&
            noise.Chart.Notes.Where(n => n.Noise).All(n => n.Time % 125 == 0), $"573 同型的 26 流噪域合入主谱 {noise.OriginalStreams}→{noise.PhysicalStreams}，物件 {noise.Chart.Notes.Count} {noise.Notice}");
        var keepNoise = AlphaCompiler.Compile(sweep.ToString(),options:new(TypeLiftNoise:false));
        check(keepNoise.Verified && keepNoise.PhysicalStreams > 0 && keepNoise.Chart.Notes.Count == noise.Chart.Notes.Count,
            "关闭噪域提升时保留独立层");
        var stress = new StringBuilder("(120){16}1,\n");
        for (int i=0;i<6393;i++) stress.Append($"@{{16}}<FAKE*True>{i%8+1}~[image/{i%8}.png],\n,");
        var mass = AlphaCompiler.Compile(stress.Append('E').ToString());
        check(mass.OriginalStreams == 6393 && mass.Verified && mass.PhysicalStreams < 100 &&
            mass.OutputInReferenceOrder.Count == 6394 && mass.OutputInReferenceOrder.Skip(1).Select((n,i) =>
                n.Time == (i+1)*125 && n.Raw == $"{i%8+1}~[image/{i%8}.png]" && n.VisualOnly).All(equal => equal),
            "6393 流合成贴图逐物件精确校验 "+mass.PhysicalStreams+" "+mass.Notice);
        var once = AlphaCompiler.Compile("(120){4}1,\n@{4}<SV*-1>3,\n,,,,,,,,\n@{4}<SPAWNMODE*Once>5,\nE");
        check(once.PhysicalStreams == 2,"负 SV 与 Once 历史隔离");
        const string pseudoSource = "(120){16}\n@*{8}<HS*1000>{16}<SV*0>,\u0060<FAKE*True><COLOR*FFFFFF>D8,  *@  @*{8}<HS*2>3,*@\n@{16},\u0060<FAKE*True><COLOR*FFFFFF>D4,\n1,2,E";
        var pseudoImported = AlphaDecompiler.Import(pseudoSource);
        var pseudoPacked = AlphaCompiler.Compile(pseudoImported.Difficulty.Source);
        check(pseudoImported.Verified && pseudoPacked.Verified &&
            pseudoImported.Difficulty.Source.Contains("D8{hs=1000,sv=0,fake,color=FFFFFF}") &&
            pseudoImported.Difficulty.Source.Contains("@at 0.28125b D4{fake,color=FFFFFF}"),
            "伪双反引号子拍指令反编译、内联属性与等价合流往返");
        const string pseudoMain = "(120){4}1\u0060<FAKE*True>D8,E";
        var pseudoChart = new Codec().ParseAlpha(pseudoMain, 0);
        var pseudoExtracted = ProjectEditing.Extract(pseudoMain, 0, [pseudoChart.Notes[0]]);
        check(new Codec().ParseAlpha(pseudoExtracted, 0).Notes.Single(n => n.Raw == "D8") is { Time: 15.625, VisualOnly: true },
            "删除或提取反引号前物件时保留后续子拍偏移");
        var lateNotes = AlphaCompiler.Compile("(120){4}1,\n@{4}<HS*1000><FAKE*True><COLOR*FFFFFF>,,,,,,,,D8,\n" +
            "@{4}<HS*1000><FAKE*True><COLOR*FFFFFF>,,,,,,,,,,,,,,,,D8,\n" +
            "@{4}<HS*1000><FAKE*True><COLOR*FFFFFF>,,,,,,,,,,,,,,,,,,,,,,,,D8,\nE");
        check(lateNotes.Verified && lateNotes.PhysicalStreams <= 1 && lateNotes.Chart.Notes.Count == 4,
            "入画前的常量前置不应占用整段物理流 " + lateNotes.PhysicalStreams + " " + lateNotes.Notice);
        foreach (var invalid in new[] { "@sprite bad=\"../bad.png\"\n(120)1~[$bad],E","(120)1~[$missing],E","@macro a(){@use a()} @use a() E", "@repeat(999999){1}E",
            "@curve \"主谱\" SV { @at 1:1 => 1 --(missing)--> @at 2:1 => 2 } E", "@at 1:1 1/2{fake} E" })
        {
            bool failed = false;
            try { AlphaCompiler.Expand(invalid); } catch (FormatException) { failed = true; }
            check(failed,"非法或递归工程语法必须报错");
        }
    }


    public static void Files(Action<bool,string> check,string root)
    {
        string original = "&title=本地工程\n&custom=保留\n&inote_4=(100){#0.2}1,E\n&inote_5=(120){4}1,\n@{4}<FAKE*True>2,\n3,E\n";
        string chart = Path.Combine(root,"maidata.txt"), side = Path.Combine(root,"maidata.mme");
        File.WriteAllText(chart,original);
        var doc = Document.Open(chart);
        var secondEditor = Document.Open(chart);
        check(!doc.IsProject && !doc.Dirty && !File.Exists(side),"普通谱不自动升级");
        doc.UpgradeProject();
        var source = doc.ProjectLevel!.Source;
        check(doc.IsProject && doc.Dirty && source.Contains("@at"),"难度升级生成增强语法");
        doc.Undo();
        check(!doc.Dirty && !doc.IsProject && doc.Text == original,"撤销升级完整恢复标准文本");
        doc.Undo(true);
        doc.ChangeLayer("main",l => l with { Name = "主旋律", Color = "FF4433" });
        doc.Save(chart);
        string saved = File.ReadAllText(chart);
        check(!saved.Contains("@at") && saved.Contains("&inote_4=(100){#0.2}1,E") && File.Exists(side) && !doc.Dirty,
            "双写只处理工程难度");
        var companionBefore = File.ReadAllText(side);
        secondEditor.Change(original.Replace("本地工程","另一个编辑窗口"));
        bool refused = false;
        try { secondEditor.Save(chart); } catch (IOException) { refused = true; }
        check(refused && secondEditor.Dirty && File.ReadAllText(chart) == saved && File.ReadAllText(side) == companionBefore,
            "已打开的普通谱不会覆盖随后创建的伴随工程");
        string unrelated = Path.Combine(root,"unrelated.txt");
        var existing = Path.ChangeExtension(unrelated,".mme");
        File.WriteAllText(existing,"保留另一个工程");
        refused = false;
        try { doc.Save(unrelated); } catch (IOException) { refused = true; }
        check(refused && doc.Path == chart && !File.Exists(unrelated) && File.ReadAllText(existing) == "保留另一个工程",
            "另存为时保护目标路径旁已有的独立伴随文件");
        var loaded = Document.Open(chart);
        check(!loaded.Dirty && loaded.ProjectLevel?.Layers[0].Name == "主旋律" && loaded.ProjectLevel.Source == source,
            "重开恢复源码与图层名");
        var revision = loaded.Text;
        loaded.ApplyProjectSource("(120){4}1,2,3{color=FF0000},E");
        loaded.Undo();
        check(!loaded.Dirty && loaded.Text == revision && loaded.ProjectLevel!.Source == source,"跨文本与工程统一撤销");
        loaded.Undo(true);
        check(loaded.Dirty && loaded.ProjectLevel!.Source.Contains("color"),"同时重做工程和标准谱");
        loaded.ApplyProjectSource("(120){4}@macro flash(){<BLOOM*(Instant,1,4:1)>}\n@use flash()1,2,E");
        loaded.Set(loaded.Key,loaded.Get(loaded.Key).Replace("1,2,E","1,3,E"));
        check(loaded.Reference!.Difficulty.Source.Contains("@use flash()1,3,E"),"标准文本局部修改能保留宏定义");
        var recovered = Document.RecoverCopy(loaded.RecoveryText());
        check(recovered.Dirty && recovered.ProjectLevel?.Source == loaded.ProjectLevel?.Source &&
            recovered.Text == loaded.Text,"崩溃恢复保留本地宏、层及文本");
        string localSource = recovered.ProjectLevel!.Source;
        string baseText = recovered.PlayerText;
        recovered.ApplyStandard(Document.Set(baseText,"title","shared"),baseText);
        check(recovered.ProjectLevel!.Source == localSource && !recovered.PlayerText.Contains("@macro"),"房间只广播标准，改元数据保留本机宏");
        baseText = recovered.PlayerText;
        recovered.ApplyStandard(Document.Set(baseText,"inote_5","(120){4}4,5,E"),baseText);
        check(recovered.ProjectLevel!.PreviousSource == localSource && recovered.Read().Notes[0].Raw == "4",
            "房间返回新谱时旧源码可恢复");
        recovered.RestoreProjectSource();
        check(recovered.ProjectLevel!.Source == localSource,"编译选项恢复旧源码");
        recovered.Undo();
        check(recovered.Read().Notes[0].Raw == "4","恢复源码可以撤销");
        recovered.Change(Document.WithoutField(recovered.Text,"inote_5"));
        check(recovered.Project == null && !recovered.PrepareSave().Standard.Contains("inote_5"),"删除难度不会在下次保存时复活");
        var pair = loaded.PrepareSave();
        var player = new ChartPackage(pair.Standard,5,0) { CompiledProject = true };
        string normal = Path.Combine(root,"player.maiz"), package = Path.Combine(root,"project.maiz");
        player.Write(normal);
        (player with { Companion = pair.Companion }).Write(package);
        check(!ChartPackage.Inspect(normal).Items.Any(i => i.Name == CompanionStore.FileName),"玩家包默认无工程源码");
        var info = ChartPackage.Inspect(package);
        var imported = ChartPackage.Import(package,root,info.Digest,false);
        check(!info.HasMedia && Document.Open(imported.File).ProjectLevel!.Source.Contains("@macro"),"跳过素材仍载入工程包");
        var conflict = Document.Set(saved,"inote_5","(180){4}8,8,8,E");
        File.WriteAllText(chart,conflict);
        bool failed = false;
        try { loaded.Save(chart); } catch (IOException) { failed = true; }
        check(failed && File.ReadAllText(chart) == conflict, "外部变更不覆盖");
        var pending = Document.Open(chart);
        check(pending.HasConflict && pending.Conflicts.SequenceEqual([5]) && pending.ProjectComparison() == saved,"冲突对比使用已编译版本");
        pending.ResolveConflict(ConflictResolution.Project);
        check(pending.ProjectLevel!.Source == source && pending.Dirty,"选择工程恢复");
        pending = Document.Open(chart);
        pending.ResolveConflict(ConflictResolution.Standard);
        check(pending.ProjectLevel!.Source.Contains("8,8,8") && pending.Dirty,"选择外部标准重新反编译");
        pending.Save(chart);
        check(Directory.EnumerateFiles(root,"maidata.mme.*.bak").Any() && !Document.Open(chart).HasConflict,"保留原工程备份并重置摘要");
        var bad = Path.Combine(root,"broken.txt");
        var badProject = Path.ChangeExtension(bad,".mme");
        File.WriteAllText(bad,original);
        Directory.CreateDirectory(badProject);
        failed = false;
        var rollback = Document.Open(bad);
        rollback.UpgradeProject();
        rollback.ApplyProjectSource("(124){4}4,5,6,E");
        try { rollback.Save(bad); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { failed = true; }
        check(failed && File.ReadAllText(bad) == original && rollback.Dirty && !Directory.EnumerateFiles(root,"*.tmp").Any(),
            "第二次替换失败标准谱回滚，文档仍未保存");
    }

    public static void Benchmark(string input, string output)
    {
        input = Path.GetFullPath(input);
        output = Path.GetFullPath(output);
        if (Path.GetDirectoryName(input)!.Equals(Path.TrimEndingDirectorySeparator(output),StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("请使用独立的输出目录");
        Directory.CreateDirectory(output);
        static string Hash(string file) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));
        var hash = Hash(input);
        var doc = new Document(File.ReadAllText(input, new UTF8Encoding(false, true)));
        string original = doc.Get(doc.Key);
        double first = (double)doc.FirstMilliseconds(doc.Level);
        var report = new StringBuilder();
        void Log(string line)
        {
            report.AppendLine(line);
            Console.WriteLine(line);
        }
        void Save(string file, string value) => File.WriteAllText(Path.Combine(output, file), value, new UTF8Encoding(false));
        Log("# Alpha+ 往返基准 · " + doc.Get("title") + "\n");
        Log($"- {RuntimeInformation.FrameworkDescription} · {RuntimeInformation.OSDescription} · {RuntimeInformation.ProcessArchitecture} · {Environment.ProcessorCount} 个逻辑处理器");
        Log($"- 输入 {doc.Key}，{new FileInfo(input).Length:N0} 字节，SHA256 {hash}");
        T Measure<T>(string name, Func<T> run)
        {
            long allocated = GC.GetTotalAllocatedBytes(true);
            var watch = Stopwatch.StartNew();
            var value = run();
            watch.Stop();
            long delta = GC.GetTotalAllocatedBytes(true) - allocated;
            Log($"- {name}用时 {watch.Elapsed.TotalMilliseconds:N1} ms，累计托管分配 {delta / 1048576d:N1} MiB");
            return value;
        }
        var reference = Measure("标准解析", () => new Codec().ParseAlpha(original,first));
        if (reference.Errors.Count > 0)
            throw new FormatException(reference.Errors[0].Message);
        var imported = Measure("反编译（含第一次展开和校验）", () => AlphaDecompiler.Import(original,first));
        var source = imported.Difficulty.Source;
        if (imported.Notice.Length > 0) Log("- " + imported.Notice);
        var textures = reference.Notes.Select(n => AlphaDecompiler.Texture(n.Raw)).OfType<string>().ToArray();
        Log($"- 贴图引用 {textures.Length:N0} 次，独立路径 {textures.Distinct().Count():N0}，共享定义 {source.Split("@sprite ").Length-1:N0} 个");
        Save(doc.Key + ".alpha+", source);
        Save("maidata.alpha.txt", Document.Set(doc.Text,doc.Key,source));
        var expanded = Measure("从源码展开", () => AlphaCompiler.Expand(File.ReadAllText(Path.Combine(output, doc.Key + ".alpha+")),first));
        var build = Measure("合流与等价校验", () => AlphaCompiler.Pack(expanded, first, new()));
        var aliases = expanded.Chart.Notes.Where(n => AlphaDecompiler.Texture(n.Raw) != null).ToArray();
        int channels = aliases.Select(n => n.Stream).Distinct().Count();
        int combined = aliases.Select(n => build.Allocation[n.Stream]).Distinct().Count();
        int reuse = aliases.GroupBy(n => AlphaDecompiler.Texture(n.Raw)).Sum(g =>
            g.Select(n => n.Stream).Distinct().Count() - g.Select(n => build.Allocation[n.Stream]).Distinct().Count());
        Log($"- 贴图物理流 {channels:N0} → {combined:N0}，其中相同路径减少 {reuse:N0} 个独立流占用");
        Save("maidata.txt",Document.Set(doc.Text, doc.Key, build.Text));
        var project = new AlphaProject().WithLevel(doc.Level,build.Difficulty with { CompiledSha256 = CompanionStore.Digest(build.Text.TrimEnd()) });
        Save("maidata.mme",CompanionStore.Encode(project));
        var disk = Measure("标准文件回读", () => new Document(File.ReadAllText(Path.Combine(output,"maidata.txt"))).Read());
        var reopened = Measure("工程重开", () => Document.Open(Path.Combine(output,"maidata.txt")));
        if (reopened.HasConflict || reopened.ProjectWarning != null || reopened.ProjectLevel?.Source != source || reopened.Dirty)
            throw new Exception("工程源码或基线不一致 " + reopened.ProjectWarning);
        Log($"- 伴随工程 {new FileInfo(Path.Combine(output,"maidata.mme")).Length:N0} 字节，重开后 Alpha+ 源码逐字相同");
        var compared = Measure("逐物件与事件校验", () => EquivalenceVerifier.Compare(reference,disk,build.Allocation));
        var difficulty = build.Difficulty;
        Log($"- 物件 {reference.Notes.Count:N0} → {disk.Notes.Count:N0}，叠加流 {reference.Alpha!.Streams.Length:N0} → {disk.Alpha!.Streams.Length:N0}");
        Log($"- 图层 {difficulty.Layers.Length:N0}，内联物件 {difficulty.Layers.Sum(l => l.Notes.Count(n => n.Overrides != null)):N0}，曲线 {difficulty.Automations.Length:N0}，片段 {difficulty.Clips.Length:N0}");
        Log($"- 同拍贴图组 {compared.StackedBeats:N0} 个，涉及贴图的同时可见物件对 {compared.ConcurrentImages:N0} 个，显示时段互斥且换序的物件对 {compared.InvisibleReorders:N0} 个");
        Log($"- 正文字符数 · 原始 {original.Length:N0}，Alpha+ {source.Length:N0}，回编译 {build.Text.Length:N0}");
        Log($"- 已比对 {compared.Notes:N0} 个物件及 {compared.Samples:N0} 次采样，最大时间误差 {compared.MaxTimeDelta:G6} ms，最大属性偏差 {compared.MaxValueDelta:G6}");
        Log($"- 进程峰值工作集 {Process.GetCurrentProcess().PeakWorkingSet64 / 1048576d:N1} MiB");
        if (hash != Hash(input)) throw new Exception("输入文件已变化");
        Log($"- 校验{(compared.Equal ? "通过" : "失败")}，原文件摘要未变化。{build.Notice}{compared.Reason}");
        compared.Require();
        string? Asset(string name) => File.Exists(Path.Combine(output,name)) ? Path.Combine(output,name) : null;
        if (Asset("track.mp3") is { } track)
        {
            string standard = File.ReadAllText(Path.Combine(output,"maidata.txt"));
            var extras = AlphaPackage.References(standard,doc.Level,disk).Select(path =>
                new PackageAsset(path,AlphaAssets.Resolve(output,path,Path.GetExtension(path)) ??
                    throw new FileNotFoundException("缺少附加素材 " + path)) { SourceRoot = output }).ToArray();
            foreach (bool withProject in new[] { false,true })
            {
                string name = withProject ? "project.maiz" : "player.maiz";
                var package = new ChartPackage(standard, doc.Level, 0, Music:track, Background:Asset("bg.jpg"),
                    Video:Asset("pv.mp4"), Alpha:extras) { CompiledProject = true,
                    Companion = withProject ? File.ReadAllText(Path.Combine(output,"maidata.mme")) : null };
                string path = Path.Combine(output,name);
                package.Write(path);
                var info = ChartPackage.Inspect(path);
                if (info.Items.Count(i => i.RelativePath != null) != extras.Length ||
                    info.Items.Any(i => i.Name == CompanionStore.FileName) != withProject)
                    throw new Exception("曲包内容未通过检查");
                var temp = Directory.CreateTempSubdirectory("MaiEditor-Bench-");
                try
                {
                    var extracted = ChartPackage.Import(path,temp.FullName,info.Digest,true,inspected:info);
                    var opened = Document.Open(extracted.File);
                    if (opened.IsProject != withProject || opened.HasConflict || opened.ProjectWarning != null ||
                        opened.Read().Notes.Count != disk.Notes.Count || extracted.Alpha.Length != extras.Length)
                        throw new Exception("实际曲包导入结果不一致");
                    Log($"- {name} · {extras.Length} 个附加素材，{new FileInfo(path).Length/1048576d:N2} MiB，解包并重新读取通过");
                }
                finally { temp.Delete(true); }
            }
        }
        Save("benchmark.md", report.ToString());
    }
}
