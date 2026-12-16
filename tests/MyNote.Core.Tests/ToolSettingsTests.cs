using MyNote.Core.Editing;
using MyNote.Core.Model;

namespace MyNote.Core.Tests;

public class ToolSettingsTests
{
    [Fact]
    public void Each_brush_remembers_its_own_settings()
    {
        var t = new ToolSettings();
        t.SelectBrush(BrushKind.BallPen);
        t.SetWidth(2f);
        t.SetColor(0xFFD93025);
        t.SelectBrush(BrushKind.Pencil);
        t.SetWidth(1f);
        t.SelectBrush(BrushKind.BallPen);
        Assert.Equal(2f, t.Current.WidthMm);
        Assert.Equal(0xFFD93025, t.Current.Color);
    }

    [Fact]
    public void Width_is_clamped_to_brush_range()
    {
        var t = new ToolSettings();
        t.SelectBrush(BrushKind.Highlighter);
        t.SetWidth(0.5f);
        Assert.Equal(2f, t.Current.WidthMm);
        t.SelectEraser();
        t.SetWidth(50f);
        Assert.Equal(ToolSettings.MaxEraserMm, t.EraserRadiusMm);
    }

    [Fact]
    public void Recent_colors_keep_last_five_unique()
    {
        var t = new ToolSettings();
        foreach (var c in new uint[] { 1, 2, 3, 4, 5, 6, 3 }) t.SetColor(0xFF000000 | c);
        Assert.Equal(new uint[] { 0xFF000003, 0xFF000006, 0xFF000005, 0xFF000004, 0xFF000002 }, t.RecentColors);
    }

    [Theory]
    [InlineData(0xFFD93025u)]
    [InlineData(0xFF1E6FD9u)]
    [InlineData(0xFF8DBF3Fu)]
    public void Hsv_roundtrip(uint color)
    {
        var (h, s, v) = ColorUtil.ToHsv(color);
        Assert.Equal(color, ColorUtil.FromHsv(h, s, v));
    }
}

public class CategoryTests
{
    [Fact]
    public void Every_brush_belongs_to_one_available_category()
    {
        foreach (var b in Brushes.BrushCatalog.All)
        {
            var c = Brushes.BrushCatalog.GetCategory(b.Category);
            Assert.True(c.IsAvailable);
            Assert.Contains(b.Kind, c.Brushes);
        }
    }

    [Fact]
    public void Category_remembers_last_used_brush()
    {
        var t = new ToolSettings();
        Assert.Equal(BrushKind.BrushPenFine, t.BrushFor(Brushes.BrushCategory.Brush));
        t.SelectBrush(BrushKind.BrushPenThick);
        t.SelectBrush(BrushKind.BallPen);
        Assert.Equal(BrushKind.BrushPenThick, t.BrushFor(Brushes.BrushCategory.Brush));
    }

    [Fact]
    public void Preview_draws_something()
    {
        var png = Rendering.BrushPreview.RenderPng(BrushKind.BrushPenThick, new ToolSettings().Get(BrushKind.BrushPenThick), 200, 60);
        using var bmp = SkiaSharp.SKBitmap.Decode(png);
        var inked = 0;
        for (var y = 0; y < bmp.Height; y++)
            for (var x = 0; x < bmp.Width; x++)
                if (bmp.GetPixel(x, y).Alpha > 0) inked++;
        Assert.InRange(inked, 200, 200 * 60 / 2);
    }
}
