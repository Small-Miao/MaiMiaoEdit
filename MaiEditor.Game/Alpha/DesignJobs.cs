using System.Threading;
using System.Threading.Tasks;

namespace MaiEditor;

public partial class Studio
{
    sealed record StepInfo(string Name, int Done, int Count);

    sealed class EditorJob(Document owner, string caption) : IDisposable
    {
        readonly IDisposable lease = owner.LockEdits();
        readonly CancellationTokenSource cancellation = new();
        readonly int level = owner.Level;
        readonly string text = owner.Text;
        readonly AlphaProject? project = owner.Project;
        public readonly Document Owner = owner;
        public CancellationToken Token => cancellation.Token;
        public volatile StepInfo Status = new(caption,0,0);
        public Task<Action> Task = null!;
        public bool Current(Document active) => active == Owner && active.Level == level &&
            ReferenceEquals(active.Text,text) && ReferenceEquals(active.Project,project);

        int state;
        public bool CanCancel => Volatile.Read(ref state) == 0;
        public void Cancel()
        {
            if (Interlocked.CompareExchange(ref state,1,0) == 0) cancellation.Cancel();
        }
        public void Writing()
        {
            if (Interlocked.CompareExchange(ref state,2,0) != 0) throw new OperationCanceledException();
            Progress("写入文件",0,0);
        }
        public void Progress(string name,int done = 0,int count = 0)
        {
            Token.ThrowIfCancellationRequested();
            Status = new(name,done,count);
        }
        public void Dispose()
        {
            lease.Dispose();
            cancellation.Dispose();
        }
    }

    EditorJob? editorJob;

    void RunJob(string caption, Func<EditorJob,Action> calculate)
    {
        if (editorJob != null) throw new InvalidOperationException("请等待当前任务完成");
        var job = new EditorJob(doc,caption);
        editorJob = job;
        job.Task = Task.Run(() => calculate(job), job.Token);
    }

    void PollEditorJobs()
    {
        CheckCompanion();
        PollDesignPreview();
        UpdateMotionPreview();
        if (editorJob is not { } job) return;
        if (!job.Current(doc)) job.Cancel();
        if (!job.Task.IsCompleted) return;
        editorJob = null;
        bool current = job.Current(doc);
        bool cancelled = job.Token.IsCancellationRequested;
        job.Dispose();
        if (!current || cancelled)
        {
            _ = job.Task.Exception;
            if (current) Msg("任务已取消，保留原谱");
            return;
        }
        Safe(() => job.Task.GetAwaiter().GetResult()());
    }

    void JobOverlay()
    {
        if (editorJob is not { } job || full) return;
        var s = job.Status;
        float x = W / 2f - 212, y = MotionMode ? MotionTop-78 : H - 175;
        Box(x,y,424,61,EditorTheme.Base,.99f,8);
        string progress = s.Count > 0 ? $"    {s.Done} / {s.Count}" : "";
        Label(job.Token.IsCancellationRequested ? "正在取消…" : s.Name+progress,x+14,y+19,15,bright,true,false,312);
        Box(x+14,y+39,304,5,muted,.25f,2);
        if (s.Count > 0) Box(x+14,y+39,304f*s.Done/s.Count,5,cyan,1,2);
        else Box(x+14+114*(1+(float)Math.Sin(Clock.CurrentTime*.006)),y+39,76,5,cyan,1,2);
        if (job.CanCancel) MotionButton("取消",x+333,y+13,78,job.Cancel);
    }

    void ImportMotion()
    {
        RequireOffline();
        if (doc.IsProject || editorJob != null) return;
        if (chart.Errors.Count > 0) throw new FormatException(chart.Errors[0].Message);
        string source = body.Length == 0 ? "(120){4}E" : body;
        double first = (double)doc.FirstMilliseconds(doc.Level);
#if WEB
        var job = new EditorJob(doc,"反编译 Alpha+");
        editorJob=job;
        job.Task=ImportInBrowser(job,source,first);
#else
        RunJob("反编译 Alpha+", job =>
        {
            var build = AlphaDecompiler.Import(source,first,false,job.Progress,job.Token);
            return () => InstallMotion(build);
        });
#endif
    }

    void InstallMotion(AlphaBuild build)
    {
        doc.ApplyProjectSource(build);
        ReloadChart(build.Chart);
        Msg(build.Notice.Length > 0 ? build.Notice : $"已更新合成 · {build.Difficulty.Layers.Length} 个图层");
    }

    void EditMotion(string source)
    {
        RequireOffline();
        double first = (double)doc.FirstMilliseconds(doc.Level);
        var previous = doc.ProjectLevel;
        var presets = doc.Project?.Presets;
        RunJob("展开合成", job =>
        {
            var build = AlphaCompiler.Expand(source, first, previous, presets);
            job.Progress("检查演出物件");
            return () => InstallMotion(build);
        });
    }
}
