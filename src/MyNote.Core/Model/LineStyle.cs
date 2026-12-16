namespace MyNote.Core.Model;

/// <summary>기획서 3.3 선 타입.</summary>
public enum LineType
{
    Solid,
    DotFollow,
    DashFollow,
    DashDotFollow,
}

/// <summary>
/// 선 타입과 무늬 크기. 길이·크기·간격은 모두 기본 굵기의 배수이며, 경로 길이 기준으로 배치한다.
/// </summary>
/// <param name="DashLength">대시 길이 (굵기 배수)</param>
/// <param name="Gap">무늬 사이 간격 (굵기 배수, 둥근 끝 포함)</param>
/// <param name="DotSize">점 지름 (굵기 배수)</param>
public sealed record LineStyle(
    LineType Type = LineType.Solid,
    float DashLength = 5f,
    float Gap = 3f,
    float DotSize = 1.2f)
{
    public static readonly LineStyle Solid = new();
}
