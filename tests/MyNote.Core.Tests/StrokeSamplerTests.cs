using MyNote.Core.Geometry;
using MyNote.Core.Model;

namespace MyNote.Core.Tests;

public class StrokeSamplerTests
{
    [Fact]
    public void Path_length_matches_straight_line()
    {
        var samples = StrokeSampler.Build(TestStrokes.Line(10, 60));
        Assert.Equal(50f, samples[^1].Dist, 1);
        Assert.True(samples.Count > 50, "보간으로 표본점이 늘어나야 함");
    }

    [Fact]
    public void Brush_pen_tapers_both_ends_when_finished()
    {
        var stroke = TestStrokes.Line(10, 80, brush: BrushKind.BrushPenFine, width: 2f, pressure: 1f);
        var s = StrokeSampler.Build(stroke, finished: true);
        var mid = LinePattern.At(s, s[^1].Dist / 2).Width;
        Assert.True(s[0].Width < mid * 0.3f);
        Assert.True(s[^1].Width < mid * 0.3f);

        var active = StrokeSampler.Build(stroke, finished: false);
        Assert.True(active[^1].Width > mid * 0.8f, "쓰는 중에는 끝을 뾰족하게 하지 않음");
    }

    [Fact]
    public void Ball_pen_has_no_taper()
    {
        var s = StrokeSampler.Build(TestStrokes.Line(10, 80, pressure: 1f));
        Assert.Equal(s[^1].Width, s[s.Count / 2].Width, 2);
    }

    [Fact]
    public void Faster_fountain_pen_is_thinner()
    {
        Stroke Make(int msPerMm)
        {
            var st = new Stroke { Brush = BrushKind.FountainPen, BaseWidthMm = 1f };
            for (var i = 0; i <= 40; i++) st.Points.Add(new InkPoint(10 + i, 50, i * msPerMm, 0.6f));
            return st;
        }

        var slow = StrokeSampler.Build(Make(20));
        var fast = StrokeSampler.Build(Make(2));
        Assert.True(fast[^1].Width < slow[^1].Width * 0.8f);
    }

    [Fact]
    public void Pencil_tilt_widens()
    {
        var upright = TestStrokes.Line(10, 30, brush: BrushKind.Pencil);
        var tilted = new Stroke { Brush = BrushKind.Pencil, BaseWidthMm = 1f };
        foreach (var p in upright.Points) tilted.Points.Add(p with { TiltRad = 1.2f });
        Assert.True(StrokeSampler.Build(tilted)[^1].Width > StrokeSampler.Build(upright)[^1].Width * 2.5f);
    }
}
