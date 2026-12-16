using MyNote.Core.Model;
using MyNote.Core.Rendering;

namespace MyNote.Core.Tests;

public class PageLayoutTests
{
    [Fact]
    public void Fit_keeps_A4_ratio_and_centers()
    {
        // TB710FU 세로: 2000 × 3200
        var l = PageLayout.Fit(2000, 3200, 0);
        var r = l.PageRectPx;
        Assert.Equal(Page.WidthMm / Page.HeightMm, r.Width / r.Height, 3);
        Assert.Equal(2000 - r.Right, r.Left, 1);
    }

    [Fact]
    public void Mm_px_roundtrip()
    {
        var l = PageLayout.Fit(1200, 1600);
        var px = l.ToPx(105f, 148.5f);
        var mm = l.ToMm(px.X, px.Y);
        Assert.Equal(105f, mm.X, 3);
        Assert.Equal(148.5f, mm.Y, 3);
    }
}
