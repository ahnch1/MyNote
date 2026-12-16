using MyNote.Core.Model;
using SkiaSharp;

namespace MyNote.Core.Rendering;

/// <summary>A4 페이지를 뷰포트(px) 가운데에 맞추고 mm ↔ px 변환을 담당한다.</summary>
public readonly record struct PageLayout(float Scale, float OffsetX, float OffsetY)
{
    public static PageLayout Fit(float viewWidthPx, float viewHeightPx, float marginPx = 16f)
    {
        var w = Math.Max(1f, viewWidthPx - marginPx * 2);
        var h = Math.Max(1f, viewHeightPx - marginPx * 2);
        var scale = Math.Min(w / Page.WidthMm, h / Page.HeightMm);
        var ox = (viewWidthPx - Page.WidthMm * scale) / 2f;
        var oy = (viewHeightPx - Page.HeightMm * scale) / 2f;
        return new PageLayout(scale, ox, oy);
    }

    public SKPoint ToMm(float px, float py) => new((px - OffsetX) / Scale, (py - OffsetY) / Scale);

    public SKPoint ToPx(float mmX, float mmY) => new(OffsetX + mmX * Scale, OffsetY + mmY * Scale);

    public SKRect PageRectPx => new(OffsetX, OffsetY, OffsetX + Page.WidthMm * Scale, OffsetY + Page.HeightMm * Scale);

    public bool Contains(SKPoint mm) => mm.X >= 0 && mm.Y >= 0 && mm.X <= Page.WidthMm && mm.Y <= Page.HeightMm;
}
