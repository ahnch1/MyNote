namespace MyNote.Core.Model;

/// <summary>기획서 3.1 브러시 분류. 1차 우선순위부터 정의하고 이후 확장한다.</summary>
public enum BrushKind
{
    BallPen,
    FountainPen,
    Pencil,
    Highlighter,
    BrushPenFine,
    BrushPenThick,
}

/// <summary>기획서 3.3 선 타입.</summary>
public enum LineType
{
    Solid,
    DotFollow,
    DashFollow,
    DashDotFollow,
}
