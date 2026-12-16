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

    /// <summary>기본 굵기(mm).</summary>
    public float BaseWidthMm { get; init; } = 0.5f;

    /// <summary>연필 질감·스프레이·거친 붓 재현용 난수 시드.</summary>
    public int Seed { get; init; }

    /// <summary>필압 감도 (1 = 기본, 클수록 약하게 눌러도 굵어짐).</summary>
    public float PressureSensitivity { get; init; } = 1f;

    /// <summary>속도 반영 강도 (0 = 속도 무시, 1 = 브러시 기본값).</summary>
    public float SpeedStrength { get; init; } = 1f;

    public List<InkPoint> Points { get; } = new();
}
