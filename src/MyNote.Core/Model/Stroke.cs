namespace MyNote.Core.Model;

/// <summary>
/// 한 획. 완성된 그림이 아니라 원본 입력값과 조절값을 저장해, 브러시 계산식이 바뀌어도 다시 그릴 수 있게 한다.
/// 필압 감도·속도 반영 강도도 획마다 저장해, 설정을 바꿔도 이미 쓴 글씨는 그대로 남는다.
/// </summary>
public sealed class Stroke
{
    public BrushKind Brush { get; init; } = BrushKind.BallPen;
    public LineStyle Line { get; init; } = LineStyle.Solid;

    /// <summary>ARGB 색상.</summary>
    public uint Color { get; init; } = 0xFF202020;

    /// <summary>기본 굵기(mm). 펜촉은 펜촉 너비, 스프레이는 분사 폭.</summary>
    public float BaseWidthMm { get; init; } = 0.5f;

    /// <summary>연필 질감·스프레이·거친 붓 재현용 난수 시드.</summary>
    public int Seed { get; init; }

    /// <summary>필압 감도 (1 = 기본, 클수록 약하게 눌러도 굵어짐).</summary>
    public float PressureSensitivity { get; init; } = 1f;

    /// <summary>속도 반영 강도 (0 = 속도 무시, 1 = 브러시 기본값).</summary>
    public float SpeedStrength { get; init; } = 1f;

    /// <summary>캘리그라피 펜촉 각도(도, 가로 기준 반시계). 기본 45°.</summary>
    public float NibAngleDeg { get; init; } = 45f;

    /// <summary>스프레이 조절값 (기획서 3.1). 모두 배수이며 1이 브러시 기본값.</summary>
    public SprayOptions Spray { get; init; } = SprayOptions.Default;

    /// <summary>
    /// 물의 양 0~1 (수채화·붓펜). 많을수록 먹·물감이 종이에 넓게 번지고 옅어진다. 0이면 번지지 않는다.
    /// 1.2 이전 획에는 없어 0으로 읽는다.
    /// </summary>
    public float Water { get; init; }

    public List<InkPoint> Points { get; } = new();
}

/// <param name="Density">밀도 배수</param>
/// <param name="ParticleSize">입자 크기 배수</param>
/// <param name="Scatter">흩어짐 배수 (작을수록 가운데로 모임)</param>
/// <param name="Opacity">불투명도 배수</param>
public readonly record struct SprayOptions(float Density, float ParticleSize, float Scatter, float Opacity)
{
    public static readonly SprayOptions Default = new(1f, 1f, 1f, 1f);

    public const float MinDensity = 0.2f, MaxDensity = 3f;
    public const float MinParticle = 0.3f, MaxParticle = 3f;
    public const float MinScatter = 0.3f, MaxScatter = 2f;
    public const float MinOpacity = 0.1f, MaxOpacity = 1f;

    public SprayOptions Clamped() => new(
        Clamp(Density, MinDensity, MaxDensity, 1f),
        Clamp(ParticleSize, MinParticle, MaxParticle, 1f),
        Clamp(Scatter, MinScatter, MaxScatter, 1f),
        Clamp(Opacity, MinOpacity, MaxOpacity, 1f));

    private static float Clamp(float v, float min, float max, float fallback) =>
        float.IsFinite(v) ? Math.Clamp(v, min, max) : fallback;
}
