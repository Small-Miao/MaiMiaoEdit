using System.Runtime.InteropServices.JavaScript;

namespace MaiEditor;

public static partial class WebEditor
{
    [JSImport("workerProgress","studio")]
    private static partial void WorkerProgress(string title,int done,int total);

    [JSExport]
    public static string Decompile(string text,double first)
    {
        var result=AlphaDecompiler.Import(text,first,false,(title,done,total)=>
        {
            if (done==total || done==1 || done%64==0) WorkerProgress(title,done,total);
        });
        return result.Difficulty.Source;
    }
}

public partial class Studio
{
    [JSImport("decompile","studio")]
    private static partial Task<string> DecompileAsync(string text,double first);
    [JSImport("stopDecompile","studio")]
    private static partial void StopDecompile();

    [JSExport]
    public static void WorkerStatus(string title,int done,int total)
    {
        if (Instance.editorJob is {CanCancel:true} job) job.Progress(title,done,total);
    }

    async Task<Action> ImportInBrowser(EditorJob job,string source,double first)
    {
        using var registration=job.Token.Register(StopDecompile);
        var enhanced=await DecompileAsync(source,first);
        job.Progress("载入时间轴");
        // 独立运行时只传回源码，当前视图需要自己的物件和位置索引。
        var build=enhanced.Length==0 ? AlphaDecompiler.Import(source,first,false,job.Progress,job.Token)
            : AlphaCompiler.Expand(enhanced,first);
        return ()=>InstallMotion(build);
    }
}
