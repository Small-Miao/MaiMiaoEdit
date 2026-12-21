// SPDX-License-Identifier: GPL-3.0-only
// Jian04/MajdataViewAlpha · NoiseZoneController 的预警网格与内描边。
using System.Runtime.InteropServices;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shaders;
using osu.Framework.Graphics.Shaders.Types;
using Point = System.Numerics.Vector2;

namespace MaiEditor;

internal sealed partial class NoiseWarnings : Drawable
{
    readonly AlphaSurface surface;
    readonly NoiseCompositor compositor;
    IShader shader = null!;
    NoiseFrame frame = NoiseFrame.Empty;
    Vector2 centre;
    float scale, time;

    public NoiseWarnings(AlphaSurface surface, NoiseCompositor compositor)
    {
        this.surface = surface;
        this.compositor = compositor;
        RelativeSizeAxes = Axes.Both;
        Blending = BlendingParameters.Additive with { Source = BlendingType.One };
        Alpha = 0;
    }

    [BackgroundDependencyLoader]
    void Load(ShaderManager shaders) => shader = shaders.Load(VertexShaderDescriptor.TEXTURE_2, "AlphaNoiseZone");

    public void Present(NoiseFrame value, Vector2 position, float radius, double seconds)
    {
        frame = value;
        Alpha = frame.Warnings.Length == 0 ? 0 : 1;
        if (Alpha == 0) return;
        centre = position;
        scale = radius / NoiseField.Radius;
        time = (float)seconds;
        Invalidate(Invalidation.DrawNode);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    record struct Parameters
    {
        public UniformVector4 Viewport, Time;
    }

    protected override DrawNode CreateDrawNode() => new Node(this);

    sealed class Node(NoiseWarnings layer) : DrawNode(layer)
    {
        IUniformBuffer<Parameters>? buffer;
        Parameters data;
        readonly List<(Triangle Vertices, ColourInfo Color, float Flash)> triangles = [];

        public override void ApplyState()
        {
            base.ApplyState();
            var bounds = layer.surface.ScreenSpaceDrawQuad.AABBFloat;
            data = new()
            {
                Viewport = new Vector4(bounds.X, bounds.Y, Math.Max(1, bounds.Width), Math.Max(1, bounds.Height)),
                Time = new Vector4(layer.time, 0, 0, 0)
            };
            Vector2 Project(Point p) => layer.ToScreenSpace(layer.centre + new Vector2(p.X, p.Y) * layer.scale);
            static ColourInfo Tint(NoisePatch patch)
            {
                var c = patch.Color;
                return ColourInfo.SingleColour(new Color4(c.X, c.Y, c.Z, c.W));
            }
            triangles.Clear();
            layer.frame.VisitWarnings((patch, a, b, c, flash) =>
                triangles.Add((new(Project(a), Project(b), Project(c)), Tint(patch), flash)));
        }

        protected override void Draw(IRenderer renderer)
        {
            base.Draw(renderer);
            if (triangles.Count == 0) return;
            var pattern = layer.compositor.Pattern(renderer);
            buffer ??= renderer.CreateUniformBuffer<Parameters>();
            buffer.Data = data;
            layer.shader.BindUniformBlock("m_Zone", buffer);
            layer.shader.Bind();
            try
            {
                foreach (var (vertices, color, flash) in triangles)
                {
                    // 屏幕 UV 在着色器中计算，顶点纹理坐标携带填充标志和预警白闪强度。
                    var flag = flash < 0 ? default : new RectangleF(pattern.Width * .75f, flash * pattern.Height, 0, 0);
                    renderer.DrawTriangle(pattern, vertices, color, textureCoords: flag);
                }
            }
            finally { layer.shader.Unbind(); }
        }

        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing) buffer?.Dispose();
            base.Dispose(isDisposing);
        }
    }
}
