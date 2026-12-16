namespace MyNote.Core.Model;

/// <summary>
/// 원본 펜 입력점. 좌표는 페이지 기준 mm (A4 = 210 × 297).
/// </summary>
/// <param name="X">페이지 좌측 기준 mm</param>
/// <param name="Y">페이지 상단 기준 mm</param>
/// <param name="TimeMs">획 시작 기준 경과 시간(ms)</param>
/// <param name="Pressure">필압 0..1</param>
/// <param name="TiltRad">기울기(라디안, 0 = 수직)</param>
/// <param name="OrientationRad">펜 방향(라디안)</param>
public readonly record struct InkPoint(
    float X,
    float Y,
    long TimeMs,
    float Pressure,
    float TiltRad = 0f,
    float OrientationRad = 0f);
