using MyNote.Core.Model;

namespace MyNote.Core.Tests;

internal static class TestStrokes
{
    /// <summary>(x0,y)에서 (x1,y)까지 1mm 간격, 10ms 간격 직선 획.</summary>
    public static Stroke Line(float x0, float x1, float y = 50f, BrushKind brush = BrushKind.BallPen,
        float width = 1f, float pressure = 0.5f, LineStyle? line = null, int seed = 1)
    {
        var s = new Stroke { Brush = brush, BaseWidthMm = width, Line = line ?? LineStyle.Solid, Seed = seed };
        var n = (int)MathF.Abs(x1 - x0);
        for (var i = 0; i <= n; i++)
            s.Points.Add(new InkPoint(x0 + (x1 - x0) * i / n, y, i * 10, pressure));
        return s;
    }
}
