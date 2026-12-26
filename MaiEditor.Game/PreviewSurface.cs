// 将圆盘、背景和字幕合成到固定分辨率的帧缓冲。进度对话框与指针由窗口单独绘制。
#if !ANDROID
using osu.Framework.Allocation;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shaders;

namespace MaiEditor;

internal sealed partial class PreviewSurface(osu.Framework.Threading.Scheduler drawScheduler) : Container, IBufferedDrawable
{
    readonly BufferedDrawNodeSharedData buffers = new();
    public Color4 BackgroundColour => Color4.Black;
    public DrawColourInfo? FrameBufferDrawColour => null;
    public Vector2 FrameBufferScale { get; set; } = Vector2.One;
    public IShader TextureShader { get; private set; } = null!;
    PreviewEncoder.Request? requested;
    public bool Queued(PreviewEncoder.Request frame) => requested == frame;

    PreviewReadback? reader;

    [BackgroundDependencyLoader]
    void Load(ShaderManager shaders, IRenderer renderer)
    {
        reader = new PreviewReadback(renderer);
        TextureShader = shaders.Load(VertexShaderDescriptor.TEXTURE_2, FragmentShaderDescriptor.TEXTURE);
    }

    public void Capture(PreviewEncoder.Request frame)
    {
        requested = frame;
        Invalidate(Invalidation.DrawNode);
    }

    void ReadAfterDraw(PreviewEncoder.Request request)
    {
        if (reader!.ReadDuringDraw) ReadFrame(request);
        else drawScheduler.Add(() => ReadFrame(request));
        request.Submitted = true;
    }

    void ReadFrame(PreviewEncoder.Request request)
    {
        if (request.Result.Task.IsCompleted) return;
        try
        {
            var image = reader!.Read(buffers.MainBuffer)
                ?? throw new IOException(Ui.Tr("当前图形后端无法读取渲染画面"));
            if (!request.Result.TrySetResult(image)) image.Dispose();
        }
        catch (Exception ex) { request.Result.TrySetException(ex); }
    }

    protected override DrawNode CreateDrawNode() => new Node(this);

    protected override void Dispose(bool isDisposing)
    {
        base.Dispose(isDisposing);
        if (isDisposing)
        {
            reader?.Dispose();
            buffers.Dispose();
        }
    }

    sealed class Node(PreviewSurface owner)
        : BufferedDrawNode(owner, new CompositeDrawableDrawNode(owner), owner.buffers), ICompositeDrawNode
    {
        public List<DrawNode>? Children
        {
            get => ((CompositeDrawableDrawNode)Child).Children;
            set => ((CompositeDrawableDrawNode)Child).Children = value;
        }
        public bool AddChildDrawNodes => RequiresRedraw;

        PreviewEncoder.Request? frame;
        public override void ApplyState()
        {
            base.ApplyState();
            frame = owner.requested;
        }

        protected override void DrawContents(IRenderer renderer)
        {
            base.DrawContents(renderer);
            if (frame is not { Submitted: false } request || request.Result.Task.IsCompleted) return;
            // OpenGL 在本次绘制中同步读取。Veldrid 在帧末提交，下一轮开始时读回。
            owner.ReadAfterDraw(request);
        }
    }
}
#endif
