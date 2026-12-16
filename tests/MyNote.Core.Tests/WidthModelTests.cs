using MyNote.Core.Brushes;
using MyNote.Core.Model;

namespace MyNote.Core.Tests;

public class WidthModelTests
{
    [Theory]
    [InlineData(0f, 0.3f)]
    [InlineData(1f, 1f)]
    [InlineData(0.5f, 0.65f)]
    public void PressureFactor_follows_formula(float pressure, float expected)
    {
        var m = new WidthModel(MinPressureRatio: 0.3f, PressureExponent: 1f);
        Assert.Equal(expected, m.PressureFactor(pressure), 3);
    }

    [Fact]
    public void SpeedFactor_decreases_to_minimum()
    {
        var m = new WidthModel(MinSpeedFactor: 0.5f, SpeedForMinMmPerMs: 2f);
        Assert.Equal(1f, m.SpeedFactor(0f), 3);
        Assert.Equal(0.75f, m.SpeedFactor(1f), 3);
        Assert.Equal(0.5f, m.SpeedFactor(10f), 3);
    }

    [Fact]
    public void Higher_sensitivity_gives_wider_line_at_light_pressure()
    {
        var info = BrushCatalog.Get(BrushKind.FountainPen);
        var normal = WidthModel.For(info, sensitivity: 1f);
        var sensitive = WidthModel.For(info, sensitivity: 2f);
        Assert.True(sensitive.PressureFactor(0.3f) > normal.PressureFactor(0.3f));
    }

    [Fact]
    public void Zero_speed_strength_ignores_speed()
    {
        var m = WidthModel.For(BrushCatalog.Get(BrushKind.BrushPenThick), speedStrength: 0f);
        Assert.Equal(1f, m.SpeedFactor(100f), 3);
    }
}
