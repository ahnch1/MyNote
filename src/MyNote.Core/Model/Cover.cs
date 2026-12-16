namespace MyNote.Core.Model;

public enum CoverStyle
{
    Solid,
    Stripe,
    Dot,
    Check,
    Leather,
    Cloth,
    /// <summary>사용자 이미지</summary>
    Image,
}

public enum LabelPosition
{
    Top,
    Center,
    Bottom,
}

/// <summary>
/// 노트북 커버 (기획서 6.1): 단색·무늬·가죽/천 질감·사용자 이미지, 제목·연도 라벨의 위치와 색.
/// 질감은 그림 파일 없이 고정 시드로 그려 어느 기기에서나 같은 모양이 된다.
/// </summary>
public sealed record Cover(
    CoverStyle Style = CoverStyle.Solid,
    uint Color = 0xFF386156,
    uint PatternColor = 0xFFE9E2D0,
    LabelPosition Label = LabelPosition.Center,
    uint LabelColor = 0xFFF5F0E6,
    bool ShowYear = true,
    int? Year = null,
    ImageAsset? Image = null)
{
    public static readonly IReadOnlyList<(CoverStyle Style, string Name)> Styles =
    [
        (CoverStyle.Solid, "단색"),
        (CoverStyle.Stripe, "줄무늬"),
        (CoverStyle.Dot, "물방울"),
        (CoverStyle.Check, "체크"),
        (CoverStyle.Leather, "가죽"),
        (CoverStyle.Cloth, "천"),
        (CoverStyle.Image, "사진"),
    ];

    public static readonly IReadOnlyList<uint> Colors =
    [
        0xFF386156, 0xFF1F3A5F, 0xFF6B2E2E, 0xFF8A5A2B, 0xFF4A4A4A, 0xFF2B2B2B,
        0xFFC9A66B, 0xFFD98C7A, 0xFF8FB3A0, 0xFF9DB0C8, 0xFFE9E2D0, 0xFFF5F0E6,
    ];

    public static readonly IReadOnlyList<uint> LabelColors =
    [
        0xFFF5F0E6, 0xFFFFFFFF, 0xFFE6C88A, 0xFF2B2B2B, 0xFF386156, 0xFF6B2E2E,
    ];

    public static string NameOf(CoverStyle s) => Styles.First(x => x.Style == s).Name;
}
