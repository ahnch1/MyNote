namespace MyNote.Core.Model;

/// <summary>
/// 기획서 3.1 브러시. 파일에는 숫자가 아닌 이름(InkCodec)으로 저장하므로 순서를 바꿔도 된다.
/// </summary>
public enum BrushKind
{
    // 1차
    BallPen,
    FountainPen,
    Pencil,
    Highlighter,
    BrushPenFine,
    BrushPenThick,

    // 2차: 펜
    GelPen,
    DryBallPen,

    // 2차: 깃펜
    QuillOld,
    QuillRough,

    // 2차: 캘리그라피 펜촉
    NibConcave,
    NibConcaveGrit,
    NibBow,
    NibExtraFine,
    NibMedium,
    NibWave,
    NibComb,
    NibOval,
    NibDip,

    // 3차: 스프레이
    SpraySplatter,
    SprayBurst,
    SprayCloud,
    SpraySmoke,
    SprayWildSmoke,
    SprayScatter,
    SprayPoof,
    SprayClumps,
    SprayOpenScatter,
    SprayPow,
    SprayDust,
    SprayDustSpray,

    // 1.2: 수채화 (물의 양으로 번짐 조절)
    Watercolor,
}
