using Android.Content;
using Android.Views;
using MyNote.Core.Editing;
using SkiaSharp.Views.Android;

namespace MyNote.Android;

/// <summary>
/// 편집 화면 캔버스. 입력을 EditorSession에 넘기고 그리기만 한다.
/// 펜(스타일러스)과 펜 뒤쪽 지우개만 처리하고 손가락은 무시한다(기획서 3.6).
/// 손바닥이 먼저 닿아 있어도 펜이 두 번째 포인터로 들어오면 펜만 따라간다.
/// </summary>
public sealed class PageCanvasView : SKCanvasView
{
    private readonly EditorSession _session;
    private int _activePointerId = -1;

    public PageCanvasView(Context context, EditorSession session) : base(context)
    {
        _session = session;
        _session.Invalidated += Invalidate;
    }

    protected override void OnPaintSurface(SkiaSharp.Views.Android.SKPaintSurfaceEventArgs e)
    {
        var margin = 12f * Resources!.DisplayMetrics!.Density;
        _session.Render(e.Surface.Canvas, e.Info.Width, e.Info.Height, margin);
    }

    private static PointerKind KindOf(MotionEventToolType t) => t switch
    {
        MotionEventToolType.Stylus => PointerKind.Pen,
        MotionEventToolType.Eraser => PointerKind.PenEraser,
        MotionEventToolType.Mouse => PointerKind.Mouse, // 에뮬레이터 확인용
        _ => PointerKind.Touch,
    };

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is null) return false;

        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
            case MotionEventActions.PointerDown:
            {
                if (_activePointerId != -1) break;
                var i = e.ActionIndex;
                var kind = KindOf(e.GetToolType(i));
                if (_session.PointerDown(kind, e.GetX(i), e.GetY(i), e.EventTime, e.GetPressure(i), e.GetAxisValue(Axis.Tilt, i)))
                {
                    _activePointerId = e.GetPointerId(i);
                    RequestUnbufferedDispatch(e); // 입력을 프레임 단위로 묶지 않고 바로 받아 지연을 줄인다
                }
                break;
            }

            case MotionEventActions.Move:
            {
                var i = e.FindPointerIndex(_activePointerId);
                if (i < 0) break;
                // 프레임 사이에 모인 과거 입력점까지 모두 반영해 선을 매끄럽게 한다.
                for (var h = 0; h < e.HistorySize; h++)
                    _session.PointerMove(e.GetHistoricalX(i, h), e.GetHistoricalY(i, h), e.GetHistoricalEventTime(h),
                        e.GetHistoricalPressure(i, h), e.GetHistoricalAxisValue(Axis.Tilt, i, h));
                _session.PointerMove(e.GetX(i), e.GetY(i), e.EventTime, e.GetPressure(i), e.GetAxisValue(Axis.Tilt, i));
                break;
            }

            case MotionEventActions.Up:
            case MotionEventActions.PointerUp:
            {
                var i = e.ActionIndex;
                if (e.GetPointerId(i) != _activePointerId) break;
                _session.PointerMove(e.GetX(i), e.GetY(i), e.EventTime, e.GetPressure(i), e.GetAxisValue(Axis.Tilt, i));
                _session.PointerUp();
                _activePointerId = -1;
                break;
            }

            case MotionEventActions.Cancel:
                if (_activePointerId != -1) _session.PointerCancel();
                _activePointerId = -1;
                break;
        }

        return true;
    }
}
