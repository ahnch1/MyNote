namespace MyNote.Core.Model;

/// <summary>
/// 한 획. 완성된 그림이 아니라 원본 입력값을 저장해 브러시 계산식이 바뀌어도 다시 그릴 수 있게 한다.
/// </summary>
public sealed class Stroke
{
    public BrushKind Brush { get; init; } = BrushKind.BallPen;
    public LineType LineType { get; init; } = LineType.Solid;

    /// <summary>ARGB 색상.</summary>
    public uint Color { get; init; } = 0xFF202020;

    /// <summary>기본 굵기(mm).</summary>
    public float BaseWidthMm { get; init; } = 0.5f;

    /// <summary>스프레이·거친 붓 재현용 난수 시드.</summary>
    public int Seed { get; init; }

    public List<InkPoint> Points { get; } = new();
}
