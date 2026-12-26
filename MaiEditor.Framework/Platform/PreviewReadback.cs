// MaiEditor 离线导出专用。直接使用项目固定版本的 Veldrid 后端，其他格式回退到框架的标准读回。
using System;
using System.Runtime.InteropServices;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Veldrid;
using osu.Framework.Graphics.Veldrid.Textures;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Veldrid;

namespace MaiEditor;

public sealed class PreviewReadback(IRenderer renderer) : IDisposable
{
    const ulong fenceTimeoutNs = 5_000_000_000;
    Texture? staging;
    CommandList? commands;
    Fence? fence;

    // 与帧缓冲共用绘制线程。固定的 RGBA8 输出只需要一份暂存纹理和一次 CPU 拷贝。
    public Image<Rgba32>? Read(IFrameBuffer buffer)
    {
        if (renderer is not IVeldridRenderer backend || backend.Device.BackendType != GraphicsBackend.Direct3D11 ||
            buffer.Texture.NativeTexture is not VeldridTexture native ||
            native.GetResourceList() is not [{ Texture: var source }] ||
            source.Format is not (PixelFormat.R8G8B8A8UNorm or PixelFormat.R8G8B8A8UNormSRgb) ||
            source.SampleCount != TextureSampleCount.Count1 || source.ArrayLayers != 1)
            return renderer.ExtractFrameBufferData(buffer);

        if (staging != null && (staging.Width != source.Width || staging.Height != source.Height || staging.Format != source.Format))
            Release();
        staging ??= backend.Factory.CreateTexture(TextureDescription.Texture2D(source.Width, source.Height, 1, 1,
            source.Format, TextureUsage.Staging));
        commands ??= backend.Factory.CreateCommandList();
        fence ??= backend.Factory.CreateFence(false);
        commands.Begin();
        // 主纹理可能自带多层缩小图，编码器只消费第 0 层。
        commands.CopyTexture(source, staging, mipLevel: 0, arrayLayer: 0);
        commands.End();
        var device = backend.Device;
        device.SubmitCommands(commands, fence);
        if (!device.WaitForFence(fence, fenceTimeoutNs)) return null;
        device.ResetFence(fence);

        var mapped = device.Map<Rgba32>(staging, MapMode.Read);
        try
        {
            int row = checked((int)mapped.MappedResource.RowPitch);
            int height = checked((int)source.Height);
            int width = checked((int)source.Width);
            int bytes = checked(width * 4);
            if (row < bytes || mapped.SizeInBytes < checked((height - 1) * row + bytes)) return null;
            if (bytes == row)
                return Image.LoadPixelData<Rgba32>(MemoryMarshal.CreateReadOnlySpan(ref mapped[0], checked(width * height)), width, height);

            // 驱动可能在每行末尾填充对齐字节，不能把这些字节写进视频。
            var image = new Image<Rgba32>(width, height);
            try
            {
                image.ProcessPixelRows(rows =>
                {
                    for (int y = 0; y < height; y++)
                        MemoryMarshal.CreateReadOnlySpan(ref mapped[0, y], width).CopyTo(rows.GetRowSpan(y));
                });
                return image;
            }
            catch { image.Dispose(); throw; }
        }
        finally { device.Unmap(staging); }
    }

    void Release()
    {
        fence?.Dispose();
        commands?.Dispose();
        staging?.Dispose();
        fence = null;
        commands = null;
        staging = null;
    }

    public void Dispose() => renderer.ScheduleDisposal(static reader => reader.Release(), this);
}
