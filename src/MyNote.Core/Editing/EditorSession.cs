using System.Diagnostics;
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

/// <summary>2페이지 펼침에서 편집 중인 페이지의 자리.</summary>
public enum SpreadSlot
{
    /// <summary>한 페이지 보기</summary>
    Single,
    /// <summary>펼침의 왼쪽 (짝수 쪽)</summary>
    Left,
    /// <summary>펼침의 오른쪽 (홀수 쪽)</summary>
    Right,
}

/// <summary>
/// 편집 화면 한 페이지의 상태와 입력 처리. WPF와 Android는 입력을 넘기고 Render만 호출한다.
/// </summary>
public sealed class EditorSession : IDisposable
{
    private readonly PageRenderer _renderer = new();
    private readonly StrokeBuilder _builder = new();
    private PageLayout _layout, _partnerLayout;
    private int _viewW, _viewH;
    private float _viewMargin;

    private RemoveStrokesEdit? _eraseEdit;
    private SKPoint? _eraserMm;

    // 이미지 편집
    private enum ImageDrag { None, Move, Resize, Rotate }
    private ImageDrag _imageDrag;
    private int _dragCorner;
    private SKPoint _dragStartMm;
    private ImagePlacement _dragStartPlacement;

    // 페이지 넘김 애니메이션
    private const double TransitionSeconds = 0.24;
    private SKImage? _transitionFrom;
    private int _transitionDir;
    private long _transitionStart;

    public EditorSession()
    {
        Tools.Changed += () =>
        {
            if (Tools.ActiveTool != Tool.Image && SelectedImage is not null)
            {
                SelectedImage = null;
                Invalidated?.Invoke();
            }
            StateChanged?.Invoke();
        };
    }

    /// <summary>이미지 편집 모드에서 선택한 이미지.</summary>
    public PageImage? SelectedImage { get; private set; }

    /// <summary>이미지 손잡이 크기(화면 픽셀). 호스트가 화면 밀도에 맞춰 정한다.</summary>
    public float HandleRadiusPx { get; set; } = 12f;

    public Page Page { get; private set; } = new();
    public ToolSettings Tools { get; } = new();
    public UndoStack History { get; private set; } = new();

    /// <summary>2페이지 펼침에서 이 페이지의 자리 (기획서 3.5).</summary>
    public SpreadSlot Slot { get; private set; } = SpreadSlot.Single;

    /// <summary>함께 펼친 다른 쪽. 첫 쪽처럼 짝이 없으면 null. 그리기만 하고, 펜이 닿으면 <see cref="PartnerTouched"/>.</summary>
    public Page? Partner { get; private set; }

    /// <summary>
    /// 펜이 펼친 다른 쪽에 닿았을 때 (입력 처리 전에 동기적으로). 호스트는 그 페이지를 Load하고 SetSpread로 자리를 바꾼다.
    /// 이어지는 입력은 바뀐 페이지에 들어간다.
    /// </summary>
    public event Action? PartnerTouched;

    /// <summary>펼침 자리와 함께 그릴 쪽을 정한다. Single이면 한 페이지 보기.</summary>
    public void SetSpread(SpreadSlot slot, Page? partner)
    {
        if (slot == SpreadSlot.Single) partner = null;
        if (Slot == slot && ReferenceEquals(Partner, partner)) return;
        Slot = slot;
        Partner = partner;
        UpdateLayout();
        Invalidated?.Invoke();
    }

    /// <summary>화면 픽셀 좌표가 펼친 다른 쪽 위인지.</summary>
    public bool IsOnPartner(float px, float py) =>
        Partner is not null && !_layout.ContainsPx(px, py) && _partnerLayout.ContainsPx(px, py);

    private void UpdateLayout()
    {
        if (_viewW <= 0 || _viewH <= 0) return;
        if (Slot == SpreadSlot.Single)
        {
            _layout = PageLayout.Fit(_viewW, _viewH, _viewMargin);
            _partnerLayout = default;
            return;
        }
        var (left, right) = PageLayout.FitSpread(_viewW, _viewH, _viewMargin, _viewMargin);
        (_layout, _partnerLayout) = Slot == SpreadSlot.Left ? (left, right) : (right, left);
    }

    /// <summary>페이지 넘김 애니메이션 중이면 true. 호스트는 다음 프레임을 다시 그려야 한다.</summary>
    public bool IsAnimating => _transitionFrom is not null;

    /// <summary>다른 페이지를 편집한다. 페이지마다 실행 취소 기록을 따로 둔다.</summary>
    public void Load(Page page, UndoStack history)
    {
        _builder.Cancel();
        _eraseEdit = null;
        _eraserMm = null;
        _imageDrag = ImageDrag.None;
        SelectedImage = null;
        Page = page;
        History = history;
        Invalidated?.Invoke();
        StateChanged?.Invoke();
    }

    /// <summary>
    /// 지금 화면을 보관해 두고, 다음 페이지가 밀려 들어오는 애니메이션을 시작한다. Load 전에 호출한다.
    /// </summary>
    /// <param name="direction">+1 = 다음 페이지(오른쪽에서 들어옴), -1 = 이전 페이지</param>
    public void BeginPageTransition(int direction)
    {
        EndTransition();
        _transitionFrom = _renderer.SnapshotCache();
        _transitionDir = Math.Sign(direction);
        _transitionStart = Stopwatch.GetTimestamp();
    }

    private void EndTransition()
    {
        _transitionFrom?.Dispose();
        _transitionFrom = null;
    }

    /// <summary>화면을 다시 그려야 할 때.</summary>
    public event Action? Invalidated;

    /// <summary>도구·실행 취소 가능 여부 등 도구 막대에 보이는 상태가 바뀔 때.</summary>
    public event Action? StateChanged;

    public bool IsBusy => _builder.Current is not null || _eraseEdit is not null || _imageDrag != ImageDrag.None;
    public bool CanUndo => History.CanUndo && !IsBusy;
    public bool CanRedo => History.CanRedo && !IsBusy;
    public float LastPressure { get; private set; }

    // ---------------- 입력 ----------------

    /// <returns>입력을 받았으면 true (손가락 등 무시한 입력은 false)</returns>
    public bool PointerDown(PointerKind kind, float px, float py, long timeMs, float pressure, float tilt = 0f)
    {
        if (_layout.Scale <= 0f) return false;
        if (IsBusy) return true;

        // 펼침: 다른 쪽에 펜이 닿으면 그 쪽이 현재 페이지가 된다 (이미지 편집 모드에서는 손가락도)
        if (IsOnPartner(px, py) && (kind != PointerKind.Touch || Tools.ActiveTool == Tool.Image))
            PartnerTouched?.Invoke();

        // 이미지 편집 모드에서는 손가락으로도 이미지를 옮길 수 있다. 이미지 밖을 누른 손가락은 넘김에 쓰도록 돌려준다.
        if (Tools.ActiveTool == Tool.Image && kind != PointerKind.PenEraser)
        {
            var handled = ImagePointerDown(_layout.ToMm(px, py));
            return handled || kind != PointerKind.Touch;
        }

        if (kind == PointerKind.Touch) return false;
        EndTransition(); // 넘기는 중에 펜을 대면 바로 새 페이지에 쓴다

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
                NibAngleDeg = b.NibAngleDeg,
                Spray = b.Spray,
                Water = Tools.CurrentInfo.SupportsWater ? b.Water : 0f,
            };
            _builder.Begin(stroke, _layout, px, py, timeMs, pressure, tilt);
        }

        Invalidated?.Invoke();
        return true;
    }

    public void PointerMove(float px, float py, long timeMs, float pressure, float tilt = 0f)
    {
        LastPressure = pressure;
        if (_imageDrag != ImageDrag.None)
        {
            ImagePointerMove(_layout.ToMm(px, py));
        }
        else if (_eraseEdit is not null)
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
        if (_imageDrag != ImageDrag.None)
        {
            if (SelectedImage is { } img && img.Placement != _dragStartPlacement)
                History.Push(new PlaceImageEdit(img, _dragStartPlacement, img.Placement));
            _imageDrag = ImageDrag.None;
        }
        else if (_eraseEdit is not null)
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
        if (_imageDrag != ImageDrag.None && SelectedImage is { } img)
        {
            img.Placement = _dragStartPlacement;
            Page.MarkChanged();
        }
        _imageDrag = ImageDrag.None;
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

    // ---------------- 이미지 ----------------

    private bool ImagePointerDown(SKPoint mm)
    {
        var handleMm = HandleRadiusPx * 1.4f / _layout.Scale; // 손잡이는 보이는 것보다 조금 넓게 잡힌다

        // 1) 선택된 이미지의 손잡이
        if (SelectedImage is { } sel)
        {
            var p = sel.Placement;
            var rot = ImageGeometry.RotateHandle(p, PageRenderer.RotateHandleOffsetMm(_layout, HandleRadiusPx));
            if (SKPoint.Distance(rot, mm) <= handleMm)
                return BeginImageDrag(ImageDrag.Rotate, mm, sel);

            for (var i = 0; i < 4; i++)
            {
                if (SKPoint.Distance(ImageGeometry.Corner(p, i), mm) > handleMm) continue;
                _dragCorner = i;
                return BeginImageDrag(ImageDrag.Resize, mm, sel);
            }
        }

        // 2) 맨 위 이미지부터 본문 판정
        for (var i = Page.Images.Count - 1; i >= 0; i--)
        {
            var img = Page.Images[i];
            if (ImageGeometry.Contains(img.Placement, mm))
                return BeginImageDrag(ImageDrag.Move, mm, img);
        }

        // 3) 빈 곳: 선택 해제
        if (SelectedImage is not null)
        {
            SelectedImage = null;
            Invalidated?.Invoke();
            StateChanged?.Invoke();
        }
        return false;
    }

    private bool BeginImageDrag(ImageDrag kind, SKPoint mm, PageImage img)
    {
        var changedSelection = SelectedImage != img;
        SelectedImage = img;
        _imageDrag = kind;
        _dragStartMm = mm;
        _dragStartPlacement = img.Placement;
        Invalidated?.Invoke();
        if (changedSelection) StateChanged?.Invoke();
        return true;
    }

    private void ImagePointerMove(SKPoint mm)
    {
        if (SelectedImage is not { } img) return;
        var start = _dragStartPlacement;
        img.Placement = _imageDrag switch
        {
            ImageDrag.Move => ImageGeometry.Move(start, mm.X - _dragStartMm.X, mm.Y - _dragStartMm.Y),
            ImageDrag.Resize => ImageGeometry.ResizeFromCorner(start, _dragCorner, mm),
            ImageDrag.Rotate => ImageGeometry.RotateToward(start, mm),
            _ => start,
        };
        Page.MarkChanged();
        Invalidated?.Invoke();
    }

    /// <summary>
    /// 이미지 파일(PNG·JPG·WEBP)을 넣는다. 줄이고 방향을 바로잡아 노트 안에 복사한 뒤, 이미지 편집 모드로 바꾸고 선택한다.
    /// </summary>
    public PageImage InsertImage(byte[] fileData)
    {
        var asset = ImageImport.Import(fileData);
        var img = new PageImage(asset, ImageImport.InitialPlacement(asset, new SKPoint(Page.WidthMm / 2f, Page.HeightMm / 2f)));
        var index = Page.Images.Count;
        Page.Images.Add(img);
        History.Push(new AddImageEdit(img, index));
        Page.MarkChanged();

        Tools.SelectImageMode(); // StateChanged 발생
        SelectedImage = img;
        Invalidated?.Invoke();
        StateChanged?.Invoke();
        return img;
    }

    /// <summary>이 페이지의 속지를 바꾼다. 필기와 이미지는 그대로 (기획서 6.2). 실행 취소된다.</summary>
    public void SetUnderlay(Underlay underlay)
    {
        if (IsBusy || underlay == Page.Underlay) return;
        History.Push(new UnderlayEdit(Page.Underlay, underlay));
        Page.Underlay = underlay;
        Invalidated?.Invoke();
        StateChanged?.Invoke();
    }

    public void DeleteSelectedImage()
    {
        if (IsBusy || SelectedImage is not { } img) return;
        var index = Page.Images.IndexOf(img);
        if (index < 0) return;
        Page.Images.RemoveAt(index);
        History.Push(new RemoveImageEdit(img, index));
        Page.MarkChanged();
        SelectedImage = null;
        Invalidated?.Invoke();
        StateChanged?.Invoke();
    }

    /// <summary>실행 취소 등으로 선택한 이미지가 페이지에서 빠졌으면 선택을 푼다.</summary>
    private void ValidateSelection()
    {
        if (SelectedImage is not null && !Page.Images.Contains(SelectedImage)) SelectedImage = null;
    }

    // ---------------- 명령 ----------------

    public void Undo()
    {
        if (IsBusy || !History.Undo(Page)) return;
        ValidateSelection();
        Invalidated?.Invoke();
        StateChanged?.Invoke();
    }

    public void Redo()
    {
        if (IsBusy || !History.Redo(Page)) return;
        ValidateSelection();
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
        if (widthPx != _viewW || heightPx != _viewH || marginPx != _viewMargin)
        {
            _viewW = widthPx;
            _viewH = heightPx;
            _viewMargin = marginPx;
            UpdateLayout();
        }

        if (_transitionFrom is not null)
        {
            var t = Stopwatch.GetElapsedTime(_transitionStart).TotalSeconds / TransitionSeconds;
            if (t < 1)
            {
                var p = (float)(1 - Math.Pow(1 - t, 3)); // ease-out
                _renderer.Render(canvas, Page, _layout, widthPx, heightPx, offsetX: _transitionDir * widthPx * (1 - p),
                    partner: Partner, partnerLayout: _partnerLayout);
                canvas.DrawImage(_transitionFrom, -_transitionDir * widthPx * p, 0, SKSamplingOptions.Default);
                return;
            }
            EndTransition();
        }

        _renderer.Render(canvas, Page, _layout, widthPx, heightPx, _builder.Current, _eraserMm, Tools.EraserRadiusMm,
            selectedImage: SelectedImage, handleRadiusPx: HandleRadiusPx, partner: Partner, partnerLayout: _partnerLayout);
    }

    public void Dispose()
    {
        EndTransition();
        _renderer.Dispose();
    }
}
