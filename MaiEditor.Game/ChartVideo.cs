// 使用 osu!framework 的解码器和 Video 着色器，定位由音轨时钟驱动。
// 与自动播放不同，编辑时向后微调一格也要重新取帧。
using System.Runtime.InteropServices;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shaders;
using osu.Framework.Graphics.Shaders.Types;
using osu.Framework.Graphics.Video;

namespace MaiEditor;

internal partial class ChartVideo : Sprite
{
    readonly VideoDecoder decoder;
    readonly Queue<DecodedFrame> frames = new();
    readonly Matrix3 conversion;
    DecodedFrame? current;
    double previous = double.NaN;
    double lastSeek = double.NegativeInfinity;
    bool needsSeek;
    readonly double frameMs;
    public double FrameTime => current?.Time ?? -1;
    public double Length => decoder.Duration;
    public bool Failed => decoder.IsFaulted;
    public bool Ready(double time) => current != null && !needsSeek &&
        Math.Abs(current.Time - Math.Clamp(time, 0, Length)) <= Math.Max(350, frameMs * 3);
    // 实时预览容忍解码落后，离线输出要等到目标帧已上传且下一帧位于将来。
    public bool Settled => !needsSeek && current != null && current.Time <= previous + .5 &&
        (frames.TryPeek(out var next) ? next.Time > previous + .5 :
            current.Time >= previous - .5 || decoder.State == VideoDecoder.DecoderState.EndOfStream);
    public ChartVideo(IRenderer renderer, string path)
    {
        Anchor = Origin = Anchor.Centre;

        // Windows 上替换正在预览的 PV 时，旧解码器继续读原文件，允许把旧名称改为备份。
        var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        try { decoder = new VideoDecoder(renderer, input); }
        catch { input.Dispose(); throw; }
        try
        {
            decoder.StartDecoding();
            if (decoder.IsFaulted || decoder.Duration <= 0 || !double.IsFinite(decoder.Duration))
                throw new FormatException(Ui.Tr("视频解码失败，请检查格式或文件内容"));
            conversion = decoder.GetConversionMatrix();
            double fps = decoder.FrameRate;
            frameMs = double.IsFinite(fps) && fps > 0 ? 1000 / fps : 40;
        }
        catch
        {
            decoder.Dispose();
            throw;
        }
    }

    [BackgroundDependencyLoader]
    private void load(ShaderManager shaders) => TextureShader = shaders.Load("Texture2D", "Video");

    public static Vector2 FrameSize(Texture texture, float radius, Vector2 area, bool fill, bool alpha)
    {
        float aspect = texture.DisplayWidth / Math.Max(1, texture.DisplayHeight);
        // Alpha 的 1080 正方形遮罩以高度为基准。普通谱面仍沿用 MajdataView 的横向缩放。
        float height = fill ? Math.Max(area.Y, area.X / aspect)
            : alpha ? radius * (10.8f / 4.8f) : radius * Studio.VideoWidthPerRadius / aspect;
        return new(height * aspect, height);
    }

    public void Layout(float radius, Vector2 area, bool fill, bool alpha)
    {
        if (Texture != null) Size = FrameSize(Texture, radius, area, fill, alpha);
    }

    public void Sync(double time, double clock)
    {
        double target = Math.Clamp(time, 0, Length);
        if (target < previous - .5 || target - previous > 350 || double.IsNaN(previous) && target > 350)
            needsSeek = true;
        previous = target;
        if (needsSeek)
        {
            if (clock - lastSeek < 65)
                return;
            lastSeek = clock;
            needsSeek = false;
            decoder.ReturnFrames(frames);
            frames.Clear();
            decoder.ReturnFrames(decoder.GetDecodedFrames());
            decoder.Seek(Math.Max(0, target - Math.Max(80, frameMs * 2)));
        }
        if (frames.Count < 2)
            foreach (var frame in decoder.GetDecodedFrames())
                frames.Enqueue(frame);
        while (frames.TryPeek(out var frame))
        {
            // 滚动时旧定位请求仍可能返回少数过期帧。
            if (frame.Time > target + Math.Max(350, frameMs * 3) || frame.Time < target - Math.Max(400, frameMs * 3))
            {
                decoder.ReturnFrames([frames.Dequeue()]);
                continue;
            }
            if (frame.Time > target + .5 && (current != null || frame.Time > frameMs))
                break;
            if (!frame.Texture.UploadComplete)
                break;
            var old = current;
            current = frames.Dequeue();
            Texture = current.Texture;
            if (old != null)
                decoder.ReturnFrames([old]);
        }
    }

    protected override void Dispose(bool isDisposing)
    {
        if (isDisposing)
        {
            Texture = null;
            if (current != null)
                frames.Enqueue(current);
            current = null;
            decoder.ReturnFrames(frames);
            frames.Clear();
            decoder.Dispose();
        }
        base.Dispose(isDisposing);
    }

    protected override DrawNode CreateDrawNode() => new BackgroundNode(this);

    // 与框架 Video 着色器的 m_yuvData 布局保持一致。
    sealed class BackgroundNode(ChartVideo source) : SpriteDrawNode(source)
    {
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        record struct ColourMatrix
        {
            public UniformMatrix3 Coefficients;
        }
        IUniformBuffer<ColourMatrix>? buffer;
        protected override void BindUniformResources(IShader shader, IRenderer renderer)
        {
            base.BindUniformResources(shader, renderer);
            buffer ??= renderer.CreateUniformBuffer<ColourMatrix>();
            buffer.Data = new ColourMatrix { Coefficients = source.conversion };
            shader.BindUniformBlock("m_yuvData", buffer);
        }
        protected override void Dispose(bool isDisposing)
        {
            buffer?.Dispose();
            base.Dispose(isDisposing);
        }
    }
}
