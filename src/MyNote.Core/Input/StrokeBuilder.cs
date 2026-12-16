using MyNote.Core.Model;
using MyNote.Core.Rendering;

namespace MyNote.Core.Input;

/// <summary>
/// 플랫폼 입력(px, 필압, 시간)을 mm 좌표 획으로 바꾼다.
/// WPF(Stylus/마우스)와 Android(MotionEvent) 모두 이 클래스를 통해 획을 만든다.
/// </summary>
public sealed class StrokeBuilder
{
    private long _startMs;

    public Stroke? Current { get; private set; }

    public BrushKind Brush { get; set; } = BrushKind.FountainPen;
    public uint Color { get; set; } = 0xFF1A2A6C;
    public float BaseWidthMm { get; set; } = 0.8f;

    public void Begin(PageLayout layout, float px, float py, long timeMs, float pressure, float tilt = 0f)
    {
        _startMs = timeMs;
        Current = new Stroke
        {
            Brush = Brush,
            Color = Color,
            BaseWidthMm = BaseWidthMm,
            Seed = Random.Shared.Next(),
        };
        Add(layout, px, py, timeMs, pressure, tilt);
    }

    public void Add(PageLayout layout, float px, float py, long timeMs, float pressure, float tilt = 0f)
    {
        if (Current is null) return;
        var mm = layout.ToMm(px, py);
        Current.Points.Add(new InkPoint(mm.X, mm.Y, timeMs - _startMs, pressure, tilt));
    }

    /// <summary>획을 끝내고 반환한다. 없으면 null.</summary>
    public Stroke? End()
    {
        var s = Current;
        Current = null;
        return s;
    }

    public void Cancel() => Current = null;
}
