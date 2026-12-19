using MyNote.Core.Brushes;
using MyNote.Core.Geometry;
using MyNote.Core.Model;
using SkiaSharp;

namespace MyNote.Core.Rendering;

/// <summary>
/// 플랫폼 공통 렌더러. 확정된 획은 비트맵 캐시에 그려 두고, 매 프레임은 캐시 + 쓰는 중인 획만 그린다.
/// 그리는 순서: 배경 → 언더레이 → (이미지) → 형광펜 → 필기.
/// 2페이지 펼침에서는 함께 펼친 쪽(partner)도 같은 캐시에 그린다.
/// </summary>
public sealed class PageRenderer : IDisposable
{
    private static readonly SKColor DeskColor = new(0xFF6E6A64);

    private SKSurface? _cache;
    private int _cacheW, _cacheH, _cacheVersion = -1;
    private Page? _cachePage;
    private PageLayout _cacheLayout;
    private Page? _cachePartner;
    private int _cachePartnerVersion = -1;
    private PageLayout _cachePartnerLayout;

    public void Render(SKCanvas canvas, Page page, PageLayout layout, int widthPx, int heightPx,
        Stroke? activeStroke = null, SKPoint? eraserMm = null, float eraserRadiusMm = 0f, float offsetX = 0f,
        PageImage? selectedImage = null, float handleRadiusPx = 0f, Page? partner = null, PageLayout partnerLayout = default)
    {
        if (!EnsureCache(page, layout, widthPx, heightPx, partner, partnerLayout))
        {
            // 캐시를 만들 수 없으면 직접 그린다
            DrawAll(canvas, page, layout, partner, partnerLayout);
        }
        else
        {
            canvas.Clear(DeskColor);
            canvas.DrawSurface(_cache, offsetX, 0);
        }

        if (activeStroke is null && eraserMm is null && selectedImage is null) return;

        canvas.Save();
        canvas.Translate(layout.OffsetX, layout.OffsetY);
        canvas.Scale(layout.Scale);
        canvas.ClipRect(new SKRect(0, 0, Page.WidthMm, Page.HeightMm));

        if (activeStroke is not null) StrokePainter.Draw(canvas, activeStroke, finished: false);

        if (eraserMm is { } e)
        {
            using var ring = new SKPaint
            {
                Color = new SKColor(0x90606060),
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 1.5f / layout.Scale,
                IsAntialias = true,
            };
            canvas.DrawCircle(e.X, e.Y, eraserRadiusMm, ring);
        }

        if (selectedImage is not null) DrawSelection(canvas, selectedImage.Placement, layout, handleRadiusPx);

        canvas.Restore();
    }

    /// <summary>마지막으로 그린 화면(확정된 획까지). 페이지 넘김 애니메이션에 쓴다.</summary>
    public SKImage? SnapshotCache() => _cache?.Snapshot();

    private bool EnsureCache(Page page, PageLayout layout, int w, int h, Page? partner, PageLayout partnerLayout)
    {
        if (w <= 0 || h <= 0) return false;

        if (_cache is null || w != _cacheW || h != _cacheH)
        {
            _cache?.Dispose();
            _cache = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
            _cacheW = w;
            _cacheH = h;
            _cacheVersion = -1;
            if (_cache is null) return false;
        }

        var partnerVersion = partner?.Version ?? -1;
        if (_cacheVersion != page.Version || !ReferenceEquals(_cachePage, page) || _cacheLayout != layout
            || !ReferenceEquals(_cachePartner, partner) || _cachePartnerVersion != partnerVersion || _cachePartnerLayout != partnerLayout)
        {
            DrawAll(_cache.Canvas, page, layout, partner, partnerLayout);
            _cache.Canvas.Flush();
            _cacheVersion = page.Version;
            _cachePage = page;
            _cacheLayout = layout;
            _cachePartner = partner;
            _cachePartnerVersion = partnerVersion;
            _cachePartnerLayout = partnerLayout;
        }

        return true;
    }

    private static void DrawAll(SKCanvas canvas, Page page, PageLayout layout, Page? partner, PageLayout partnerLayout)
    {
        canvas.Clear(DeskColor);
        DrawAt(canvas, page, layout);
        if (partner is not null && partnerLayout.Scale > 0) DrawAt(canvas, partner, partnerLayout);
    }

    private static void DrawAt(SKCanvas canvas, Page page, PageLayout layout)
    {
        canvas.Save();
        canvas.Translate(layout.OffsetX, layout.OffsetY);
        canvas.Scale(layout.Scale);
        DrawPage(canvas, page);
        canvas.Restore();
    }

    /// <summary>mm 좌표계 캔버스에 페이지 전체를 그린다. 내보내기·썸네일에도 쓴다.</summary>
    /// <param name="includePaper">false면 속지(재질·색·언더레이 선)를 빼고 이미지와 필기만 그린다 (기획서 3.7).</param>
    public static void DrawPage(SKCanvas canvas, Page page, bool includePaper = true)
    {
        if (includePaper) UnderlayRenderer.DrawPaper(canvas, page.Underlay);
        canvas.Save();
        canvas.ClipRect(new SKRect(0, 0, Page.WidthMm, Page.HeightMm));
        if (includePaper) UnderlayRenderer.Draw(canvas, page.Underlay, page.Date);

        // 이미지는 언더레이 위, 필기 아래 (기획서 3.4)
        foreach (var img in page.Images) DrawImage(canvas, img);

        // 형광펜은 글자 아래에 깔린다
        foreach (var s in page.Strokes)
            if (BrushCatalog.Get(s.Brush).Mode == RenderMode.Highlighter) StrokePainter.Draw(canvas, s);
        foreach (var s in page.Strokes)
            if (BrushCatalog.Get(s.Brush).Mode != RenderMode.Highlighter) StrokePainter.Draw(canvas, s);

        canvas.Restore();
    }

    private static readonly SKSamplingOptions ImageSampling = new(SKFilterMode.Linear, SKMipmapMode.Linear);

    private static void DrawImage(SKCanvas canvas, PageImage img)
    {
        var p = img.Placement;
        canvas.Save();
        canvas.Translate(p.Center.X, p.Center.Y);
        canvas.RotateDegrees(p.Rotation);
        canvas.DrawImage(img.Asset.Image, new SKRect(-p.W / 2f, -p.H / 2f, p.W / 2f, p.H / 2f), ImageSampling);
        canvas.Restore();
    }

    /// <summary>이미지 편집 모드에서 선택한 이미지의 테두리와 손잡이 (화면 픽셀 크기 고정).</summary>
    private static void DrawSelection(SKCanvas canvas, ImagePlacement p, PageLayout layout, float handleRadiusPx)
    {
        var px = 1f / layout.Scale;  // 1 화면 픽셀 = px mm
        var r = handleRadiusPx * px;
        var accent = new SKColor(0xFF2F7A63);

        using var line = new SKPaint { Color = accent, Style = SKPaintStyle.Stroke, StrokeWidth = 2f * px, IsAntialias = true };
        using var fill = new SKPaint { Color = SKColors.White, Style = SKPaintStyle.Fill, IsAntialias = true };

        canvas.Save();
        canvas.Translate(p.Center.X, p.Center.Y);
        canvas.RotateDegrees(p.Rotation);
        canvas.DrawRect(new SKRect(-p.W / 2f, -p.H / 2f, p.W / 2f, p.H / 2f), line);
        canvas.Restore();

        var top = ImageGeometry.ToWorld(p, new SKPoint(0, -p.H / 2f));
        var rot = ImageGeometry.RotateHandle(p, RotateHandleOffsetMm(layout, handleRadiusPx));
        canvas.DrawLine(top, rot, line);
        canvas.DrawCircle(rot, r * 0.8f, fill);
        canvas.DrawCircle(rot, r * 0.8f, line);

        for (var i = 0; i < 4; i++)
        {
            var c = ImageGeometry.Corner(p, i);
            var rect = new SKRect(c.X - r * 0.6f, c.Y - r * 0.6f, c.X + r * 0.6f, c.Y + r * 0.6f);
            canvas.DrawRect(rect, fill);
            canvas.DrawRect(rect, line);
        }
    }

    /// <summary>회전 손잡이가 위쪽 가장자리에서 떨어진 거리 (mm). 화면에서 손잡이 3개 크기만큼.</summary>
    public static float RotateHandleOffsetMm(PageLayout layout, float handleRadiusPx) => handleRadiusPx * 3f / layout.Scale;

    public void Dispose()
    {
        _cache?.Dispose();
        _cache = null;
    }
}
