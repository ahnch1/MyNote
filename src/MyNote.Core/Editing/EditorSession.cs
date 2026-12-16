using MyNote.Core.Geometry;
using MyNote.Core.Input;
using MyNote.Core.Model;
using MyNote.Core.Rendering;
using SkiaSharp;

namespace MyNote.Core.Editing;

public enum PointerKind
{
    /// <summary>펜 촉</summary>
    Pen,
    /// <summary>펜 뒤쪽 지우개 (또는 지우개 버튼)</summary>
    PenEraser,
    /// <summary>마우스 (WPF·에뮬레이터 테스트용, 펜처럼 취급)</summary>
    Mouse,
    /// <summary>손가락. 필기하지 않는다 (기획서 3.6)</summary>
    Touch,
}

/// <summary>
/// 편집 화면 한 페이지의 상태와 입력 처리. WPF와 Android는 입력을 넘기고 Render만 호출한다.
/// </summary>
public sealed class EditorSession : IDisposable
{
    private readonly PageRenderer _renderer = new();
    private readonly StrokeBuilder _builder = new();
    private PageLayout _layout;

    private RemoveStrokesEdit? _eraseEdit;
    private SKPoint? _eraserMm;

    public EditorSession()
    {
        Tools.Changed += () => StateChanged?.Invoke();
    }

    public Page Page { get; } = new();
    public ToolSettings Tools { get; } = new();
    public UndoStack History { get; } = new();

    /// <summary>화면을 다시 그려야 할 때.</summary>
    public event Action? Invalidated;

    /// <summary>도구·실행 취소 가능 여부 등 도구 막대에 보이는 상태가 바뀔 때.</summary>
    public event Action? StateChanged;

    public bool IsBusy => _builder.Current is not null || _eraseEdit is not null;
    public bool CanUndo => History.CanUndo && !IsBusy;
    public bool CanRedo => History.CanRedo && !IsBusy;
    public float LastPressure { get; private set; }

    // ---------------- 입력 ----------------

    /// <returns>입력을 받았으면 true (손가락 등 무시한 입력은 false)</returns>
    public bool PointerDown(PointerKind kind, float px, float py, long timeMs, float pressure, float tilt = 0f)
    {
        if (kind == PointerKind.Touch || _layout.Scale <= 0f) return false;
        if (IsBusy) return true;

        LastPressure = pressure;
        if (kind == PointerKind.PenEraser || Tools.ActiveTool == Tool.Eraser)
        {
            _eraseEdit = new RemoveStrokesEdit();
            var mm = _layout.ToMm(px, py);
            _eraserMm = mm;
            EraseAt(mm);
        }
        else
        {
            var b = Tools.Current;
            var stroke = new Stroke
            {
                Brush = Tools.ActiveBrush,
                Line = b.Line,
                Color = b.Color,
                BaseWidthMm = b.WidthMm,
                Seed = Random.Shared.Next(),
                PressureSensitivity = Tools.PressureSensitivity,
                SpeedStrength = Tools.SpeedStrength,
            };
            _builder.Begin(stroke, _layout, px, py, timeMs, pressure, tilt);
        }

        Invalidated?.Invoke();
        return true;
    }

    public void PointerMove(float px, float py, long timeMs, float pressure, float tilt = 0f)
    {
        LastPressure = pressure;
        if (_eraseEdit is not null)
        {
            var mm = _layout.ToMm(px, py);
            // 빠르게 움직여도 빈틈없이 지우도록 이전 위치와의 사이를 촘촘히 검사
            var from = _eraserMm ?? mm;
            var step = MathF.Max(0.5f, Tools.EraserRadiusMm / 2f);
            var len = SKPoint.Distance(from, mm);
            var n = Math.Max(1, (int)MathF.Ceiling(len / step));
            for (var i = 1; i <= n; i++)
                EraseAt(new SKPoint(from.X + (mm.X - from.X) * i / n, from.Y + (mm.Y - from.Y) * i / n));
            _eraserMm = mm;
            Invalidated?.Invoke();
        }
        else if (_builder.Current is not null)
        {
            _builder.Add(_layout, px, py, timeMs, pressure, tilt);
            Invalidated?.Invoke();
        }
    }

    public void PointerUp()
    {
        if (_eraseEdit is not null)
        {
            if (_eraseEdit.Count > 0) History.Push(_eraseEdit);
            _eraseEdit = null;
            _eraserMm = null;
        }
        else if (_builder.End() is { } stroke)
        {
            Page.Strokes.Add(stroke);
            History.Push(new AddStrokeEdit(stroke));
            Page.MarkChanged();
        }

        Invalidated?.Invoke();
        StateChanged?.Invoke();
    }

    public void PointerCancel()
    {
        _builder.Cancel();
        if (_eraseEdit is { Count: > 0 }) History.Push(_eraseEdit);
        _eraseEdit = null;
        _eraserMm = null;
        Invalidated?.Invoke();
        StateChanged?.Invoke();
    }

    private void EraseAt(SKPoint mm)
    {
        if (_eraseEdit is null) return;
        var r = Tools.EraserRadiusMm;
        var changed = false;
        for (var i = Page.Strokes.Count - 1; i >= 0; i--)
        {
            var s = Page.Strokes[i];
            if (!HitTest.Hits(s, mm.X, mm.Y, r)) continue;
            _eraseEdit.RemoveNow(Page, s);
            changed = true;
        }
        if (changed) Page.MarkChanged();
    }

    // ---------------- 명령 ----------------

    public void Undo()
    {
        if (IsBusy || !History.Undo(Page)) return;
        Invalidated?.Invoke();
        StateChanged?.Invoke();
    }

    public void Redo()
    {
        if (IsBusy || !History.Redo(Page)) return;
        Invalidated?.Invoke();
        StateChanged?.Invoke();
    }

    public void ClearPage()
    {
        if (IsBusy || Page.Strokes.Count == 0) return;
        History.Push(RemoveStrokesEdit.All(Page));
        Page.MarkChanged();
        Invalidated?.Invoke();
        StateChanged?.Invoke();
    }

    // ---------------- 렌더링 ----------------

    public void Render(SKCanvas canvas, int widthPx, int heightPx, float marginPx)
    {
        _layout = PageLayout.Fit(widthPx, heightPx, marginPx);
        _renderer.Render(canvas, Page, _layout, widthPx, heightPx, _builder.Current, _eraserMm, Tools.EraserRadiusMm);
    }

    public void Dispose() => _renderer.Dispose();
}
