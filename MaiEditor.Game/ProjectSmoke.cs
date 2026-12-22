#if !ANDROID && !WEB
using osuTK.Input;

namespace MaiEditor;

public partial class Studio
{
    void ProjectSmoke()
    {
        const string flag = "--sprite-frames=";
        if (args.FirstOrDefault(s => s.StartsWith(flag,StringComparison.Ordinal)) is { } request)
        {
            SpriteFrames(Path.GetFullPath(request[flag.Length..]));
            return;
        }
        var w = new WindowChecks(this,"alpha-project");
        const string fixture = "&title=Alpha Studio\n&lv_5=13\n&inote_5=(120){4}1,2,\n@{8}<FAKE*True><ANGLE*15>5,7,\n3,4,5,6,7,8,E";
        Vector2 Left(float x, float y) => new(x,y+extraY/2);
        Vector2 Right(float x, float y) => Left(W-360+x,y);
        CodeView View() => (CodeView)simaiPane!.InitialFocus!;
        string Source() => doc.ProjectLevel!.Source;
        string initial = "", pattern = "", pair = "";
        w.Do(() =>
        {
            cfg.EditorMode = 1;
            StartDocument(new Document(fixture),null,1);
            Seek(1120);
        });
        w.Until("普通谱打开后保持标准文本", () => page == 1 && !doc.IsProject && !LayersOpen && chart.Notes.Count == 10);
        w.Do(() => w.Click(Left(72,223)));
        w.Until("左侧显示主谱与假物件", () => LayersOpen && projectLayers.Length == 2);
        w.Do(() => w.Click(Left(110,795)));
        w.Until("升级为增强工程", () => doc.IsProject && Source().Contains("@layer"));
        w.Do(() => { initial = Source(); w.Click(Left(170,294)); });
        w.Until("主谱锁定", () => projectLayers[0].Locked);
        w.Do(() => w.Press(Key.A,true));
        w.Until("全选只选中未锁定层", () => selected.Count == 2 && selected.All(n => n.Stream != 0));
        w.Shot("01-layers");
        w.Do(() => { w.Press(Key.Escape); w.Click(Left(170,294)); });
        w.Until("主谱解锁", () => selected.Count == 0 && !projectLayers[0].Locked);
        w.Do(() => w.Click(Right(80,581)));
        w.Until("开启笔刷", () => zoneBrush);
        w.Do(() => w.Drag(centre,KeyAt(3,"A")));
        w.Until("划过多个触区，整笔提交", () => chart.Notes.Count(n => n.Noise) >= 3);
        w.Shot("02-brush");
        w.Do(() => w.Press(Key.Z,true));
        w.Until("一笔一次撤销", () => Source()==initial && chart.Notes.Count == 10);
        w.Do(() => w.Press(Key.Y,true));
        w.Until("整笔重做", () => chart.Notes.Any(n => n.Noise));
        w.Do(() => w.Click(Right(80,581)));
        w.Do(() => w.Click(Right(70,715)));
        w.Until("顺时针扫圈", () => !zoneBrush && Source().Contains("@repeat"));
        w.Do(() =>
        {
            pattern = Source();
            w.Drag(Right(90,759),Right(122,759));
        });
        w.Until("拖动拍距作用于整组", () => Source().Contains("step=24:1"));
        w.Shot("03-pattern");
        w.Do(() => w.Press(Key.Z,true));
        w.Until("拍距撤销", () => Source()==pattern);
        w.Do(() => w.Press(Key.F6));
        w.Until("F6 打开增强源码", () => simaiPane?.InitialFocus?.IsLoaded == true && View().TestBuffer.Text.Contains("@repeat"));
        w.Shot("04-source");
        w.Do(() => w.Click(new(202,NoteTracks.Bottom+30)));
        w.Until("切换标准 Simai 只读预览", () => StandardPreview && simaiPane?.InitialFocus?.IsLoaded == true &&
            !View().TestBuffer.Text.Contains("@repeat") && doc.Compiled!.Verified);
        w.Shot("05-standard");
        w.Do(() =>
        {
            string standard = View().TestBuffer.Text;
            View().TestTyping("7,");
            w.Check(View().TestBuffer.Text == standard && Source()==pattern,"标准预览不接受输入");
            w.Click(new(65,NoteTracks.Bottom+30));
        });
        w.Until("返回源码保留图案", () => !StandardPreview && simaiPane?.InitialFocus?.IsLoaded == true && View().TestBuffer.Text.Contains("@repeat"));
        w.Do(() => w.Press(Key.F6));
        w.Until("返回编排", () => page==1 && simaiPane==null);
        w.Do(() => w.Press(Key.F3));
        w.Until("切换演出", () => page==3 && designShelf!=null);
        w.Do(() => w.Click(new(DiscLeft+8+713*Math.Min(1,(DiscWidth-12)/826f),NoteTracks.Bottom+18)),350);
        w.Until("展开自动化轨", () => automationOpen && selectedLane!=null);
        void Insert(float x,float y)
        {
            w.Click(new(x,y));
            w.Click(new(x,y));
        }
        w.Do(() => Insert(Tx(1250),laneTop+43));
        w.Do(() => Insert(Tx(1750),laneTop+25));
        w.Until("双击插入两枚关键帧", () => selectedLane?.Points.Length==2 && Source().Contains("@curve"));
        w.Shot("06-automation");
        w.Do(() =>
        {
            pair = Source();
            var at = LanePosition(selectedLane!.Points[0]);
            w.Drag(at,at+new Vector2(35,15));
        });
        w.Until("移动关键帧写回源码", () => Source()!=pair);
        w.Do(() => w.Press(Key.Z,true));
        w.Until("单次撤销还原自动化", () => Source()==pair);
        w.Do(() =>
        {
            var files = doc.PrepareSave();
            var loaded = new Document(files.Standard);
            loaded.AttachProject(files.Companion!);
            w.Check(!loaded.HasConflict && loaded.ProjectLevel!.Source == pair &&
                loaded.PrepareSave().Standard == files.Standard,"工程重开后源码和标准输出不变");
        });
        w.Run();
    }

    // 对同一份本机谱、同一素材目录和同一组时刻分别走三条渲染路径。排除音轨和背景视频的时钟误差。
    void SpriteFrames(string file)
    {
        SetMaster(0);
        var checks = new WindowChecks(this,"sprites");
        var input = new Document(File.ReadAllText(file),file);
        var project = new Document(input.Text,file);
        project.UpgradeProject();
        var saved = project.PrepareSave();
        var output = new Document(saved.Standard,file);
        var reference = input.Read();
        var playback = PlaybackFor(reference) ?? throw new InvalidDataException("请提供 Alpha 谱面");
        var pictures = reference.Notes.Where(n => AlphaDecompiler.Texture(n.Raw)!=null).ToArray();
        var paths = pictures.ToDictionary(n=>n.Position,n=>AlphaDecompiler.Texture(n.Raw)!);
        if (pictures.Length==0) throw new InvalidDataException("谱面没有引用贴图");
        int from = Math.Max(0,(int)pictures.Min(n=>playback.VisibleFrom(n)));
        int until = Math.Max(from+1,(int)pictures.Max(n=>n.End));
        var starts = pictures.ToDictionary(n=>n.Position,n=>playback.Appearance(n));
        (int Count,int Reused) Density(int ms)
        {
            var visible = pictures.Where(n => n.End>=ms && starts[n.Position]<=ms && playback.Style(n,ms).Opacity>0)
                .Select(n=>paths[n.Position]).ToArray();
            return (visible.Length,visible.Length-visible.Distinct().Count());
        }
        IEnumerable<int> OpacityEdges()
        {
            var streams = pictures.Select(n=>n.Stream).ToHashSet();
            var edges = reference.Alpha!.Tokens.Where(t=>t.Name=="ALPHAV" && streams.Contains(t.Stream) &&
                t.Time>=from+2 && t.Time<until-2)
                .GroupBy(t=>(int)Math.Round(t.Time)).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key);
            List<int> picked = [];
            foreach (var edge in edges)
            {
                if (picked.Any(at=>Math.Abs(at-edge.Key)<200)) continue;
                if (Density(edge.Key-1).Count+Density(edge.Key+1).Count==0) continue;
                picked.Add(edge.Key);
                yield return edge.Key-1;
                yield return edge.Key+1;
                if (picked.Count>=12) yield break;
            }
        }
        var times = args.FirstOrDefault(s=>s.StartsWith("--times=",StringComparison.Ordinal))?[8..]
            .Split(',').Select(int.Parse).Distinct().Take(48).ToArray() ??
            Enumerable.Range(0,1440).Select(i => (int)(from + (until-from)*(i+.5)/1440)).Distinct()
                .Select(ms => (ms,density:Density(ms))).Where(v => v.density.Count>0)
                .GroupBy(v => (int)((v.ms-from)*16.0/(until-from)))
                .Select(g => g.MaxBy(v=>(v.density.Reused,v.density.Count)).ms).Concat(OpacityEdges()).Distinct().Order().ToArray();
        if (times.Length==0) throw new InvalidDataException("未找到可见贴图的采样点");
        foreach (var (label,document) in new[] { ("original",input),("project",project),("packed",output) })
        {
            Directory.CreateDirectory(Path.Combine("MaiEditor.VisualTests","sprites",label));
            checks.Do(() =>
            {
                StartDocument(document,null,1);
                full = true;
                checks.Check(chart.Errors.Count==0 && chart.Notes.Count==reference.Notes.Count,
                    $"{label} · {chart.Notes.Count} 个物件，{chart.Alpha?.Streams.Length} 条叠加流");
            });
            foreach (int ms in times)
            {
                var count = Density(ms);
                checks.Do(()=>Seek(ms));
                checks.Until($"{ms} ms · {count.Count} 个可见贴图，{count.Reused} 处复用",()=>Math.Abs(Time-ms)<.5);
                checks.Shot(label+"/"+ms);
            }
            checks.Do(()=>checks.Check(localImages.Count>0 && localImages.Values.All(t=>t!=null),
                $"{label} · 已读取 {localImages.Count} 张图片，失败 {localImages.Values.Count(t=>t==null)} 张"));
        }
        checks.Run();
    }
}
#endif
