// SPDX-License-Identifier: GPL-3.0-only
// 以 osu!framework 的渲染接口适配 MajdataViewAlpha 的 AlphaGlassMesh.Blit。
using System.Runtime.InteropServices;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Shaders;
using osu.Framework.Graphics.Shaders.Types;

namespace MaiEditor;

internal sealed class GlassMap : IDisposable
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    record struct Parameters
    {
        public UniformVector4 Frame, Effect;
    }

    readonly IFrameBuffer?[] maps = new IFrameBuffer?[2];
    readonly IUniformBuffer<Parameters>?[] data = new IUniformBuffer<Parameters>?[2];
    IVertexBatch<GlassVertex>? triangles;
    Vector2 size;
    float strength, phase;
    bool active;

    public void Prepare(IRenderer renderer, IShader shader, Vector2 dimensions, float amount, float elapsed)
    {
        active = amount > .0001f;
        if (!active) return;
        elapsed = Math.Max(0, elapsed);
        if (size == dimensions && strength == amount && phase == elapsed) return;

        // 框架的彩色目标每通道 8 位。第一张图分高低字节保存 16 位 UV，第二张保存反射率和透射率。
        var vertices = GlassGeometry.Vertices;
        triangles ??= renderer.CreateLinearBatch<GlassVertex>(vertices.Length, 3, PrimitiveTopology.Triangles);
        renderer.PushScissorState(false);
        renderer.PushDepthInfo(new DepthInfo(true, true, BufferTestFunction.LessThanOrEqual));
        try
        {
            renderer.SetBlend(BlendingParameters.None);
            for (int i = 0; i < maps.Length; i++)
            {
                var target = maps[i] ??= renderer.CreateFrameBuffer(renderBufferFormats: [RenderBufferFormat.D24S8],
                    filteringMode: TextureFilteringMode.Nearest);
                target.Size = dimensions;
                var buffer = data[i] ??= renderer.CreateUniformBuffer<Parameters>();
                buffer.Data = new()
                {
                    Frame = new Vector4(dimensions.X, dimensions.Y, dimensions.X / dimensions.Y, i),
                    Effect = new Vector4(amount, elapsed, 0, 0)
                };
                target.Bind();
                try
                {
                    renderer.Clear(ClearInfo.Default);
                    shader.BindUniformBlock("m_Glass", buffer);
                    shader.Bind();
                    try
                    {
                        foreach (var vertex in vertices) triangles.Add(vertex);
                        triangles.Draw();
                    }
                    finally { shader.Unbind(); }
                }
                finally { target.Unbind(); }
            }
            (size, strength, phase) = (dimensions, amount, elapsed);
        }
        finally
        {
            renderer.PopDepthInfo();
            renderer.PopScissorState();
        }
    }

    public void Bind(IRenderer renderer, IFrameBuffer fallback)
    {
        for (int i = 0; i < maps.Length; i++)
            renderer.BindTexture((active ? maps[i]! : fallback).Texture, i + 4);
    }

    public void Dispose()
    {
        triangles?.Dispose();
        foreach (var buffer in data) buffer?.Dispose();
        foreach (var map in maps) map?.Dispose();
    }
}
