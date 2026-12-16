namespace MyNote.Core.Brushes;

/// <summary>
/// 기획서 3.2: 선 굵기 = 기본 굵기 × 필압 계수 × 속도 계수.
/// </summary>
public sealed record WidthModel(
    float MinPressureRatio = 0.3f,
    float PressureSensitivity = 1.0f,
    float MinSpeedFactor = 1.0f,
    float SpeedForMinMmPerMs = 1.5f,
    float Smoothing = 0.6f)
{
    /// <summary>필압 계수: 최소 비율 + (1 - 최소 비율) × 필압^감도</summary>
    public float PressureFactor(float pressure)
    {
        var p = Math.Clamp(pressure, 0f, 1f);
        return MinPressureRatio + (1f - MinPressureRatio) * MathF.Pow(p, PressureSensitivity);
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

    public static WidthModel For(Model.BrushKind kind) => kind switch
    {
        Model.BrushKind.BallPen => new(MinPressureRatio: 0.7f),
        Model.BrushKind.FountainPen => new(MinPressureRatio: 0.25f, MinSpeedFactor: 0.6f),
        Model.BrushKind.Pencil => new(MinPressureRatio: 0.5f, MinSpeedFactor: 0.9f),
        Model.BrushKind.Highlighter => new(MinPressureRatio: 1f),
        Model.BrushKind.BrushPenFine => new(MinPressureRatio: 0.1f, PressureSensitivity: 1.4f, MinSpeedFactor: 0.5f),
        Model.BrushKind.BrushPenThick => new(MinPressureRatio: 0.1f, PressureSensitivity: 1.2f, MinSpeedFactor: 0.5f),
        _ => new(),
    };
}
