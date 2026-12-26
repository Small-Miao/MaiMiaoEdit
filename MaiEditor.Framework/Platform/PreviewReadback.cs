// MaiEditor 离线导出专用。直接使用项目固定版本的 Veldrid 后端，其他格式回退到框架的标准读回。
using System;
using System.Runtime.InteropServices;
using osu.Framework.Graphics.OpenGL;
using osu.Framework.Graphics.Rendering;
using osu.Framework.Graphics.Veldrid;
using osu.Framework.Graphics.Veldrid.Textures;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Memory;
using SixLabors.ImageSharp.PixelFormats;
using GL = osuTK.Graphics.ES30.GL;
using GLName = osuTK.Graphics.ES30.GetPName;
using GLFormat = osuTK.Graphics.ES30.PixelFormat;
using GLType = osuTK.Graphics.ES30.PixelType;
using Veldrid;

namespace MaiEditor;

public sealed class PreviewReadback(IRenderer renderer) : IDisposable
{
    const ulong fenceTimeoutNs = 5_000_000_000;
    Texture? staging;
    CommandList? commands;
    Fence? fence;

    // OpenGL 在 BeginFrame 才重新绑定当前上下文，不能推迟到下一轮绘制前的调度器。
    public bool ReadDuringDraw => renderer is GLRenderer;

    // 画面已经在同一上下文内绘制完成。固定连续的接收区，读完后把所有权直接移交给编码线程。
    static unsafe Image<Rgba32>? ReadOpenGL(IFrameBuffer buffer)
    {
        int width = buffer.Texture.Width, height = buffer.Texture.Height;
        int alignment = GL.GetInteger(GLName.PackAlignment);
        // 不允许 GL 将接收指针解释为缓冲区偏移，也不能让驱动写出目标像素行。
        if (width <= 0 || height <= 0 || alignment <= 0 || (long)width * 4 % alignment != 0 ||
            GL.GetInteger(GLName.PixelPackBufferBinding) != 0 || GL.GetInteger(GLName.PackRowLength) != 0 ||
            GL.GetInteger(GLName.PackSkipPixels) != 0 || GL.GetInteger(GLName.PackSkipRows) != 0) return null;

        var pixels = MemoryAllocator.Default.Allocate<Rgba32>(checked(width * height), AllocationOptions.Clean);
        try
        {
            buffer.Bind();
            try
            {
                using var pin = pixels.Memory.Pin();
                GL.ReadPixels(0, 0, width, height, GLFormat.Rgba, GLType.UnsignedByte, (IntPtr)pin.Pointer);
            }
            finally { buffer.Unbind(); }
            return Image.WrapMemory<Rgba32>(pixels, width, height);
        }
        catch { pixels.Dispose(); throw; }
    }

    // Direct3D 11 与帧缓冲共用绘制线程。固定的 RGBA8 输出只需要一份暂存纹理和一次 CPU 拷贝。
    public Image<Rgba32>? Read(IFrameBuffer buffer)
    {
        if (ReadDuringDraw) return ReadOpenGL(buffer);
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
