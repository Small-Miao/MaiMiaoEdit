using osu.Framework.Graphics.Textures;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace MaiEditor;

public partial class Studio
{
    const int coverSize = 72;
    byte[]? recentCover;

    // 复用实际打开的背景，缓存固定大小的 RGBA 像素。起始页不需要再访问用户的文件或解码整张图片。
    void CaptureCover(Image<Rgba32> source)
    {
#if !ANDROID
        movieCoverScale = CoverScale(source);
#endif
        using var thumb = source.Clone(context => context.Resize(new ResizeOptions
        {
            Size = new(coverSize, coverSize), Mode = ResizeMode.Crop
        }));
        var pixels = new byte[coverSize * coverSize * 4];
        thumb.CopyPixelDataTo(pixels);
        recentCover = pixels;
    }

    Sprite CoverSprite(byte[] pixels)
    {
        var texture = renderer.CreateTexture(coverSize, coverSize);
        texture.SetData(new TextureUpload(SixLabors.ImageSharp.Image.LoadPixelData<Rgba32>(pixels, coverSize, coverSize)));
        return new CoverImage { RelativeSizeAxes = Axes.Both, Texture = texture };
    }

    sealed partial class CoverImage : Sprite
    {
        protected override void Dispose(bool isDisposing)
        {
            if (isDisposing) Texture?.Dispose();
            base.Dispose(isDisposing);
        }
    }
}
