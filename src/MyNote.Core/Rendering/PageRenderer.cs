using MyNote.Core.Brushes;
using MyNote.Core.Model;
using SkiaSharp;

namespace MyNote.Core.Rendering;

/// <summary>
/// 플랫폼 공통 렌더러. WPF와 Android가 같은 코드로 페이지를 그린다.
/// 그리는 순서: 배경 → 언더레이 → (이미지) → 필기.
/// </summary>
public sealed class PageRenderer
{
    public void Render(SKCanvas canvas, Page page, PageLayout layout, Stroke? activeStroke = null)
    {
        canvas.Clear(new SKColor(0xFF6E6A64));

        canvas.Save();
        canvas.Translate(layout.OffsetX, layout.OffsetY);
        canvas.Scale(layout.Scale);   // 이후 좌표는 mm

        DrawPaper(canvas, page.Underlay);
        DrawUnderlay(canvas, page.Underlay);

        foreach (var s in page.Strokes) DrawStroke(canvas, s);
        if (activeStroke is not null) DrawStroke(canvas, activeStroke);

        canvas.Restore();
    }

    private static void DrawPaper(SKCanvas canvas, Underlay u)
    {
        using var shadow = new SKPaint { Color = new SKColor(0, 0, 0, 60), IsAntialias = true };
        canvas.DrawRect(1.2f, 1.2f, Page.WidthMm, Page.HeightMm, shadow);
        using var paper = new SKPaint { Color = new SKColor(u.PaperColor), IsAntialias = true };
        canvas.DrawRect(0, 0, Page.WidthMm, Page.HeightMm, paper);
    }

    private static void DrawUnderlay(SKCanvas canvas, Underlay u)
    {
        if (u.Type == UnderlayType.Blank) return;

        using var line = new SKPaint
        {
            Color = new SKColor(u.LineColor),
            StrokeWidth = 0.2f,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
        };

        // TODO: College / Manuscript / PictureDiary 는 4단계(꾸미기)에서 구현. 지금은 줄 노트로 대체.
        const float top = 20f, side = 10f;
        for (var y = top; y <= Page.HeightMm - 10f; y += u.LineGapMm)
            canvas.DrawLine(side, y, Page.WidthMm - side, y, line);
    }

    /// <summary>
    /// 연속선 렌더링(펜·붓). 점마다 굵기를 계산해 원형 캡 선분으로 잇는다.
    /// 성능 최적화(외곽선 폴리곤, 비트맵 캐시)는 1단계에서 진행한다.
    /// </summary>
    public static void DrawStroke(SKCanvas canvas, Stroke stroke)
    {
        var pts = stroke.Points;
        if (pts.Count == 0) return;

        var model = WidthModel.For(stroke.Brush);
        var color = new SKColor(stroke.Color);
        if (stroke.Brush == BrushKind.Highlighter) color = color.WithAlpha(90);

        using var paint = new SKPaint
        {
            Color = color,
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeCap = stroke.Brush == BrushKind.Highlighter ? SKStrokeCap.Square : SKStrokeCap.Round,
        };

        if (pts.Count == 1)
        {
            paint.Style = SKPaintStyle.Fill;
            var r = stroke.BaseWidthMm * model.PressureFactor(pts[0].Pressure) / 2f;
            canvas.DrawCircle(pts[0].X, pts[0].Y, r, paint);
            return;
        }

        var prevWidth = 0f;
        for (var i = 1; i < pts.Count; i++)
        {
            var a = pts[i - 1];
            var b = pts[i];
            var dist = MathF.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
            var dt = Math.Max(1, b.TimeMs - a.TimeMs);
            var w = stroke.BaseWidthMm * model.PressureFactor(b.Pressure) * model.SpeedFactor(dist / dt);
            w = model.Smooth(prevWidth, w);
            prevWidth = w;

            paint.StrokeWidth = w;
            canvas.DrawLine(a.X, a.Y, b.X, b.Y, paint);
        }
    }
}
