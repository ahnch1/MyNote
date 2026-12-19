using MyNote.Core.Brushes;
using MyNote.Core.Geometry;
using MyNote.Core.Model;
using SkiaSharp;

namespace MyNote.Core.Rendering;

/// <summary>
/// 물을 머금은 붓: 수채화와 붓글씨(붓펜)의 번짐. 물의 양(<see cref="Stroke.Water"/>) 0~1로 번지는 정도를 조절한다.
/// 1) 번짐: 획보다 넓고 가장자리가 불규칙한 흐린 띠. 천천히·세게 칠한 곳(물이 많이 나온 곳)일수록 멀리 퍼진다.
/// 2) 물자국 꽃: 물이 고인 곳에 옅게 피는 둥근 얼룩.
/// 3) 본체: 물이 많을수록 옅어진다(먹의 농담). 수채화는 마르며 가장자리에 물감이 모여 테두리가 진하다.
/// 모양은 획의 시드와 경로 위치로만 정해져, 다시 열어도 같다. 획 하나는 한 레이어에 그려 자기 자신과 겹쳐도 진해지지 않는다.
/// </summary>
internal static class WetPainter
{
    public static void Draw(SKCanvas canvas, Stroke stroke, BrushInfo info, LinePattern.Result pattern, SKColor color)
    {
        var wet = info.Wet!;
        var water = Math.Clamp(float.IsFinite(stroke.Water) ? stroke.Water : 0f, BrushCatalog.MinWater, BrushCatalog.MaxWater);
        var seed = stroke.Seed;
        var w0 = MathF.Max(0.3f, stroke.BaseWidthMm);

        var bodyRuns = wet.Ripple > 0f ? pattern.Runs.Select(r => Ripple(r, seed, wet.Ripple)).ToList() : pattern.Runs.ToList();
        using var body = StrokePainter.BuildPath(bodyRuns, pattern.Dots);

        var reach = wet.BleedReach * water;
        var bounds = body.Bounds;
        bounds.Inflate(w0 * (1.5f + 3f * reach) + 1f, w0 * (1.5f + 3f * reach) + 1f);

        canvas.SaveLayer(bounds, null);

        // 1) 번짐
        if (water > 0.01f)
        {
            var bleedRuns = pattern.Runs.Select(r => Spread(r, seed, reach, water, w0)).ToList();
            var bleedDots = pattern.Dots.Select(d => d with { Width = d.Width * (1f + reach) }).ToList();
            using var bleed = StrokePainter.BuildPath(bleedRuns, bleedDots);
            using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, w0 * (0.05f + 0.18f * water));
            using var paint = new SKPaint
            {
                Color = color.WithAlpha(Alpha(color, wet.BleedAlpha * (0.45f + 0.55f * water))),
                IsAntialias = true,
                MaskFilter = blur,
            };
            canvas.DrawPath(bleed, paint);

            // 2) 물자국 꽃
            if (wet.Bloom > 0f) DrawBlooms(canvas, bleedRuns, seed, wet, water, color);
        }

        // 3) 본체: 물이 많을수록 옅다
        var bodyAlpha = wet.BodyAlpha * (1f - wet.Thinning * water);
        if (wet.EdgeDarken > 0f)
        {
            // 가장자리 진하게: 진한 본체를 그린 뒤, 흐리게 한 본체로 안쪽을 더 많이 덜어 낸다
            var rim = MathF.Min(1f, bodyAlpha * (1f + wet.EdgeDarken * (0.6f + 0.4f * water)));
            canvas.SaveLayer(bounds, null);
            using (var soft = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, w0 * (0.03f + 0.05f * water)))
            using (var paint = new SKPaint { Color = color.WithAlpha(Alpha(color, rim)), IsAntialias = true, MaskFilter = soft })
                canvas.DrawPath(body, paint);
            var carve = 1f - bodyAlpha / rim; // 안쪽이 bodyAlpha가 되도록
            using (var inner = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, w0 * 0.16f))
            using (var erase = new SKPaint
                   {
                       Color = SKColors.Black.WithAlpha((byte)(255 * Math.Clamp(carve, 0f, 1f))),
                       BlendMode = SKBlendMode.DstOut,
                       IsAntialias = true,
                       MaskFilter = inner,
                   })
                canvas.DrawPath(body, erase);
            canvas.Restore();
        }
        else
        {
            // 붓펜: 물이 있으면 먹선 가장자리가 살짝 풀린다
            using var soft = water > 0.01f ? SKMaskFilter.CreateBlur(SKBlurStyle.Normal, w0 * 0.025f * water) : null;
            using var paint = new SKPaint { Color = color.WithAlpha(Alpha(color, bodyAlpha)), IsAntialias = true, MaskFilter = soft };
            canvas.DrawPath(body, paint);
        }

        canvas.Restore();
    }

    private static byte Alpha(SKColor color, float a) => (byte)Math.Clamp(color.Alpha * a, 0f, 255f);

    /// <summary>
    /// 번짐 띠: 굵기를 물이 나온 양만큼 넓히고 가장자리를 잡음으로 흔든다.
    /// 천천히 칠할수록, 세게 누를수록 물이 많이 나와 멀리 퍼진다.
    /// </summary>
    private static List<Sample> Spread(List<Sample> run, int seed, float reach, float water, float baseWidth)
    {
        var result = new List<Sample>(run.Count);
        foreach (var s in run)
        {
            var deposit = (0.45f + 0.55f * s.Pressure) * Slowness(s.Speed);
            var freq = 0.7f / MathF.Max(0.6f, s.Width);
            var n = 0.6f * Noise.Smooth(seed + 11, s.Dist * freq) + 0.4f * Noise.Smooth(seed + 12, s.Dist * freq * 3.1f + 7f);
            // 가늘어진 시작·끝에서도 번지도록 붓 굵기를 섞는다
            var spread = reach * deposit * (0.6f * s.Width + 0.4f * baseWidth) * (1f + 0.9f * water * n);
            var w = s.Width + MathF.Max(0f, spread);
            result.Add(s with { Width = MathF.Max(s.Width, w) });
        }
        return result;
    }

    /// <summary>1 = 멈춰 있음, 빠를수록 0.25까지 줄어든다 (속도 mm/ms).</summary>
    private static float Slowness(float speed) => Math.Clamp(1f - speed / 0.5f, 0.25f, 1f);

    /// <summary>본체 가장자리를 붓털 자국처럼 살짝 흔든다.</summary>
    private static List<Sample> Ripple(List<Sample> run, int seed, float amount)
    {
        var result = new List<Sample>(run.Count);
        foreach (var s in run)
        {
            var n = Noise.Smooth(seed + 21, s.Dist * 1.3f / MathF.Max(0.6f, s.Width));
            result.Add(s with { Width = s.Width * MathF.Max(0.5f, 1f + amount * n) });
        }
        return result;
    }

    /// <summary>물이 고인 곳(천천히·세게)에 옅은 둥근 얼룩. 물의 양의 제곱에 비례해 물이 적으면 거의 생기지 않는다.</summary>
    private static void DrawBlooms(SKCanvas canvas, List<List<Sample>> runs, int seed, WetStyle wet, float water, SKColor color)
    {
        using var b = new SKPathBuilder();
        var index = 0;
        var maxWidth = 0f;
        foreach (var run in runs)
        {
            for (var i = 0; i + 1 < run.Count; i++, index++)
            {
                var s = run[i];
                var next = run[i + 1];
                var len = MathF.Sqrt((next.X - s.X) * (next.X - s.X) + (next.Y - s.Y) * (next.Y - s.Y));
                var rng = Noise.For(seed ^ 0x0B10, index);
                var expected = len / MathF.Max(0.8f, s.Width) * wet.Bloom * water * water * 0.35f
                               * Slowness(s.Speed) * (0.4f + 0.6f * s.Pressure);
                if (rng.NextFloat() >= expected) continue;

                var r = s.Width * (0.18f + 0.22f * rng.NextFloat());
                var off = rng.NextSigned() * s.Width * 0.3f;
                var ang = rng.NextFloat() * MathF.Tau;
                StrokePainter.AddDisc(b, s.X + MathF.Cos(ang) * off, s.Y + MathF.Sin(ang) * off, r);
                maxWidth = MathF.Max(maxWidth, s.Width);
            }
        }
        if (maxWidth <= 0f) return;

        using var path = b.Detach();
        using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, maxWidth * 0.08f);
        using var paint = new SKPaint { Color = color.WithAlpha(Alpha(color, 0.16f * water)), IsAntialias = true, MaskFilter = blur };
        canvas.DrawPath(path, paint);
    }
}
