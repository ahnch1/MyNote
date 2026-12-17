using MyNote.Core.Model;
using SkiaSharp;

namespace MyNote.Core.Rendering;

/// <summary>페이지 목록용 미리보기 (thumbs/p_{id}.webp).</summary>
public static class ThumbnailRenderer
{
    public const int WidthPx = 248;

    public static byte[] RenderWebp(Page page, int widthPx = WidthPx, int quality = 80) =>
        Render(page, widthPx, SKEncodedImageFormat.Webp, quality);

    public static byte[] Render(Page page, int widthPx, SKEncodedImageFormat format, int quality)
    {
        var scale = widthPx / Page.WidthMm;
        var heightPx = (int)MathF.Ceiling(Page.HeightMm * scale);
        using var surface = SKSurface.Create(new SKImageInfo(widthPx, heightPx, SKColorType.Rgba8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.White);
        canvas.Scale(scale);
        PageRenderer.DrawPage(canvas, page);
        using var image = surface.Snapshot();
        using var data = image.Encode(format, quality);
        return data.ToArray();
    }
}
