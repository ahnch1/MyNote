using Android.Content;
using Android.Views;
using MyNote.Core.Input;
using MyNote.Core.Model;
using MyNote.Core.Rendering;
using SkiaSharp.Views.Android;

namespace MyNote.Android;

/// <summary>
/// MyNote.Core 렌더러를 쓰는 필기 화면.
/// 펜(스타일러스)만 필기하고 손가락은 무시한다(기획서 3.6). 에뮬레이터 확인을 위해 마우스도 허용.
/// </summary>
public sealed class PageCanvasView : SKCanvasView
{
    private readonly Page _page = new();
    private readonly PageRenderer _renderer = new();
    private readonly StrokeBuilder _builder = new();
    private PageLayout _layout;

    public PageCanvasView(Context context) : base(context) { }

    protected override void OnPaintSurface(SkiaSharp.Views.Android.SKPaintSurfaceEventArgs e)
    {
        _layout = PageLayout.Fit(e.Info.Width, e.Info.Height, 24f);
        _renderer.Render(e.Surface.Canvas, _page, _layout, _builder.Current);
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is null) return false;
        var tool = e.GetToolType(0);
        if (tool is not (MotionEventToolType.Stylus or MotionEventToolType.Mouse))
            return true; // 손가락: 추후 페이지 넘김 제스처로 사용

        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
                _builder.Begin(_layout, e.GetX(), e.GetY(), e.EventTime, e.GetPressure(0), e.GetAxisValue(Axis.Tilt));
                break;

            case MotionEventActions.Move:
                // 프레임 사이에 모인 과거 입력점까지 모두 반영해 선을 매끄럽게 한다.
                for (var h = 0; h < e.HistorySize; h++)
                    _builder.Add(_layout, e.GetHistoricalX(0, h), e.GetHistoricalY(0, h),
                        e.GetHistoricalEventTime(h), e.GetHistoricalPressure(0, h),
                        e.GetHistoricalAxisValue(Axis.Tilt, 0, h));
                _builder.Add(_layout, e.GetX(), e.GetY(), e.EventTime, e.GetPressure(0), e.GetAxisValue(Axis.Tilt));
                break;

            case MotionEventActions.Up:
                _builder.Add(_layout, e.GetX(), e.GetY(), e.EventTime, e.GetPressure(0), e.GetAxisValue(Axis.Tilt));
                if (_builder.End() is { } s) _page.Strokes.Add(s);
                break;

            case MotionEventActions.Cancel:
                _builder.Cancel();
                break;
        }

        Invalidate();
        return true;
    }
}
