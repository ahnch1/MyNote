using MyNote.Core.Geometry;
using MyNote.Core.Model;

namespace MyNote.Core.Tests;

public class LinePatternTests
{
    [Fact]
    public void Dash_period_follows_path_length()
    {
        // 굵기 1mm, 대시 5 + 간격 3 → 주기 8mm, 80mm 직선이면 대시 10개
        var style = new LineStyle(LineType.DashFollow, DashLength: 5, Gap: 3);
        var samples = StrokeSampler.Build(TestStrokes.Line(0, 80, width: 1f, line: style));
        var r = LinePattern.Split(samples, style, 1f);
        Assert.Equal(10, r.Runs.Count);
        Assert.Empty(r.Dots);
        var first = r.Runs[0];
        Assert.Equal(5f, first[^1].Dist - first[0].Dist, 2);
        Assert.Equal(8f, r.Runs[1][0].Dist, 2);
    }

    [Fact]
    public void Dots_are_evenly_spaced_on_a_curve()
    {
        var stroke = new Stroke { BaseWidthMm = 1f };
        for (var i = 0; i <= 90; i++)
        {
            var a = i * MathF.PI / 90f; // 반지름 30mm 반원
            stroke.Points.Add(new InkPoint(100 + 30 * MathF.Cos(a), 100 + 30 * MathF.Sin(a), i * 10, 0.5f));
        }

        var style = new LineStyle(LineType.DotFollow, DotSize: 1f, Gap: 2f);
        var samples = StrokeSampler.Build(stroke);
        var dots = LinePattern.Split(samples, style, 1f).Dots;
        for (var i = 1; i < dots.Count; i++)
            Assert.Equal(3f, dots[i].Dist - dots[i - 1].Dist, 2);
    }

    [Fact]
    public void Dash_dot_alternates()
    {
        var style = new LineStyle(LineType.DashDotFollow, DashLength: 4, Gap: 2, DotSize: 1);
        var samples = StrokeSampler.Build(TestStrokes.Line(0, 45, width: 1f));
        var r = LinePattern.Split(samples, style, 1f);
        // 주기 4+2+1+2 = 9mm → 45mm에 5주기
        Assert.Equal(5, r.Runs.Count);
        Assert.Equal(5, r.Dots.Count);
        Assert.Equal(6.5f, r.Dots[0].Dist, 2);
    }

    [Fact]
    public void Solid_is_single_run()
    {
        var samples = StrokeSampler.Build(TestStrokes.Line(0, 20));
        var r = LinePattern.Split(samples, LineStyle.Solid, 1f);
        Assert.Single(r.Runs);
        Assert.Same(samples, r.Runs[0]);
    }
}
