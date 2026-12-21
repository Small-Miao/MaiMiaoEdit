using osu.Framework.Allocation;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Primitives;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shaders;
using osu.Framework.Graphics.Rendering.Vertices;
using osu.Framework.Utils;

namespace MaiEditor;

public partial class Studio
{
    // 普通贴图按原有层次连续提交。每个 DrawNode 拥有单独的快照，更新线程只复用写入列表。
    sealed partial class SpriteBatch : Drawable
    {
        public readonly record struct Image(Texture Texture, Vector2 Centre, Vector2 Size, float Angle, Color4 Colour, bool Ring);
        public readonly List<Image> Images = [];
        IShader shader = null!;

        [BackgroundDependencyLoader]
        void Load(ShaderManager shaders) =>
            shader = shaders.Load(VertexShaderDescriptor.TEXTURE_2, FragmentShaderDescriptor.TEXTURE);

        // 皮肤可替换。只对确认透明的内外区域裁掉填充，给线性过滤和 mipmap 留出余量。
        public static bool IsRing(SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32> image)
        {
            if (image.Width is not (1080 or 980) || image.Height != image.Width) return false;
            float mid = (image.Width - 1) * .5f;
            int inner = image.Width == 980 ? 475 : 440;
            int outer = image.Width == 980 ? 484 : 517;
            bool ring = true;
            image.ProcessPixelRows(rows =>
            {
                for (int y = 0; y < rows.Height && ring; y++)
                {
                    var row = rows.GetRowSpan(y);
                    for (int x = 0; x < row.Length; x++)
                    {
                        if (row[x].A == 0) continue;
                        float dx = x - mid, dy = y - mid;
                        float r2 = dx * dx + dy * dy;
                        if (r2 >= inner * inner && r2 <= outer * outer) continue;
                        ring = false;
                        break;
                    }
                }
            });
            return ring;
        }

        public void Begin()
        {
            Images.Clear();
            Alpha = 1;
            Invalidate(Invalidation.DrawNode);
        }

        protected override DrawNode CreateDrawNode() => new Node(this);

        sealed class Node(SpriteBatch batch) : DrawNode(batch)
        {
            readonly List<Image> images = [];

            public override void ApplyState()
            {
                base.ApplyState();
                images.Clear();
                images.AddRange(batch.Images);
            }

            IVertexBatch<TexturedVertex2D>? vertices;
            // 将轴线放在每条边的中点，外边界与贴图方形相切，UV 不会越过图集边缘。
            static readonly Vector2[] circle = Enumerable.Range(0, 16).Select(i =>
            {
                var (sin, cos) = MathF.SinCos((i + .5f) * MathF.Tau / 16);
                return new Vector2(cos, sin) / MathF.Cos(MathF.PI / 16);
            }).ToArray();

            static void DrawRing(IVertexBatch<TexturedVertex2D> vertices, Quad quad, TexturedVertex2D vertex, bool each)
            {
                var u = (quad.TopRight - quad.TopLeft) * .5f;
                var v = (quad.BottomLeft - quad.TopLeft) * .5f;
                var centre = quad.TopLeft + u + v;
                var rect = vertex.TextureRect;
                var mid = new Vector2(rect.X + rect.Z, rect.Y + rect.W) * .5f;
                var half = new Vector2(rect.Z - rect.X, rect.W - rect.Y) * .5f;
                TexturedVertex2D At(Vector2 unit)
                {
                    vertex.Position = centre + u * unit.X + v * unit.Y;
                    vertex.TexturePosition = mid + unit * half;
                    return vertex;
                }
                float inner = (each ? 460f / 490 : 425f / 540) * MathF.Cos(MathF.PI / 16);
                var outerEdge = At(circle[^1]);
                var innerEdge = At(circle[^1] * inner);
                foreach (var unit in circle)
                {
                    vertices.Add(innerEdge);
                    vertices.Add(innerEdge = At(unit * inner));
                    var previous = outerEdge;
                    vertices.Add(outerEdge = At(unit));
                    vertices.Add(previous);
                }
            }

            protected override void Dispose(bool isDisposing)
            {
                if (isDisposing) vertices?.Dispose();
                base.Dispose(isDisposing);
            }

            protected override void Draw(IRenderer renderer)
            {
                base.Draw(renderer);
                if (images.Count == 0) return;
                var transform = DrawInfo.Matrix;
                var parent = DrawColourInfo.Colour;
                bool white = parent.Equals((SRGBColour)Color4.White);
                var shader = batch.shader;
                // 大量连续的同图集贴图共用较大的顶点缓冲，减少每帧向驱动提交的小批次。
                if (images.Count >= 256) vertices ??= renderer.CreateQuadBatch<TexturedVertex2D>(2048, 8);
                shader.Bind();
                try
                {
                    foreach (var image in images)
                    {
                        if (!image.Texture.Available) continue;
                        Vector2 half = image.Size * .5f;
                        Vector2 x = new(half.X, 0), y = new(0, half.Y);
                        if (image.Angle != 0)
                        {
                            var (sin, cos) = MathF.SinCos(float.DegreesToRadians(image.Angle));
                            x = new(cos * half.X, sin * half.X);
                            y = new(-sin * half.Y, cos * half.Y);
                        }
                        var p = image.Centre;
                        var quad = new Quad(
                            Vector2Extensions.Transform(p - x - y, transform),
                            Vector2Extensions.Transform(p + x - y, transform),
                            Vector2Extensions.Transform(p - x + y, transform),
                            Vector2Extensions.Transform(p + x + y, transform));
                        if (vertices == null || !white)
                        {
                            var colour = ColourInfo.SingleColour(image.Colour);
                            if (!white) colour.ApplyChild(parent);
                            renderer.DrawQuad(image.Texture, quad, colour);
                            continue;
                        }
                        if (!renderer.BindTexture(image.Texture)) continue;
                        var uv = image.Texture.GetTextureRect();
                        var vertex = new TexturedVertex2D(renderer)
                        {
                            Colour = image.Colour,
                            TextureRect = new(uv.Left, uv.Top, uv.Right, uv.Bottom)
                        };
                        if (image.Ring) DrawRing(vertices, quad, vertex, image.Texture.Width == 980);
                        else
                        {
                            vertex.Position = quad.BottomLeft;
                            vertex.TexturePosition = uv.BottomLeft;
                            vertices.Add(vertex);
                            vertex.Position = quad.BottomRight;
                            vertex.TexturePosition = uv.BottomRight;
                            vertices.Add(vertex);
                            vertex.Position = quad.TopRight;
                            vertex.TexturePosition = uv.TopRight;
                            vertices.Add(vertex);
                            vertex.Position = quad.TopLeft;
                            vertex.TexturePosition = uv.TopLeft;
                            vertices.Add(vertex);
                        }
                    }
                }
                finally { shader.Unbind(); }
            }
        }
    }

    sealed partial class NoteLayer
    {
        public readonly List<SpriteBatch> Batches = [];
        public int NextBatch, LastBatches, LastUsed, Batched;
        public bool Batch;

        public SpriteBatch StartBatch(float depth)
        {
            if (NextBatch == Batches.Count)
            {
                var batch = new SpriteBatch { RelativeSizeAxes = Axes.Both, Depth = depth };
                Batches.Add(batch);
                Add(batch);
            }
            var current = Batches[NextBatch++];
            if (current.Depth != depth) ChangeChildDepth(current, depth);
            current.Begin();
            return current;
        }

        public void FinishFrame()
        {
            for (int i = Used; i < LastUsed; i++) Sprites[i].Alpha = 0;
            for (int i = NextBatch; i < LastBatches; i++) Batches[i].Alpha = 0;
            LastUsed = Used;
            LastBatches = NextBatch;
            Batched = 0;
            for (int i = 0; i < NextBatch; i++) Batched += Batches[i].Images.Count;
            NextBatch = 0;
            Batch = false;
        }
    }

    SpriteBatch CurrentBatch()
    {
        float depth = .25f - used;
        return ui.NextBatch > 0 && ui.Batches[ui.NextBatch - 1].Depth == depth
            ? ui.Batches[ui.NextBatch - 1] : ui.StartBatch(depth);
    }

    // 只有无需单独着色器或后续变换的贴图走这里。遇到独立精灵时自动划分绘制层。
    void Flat(Texture texture, float x, float y, float w, float h, string color = bright, float opacity = 1, float angle = 0, bool ring = false)
    {
        if (!ui.Batch || ui.NextBatch >= 32)
        {
            Draw(texture, x, y, w, h, color, opacity, angle);
            return;
        }
        var batch = CurrentBatch();
        var tint = Col(color);
        tint.A = Math.Clamp(opacity, 0, 1);
        batch.Images.Add(new(texture, new(x, y), new(Math.Max(.01f, w), Math.Max(.01f, h)), angle, tint, ring));
    }
}
