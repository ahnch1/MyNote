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

    /// <summary>
    /// 2페이지 펼침 (기획서 3.5): 두 A4를 책처럼 가운데 맞춰 나란히 놓는다. gapPx는 두 쪽 사이의 틈.
    /// </summary>
    public static (PageLayout Left, PageLayout Right) FitSpread(float viewWidthPx, float viewHeightPx, float marginPx = 16f, float gapPx = 0f)
    {
        var w = Math.Max(1f, viewWidthPx - marginPx * 2 - gapPx);
        var h = Math.Max(1f, viewHeightPx - marginPx * 2);
        var scale = Math.Min(w / (Page.WidthMm * 2), h / Page.HeightMm);
        var pageW = Page.WidthMm * scale;
        var oy = (viewHeightPx - Page.HeightMm * scale) / 2f;
        var cx = viewWidthPx / 2f;
        return (new PageLayout(scale, cx - gapPx / 2f - pageW, oy), new PageLayout(scale, cx + gapPx / 2f, oy));
    }

    public SKPoint ToMm(float px, float py) => new((px - OffsetX) / Scale, (py - OffsetY) / Scale);

    public SKPoint ToPx(float mmX, float mmY) => new(OffsetX + mmX * Scale, OffsetY + mmY * Scale);

    public SKRect PageRectPx => new(OffsetX, OffsetY, OffsetX + Page.WidthMm * Scale, OffsetY + Page.HeightMm * Scale);

    /// <summary>화면 픽셀 좌표가 페이지 안인지.</summary>
    public bool ContainsPx(float px, float py) => Scale > 0 && PageRectPx.Contains(px, py);

    public bool Contains(SKPoint mm) => mm.X >= 0 && mm.Y >= 0 && mm.X <= Page.WidthMm && mm.Y <= Page.HeightMm;
}
