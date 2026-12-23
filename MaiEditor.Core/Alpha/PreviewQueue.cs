namespace MaiEditor;

// 由界面线程提交及取回结果。后台只看请求自己的快照，不接触编辑器。
public sealed class PreviewQueue<T>
{
    Task<T>? running;
    Func<T>? pending;
    bool discard;

    public bool Busy => running != null || pending != null;

    public void Request(Func<T> calculate)
    {
        pending = calculate;
        StartNext();
    }

    void StartNext()
    {
        if (running != null || pending == null) return;
        running = Task.Run(pending);
        pending = null;
        discard = false;
    }

    public void Cancel()
    {
        pending = null;
        discard = true;
    }

    // 每帧最多交付一个结果，取消后仍观察旧任务的异常。
    public void Poll(Action<T> accept, Action<Exception> failed, bool showIntermediate = false)
    {
        if (running is not { IsCompleted: true } finished) return;
        running = null;
        if (discard || pending != null && (!showIntermediate || !finished.IsCompletedSuccessfully))
        {
            _ = finished.Exception;
            StartNext();
            return;
        }
        // 持续拖动时可以先显示最近完成的帧。最终提交仍需等待最后一个请求。
        StartNext();
        T result;
        try { result = finished.GetAwaiter().GetResult(); }
        catch (Exception error) { failed(error); return; }
        accept(result);
    }
}
