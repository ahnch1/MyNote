using MyNote.Core.Model;

namespace MyNote.Core.Brushes;

/// <summary>도구 막대에 보이는 분류 (기획서 3.1: 도구 막대에는 분류만 두고, 누르면 미리보기 목록).</summary>
public enum BrushCategory
{
    Pen,
    Pencil,
    Brush,
    Calligraphy,
    Spray,
    Highlighter,
}

/// <param name="IconKey">아이콘 파일 이름 (assets/tools/tool_{IconKey}.png)</param>
/// <param name="PlannedStage">아직 브러시가 없으면 예정 단계 (예: "2차"), 있으면 null</param>
public sealed record CategoryInfo(BrushCategory Category, string Name, string IconKey, IReadOnlyList<BrushKind> Brushes, string? PlannedStage = null)
{
    public bool IsAvailable => Brushes.Count > 0;
}

/// <summary>기획서 7장: 연속선(펜·붓), 펜촉 이어 찍기(캘리그라피), 입자 뿌리기(스프레이) + 질감선.</summary>
public enum RenderMode
{
    /// <summary>연속선 (펜·붓)</summary>
    Continuous,
    /// <summary>질감선 (연필)</summary>
    Pencil,
    /// <summary>반투명, 글자 아래에 깔림</summary>
    Highlighter,
    /// <summary>가장자리가 거칠고 잉크가 갈라지는 질감선 (마른 볼펜, 깃펜)</summary>
    Textured,
    /// <summary>펜촉 모양을 경로를 따라 이어 찍기 (캘리그라피)</summary>
    Nib,
    /// <summary>입자 흩뿌리기 (스프레이)</summary>
    Spray,
    /// <summary>반투명 물감 + 번짐 + 가장자리 진하게 (수채화)</summary>
    Watercolor,
}

/// <summary>브러시별 고정 특성.</summary>
/// <param name="MinPressureRatio">필압 0일 때 굵기 비율</param>
/// <param name="PressureExponent">필압 곡선 지수 (클수록 세게 눌러야 굵어짐)</param>
/// <param name="MinSpeedFactor">아주 빠를 때 굵기 비율 (1 = 속도 무시)</param>
/// <param name="TaperWidths">시작·끝을 뾰족하게 만드는 길이 (굵기 배수, 0 = 없음)</param>
/// <param name="Opacity">불투명도 (형광펜 등)</param>
public sealed record BrushInfo(
    BrushKind Kind,
    string Name,
    BrushCategory Category,
    RenderMode Mode,
    float MinWidthMm,
    float MaxWidthMm,
    float DefaultWidthMm,
    uint DefaultColor,
    float MinPressureRatio,
    float PressureExponent,
    float MinSpeedFactor,
    float TaperWidths = 0f,
    float Opacity = 1f,
    NibShape? Nib = null,
    TextureStyle? Texture = null,
    SprayStyle? Spray = null,
    WetStyle? Wet = null)
{
    /// <summary>선 타입 무늬를 쓸 수 있는지 (기획서 3.3: 스프레이는 제외).</summary>
    public bool SupportsLinePattern => Mode != RenderMode.Spray;

    /// <summary>물의 양(번짐)을 조절할 수 있는지 (수채화·붓펜).</summary>
    public bool SupportsWater => Wet is not null;

    public float DefaultWater => Wet?.DefaultWater ?? 0f;
}

public static class BrushCatalog
{
    private const uint Ink = 0xFF202020;

    /// <summary>붓펜의 먹 번짐: 기본은 물 없음(이전과 같은 선). All보다 먼저 초기화되도록 위에 둔다.</summary>
    private static readonly WetStyle InkWash = new(DefaultWater: 0f, BodyAlpha: 1f, Thinning: 0.3f, BleedReach: 1.1f, BleedAlpha: 0.38f,
        Bloom: 0.35f, Ripple: 0.05f);

    // 굵기 범위: 펜 0.1~5mm, 붓·펜촉 0.5~20mm, 형광펜 2~15mm, 스프레이 분사 폭 2~40mm (기획서 3.1)
    public static readonly IReadOnlyList<BrushInfo> All =
    [
        // ---- 펜 ----
        new(BrushKind.BallPen, "볼펜", BrushCategory.Pen, RenderMode.Continuous, 0.1f, 5f, 0.5f, Ink,
            MinPressureRatio: 0.75f, PressureExponent: 1f, MinSpeedFactor: 1f),
        new(BrushKind.GelPen, "젤펜", BrushCategory.Pen, RenderMode.Continuous, 0.1f, 5f, 0.6f, 0xFF1E3A8A,
            MinPressureRatio: 0.85f, PressureExponent: 1f, MinSpeedFactor: 1f),
        new(BrushKind.DryBallPen, "마른 볼펜", BrushCategory.Pen, RenderMode.Textured, 0.1f, 5f, 0.6f, Ink,
            MinPressureRatio: 0.7f, PressureExponent: 1f, MinSpeedFactor: 1f,
            Texture: new TextureStyle(Roughness: 0.06f, Frequency: 0.9f, Wobble: 0f, Dryness: 1f, Speckle: 0f, StreakMm: 1.4f)),
        new(BrushKind.FountainPen, "만년필", BrushCategory.Pen, RenderMode.Continuous, 0.1f, 5f, 0.7f, 0xFF1A2A6C,
            MinPressureRatio: 0.3f, PressureExponent: 1.2f, MinSpeedFactor: 0.55f),

        // ---- 연필 ----
        new(BrushKind.Pencil, "연필", BrushCategory.Pencil, RenderMode.Pencil, 0.1f, 5f, 0.6f, 0xFF3A3A3A,
            MinPressureRatio: 0.6f, PressureExponent: 1f, MinSpeedFactor: 0.9f),

        // ---- 붓 ----
        // 붓펜(붓글씨): 물의 양 0이면 또렷한 먹선, 늘리면 화선지에 먹이 번지듯 퍼지고 옅어진다
        new(BrushKind.BrushPenFine, "가는 붓펜", BrushCategory.Brush, RenderMode.Continuous, 0.5f, 20f, 1.5f, Ink,
            MinPressureRatio: 0.12f, PressureExponent: 1.5f, MinSpeedFactor: 0.5f, TaperWidths: 4f,
            Wet: InkWash),
        new(BrushKind.BrushPenThick, "굵은 붓펜", BrushCategory.Brush, RenderMode.Continuous, 0.5f, 20f, 4f, Ink,
            MinPressureRatio: 0.1f, PressureExponent: 1.3f, MinSpeedFactor: 0.45f, TaperWidths: 3f,
            Wet: InkWash),
        // 수채화 붓: 반투명 물감, 번짐, 마르며 진해지는 가장자리, 물자국 꽃
        new(BrushKind.Watercolor, "수채화 붓", BrushCategory.Brush, RenderMode.Watercolor, 0.5f, 20f, 6f, 0xFF2F6DB5,
            MinPressureRatio: 0.25f, PressureExponent: 1.2f, MinSpeedFactor: 0.6f, TaperWidths: 1.5f,
            Wet: new WetStyle(DefaultWater: 0.5f, BodyAlpha: 0.5f, Thinning: 0.45f, BleedReach: 1.1f, BleedAlpha: 0.32f,
                EdgeDarken: 0.8f, Bloom: 1f, Ripple: 0.08f)),
        new(BrushKind.QuillOld, "낡은 깃펜", BrushCategory.Brush, RenderMode.Textured, 0.5f, 20f, 2f, 0xFF2B2118,
            MinPressureRatio: 0.25f, PressureExponent: 1.2f, MinSpeedFactor: 0.6f, TaperWidths: 2.5f,
            Texture: new TextureStyle(Roughness: 0.16f, Frequency: 0.45f, Wobble: 0.05f, Dryness: 0.55f, Speckle: 0.08f, StreakMm: 3f)),
        new(BrushKind.QuillRough, "거친 깃펜", BrushCategory.Brush, RenderMode.Textured, 0.5f, 20f, 3f, 0xFF2B2118,
            MinPressureRatio: 0.25f, PressureExponent: 1.1f, MinSpeedFactor: 0.6f, TaperWidths: 2f,
            Texture: new TextureStyle(Roughness: 0.38f, Frequency: 1.5f, Wobble: 0.1f, Dryness: 0.75f, Speckle: 0.6f, StreakMm: 2f)),

        // ---- 캘리그라피 펜촉 (필압 약하게, 속도 없음) ----
        Nib(BrushKind.NibConcave, "Concave 45", 4f, NibShape.Concave("concave", 0.13f, 0.035f)),
        Nib(BrushKind.NibConcaveGrit, "Concave Grit 45", 4f, NibShape.Concave("concave_grit", 0.13f, 0.035f, grit: 0.8f)),
        Nib(BrushKind.NibBow, "Bow 45", 4f, NibShape.Curve("bow", x => 0.16f * (1f - 4f * x * x) - 0.08f, 0.07f, 8)),
        Nib(BrushKind.NibExtraFine, "Extra Fine 45", 2f, NibShape.Rect("extra_fine", 0.05f)),
        Nib(BrushKind.NibMedium, "Medium 45", 3f, NibShape.Chisel("medium", 0.11f)),
        Nib(BrushKind.NibWave, "Wave 45", 4f, NibShape.Curve("wave", x => 0.09f * MathF.Sin(x * MathF.Tau * 1.5f), 0.06f, 12)),
        Nib(BrushKind.NibComb, "Comb 45", 4f, NibShape.Comb("comb", 5, 0.055f)),
        Nib(BrushKind.NibOval, "Oval 45", 3f, NibShape.Ellipse("oval", 0.18f)),
        // 딥펜: 끝이 갈라진 유연한 펜촉. 세게 누르면 벌어져 굵어지고 시작·끝이 가늘다.
        new(BrushKind.NibDip, "Dip", BrushCategory.Calligraphy, RenderMode.Nib, 0.5f, 20f, 1.5f, 0xFF15151F,
            MinPressureRatio: 0.18f, PressureExponent: 1.4f, MinSpeedFactor: 0.8f, TaperWidths: 2f,
            Nib: NibShape.Ellipse("dip", 0.42f)),

        // ---- 스프레이 (필압 → 분사량·크기, 빠를수록 성기게) ----
        Spray(BrushKind.SpraySplatter, "Splatter", new SprayStyle(1f, 0.07f, 0.3f, 1f, 0.9f, BigChance: 0.03f)),
        Spray(BrushKind.SprayBurst, "Burst", new SprayStyle(0.7f, 0.05f, 0.13f, 1.05f, 0.85f, SprayDistribution.Uniform, Streak: 5f)),
        Spray(BrushKind.SprayCloud, "Cloud", new SprayStyle(0.3f, 0.6f, 1.4f, 0.9f, 0.12f, Soft: 0.7f)),
        Spray(BrushKind.SpraySmoke, "Smoke spray", new SprayStyle(0.16f, 1f, 2.4f, 1f, 0.07f, Soft: 1f)),
        Spray(BrushKind.SprayWildSmoke, "Wild smoke", new SprayStyle(0.16f, 0.9f, 2.6f, 1.1f, 0.08f, Soft: 1f, Jitter: 0.35f)),
        Spray(BrushKind.SprayScatter, "Scatter", new SprayStyle(0.9f, 0.06f, 0.16f, 1f, 0.9f, SprayDistribution.Uniform)),
        Spray(BrushKind.SprayPoof, "Poof", new SprayStyle(0.04f, 0.5f, 1.1f, 0.9f, 0.2f, Soft: 0.5f, Clump: 6, ClumpRadius: 0.12f)),
        Spray(BrushKind.SprayClumps, "Clumps", new SprayStyle(0.07f, 0.06f, 0.18f, 0.95f, 0.9f, Clump: 12, ClumpRadius: 0.1f)),
        Spray(BrushKind.SprayOpenScatter, "Open scatter", new SprayStyle(0.15f, 0.08f, 0.2f, 1.6f, 0.9f, SprayDistribution.Uniform)),
        Spray(BrushKind.SprayPow, "Pow", new SprayStyle(0.12f, 0.15f, 0.4f, 1f, 1f, Streak: 3f, BigChance: 0.1f)),
        Spray(BrushKind.SprayDust, "Dust", new SprayStyle(4f, 0.025f, 0.06f, 1f, 0.7f)),
        Spray(BrushKind.SprayDustSpray, "Dust spray", new SprayStyle(7f, 0.02f, 0.05f, 0.6f, 0.8f)),

        // ---- 형광펜 ----
        new(BrushKind.Highlighter, "형광펜", BrushCategory.Highlighter, RenderMode.Highlighter, 2f, 15f, 6f, 0xFFF2C200,
            MinPressureRatio: 1f, PressureExponent: 1f, MinSpeedFactor: 1f, Opacity: 0.38f),
    ];

    /// <summary>물의 양 범위 (0 = 번짐 없음, 1 = 가장 많이).</summary>
    public const float MinWater = 0f, MaxWater = 1f;

    private static readonly Dictionary<BrushKind, BrushInfo> ByKind = All.ToDictionary(b => b.Kind);

    public static BrushInfo Get(BrushKind kind) => ByKind[kind];

    /// <summary>도구 막대 순서.</summary>
    public static readonly IReadOnlyList<CategoryInfo> Categories =
    [
        Category(BrushCategory.Pen, "펜", "pen"),
        Category(BrushCategory.Pencil, "연필", "pencil"),
        Category(BrushCategory.Brush, "붓", "brush"),
        Category(BrushCategory.Calligraphy, "캘리그라피 펜촉", "calligraphy"),
        Category(BrushCategory.Spray, "스프레이", "spray"),
        Category(BrushCategory.Highlighter, "형광펜", "highlighter"),
    ];

    public const string EraserIconKey = "eraser";

    /// <summary>펜촉 각도 범위 (기획서 3.1: 기본 45°).</summary>
    public const float MinNibAngle = 0f, MaxNibAngle = 180f, DefaultNibAngle = 45f;

    public static CategoryInfo GetCategory(BrushCategory c) => Categories.First(x => x.Category == c);

    private static CategoryInfo Category(BrushCategory c, string name, string icon, string? planned = null) =>
        new(c, name, icon, All.Where(b => b.Category == c).Select(b => b.Kind).ToList(), planned);

    private static BrushInfo Nib(BrushKind kind, string name, float defaultWidth, NibShape shape) =>
        new(kind, name, BrushCategory.Calligraphy, RenderMode.Nib, 0.5f, 20f, defaultWidth, Ink,
            MinPressureRatio: 0.8f, PressureExponent: 1f, MinSpeedFactor: 1f, Nib: shape);

    private static BrushInfo Spray(BrushKind kind, string name, SprayStyle style) =>
        new(kind, name, BrushCategory.Spray, RenderMode.Spray, 2f, 40f, 12f, Ink,
            MinPressureRatio: 1f, PressureExponent: 1f, MinSpeedFactor: 1f, Spray: style);
}
