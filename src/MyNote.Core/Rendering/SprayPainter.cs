using MyNote.Core.Brushes;
using MyNote.Core.Geometry;
using MyNote.Core.Model;
using SkiaSharp;

namespace MyNote.Core.Rendering;

/// <summary>
/// 스프레이: 입자 흩뿌리기 (기획서 3.1: 필압 → 분사량·크기, 빠를수록 성기게, 조절값 밀도·입자 크기·흩어짐·불투명도).
/// 입자는 표본점마다 따로 만든 시드로 뿌려, 저장 후 다시 열어도 같은 자리에 같은 입자가 나온다.
/// 불투명도 4단계 × 묶음 3개로 나눠 경로 하나씩 칠한다. 한 경로 안에서 겹친 입자는 진해지지 않으므로,
/// 묶음을 나눠 겹친 자리가 조금씩 진해지게 한다 (연기·구름이 뭉쳐 보이도록).
/// </summary>
internal static class SprayPainter
{
    private const int Levels = 4;
    private const int Groups = 3;
    private const int MaxParticles = 60_000;

    public static void Draw(SKCanvas canvas, Stroke stroke, BrushInfo info, List<Sample> samples, SKColor color)
    {
        var style = info.Spray!;
        var opt = stroke.Spray.Clamped();
        var half = stroke.BaseWidthMm / 2f;
        var sizeScale = (0.5f + 0.5f * MathF.Sqrt(stroke.BaseWidthMm / 12f)) * opt.ParticleSize;
        var maxAlpha = Math.Clamp(style.Alpha * opt.Opacity, 0.02f, 1f);

        var levels = new SKPathBuilder[Levels * Groups];
        for (var i = 0; i < levels.Length; i++) levels[i] = new SKPathBuilder();
        var total = 0;

        for (var i = 0; i < samples.Count && total < MaxParticles; i++)
        {
            var a = samples[i];
            var b = i + 1 < samples.Count ? samples[i + 1] : a;
            var len = samples.Count == 1 ? half : Dist(a, b);
            if (len <= 0f) continue;

            var rng = Noise.For(stroke.Seed, i);
            var amount = 0.3f + 0.7f * a.Pressure;                        // 필압 → 분사량
            var size = 0.6f + 0.8f * a.Pressure;                          // 필압 → 입자 크기
            var sparse = 1f - 0.6f * Math.Clamp(a.Speed / 0.4f, 0f, 1f);   // 빠를수록 성기게
            var expected = len * 2f * half * style.Count * opt.Density * amount * sparse;
            var n = (int)expected + (rng.NextFloat() < expected - (int)expected ? 1 : 0);

            float jx = 0f, jy = 0f;
            if (style.Jitter > 0f)
            {
                jx = style.Jitter * 2f * half * Noise.Smooth(stroke.Seed, a.Dist * 0.12f);
                jy = style.Jitter * 2f * half * Noise.Smooth(stroke.Seed + 9, a.Dist * 0.12f);
            }

            for (var k = 0; k < n && total < MaxParticles; k++)
            {
                var t = rng.NextFloat();
                var cx = a.X + (b.X - a.X) * t + jx;
                var cy = a.Y + (b.Y - a.Y) * t + jy;
                var (ox, oy) = Offset(ref rng, style, half * style.Spread * opt.Scatter);

                if (style.Clump > 0)
                {
                    var clumpR = style.ClumpRadius * 2f * half * opt.Scatter;
                    var count = style.Clump / 2 + (int)(rng.NextFloat() * style.Clump);
                    for (var c = 0; c < count; c++)
                    {
                        var ang = rng.NextFloat() * MathF.Tau;
                        var r = clumpR * MathF.Sqrt(rng.NextFloat());
                        Particle(levels, ref rng, style, cx + ox + r * MathF.Cos(ang), cy + oy + r * MathF.Sin(ang), 0f, 0f, size * sizeScale, maxAlpha);
                    }
                    total += count;
                }
                else
                {
                    Particle(levels, ref rng, style, cx + ox, cy + oy, ox, oy, size * sizeScale, maxAlpha);
                    total++;
                }
            }
        }

        var soft = style.Soft > 0f ? (style.SizeMin + style.SizeMax) / 2f * sizeScale * style.Soft : 0f;
        using var mask = soft > 0f ? SKMaskFilter.CreateBlur(SKBlurStyle.Normal, soft) : null;
        using var paint = new SKPaint { IsAntialias = true, MaskFilter = mask };
        for (var i = 0; i < levels.Length; i++)
        {
            paint.Color = color.WithAlpha((byte)(color.Alpha * maxAlpha * (i % Levels + 1) / Levels));
            using var path = levels[i].Detach();
            canvas.DrawPath(path, paint);
            levels[i].Dispose();
        }
    }

    /// <summary>분사 중심에서 입자까지의 거리. reach = 분사 폭 절반 × 퍼짐 × 흩어짐.</summary>
    private static (float X, float Y) Offset(ref Rng rng, SprayStyle style, float reach)
    {
        var ang = rng.NextFloat() * MathF.Tau;
        float r;
        if (style.Distribution == SprayDistribution.Uniform)
            r = reach * MathF.Sqrt(rng.NextFloat());
        else
        {
            // 정규 분포 (Box-Muller), 분사 폭 밖으로 너무 멀리 가지 않게 자른다
            var u = MathF.Max(1e-6f, rng.NextFloat());
            r = MathF.Min(reach * 0.5f * MathF.Sqrt(-2f * MathF.Log(u)), reach * 1.6f);
        }
        return (r * MathF.Cos(ang), r * MathF.Sin(ang));
    }

    private static void Particle(SKPathBuilder[] levels, ref Rng rng, SprayStyle style, float x, float y, float ox, float oy, float sizeScale, float maxAlpha)
    {
        var u = rng.NextFloat();
        var r = (style.SizeMin + (style.SizeMax - style.SizeMin) * u * u) * sizeScale;
        if (style.BigChance > 0f && rng.NextFloat() < style.BigChance) r *= 2.5f + 2f * rng.NextFloat();
        var level = Math.Min(Levels - 1, (int)((0.45f + 0.55f * rng.NextFloat()) * Levels));
        var b = levels[(int)(rng.NextUInt() % Groups) * Levels + level];
        var segments = Math.Clamp(6 + (int)(r * 5f), 6, 20);

        var d = MathF.Sqrt(ox * ox + oy * oy);
        if (style.Streak > 0f && d > 1e-3f)
        {
            // 가운데에서 바깥으로 길게 튄 자국: 안쪽은 가늘고 바깥 끝은 둥근 방울
            float ux = ox / d, uy = oy / d;
            var l = r * style.Streak * (0.4f + 0.8f * rng.NextFloat());
            float bx = x - ux * l, by = y - uy * l;
            float nx = -uy, ny = ux, tw = r * 0.35f;
            Span<SKPoint> q = [new(bx + nx * tw * 0.3f, by + ny * tw * 0.3f), new(x + nx * r, y + ny * r), new(x - nx * r, y - ny * r), new(bx - nx * tw * 0.3f, by - ny * tw * 0.3f)];
            StrokePainter.AddPolygon(b, q);
        }
        StrokePainter.AddDisc(b, x, y, r, segments);
    }

    private static float Dist(Sample a, Sample b) => MathF.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
}
