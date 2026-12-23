using MaiEditor;

static class PreviewQueueTests
{
    public static void Run(Action<bool,string> check)
    {
        string chart = "(100){4}1,,,,2,,,,E";
        foreach (var source in MotionSource.Library)
        {
            var instance = new MotionInstance(source.Name,6);
            var build = AlphaCompiler.Compile(chart+"\n"+source.Definition+"\n"+instance.Command);
            check(build.Verified && build.Difficulty.Instances.Length == 1, source.Name+" 回编译");
            if (source.Name != "横向点列") continue;
            check(build.Chart.Notes.Count(n=>n.VisualOnly)==8, "点列保留八个假 Tap");
            var cues=MotionAnalysis.Read(build.Chart,7.5,7.5);
            var cue=cues.Single();
            var extracted=MotionAnalysis.Extract(build.Chart,cue,new ProjectClock(build.Chart),"Test");
            var restored=AlphaCompiler.Expand(chart+"\n"+extracted.Definition+"\n"+new MotionInstance("Test",12).Command);
            var replay=MotionAnalysis.Read(restored.Chart,7.5,7.5).Single();
            check(replay.Objects.Length==8 && Math.Abs((replay.Hit-replay.Start)-(cue.Hit-cue.Start))<.01,"提取后保留八流提前量");
            check(restored.Chart.Notes.Count(n=>n.PlayableHead)==2,"合成不改动判定物件");
            var doc = new Document(Document.Set(Document.Empty,"inote_5",chart));
            doc.ApplyProjectSource(build.Difficulty.Source);
            var saved = doc.PrepareSave();
            var reopened = new Document(saved.Standard);
            reopened.AttachProject(saved.Companion!);
            check(reopened.ProjectLevel?.Instances.Single().Beat==6, "保存重开片段");
            using (doc.LockEdits())
            {
                try { doc.Undo(); throw new Exception("撤销绕过锁定"); }
                catch (InvalidOperationException) { }
                check(doc.EditingLocked, "后台编辑锁生效");
            }
            doc.Undo();
            check(!doc.IsProject, "处理完毕后可撤销");
        }
        var visual=new MotionSource("安全检查",[new(0,0,"1")]);
        try
        {
            AlphaCompiler.Expand(chart+"\n"+visual.Definition+"\n"+new MotionInstance(visual.Name,2).Command);
            throw new Exception("片段误写判定物件");
        }
        catch(AlphaSourceException error){check(error.Message.Contains("视觉物件"),"阻止插入判定物件");}
        using (var cancel=new CancellationTokenSource())
        {
            cancel.Cancel();
            try { AlphaDecompiler.Import(chart,cancel:cancel.Token); throw new Exception("未响应取消"); }
            catch(OperationCanceledException){check(true,"反编译支持取消");}
        }
        using var release = new ManualResetEventSlim();
        var queue = new PreviewQueue<int>();
        List<int> applied = [];
        List<Exception> errors = [];
        int dropped = 0;
        void Drain()
        {
            if (!SpinWait.SpinUntil(() =>
            {
                queue.Poll(applied.Add, errors.Add);
                return !queue.Busy;
            }, TimeSpan.FromSeconds(5))) throw new TimeoutException("等待预览队列");
        }

        queue.Request(() => { release.Wait(); return 1; });
        queue.Request(() => Interlocked.Increment(ref dropped));
        queue.Request(() => 3);
        release.Set();
        Drain();
        check(applied.SequenceEqual([3]) && dropped == 0, "合并拖动请求，只应用最后结果");
        queue.Request(() => throw new FormatException());
        queue.Cancel();
        Drain();
        check(errors.Count == 0 && applied.Count == 1, "取消后不回写旧预览和异常");
        queue.Request(() => throw new FormatException());
        Drain();
        queue.Request(() => 4);
        Drain();
        check(errors is [FormatException] && applied.SequenceEqual([3,4]), "预览失败后恢复");
        queue.Request(()=>5);
        queue.Request(()=>6);
        if (!SpinWait.SpinUntil(() =>
        {
            queue.Poll(applied.Add,errors.Add,true);
            return !queue.Busy;
        },TimeSpan.FromSeconds(5))) throw new TimeoutException("连续拖动");
        check(applied.SequenceEqual([3,4,5,6]),"持续拖动可逐帧显示完成的预览");
    }
}
