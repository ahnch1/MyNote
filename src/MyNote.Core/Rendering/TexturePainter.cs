using MyNote.Core.Brushes;
using MyNote.Core.Geometry;
using MyNote.Core.Model;
using SkiaSharp;

namespace MyNote.Core.Rendering;

/// <summary>
/// 질감선: 마른 볼펜과 깃펜 (기획서 3.1: 질감선, 가장자리 거칠게, 필압 → 굵기와 진하기).
/// 1) 경로 길이 기준 잡음으로 가장자리 굵기와 중심선을 흔들고 2) 잉크가 갈라진 가는 줄을 지우고
/// 3) 거친 깃펜은 가장자리 밖에 잉크 점을 튀긴다. 약하게 누를수록 갈라짐이 많아 옅어 보인다.
/// </summary>
internal static class TexturePainter
{
    public static void Draw(SKCanvas canvas, Stroke stroke, BrushInfo info, LinePattern.Result pattern, SKColor color)
    {
        var tex = info.Texture!;
        var runs = pattern.Runs.Select(r => Roughen(r, tex, stroke.Seed)).ToList();
        var dots = pattern.Dots;

        using var path = StrokePainter.BuildPath(runs, dots);
        var bounds = path.Bounds;
        bounds.Inflate(2f + stroke.BaseWidthMm, 2f + stroke.BaseWidthMm);

        using var ink = new SKPaint { Color = color.WithAlpha((byte)(color.Alpha * info.Opacity)), IsAntialias = true };
        canvas.SaveLayer(bounds, null);
        canvas.DrawPath(path, ink);
        if (tex.Dryness > 0f) DrawDryStreaks(canvas, stroke.Seed, tex, runs);
        canvas.Restore();

        if (tex.Speckle > 0f) DrawSpeckles(canvas, stroke.Seed, tex, runs, ink);
    }

    /// <summary>굵기·중심선을 잡음으로 흔든 표본점.</summary>
    private static List<Sample> Roughen(List<Sample> run, TextureStyle tex, int seed)
    {
        var result = new List<Sample>(run.Count);
        for (var i = 0; i < run.Count; i++)
        {
            var s = run[i];
            var d = s.Dist * tex.Frequency;
            var n = 0.7f * Noise.Smooth(seed, d) + 0.3f * Noise.Smooth(seed + 1, d * 2.7f + 13f);
            var w = s.Width * MathF.Max(0.25f, 1f + tex.Roughness * n);

            float x = s.X, y = s.Y;
            if (tex.Wobble > 0f && run.Count > 1)
            {
                var (nx, ny) = Normal(run, i);
                var off = tex.Wobble * s.Width * Noise.Smooth(seed + 2, d * 0.7f + 5f);
                x += nx * off;
                y += ny * off;
            }
            result.Add(s with { X = x, Y = y, Width = w });
        }
        return result;
    }

    private static void DrawDryStreaks(SKCanvas canvas, int seed, TextureStyle tex, List<List<Sample>> runs)
    {
        using var erase = new SKPaint { BlendMode = SKBlendMode.DstOut, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round };
        var index = 0;
        foreach (var run in runs)
        {
            for (var i = 0; i + 1 < run.Count; i++, index++)
            {
                var s = run[i];
                var len = Dist(s, run[i + 1]);
                if (len < 1e-4f) continue;
                var (nx, ny) = Normal(run, i);
                float ux = ny, uy = -nx; // 진행 방향

                var rng = Noise.For(seed ^ 0x51ED, index);
                var expected = len / tex.StreakMm * tex.Dryness * MathF.Max(0f, 1.25f - 0.95f * s.Pressure) * (1f + s.Width * 1.2f);
                var n = (int)expected + (rng.NextFloat() < expected - (int)expected ? 1 : 0);
                for (var k = 0; k < n; k++)
                {
                    var lateral = rng.NextSigned() * 0.42f * s.Width;
                    var x = s.X + nx * lateral;
                    var y = s.Y + ny * lateral;
                    var l = tex.StreakMm * (0.4f + 0.8f * rng.NextFloat());
                    erase.StrokeWidth = MathF.Max(0.035f, s.Width * (0.05f + 0.1f * rng.NextFloat()));
                    erase.Color = SKColors.Black.WithAlpha((byte)(140 + 115 * rng.NextFloat()));
                    canvas.DrawLine(x, y, x + ux * l, y + uy * l, erase);
                }
            }
        }
    }

    private static void DrawSpeckles(SKCanvas canvas, int seed, TextureStyle tex, List<List<Sample>> runs, SKPaint ink)
    {
        using var b = new SKPathBuilder();
        var index = 0;
        foreach (var run in runs)
        {
            for (var i = 0; i + 1 < run.Count; i++, index++)
            {
                var s = run[i];
                var len = Dist(s, run[i + 1]);
                var (nx, ny) = Normal(run, i);
                var rng = Noise.For(seed ^ 0x5BEC, index);
                var expected = len * tex.Speckle * (0.4f + s.Pressure);
                var n = (int)expected + (rng.NextFloat() < expected - (int)expected ? 1 : 0);
                for (var k = 0; k < n; k++)
                {
                    var side = rng.NextFloat() < 0.5f ? -1f : 1f;
                    var off = side * s.Width * (0.5f + 0.6f * rng.NextFloat());
                    var r = MathF.Max(0.04f, s.Width * (0.03f + 0.07f * rng.NextFloat()));
                    StrokePainter.AddDisc(b, s.X + nx * off, s.Y + ny * off, r, 8);
                }
            }
        }
        using var path = b.Detach();
        canvas.DrawPath(path, ink);
    }

    private static (float X, float Y) Normal(List<Sample> run, int i)
    {
        var a = run[Math.Max(0, i - 1)];
        var c = run[Math.Min(run.Count - 1, i + 1)];
        float dx = c.X - a.X, dy = c.Y - a.Y;
        var len = MathF.Sqrt(dx * dx + dy * dy);
        return len < 1e-5f ? (0f, 1f) : (-dy / len, dx / len);
    }

    private static float Dist(Sample a, Sample b) => MathF.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
}
