namespace MyNote.Core.Model;

/// <summary>속지 종류. 저장 파일에는 이름(id)으로 들어가므로 순서를 바꿔도 된다.</summary>
public enum UnderlayType
{
    Blank,
    Lined,
    College,
    Manuscript,
    PictureDiary,
    BlankDate,
    KeywordLeft,
    KeywordRight,
    Monthly,
    Daily,
    Weekly,
    Checklist,
    Grid,
    Grid10,
    DotGrid,
    Dictation,
    Envelope,
    Meeting,
}

/// <summary>
/// 속지 설정 (기획서 6.2, doc/notebook_underlay_samples). 이미지가 아니라 설정값으로 벡터를 그린다.
/// LineGapMm은 종류에 따라 줄 간격 또는 모눈 간격이다 (<see cref="GapRange"/>).
/// 종이는 <see cref="PaperColor"/> 색에 <see cref="Texture"/> 재질의 질감을 입힌 것이다 (기획서 6.3).
/// </summary>
public sealed record Underlay(
    UnderlayType Type = UnderlayType.Lined,
    float LineGapMm = 13.9f,
    uint LineColor = 0xFFCCCFDB,
    uint PaperColor = 0xFFF9F8F4,
    float PictureRatio = 0.56f,
    float CellMm = 17.5f,
    PaperTexture Texture = PaperTexture.None)
{
    public const uint DefaultLineColor = 0xFFCCCFDB;
    public const uint DefaultPaperColor = 0xFFF9F8F4;

    public const float MinPictureRatio = 0.3f, MaxPictureRatio = 0.75f;
    public const float MinCellMm = 10f, MaxCellMm = 24f;

    public const uint ManuscriptRed = 0xFFD95A4E;
    public const uint ManuscriptGreen = 0xFF8DBB98;
    public const uint ManuscriptGray = 0xFFA9A9A9;

    /// <summary>선 색 고르기용 (원고지 제외).</summary>
    public static readonly IReadOnlyList<(string Name, uint Color)> LineColors =
    [
        ("회보라", DefaultLineColor),
        ("파랑", 0xFFB8C8E0),
        ("회색", 0xFFC9C4BA),
        ("초록", 0xFFB5D3BD),
        ("분홍", 0xFFE8BFC4),
    ];

    public static readonly IReadOnlyList<(string Name, uint Color)> ManuscriptColors =
    [
        ("적색", ManuscriptRed),
        ("녹색", ManuscriptGreen),
        ("회색", ManuscriptGray),
    ];

    /// <summary>종이색. 앞쪽은 기본 색, 이어서 재질 기본 색, 뒤쪽은 연한 색지.</summary>
    public static readonly IReadOnlyList<(string Name, uint Color)> PaperColors =
    [
        ("미색", DefaultPaperColor),
        ("흰색", 0xFFFFFFFF),
        ("크림", 0xFFFBF3E2),
        ("연회색", 0xFFF0EFEC),
        ("한지", 0xFFF6F2E9),
        ("아이보리", 0xFFFAF6ED),
        ("오프 화이트", 0xFFF4F1EA),
        ("웜 그레이", 0xFFEAE6DF),
        ("닥종이", 0xFFDCD6D5),
        ("크라프트", 0xFFD8C3A5),
        ("연하늘", 0xFFE8F0F6),
        ("연분홍", 0xFFF8EAEA),
        ("연두", 0xFFEDF3E4),
        ("연보라", 0xFFEEEAF4),
        ("레몬", 0xFFFAF5DC),
        ("연먹색", 0xFFDCDCDA),
    ];

    /// <summary>고르기 화면 순서 (doc/notebook_underlay_samples 번호 순, 샘플에 없는 대학노트는 키워드 노트 뒤).</summary>
    public static readonly IReadOnlyList<(UnderlayType Type, string Name)> Types =
    [
        (UnderlayType.Blank, "무지"),
        (UnderlayType.BlankDate, "날짜 무지"),
        (UnderlayType.Lined, "줄 노트"),
        (UnderlayType.KeywordLeft, "키워드(왼쪽)"),
        (UnderlayType.KeywordRight, "키워드(오른쪽)"),
        (UnderlayType.College, "대학노트"),
        (UnderlayType.Monthly, "월간"),
        (UnderlayType.Daily, "일간"),
        (UnderlayType.Weekly, "주간"),
        (UnderlayType.Checklist, "체크리스트"),
        (UnderlayType.Grid, "모눈"),
        (UnderlayType.Grid10, "10×10 모눈"),
        (UnderlayType.PictureDiary, "그림일기"),
        (UnderlayType.Dictation, "받아쓰기"),
        (UnderlayType.Manuscript, "원고지"),
        (UnderlayType.Envelope, "편지봉투"),
        (UnderlayType.DotGrid, "점 모눈"),
        (UnderlayType.Meeting, "회의록"),
    ];

    public static string NameOf(UnderlayType t) => Types.First(x => x.Type == t).Name;

    /// <summary>간격을 조절할 수 있는 종류의 범위와 기본값 (없으면 null). 이름은 "줄 간격" 또는 "칸 간격".</summary>
    public static (string Name, float Min, float Max, float Default)? GapRange(UnderlayType t) => t switch
    {
        UnderlayType.Lined => ("줄 간격", 6f, 18f, 13.9f),
        UnderlayType.KeywordLeft or UnderlayType.KeywordRight => ("줄 간격", 6f, 18f, 13.3f),
        UnderlayType.College => ("줄 간격", 5f, 10f, 6f),
        UnderlayType.Checklist => ("줄 간격", 8f, 30f, 25f),
        UnderlayType.Grid or UnderlayType.DotGrid => ("칸 간격", 3f, 10f, 5f),
        _ => null,
    };

    public static bool HasLineColor(UnderlayType t) => t != UnderlayType.Blank;

    /// <summary>종류를 바꿀 때 쓰는 그 종류의 기본값. 종이색과 재질은 유지한다.</summary>
    public Underlay WithType(UnderlayType type) => Defaults(type) with { PaperColor = PaperColor, Texture = Texture };

    /// <summary>재질을 바꾼다. 재질의 기본 색이 함께 적용된다.</summary>
    public Underlay WithTexture(PaperTexture texture) => this with { Texture = texture, PaperColor = PaperTextures.DefaultColor(texture) };

    public static Underlay Defaults(UnderlayType type) => new(
        type,
        GapRange(type)?.Default ?? 9.5f,
        type == UnderlayType.Manuscript ? ManuscriptRed : DefaultLineColor);

    /// <summary>파일에서 읽은 값이 범위를 벗어나도 그릴 수 있게 맞춘다.</summary>
    public Underlay Clamped()
    {
        var gap = GapRange(Type);
        return this with
        {
            LineGapMm = gap is { } g ? Math.Clamp(float.IsFinite(LineGapMm) ? LineGapMm : g.Default, g.Min, g.Max) : (float.IsFinite(LineGapMm) ? LineGapMm : 9.5f),
            PictureRatio = Math.Clamp(float.IsFinite(PictureRatio) ? PictureRatio : 0.56f, MinPictureRatio, MaxPictureRatio),
            CellMm = Math.Clamp(float.IsFinite(CellMm) ? CellMm : 17.5f, MinCellMm, MaxCellMm),
        };
    }
}
