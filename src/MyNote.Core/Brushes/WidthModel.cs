namespace MyNote.Core.Brushes;

/// <summary>
/// 기획서 3.2: 선 굵기 = 기본 굵기 × 필압 계수 × 속도 계수.
/// </summary>
public sealed record WidthModel(
    float MinPressureRatio = 0.3f,
    float PressureExponent = 1.0f,
    float MinSpeedFactor = 1.0f,
    float SpeedForMinMmPerMs = 0.35f,
    float Smoothing = 0.6f)
{
    /// <summary>필압 계수: 최소 비율 + (1 - 최소 비율) × 필압^지수</summary>
    public float PressureFactor(float pressure)
    {
        var p = Math.Clamp(pressure, 0f, 1f);
        return MinPressureRatio + (1f - MinPressureRatio) * MathF.Pow(p, PressureExponent);
    }

    /// <summary>속도 계수: 빠를수록 1.0에서 MinSpeedFactor까지 선형 감소.</summary>
    public float SpeedFactor(float mmPerMs)
    {
        if (SpeedForMinMmPerMs <= 0f) return 1f;
        var t = Math.Clamp(mmPerMs / SpeedForMinMmPerMs, 0f, 1f);
        return 1f + (MinSpeedFactor - 1f) * t;
    }

    /// <summary>직전 굵기와 섞어 급격한 변화를 줄인다.</summary>
    public float Smooth(float previous, float current) =>
        previous <= 0f ? current : previous * Smoothing + current * (1f - Smoothing);

    /// <param name="sensitivity">필압 감도 (1 = 기본, 클수록 약하게 눌러도 굵어짐)</param>
    /// <param name="speedStrength">속도 반영 강도 (0 = 무시, 1 = 브러시 기본)</param>
    public static WidthModel For(BrushInfo info, float sensitivity = 1f, float speedStrength = 1f) => new(
        MinPressureRatio: info.MinPressureRatio,
        PressureExponent: info.PressureExponent / Math.Clamp(sensitivity, 0.2f, 5f),
        MinSpeedFactor: 1f - (1f - info.MinSpeedFactor) * Math.Clamp(speedStrength, 0f, 1f));
}
