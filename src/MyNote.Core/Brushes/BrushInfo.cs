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

public enum RenderMode
{
    /// <summary>연속선 (펜·붓)</summary>
    Continuous,
    /// <summary>질감선 (연필)</summary>
    Pencil,
    /// <summary>반투명, 글자 아래에 깔림</summary>
    Highlighter,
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
    float Opacity = 1f);

public static class BrushCatalog
{
    // 굵기 범위: 펜 0.1~5mm, 붓 0.5~20mm, 형광펜 2~15mm (기획서 3.1)
    public static readonly IReadOnlyList<BrushInfo> All =
    [
        new(BrushKind.BallPen, "볼펜", BrushCategory.Pen, RenderMode.Continuous, 0.1f, 5f, 0.5f, 0xFF202020,
            MinPressureRatio: 0.75f, PressureExponent: 1f, MinSpeedFactor: 1f),
        new(BrushKind.FountainPen, "만년필", BrushCategory.Pen, RenderMode.Continuous, 0.1f, 5f, 0.7f, 0xFF1A2A6C,
            MinPressureRatio: 0.3f, PressureExponent: 1.2f, MinSpeedFactor: 0.55f),
        new(BrushKind.Pencil, "연필", BrushCategory.Pencil, RenderMode.Pencil, 0.1f, 5f, 0.6f, 0xFF3A3A3A,
            MinPressureRatio: 0.6f, PressureExponent: 1f, MinSpeedFactor: 0.9f),
        new(BrushKind.Highlighter, "형광펜", BrushCategory.Highlighter, RenderMode.Highlighter, 2f, 15f, 6f, 0xFFF2C200,
            MinPressureRatio: 1f, PressureExponent: 1f, MinSpeedFactor: 1f, Opacity: 0.38f),
        new(BrushKind.BrushPenFine, "가는 붓펜", BrushCategory.Brush, RenderMode.Continuous, 0.5f, 20f, 1.5f, 0xFF202020,
            MinPressureRatio: 0.12f, PressureExponent: 1.5f, MinSpeedFactor: 0.5f, TaperWidths: 4f),
        new(BrushKind.BrushPenThick, "굵은 붓펜", BrushCategory.Brush, RenderMode.Continuous, 0.5f, 20f, 4f, 0xFF202020,
            MinPressureRatio: 0.1f, PressureExponent: 1.3f, MinSpeedFactor: 0.45f, TaperWidths: 3f),
    ];

    public static BrushInfo Get(BrushKind kind) => All[(int)kind];

    /// <summary>도구 막대 순서. 캘리그라피 펜촉(2차)·스프레이(3차)는 자리만 잡아 둔다.</summary>
    public static readonly IReadOnlyList<CategoryInfo> Categories =
    [
        Category(BrushCategory.Pen, "펜", "pen"),
        Category(BrushCategory.Pencil, "연필", "pencil"),
        Category(BrushCategory.Brush, "붓", "brush"),
        Category(BrushCategory.Calligraphy, "캘리그라피 펜촉", "calligraphy", "2차"),
        Category(BrushCategory.Spray, "스프레이", "spray", "3차"),
        Category(BrushCategory.Highlighter, "형광펜", "highlighter"),
    ];

    public const string EraserIconKey = "eraser";

    public static CategoryInfo GetCategory(BrushCategory c) => Categories.First(x => x.Category == c);

    private static CategoryInfo Category(BrushCategory c, string name, string icon, string? planned = null) =>
        new(c, name, icon, All.Where(b => b.Category == c).Select(b => b.Kind).ToList(), planned);
}
