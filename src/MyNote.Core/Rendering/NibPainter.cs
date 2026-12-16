using MyNote.Core.Brushes;
using MyNote.Core.Geometry;
using MyNote.Core.Model;
using SkiaSharp;

namespace MyNote.Core.Rendering;

/// <summary>
/// 캘리그라피 펜촉 (기획서 3.1: 펜촉 모양을 경로를 따라 이어 찍기).
/// 펜촉을 표본점마다 찍기만 하면 얇은 펜촉에서 틈이 생기므로, 이웃한 두 표본점의 펜촉을 감싼 볼록 껍질을 칠한다.
/// 펜촉 각도에 따라 가로획·세로획의 굵기가 달라진다.
/// </summary>
internal static class NibPainter
{
    public static void Draw(SKCanvas canvas, Stroke stroke, BrushInfo info, LinePattern.Result pattern, SKColor color)
    {
        var nib = info.Nib!;
        // 화면 좌표는 y가 아래로 커지므로, 반시계 각도는 음수로 돌린다 (45° = 오른쪽 위로 향한 펜촉 날)
        var a = -Math.Clamp(stroke.NibAngleDeg, BrushCatalog.MinNibAngle, BrushCatalog.MaxNibAngle) * MathF.PI / 180f;
        float cos = MathF.Cos(a), sin = MathF.Sin(a);

        using var builder = new SKPathBuilder();
        var pts = new List<SKPoint>(64);
        foreach (var run in pattern.Runs)
        {
            if (run.Count == 1) Stamp(builder, nib, run[0], cos, sin, pts);
            for (var i = 1; i < run.Count; i++)
                foreach (var part in nib.Parts)
                {
                    pts.Clear();
                    Place(pts, part, run[i - 1], cos, sin);
                    Place(pts, part, run[i], cos, sin);
                    AddConvexHull(builder, pts);
                }
        }
        foreach (var d in pattern.Dots) Stamp(builder, nib, d, cos, sin, pts);

        using var path = builder.Detach();
        using var paint = new SKPaint { Color = color.WithAlpha((byte)(color.Alpha * info.Opacity)), IsAntialias = true };
        if (nib.Grit <= 0f)
        {
            canvas.DrawPath(path, paint);
            return;
        }

        // 거친 펜촉: 잉크가 덜 묻은 자리를 지운다
        var bounds = path.Bounds;
        bounds.Inflate(1f, 1f);
        canvas.SaveLayer(bounds, null);
        canvas.DrawPath(path, paint);
        DrawGrit(canvas, stroke, nib, pattern, cos, sin);
        canvas.Restore();
    }

    private static void Stamp(SKPathBuilder b, NibShape nib, Sample s, float cos, float sin, List<SKPoint> pts)
    {
        foreach (var part in nib.Parts)
        {
            pts.Clear();
            Place(pts, part, s, cos, sin);
            AddConvexHull(b, pts);
        }
    }

    private static void Place(List<SKPoint> pts, (float X, float Y)[] part, Sample s, float cos, float sin)
    {
        var w = s.Width;
        foreach (var (x, y) in part)
            pts.Add(new SKPoint(s.X + w * (x * cos - y * sin), s.Y + w * (x * sin + y * cos)));
    }

    /// <summary>
    /// 펜촉 날을 따라 흩어진 짧은 빈틈. 약하게 누를수록 많다. 표본점마다 시드를 따로 써서 다시 그려도 같다.
    /// </summary>
    private static void DrawGrit(SKCanvas canvas, Stroke stroke, NibShape nib, LinePattern.Result pattern, float cos, float sin)
    {
        using var erase = new SKPaint { BlendMode = SKBlendMode.DstOut, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round };
        var index = 0;
        foreach (var run in pattern.Runs)
        {
            for (var i = 0; i < run.Count; i++, index++)
            {
                var s = run[i];
                var next = i + 1 < run.Count ? run[i + 1] : s;
                float dx = next.X - s.X, dy = next.Y - s.Y;
                var len = MathF.Sqrt(dx * dx + dy * dy);
                if (len < 1e-4f) continue;
                float ux = dx / len, uy = dy / len;

                var rng = Noise.For(stroke.Seed, index);
                var expected = len * nib.Grit * (1.3f - 0.8f * s.Pressure) * (1.5f + s.Width * 0.8f);
                var n = (int)expected + (rng.NextFloat() < expected - (int)expected ? 1 : 0);
                for (var k = 0; k < n; k++)
                {
                    var u = rng.NextSigned() * 0.5f;
                    var x = s.X + s.Width * u * cos;
                    var y = s.Y + s.Width * u * sin;
                    var gapLen = 0.25f + rng.NextFloat() * (0.4f + s.Width * 0.15f);
                    erase.StrokeWidth = MathF.Max(0.04f, s.Width * (0.012f + 0.03f * rng.NextFloat()));
                    erase.Color = SKColors.Black.WithAlpha((byte)(150 + 105 * rng.NextFloat()));
                    canvas.DrawLine(x, y, x + ux * gapLen, y + uy * gapLen, erase);
                }
            }
        }
    }

    /// <summary>점들의 볼록 껍질을 양의 방향 다각형으로 넣는다 (모든 조각이 같은 방향이라 Winding 채우기로 겹쳐도 진해지지 않음).</summary>
    internal static void AddConvexHull(SKPathBuilder b, List<SKPoint> pts)
    {
        if (pts.Count < 3) return;
        pts.Sort((p, q) => p.X != q.X ? p.X.CompareTo(q.X) : p.Y.CompareTo(q.Y));
        Span<SKPoint> hull = pts.Count <= 64 ? stackalloc SKPoint[pts.Count * 2] : new SKPoint[pts.Count * 2];
        var k = 0;
        for (var i = 0; i < pts.Count; i++)
        {
            while (k >= 2 && Cross(hull[k - 2], hull[k - 1], pts[i]) <= 0) k--;
            hull[k++] = pts[i];
        }
        for (int i = pts.Count - 2, lower = k + 1; i >= 0; i--)
        {
            while (k >= lower && Cross(hull[k - 2], hull[k - 1], pts[i]) <= 0) k--;
            hull[k++] = pts[i];
        }
        k--; // 마지막 점은 첫 점과 같다
        if (k < 3) return;
        StrokePainter.AddPolygon(b, hull[..k]);
    }

    private static float Cross(SKPoint o, SKPoint a, SKPoint b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
}
