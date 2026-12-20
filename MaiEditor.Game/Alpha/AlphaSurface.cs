using System.Runtime.InteropServices;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shaders;
using osu.Framework.Graphics.Shaders.Types;

namespace MaiEditor;

// 独立的预览渲染目标。框架负责帧缓冲与跨后端着色器，面板、时间轴和鼠标在这层之外。
internal sealed partial class AlphaSurface : Container, IBufferedDrawable
{
    readonly Shared buffers = new();
    public Color4 BackgroundColour => Color4.Black;
    public DrawColourInfo? FrameBufferDrawColour => null;
    public Vector2 FrameBufferScale => Vector2.One;
    public IShader TextureShader { get; private set; } = null!;
    IShader copy = null!, noiseShader = null!, glassShader = null!;
    NoisePatch[] regions = [];
    System.Numerics.Matrix3x2 projection;
    public NoiseWarnings Warnings { get; }
    public AlphaSurface() => Warnings = new(this, buffers.Noise);
    Parameters parameters;
    bool trail, prepareTrail;
    double time;
    int epoch;

    [BackgroundDependencyLoader]
    void Load(ShaderManager shaders)
    {
        copy = shaders.Load(VertexShaderDescriptor.TEXTURE_2, FragmentShaderDescriptor.TEXTURE);
        TextureShader = shaders.Load(VertexShaderDescriptor.TEXTURE_2, "AlphaScreen");
        noiseShader = shaders.Load(VertexShaderDescriptor.TEXTURE_2, "AlphaNoiseComposite");
        glassShader = shaders.Load("AlphaGlass", "AlphaGlass");
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    record struct Parameters
    {
        public UniformVector4 Clock, Optics, Tone, Shift, Extra, Glass, Tint, Palette, Display;
    }

    public void ResetHistory() => epoch++;

    public void Present(AlphaScreen screen, NoisePatch[] areas, System.Numerics.Matrix3x2 worldToViewport)
    {
        regions = areas;
        projection = worldToViewport;
        double delta = screen.Time - time;
        time = screen.Time;
        if (delta < 0 || delta > .15) ResetHistory();
        float t = (float)time;
        float Get(string name) => screen.Value(name);
        float Unit(string name) => Math.Clamp(Get(name), 0, 1);
        float Since(string name) => t - (float)(screen[name].Event?.time ?? time);
        var tint = AlphaStyle.ParseColor(screen["Tint"].Event?.color);
        var (amount, shake) = screen["Shake"];
        float frequency = shake?.paramA is > 0 ? shake.paramA : 18;
        float phase = t * frequency;
        float dx = (.62f * MathF.Sin(phase * 2.3f) + .38f * MathF.Sin(phase * 4.41f)) * amount * .05f;
        float dy = (.64f * MathF.Cos(phase * 2.7f) + .36f * MathF.Sin(phase * 4.81f)) * amount * .05f;
        if (shake?.hasDirection == true) (dx, dy) = (dx * MathF.Cos(shake.paramB), dx * MathF.Sin(shake.paramB));
        trail = Unit("Trail") > .001f;
        prepareTrail = !trail && screen.PrepareTrail;
        parameters = new()
        {
            Clock = new Vector4(t, Width / Math.Max(1, Height), Since("Ripple"), Since("Shatter")),
            Optics = new Vector4(Get("Gaussian"), Get("Neon"), trail ? Unit("Trail") : 0, Math.Clamp(Get("Flash"), -1, 1)),
            Tone = new Vector4(Get("Brightness"), Unit("Saturation"), Get("Contrast"), Unit("Rainbow")),
            Shift = new Vector4(dx, dy, Unit("Glitch"), Unit("TVNoise")),
            Extra = new Vector4(Unit("RadialBlur"), Unit("Ripple"), Unit("Pixelate"), Math.Clamp(Get("LensDistort"), -1, 1)),
            Glass = new Vector4(Unit("Shatter"), Unit("Split"), Unit("KaleidoscopeBlend"), float.DegreesToRadians(Get("Kaleidoscope"))),
            Tint = new Vector4(tint.X, tint.Y, tint.Z, tint == default ? 0 : Unit("Tint")),
            Palette = new Vector4(Math.Clamp(Get("Bloom"), 0, 4), Unit("Invert"), Unit("Posterize"), float.DegreesToRadians(Get("Hue"))),
            Display = new Vector4(Unit("Vignette"), screen["Vignette"].Event?.gradient == true ? 1 : 0,
                screen.ScreenMirrorAxis.X, screen.ScreenMirrorAxis.Y)
        };
        Invalidate(Invalidation.DrawNode);
    }

    protected override DrawNode CreateDrawNode() => new Node(this, buffers);

    protected override void Dispose(bool isDisposing)
    {
        base.Dispose(isDisposing);
        if (isDisposing) buffers.Dispose();
    }

    sealed class Shared : BufferedDrawNodeSharedData
    {
        public readonly NoiseCompositor Noise = new();
        public readonly GlassMap Glass = new();
        public IFrameBuffer Scene = null!;
        public readonly IFrameBuffer?[] History = new IFrameBuffer?[3];
        public IFrameBuffer? Pending;
        public bool RotateHistory;
        public int Frames, Count, Epoch;
        public double Last;

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing)
            {
                Noise.Dispose();
                Glass.Dispose();
                Pending?.Dispose();
                foreach (var frame in History) frame?.Dispose();
            }
            base.Dispose(isDisposing);
        }
    }

    sealed class Node(AlphaSurface owner, Shared buffers)
        : BufferedDrawNode(owner, new CompositeDrawableDrawNode(owner), buffers), ICompositeDrawNode
    {
        public List<DrawNode>? Children
        {
            get => ((CompositeDrawableDrawNode)Child).Children;
            set => ((CompositeDrawableDrawNode)Child).Children = value;
        }
        public bool AddChildDrawNodes => RequiresRedraw;
        IUniformBuffer<Parameters>? uniforms;
        Parameters snapshot;
        NoisePatch[] regions = [];
        System.Numerics.Matrix3x2 projection;
        bool trail, prepareTrail;
        double time;
        int epoch;

        public override void ApplyState()
        {
            base.ApplyState();
            snapshot = owner.parameters;
            regions = owner.regions;
            projection = owner.projection;
            trail = owner.trail;
            prepareTrail = owner.prepareTrail;
            time = owner.time;
            epoch = owner.epoch;
        }

        protected override void PopulateContents(IRenderer renderer)
        {
            buffers.Scene = buffers.Noise.Composite(renderer, owner.noiseShader, buffers.MainBuffer, regions, projection, time);
            buffers.Glass.Prepare(renderer, owner.glassShader, buffers.Scene.Size, snapshot.Glass.X, snapshot.Clock.W);
            // 进入残影前半秒预热三帧。第五帧合成后才轮换，避免以当前帧覆盖正在采样的历史。
            var frames = buffers.History;
            if (!(trail || prepareTrail) || buffers.Epoch != epoch || frames[0]?.Size != buffers.Scene.Size)
            {
                buffers.Frames = buffers.Count = 0;
                buffers.RotateHistory = false;
                buffers.Epoch = epoch;
            }
            if (!(trail || prepareTrail) || buffers.Count != 0 && buffers.Last == time) return;
            buffers.Last = time;
            if (prepareTrail)
            {
                buffers.Frames = 0;
                if (buffers.Count < frames.Length) Capture(renderer, ref frames[buffers.Count++]);
                return;
            }
            if (buffers.RotateHistory)
            {
                (frames[0], frames[1], frames[2], buffers.Pending) = (buffers.Pending, frames[0], frames[1], frames[2]);
                buffers.RotateHistory = false;
            }
            while (buffers.Count < frames.Length) Capture(renderer, ref frames[buffers.Count++]);
            if (++buffers.Frames < 5) return;
            buffers.Frames = 0;
            Capture(renderer, ref buffers.Pending);
            buffers.RotateHistory = true;
        }

        void Capture(IRenderer renderer, ref IFrameBuffer? frame)
        {
            var destination = frame ??= renderer.CreateFrameBuffer();
            renderer.PushScissorState(false);
            try
            {
                renderer.SetBlend(BlendingParameters.None);
                using (BindFrameBuffer(destination))
                {
                    owner.copy.Bind();
                    try
                    {
                        renderer.DrawFrameBuffer(buffers.Scene, new RectangleF(0, 0, destination.Size.X, destination.Size.Y),
                            ColourInfo.SingleColour(Color4.White));
                    }
                    finally { owner.copy.Unbind(); }
                }
            }
            finally { renderer.PopScissorState(); }
        }

        protected override void DrawContents(IRenderer renderer) =>
            renderer.DrawFrameBuffer(buffers.Scene, DrawRectangle, DrawColourInfo.Colour);

        protected override void BindUniformResources(IShader shader, IRenderer renderer)
        {
            uniforms ??= renderer.CreateUniformBuffer<Parameters>();
            uniforms.Data = snapshot;
            shader.BindUniformBlock("m_Alpha", uniforms);
            for (int i = 0; i < buffers.History.Length; i++)
            {
                var frame = trail && i < buffers.Count ? buffers.History[i]! : buffers.Scene;
                renderer.BindTexture(frame.Texture, i + 1);
            }
            buffers.Glass.Bind(renderer, buffers.Scene);
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing) uniforms?.Dispose();
            base.Dispose(isDisposing);
        }
    }
}
