using MyNote.Core.Brushes;
using MyNote.Core.Geometry;
using MyNote.Core.Model;
using SkiaSharp;

namespace MyNote.Core.Rendering;

/// <summary>
/// 획 그리기. 캔버스는 mm 좌표계로 변환된 상태여야 한다.
/// 연속선은 표본점마다 원 + 이웃 원을 잇는 접선 사다리꼴을 하나의 경로에 모아 한 번에 칠한다.
/// 모든 도형을 같은 방향(양의 면적)으로 넣고 Winding 채우기를 써서 겹친 부분이 진해지지 않는다.
/// </summary>
public static class StrokePainter
{
    public static void Draw(SKCanvas canvas, Stroke stroke, bool finished = true)
    {
        var samples = StrokeSampler.Build(stroke, finished);
        if (samples.Count == 0) return;

        var info = BrushCatalog.Get(stroke.Brush);
        var color = new SKColor(stroke.Color);
        if (info.Mode == RenderMode.Spray)
        {
            SprayPainter.Draw(canvas, stroke, info, samples, color); // 선 타입 무늬 없음 (기획서 3.3)
            return;
        }

        var pattern = LinePattern.Split(samples, stroke.Line, stroke.BaseWidthMm);

        // 수채화, 물을 머금은 붓펜: 번짐 (물의 양 0인 붓펜은 아래 연속선 그대로)
        if (info.Mode == RenderMode.Watercolor || (info.Wet is not null && stroke.Water > 0.01f))
        {
            WetPainter.Draw(canvas, stroke, info, pattern, color);
            return;
        }

        switch (info.Mode)
        {
            case RenderMode.Pencil:
                DrawPencil(canvas, stroke, pattern, color);
                return;
            case RenderMode.Nib:
                NibPainter.Draw(canvas, stroke, info, pattern, color);
                return;
            case RenderMode.Textured:
                TexturePainter.Draw(canvas, stroke, info, pattern, color);
                return;
        }

        using var path = BuildPath(pattern);
        using var paint = new SKPaint
        {
            Color = color.WithAlpha((byte)(color.Alpha * info.Opacity)),
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
        };
        canvas.DrawPath(path, paint);
    }

    private static SKPath BuildPath(LinePattern.Result pattern) => BuildPath(pattern.Runs, pattern.Dots);

    internal static SKPath BuildPath(IEnumerable<List<Sample>> runs, IEnumerable<Sample> dots)
    {
        using var b = new SKPathBuilder();
        foreach (var run in runs) AddRun(b, run);
        foreach (var d in dots) AddDisc(b, d.X, d.Y, d.Width / 2f);
        return b.Detach(); // 기본 채우기 규칙 Winding
    }

    /// <summary>다각형을 양의 방향으로 넣는다.</summary>
    internal static void AddPolygon(SKPathBuilder path, Span<SKPoint> q)
    {
        var area = 0f;
        for (var i = 0; i < q.Length; i++)
        {
            var p = q[i];
            var n = q[(i + 1) % q.Length];
            area += p.X * n.Y - n.X * p.Y;
        }
        if (area < 0f) q.Reverse();
        path.MoveTo(q[0]);
        for (var i = 1; i < q.Length; i++) path.LineTo(q[i]);
        path.Close();
    }

    private static void AddRun(SKPathBuilder path, List<Sample> run)
    {
        if (run.Count == 0) return;
        AddDisc(path, run[0].X, run[0].Y, run[0].Width / 2f);
        for (var i = 1; i < run.Count; i++)
        {
            AddDisc(path, run[i].X, run[i].Y, run[i].Width / 2f);
            AddHull(path, run[i - 1], run[i]);
        }
    }

    /// <summary>
    /// 연필: 옅은 바탕 + 시드 기반 흑연 입자. 필압이 셀수록 입자가 진하다.
    /// 입자 크기는 굵기에 비례시켜, 기울여 넓게 칠해도 입자 수가 과하게 늘지 않게 한다.
    /// </summary>
    private static void DrawPencil(SKCanvas canvas, Stroke stroke, LinePattern.Result pattern, SKColor color)
    {
        using (var basePath = BuildPath(pattern))
        using (var basePaint = new SKPaint { Color = color.WithAlpha((byte)(color.Alpha * 0.42f)), IsAntialias = true })
            canvas.DrawPath(basePath, basePaint);

        float[] alphas = [0.25f, 0.45f, 0.65f, 0.85f];
        var grains = new SKPathBuilder[alphas.Length];
        for (var i = 0; i < grains.Length; i++) grains[i] = new SKPathBuilder();

        var rng = new Rng(stroke.Seed);
        var carry = 0f;
        var runs = new List<List<Sample>>(pattern.Runs);
        foreach (var d in pattern.Dots) runs.Add([d]);

        foreach (var run in runs)
        {
            for (var i = 0; i < run.Count; i++)
            {
                var a = run[i];
                var b = i + 1 < run.Count ? run[i + 1] : a;
                var segLen = MathF.Max(0.05f, MathF.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y)));
                var w = (a.Width + b.Width) / 2f;
                var p = (a.Pressure + b.Pressure) / 2f;
                var r = MathF.Max(0.08f, w * 0.09f); // 화면에서 보일 만큼 (태블릿 약 10px/mm)
                var coverage = 0.6f * (0.35f + 0.65f * p);
                carry += segLen * w * coverage / (MathF.PI * r * r);

                var nx = -(b.Y - a.Y) / segLen;
                var ny = (b.X - a.X) / segLen;
                for (; carry >= 1f; carry -= 1f)
                {
                    var t = rng.NextFloat();
                    var off = rng.NextSigned() * w / 2f;
                    var x = a.X + (b.X - a.X) * t + nx * off;
                    var y = a.Y + (b.Y - a.Y) * t + ny * off;
                    var bucket = Math.Min(alphas.Length - 1, (int)(rng.NextFloat() * alphas.Length * (0.4f + 0.6f * p)));
                    AddDisc(grains[bucket], x, y, r * (0.6f + 0.6f * rng.NextFloat()), 6);
                }
            }
        }

        using var paint = new SKPaint { IsAntialias = true };
        for (var i = 0; i < grains.Length; i++)
        {
            paint.Color = color.WithAlpha((byte)(color.Alpha * alphas[i]));
            using var grainPath = grains[i].Detach();
            canvas.DrawPath(grainPath, paint);
            grains[i].Dispose();
        }
    }

    /// <summary>양의 방향(화면상 시계 방향) 다각형 원.</summary>
    internal static void AddDisc(SKPathBuilder path, float cx, float cy, float r, int segments = 0)
    {
        if (r <= 0f) return;
        if (segments <= 0) segments = Math.Clamp(8 + (int)(r * 6f), 8, 48);
        path.MoveTo(cx + r, cy);
        for (var i = 1; i < segments; i++)
        {
            var a = i * MathF.Tau / segments;
            path.LineTo(cx + r * MathF.Cos(a), cy + r * MathF.Sin(a));
        }
        path.Close();
    }

    /// <summary>두 원의 바깥 접선으로 만든 사다리꼴 (양의 방향).</summary>
    private static void AddHull(SKPathBuilder path, Sample s1, Sample s2)
    {
        float r1 = s1.Width / 2f, r2 = s2.Width / 2f;
        float dx = s2.X - s1.X, dy = s2.Y - s1.Y;
        var d = MathF.Sqrt(dx * dx + dy * dy);
        if (d < 1e-4f || d <= MathF.Abs(r1 - r2)) return; // 한 원이 다른 원 안에 있음

        float ux = dx / d, uy = dy / d;
        float nx = -uy, ny = ux;
        var a = (r1 - r2) / d;
        var b = MathF.Sqrt(MathF.Max(0f, 1f - a * a));

        float v1x = ux * a + nx * b, v1y = uy * a + ny * b;
        float v2x = ux * a - nx * b, v2y = uy * a - ny * b;

        Span<SKPoint> q =
        [
            new(s1.X + r1 * v1x, s1.Y + r1 * v1y),
            new(s2.X + r2 * v1x, s2.Y + r2 * v1y),
            new(s2.X + r2 * v2x, s2.Y + r2 * v2y),
            new(s1.X + r1 * v2x, s1.Y + r1 * v2y),
        ];

        var area = 0f;
        for (var i = 0; i < 4; i++)
        {
            var p = q[i];
            var n = q[(i + 1) % 4];
            area += p.X * n.Y - n.X * p.Y;
        }
        if (area < 0f) q.Reverse();

        path.MoveTo(q[0]);
        path.LineTo(q[1]);
        path.LineTo(q[2]);
        path.LineTo(q[3]);
        path.Close();
    }
}
