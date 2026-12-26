// 将圆盘、背景和字幕合成到固定分辨率的帧缓冲。进度对话框与指针由窗口单独绘制。
#if !ANDROID
using osu.Framework.Allocation;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shaders;

namespace MaiEditor;

internal sealed partial class PreviewSurface : Container, IBufferedDrawable
{
    readonly BufferedDrawNodeSharedData buffers = new();
    public Color4 BackgroundColour => Color4.Black;
    public DrawColourInfo? FrameBufferDrawColour => null;
    public Vector2 FrameBufferScale { get; set; } = Vector2.One;
    public IShader TextureShader { get; private set; } = null!;
    PreviewEncoder.Request? requested;
    PreviewEncoder.Request? drawn;

    [BackgroundDependencyLoader]
    void Load(ShaderManager shaders) =>
        TextureShader = shaders.Load(VertexShaderDescriptor.TEXTURE_2, FragmentShaderDescriptor.TEXTURE);

    public void Capture(PreviewEncoder.Request frame)
    {
        requested = frame;
        Invalidate(Invalidation.DrawNode);
    }

    protected override DrawNode CreateDrawNode() => new Node(this);

    protected override void Dispose(bool isDisposing)
    {
        base.Dispose(isDisposing);
        if (isDisposing) buffers.Dispose();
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
            if (frame == null || frame.Result.Task.IsCompleted) return;
            // Veldrid 在帧末才提交命令。等同一请求经过一次完整绘制，再读取已提交的纹理。
            if (owner.drawn != frame)
            {
                owner.drawn = frame;
                return;
            }
            try
            {
                var image = renderer.ExtractFrameBufferData(owner.buffers.MainBuffer)
                    ?? throw new IOException(Ui.Tr("当前图形后端无法读取渲染画面"));
                if (!frame.Result.TrySetResult(image)) image.Dispose();
            }
            catch (Exception ex) { frame.Result.TrySetException(ex); }
        }
    }
}
#endif
