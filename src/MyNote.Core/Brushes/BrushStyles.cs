namespace MyNote.Core.Brushes;

/// <summary>
/// 마른 볼펜·깃펜의 질감 (기획서 3.1: 질감선, 가장자리 거칠게).
/// </summary>
/// <param name="Roughness">가장자리 굵기 흔들림 (굵기 배수)</param>
/// <param name="Frequency">흔들림 빈도 (1mm당)</param>
/// <param name="Wobble">중심선 흔들림 (굵기 배수)</param>
/// <param name="Dryness">잉크가 갈라진 줄무늬 정도 (약하게 누를수록 많아진다)</param>
/// <param name="Speckle">가장자리 밖으로 튄 잉크 점</param>
/// <param name="StreakMm">갈라진 줄무늬 길이 (mm)</param>
public sealed record TextureStyle(float Roughness, float Frequency, float Wobble, float Dryness, float Speckle, float StreakMm);

/// <summary>
/// 물을 머금은 붓의 번짐 (수채화·붓글씨). 물의 양(<see cref="Model.Stroke.Water"/>) 0~1에 곱해 쓴다.
/// </summary>
/// <param name="DefaultWater">물의 양 기본값</param>
/// <param name="BodyAlpha">획 본체 불투명도 (물이 없을 때)</param>
/// <param name="Thinning">물이 많을수록 본체가 옅어지는 정도 (먹의 농담)</param>
/// <param name="BleedReach">번짐이 획 밖으로 퍼지는 거리 (굵기 배수, 물 1일 때)</param>
/// <param name="BleedAlpha">번짐 불투명도</param>
/// <param name="EdgeDarken">마르며 가장자리에 물감이 모이는 정도 (수채화)</param>
/// <param name="Bloom">천천히·세게 칠한 곳에 피는 물자국 꽃의 양</param>
/// <param name="Ripple">본체 가장자리 흔들림 (굵기 배수)</param>
public sealed record WetStyle(
    float DefaultWater,
    float BodyAlpha,
    float Thinning,
    float BleedReach,
    float BleedAlpha,
    float EdgeDarken = 0f,
    float Bloom = 0f,
    float Ripple = 0f);

public enum SprayDistribution
{
    /// <summary>가운데가 진하고 바깥으로 갈수록 성김</summary>
    Gaussian,
    /// <summary>분사 폭 안에 고르게</summary>
    Uniform,
}

/// <summary>
/// 스프레이 한 종류의 입자 특성 (기획서 3.1). 크기는 분사 폭 12mm, 입자 크기 배수 1 기준 mm.
/// </summary>
/// <param name="Count">분사 면적 1mm²당 입자 수</param>
/// <param name="SizeMin">입자 반지름 최소 (mm)</param>
/// <param name="SizeMax">입자 반지름 최대 (mm)</param>
/// <param name="Spread">입자가 퍼지는 거리 (분사 폭 절반 기준 배수)</param>
/// <param name="Alpha">입자 불투명도</param>
/// <param name="Soft">흐림 정도 (입자 반지름 배수, 0 = 또렷)</param>
/// <param name="Streak">가운데에서 바깥으로 길게 늘인 정도 (0 = 둥근 점)</param>
/// <param name="Clump">한 번에 뭉쳐 나오는 입자 수 (0 = 하나씩)</param>
/// <param name="ClumpRadius">뭉치 반지름 (분사 폭 배수)</param>
/// <param name="BigChance">큰 방울이 나올 확률</param>
/// <param name="Jitter">분사 중심이 경로에서 벗어나는 정도 (분사 폭 배수)</param>
public sealed record SprayStyle(
    float Count,
    float SizeMin,
    float SizeMax,
    float Spread,
    float Alpha,
    SprayDistribution Distribution = SprayDistribution.Gaussian,
    float Soft = 0f,
    float Streak = 0f,
    int Clump = 0,
    float ClumpRadius = 0.1f,
    float BigChance = 0f,
    float Jitter = 0f);
