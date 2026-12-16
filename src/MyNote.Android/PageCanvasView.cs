using Android.Content;
using Android.Views;
using MyNote.Core.Editing;
using SkiaSharp.Views.Android;

namespace MyNote.Android;

/// <summary>
/// 편집 화면 캔버스. 입력을 EditorSession에 넘기고 그리기만 한다 (기획서 3.6).
/// - 펜(스타일러스)과 펜 뒤쪽 지우개만 필기한다. 손바닥이 먼저 닿아 있어도 펜이 들어오면 펜만 따라간다.
/// - 손가락 한 개로 좌우로 밀면 페이지를 넘긴다. 펜이 닿아 있거나 가까이 있는 동안(및 직후)에는 무시한다.
/// - 이미지 편집 모드에서는 이미지를 누른 손가락으로 이미지를 옮긴다. 빈 곳을 누른 손가락은 넘김에 쓴다.
/// </summary>
public sealed class PageCanvasView : SKCanvasView
{
    private const long PenQuietMs = 500;

    private readonly EditorSession _session;
    private int _activePointerId = -1;

    // 손가락 넘김
    private int _swipePointerId = -1;
    private float _swipeX, _swipeY;
    private long _swipeTime;
    private bool _penNear;
    private long _lastPenTime = long.MinValue / 2;

    public PageCanvasView(Context context, EditorSession session) : base(context)
    {
        _session = session;
        _session.Invalidated += Invalidate;
    }

    /// <summary>손가락 넘김: +1 다음 페이지, -1 이전 페이지.</summary>
    public event Action<int>? Swiped;

    protected override void OnPaintSurface(SkiaSharp.Views.Android.SKPaintSurfaceEventArgs e)
    {
        var margin = 12f * Resources!.DisplayMetrics!.Density;
        _session.Render(e.Surface.Canvas, e.Info.Width, e.Info.Height, margin);
        if (_session.IsAnimating) PostInvalidateOnAnimation();
    }

    private static PointerKind KindOf(MotionEventToolType t) => t switch
    {
        MotionEventToolType.Stylus => PointerKind.Pen,
        MotionEventToolType.Eraser => PointerKind.PenEraser,
        MotionEventToolType.Mouse => PointerKind.Mouse, // 에뮬레이터 확인용
        _ => PointerKind.Touch,
    };

    public override bool OnHoverEvent(MotionEvent? e)
    {
        if (e is not null && KindOf(e.GetToolType(0)) is PointerKind.Pen or PointerKind.PenEraser)
        {
            _penNear = e.ActionMasked != MotionEventActions.HoverExit;
            _lastPenTime = e.EventTime;
            _swipePointerId = -1;
        }
        return base.OnHoverEvent(e);
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is null) return false;

        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
            case MotionEventActions.PointerDown:
            {
                var i = e.ActionIndex;
                var kind = KindOf(e.GetToolType(i));
                if (kind == PointerKind.Touch)
                {
                    if (_activePointerId == -1 && e.ActionMasked == MotionEventActions.Down
                        && _session.Tools.ActiveTool == Tool.Image
                        && _session.PointerDown(kind, e.GetX(i), e.GetY(i), e.EventTime, 1f))
                    {
                        _activePointerId = e.GetPointerId(i);
                        _swipePointerId = -1;
                        break;
                    }
                    StartSwipe(e, i);
                    break;
                }

                _swipePointerId = -1;
                _lastPenTime = e.EventTime;
                if (_activePointerId != -1) break;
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
                if (KindOf(e.GetToolType(i)) != PointerKind.Touch) _lastPenTime = e.EventTime;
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
                var id = e.GetPointerId(i);
                if (id == _activePointerId)
                {
                    _session.PointerMove(e.GetX(i), e.GetY(i), e.EventTime, e.GetPressure(i), e.GetAxisValue(Axis.Tilt, i));
                    _session.PointerUp();
                    _activePointerId = -1;
                    _lastPenTime = e.EventTime;
                }
                else if (id == _swipePointerId)
                {
                    EndSwipe(e, i);
                }
                break;
            }

            case MotionEventActions.Cancel:
                if (_activePointerId != -1) _session.PointerCancel();
                _activePointerId = -1;
                _swipePointerId = -1;
                break;
        }

        return true;
    }

    private void StartSwipe(MotionEvent e, int index)
    {
        // 두 번째 손가락이 닿거나, 펜이 쓰는 중·가까이 있거나·막 뗀 직후면 넘기지 않는다
        var penBusy = _activePointerId != -1 || _penNear || e.EventTime - _lastPenTime < PenQuietMs;
        if (e.ActionMasked == MotionEventActions.PointerDown || penBusy)
        {
            _swipePointerId = -1;
            return;
        }
        _swipePointerId = e.GetPointerId(index);
        _swipeX = e.GetX(index);
        _swipeY = e.GetY(index);
        _swipeTime = e.EventTime;
    }

    private void EndSwipe(MotionEvent e, int index)
    {
        _swipePointerId = -1;
        if (_penNear || e.EventTime - _lastPenTime < PenQuietMs) return;

        var dx = e.GetX(index) - _swipeX;
        var dy = e.GetY(index) - _swipeY;
        var minDistance = 80f * Resources!.DisplayMetrics!.Density;
        if (Math.Abs(dx) > minDistance && Math.Abs(dx) > Math.Abs(dy) * 1.5f && e.EventTime - _swipeTime < 700)
            Swiped?.Invoke(dx < 0 ? +1 : -1);
    }
}
