using MyNote.Core.Editing;
using MyNote.Core.Model;
using SkiaSharp;

namespace MyNote.Core.Rendering;

/// <summary>
/// 브러시 미리보기 목록용 견본 획. 실제 렌더러로 그리므로 필압·속도·선 타입이 그대로 보인다.
/// </summary>
public static class BrushPreview
{
    private const float SpanMm = 44f;

    /// <summary>투명 배경 PNG.</summary>
    public static byte[] RenderPng(BrushKind kind, BrushSettings settings, int widthPx, int heightPx)
    {
        using var surface = SKSurface.Create(new SKImageInfo(widthPx, heightPx, SKColorType.Rgba8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        var scale = widthPx / (SpanMm + 8f);
        canvas.Translate(widthPx / 2f, heightPx / 2f);
        canvas.Scale(scale);
        StrokePainter.Draw(canvas, SampleStroke(kind, settings, heightPx / scale));

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>
    /// 가로로 흐르는 S자 곡선. 필압은 약 → 강 → 약, 가운데에서 빠르게 써서 속도 반응도 보인다.
    /// 좌표는 가운데가 (0, 0)인 mm.
    /// </summary>
    public static Stroke SampleStroke(BrushKind kind, BrushSettings settings, float heightMm)
    {
        var amp = MathF.Min(heightMm * 0.28f, 6f);
        var stroke = new Stroke
        {
            Brush = kind,
            Color = settings.Color,
            BaseWidthMm = MathF.Min(settings.WidthMm, heightMm * 0.45f),
            Line = settings.Line,
            NibAngleDeg = settings.NibAngleDeg,
            Spray = settings.Spray,
            Water = settings.Water,
            Seed = 7,
        };

        const int n = 60;
        float t = 0;
        for (var i = 0; i <= n; i++)
        {
            var u = (float)i / n;
            var x = (u - 0.5f) * SpanMm;
            var y = -MathF.Sin(u * MathF.Tau) * amp;
            var pressure = 0.25f + 0.75f * MathF.Sin(u * MathF.PI);
            stroke.Points.Add(new InkPoint(x, y, (long)t, pressure));
            t += 6f + 14f * MathF.Abs(u - 0.5f) * 2f; // 가운데가 빠름
        }
        return stroke;
    }
}
