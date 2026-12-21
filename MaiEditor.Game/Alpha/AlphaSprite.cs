using System.Runtime.InteropServices;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shaders;
using osu.Framework.Graphics.Shaders.Types;

namespace MaiEditor;

// 普通物件始终使用原框架的着色器。染色与遮罩只在使用时创建绘制参数。
internal sealed partial class AlphaSprite : Sprite
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    record struct Parameters
    {
        public UniformVector4 Tint, Options;
    }
    Parameters parameters;
    IShader normal = null!, styled = null!;
    bool active;
    float progress;

    [BackgroundDependencyLoader]
    void LoadTint(ShaderManager shaders)
    {
        normal = TextureShader;
        styled = shaders.Load(VertexShaderDescriptor.TEXTURE_2, "AlphaNote");
        if (active) TextureShader = styled;
    }

    public void ResetStyle()
    {
        if (!active) return;
        TextureShader = normal;
        progress = 0;
        active = false;
        Invalidate(Invalidation.DrawNode);
    }

    public void Tint(System.Numerics.Vector4 colour, bool isBreak, bool grayscale = false, bool baseArrow = false) =>
        Apply(new(colour.X, colour.Y, colour.Z, colour.W),
            new(grayscale ? -2 : isBreak ? 1 : 0, baseArrow ? -1 : 0, 0, progress));

    public void Repeat(int count)
    {
        if (!active) Apply(Vector4.Zero, Vector4.Zero);
        var options = (Vector4)parameters.Options;
        options.Z = -count;
        parameters.Options = options;
        Invalidate(Invalidation.DrawNode);
    }

    public void Cover(float inner, float outer, float radius, Vector2 centre) =>
        Apply(new(inner, outer, centre.X, centre.Y), new(radius, 1, 0, 0));

    public void TouchProgress(float fraction)
    {
        progress = fraction;
        Apply(Vector4.Zero, new(-1, 0, 0, fraction));
    }

    public void Firework(float alpha, double time) =>
        Apply(new(alpha, (float)(Math.Ceiling(time / 400) % 5) * .2f, 0, 0), new(0, 0, 1, 0));

    void Apply(Vector4 tint, Vector4 options)
    {
        parameters = new Parameters { Tint = tint, Options = options };
        TextureShader = styled;
        active = true;
        Invalidate(Invalidation.DrawNode);
    }

    protected override DrawNode CreateDrawNode() => new Node(this);

    sealed class Node(AlphaSprite sprite) : SpriteDrawNode(sprite)
    {
        IUniformBuffer<Parameters>? uniforms;
        Parameters data;
        bool enabled;

        public override void ApplyState()
        {
            base.ApplyState();
            data = sprite.parameters;
            enabled = sprite.active;
        }

        protected override bool CanDrawOpaqueInterior => !enabled && base.CanDrawOpaqueInterior;
        protected override void BindUniformResources(IShader shader, IRenderer renderer)
        {
            base.BindUniformResources(shader, renderer);
            if (!enabled) return;
            uniforms ??= renderer.CreateUniformBuffer<Parameters>();
            uniforms.Data = data;
            shader.BindUniformBlock("m_AlphaNote", uniforms);
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing) uniforms?.Dispose();
            base.Dispose(isDisposing);
        }
    }
}
