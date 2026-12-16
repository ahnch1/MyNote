using MyNote.Core.Brushes;

namespace MyNote.Core.Tests;

public class WidthModelTests
{
    [Theory]
    [InlineData(0f, 0.3f)]
    [InlineData(1f, 1f)]
    [InlineData(0.5f, 0.65f)]
    public void PressureFactor_follows_formula(float pressure, float expected)
    {
        var m = new WidthModel(MinPressureRatio: 0.3f, PressureSensitivity: 1f);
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
}
