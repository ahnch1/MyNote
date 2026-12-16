using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MyNote.Core.Input;
using MyNote.Core.Model;
using MyNote.Core.Rendering;
using Page = MyNote.Core.Model.Page;
using SkiaSharp.Views.Desktop;

namespace MyNote.Wpf;

/// <summary>
/// Android 앱과 같은 MyNote.Core 렌더러/입력 처리를 Windows에서 확인하기 위한 테스트 호스트.
/// - 스타일러스: 필압 사용
/// - 마우스: 필압 0.5 고정 (펜 대용)
/// - 터치: 필기 안 함 (기획서 3.6 손바닥 오터치 방지)
/// </summary>
public partial class MainWindow : Window
{
    private readonly Page _page = new();
    private readonly PageRenderer _renderer = new();
    private readonly StrokeBuilder _builder = new();
    private PageLayout _layout;
    private float _dpiScale = 1f;

    public MainWindow()
    {
        InitializeComponent();

        BrushBox.ItemsSource = Enum.GetValues<BrushKind>();
        BrushBox.SelectedItem = _builder.Brush;
        WidthLabel.Text = WidthSlider.Value.ToString("0.0");

        Canvas.StylusDown += (_, e) => { BeginStroke(e.GetStylusPoints(Canvas)); Canvas.CaptureStylus(); e.Handled = true; };
        Canvas.StylusMove += (_, e) => { AddPoints(e.GetStylusPoints(Canvas)); e.Handled = true; };
        Canvas.StylusUp += (_, e) => { AddPoints(e.GetStylusPoints(Canvas)); EndStroke(); Canvas.ReleaseStylusCapture(); e.Handled = true; };

        Canvas.MouseLeftButtonDown += OnMouseDown;
        Canvas.MouseMove += OnMouseMove;
        Canvas.MouseLeftButtonUp += OnMouseUp;
    }

    private static long NowMs() => Environment.TickCount64;

    // ---- 스타일러스 ----
    private void BeginStroke(StylusPointCollection pts)
    {
        if (pts.Count == 0) return;
        if (Stylus.CurrentStylusDevice?.TabletDevice?.Type == TabletDeviceType.Touch) return; // 손가락 무시
        var p = pts[0];
        _builder.Begin(_layout, (float)p.X * _dpiScale, (float)p.Y * _dpiScale, NowMs(), p.PressureFactor);
        AddPoints(pts, skipFirst: true);
    }

    private void AddPoints(StylusPointCollection pts, bool skipFirst = false)
    {
        if (_builder.Current is null) return;
        var t = NowMs();
        for (var i = skipFirst ? 1 : 0; i < pts.Count; i++)
            _builder.Add(_layout, (float)pts[i].X * _dpiScale, (float)pts[i].Y * _dpiScale, t, pts[i].PressureFactor);
        Canvas.InvalidateVisual();
    }

    // ---- 마우스 (스타일러스에서 승격된 이벤트는 제외) ----
    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.StylusDevice is not null) return;
        var p = e.GetPosition(Canvas);
        _builder.Begin(_layout, (float)p.X * _dpiScale, (float)p.Y * _dpiScale, NowMs(), 0.5f);
        Canvas.CaptureMouse();
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (e.StylusDevice is not null || _builder.Current is null) return;
        var p = e.GetPosition(Canvas);
        _builder.Add(_layout, (float)p.X * _dpiScale, (float)p.Y * _dpiScale, NowMs(), 0.5f);
        Canvas.InvalidateVisual();
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.StylusDevice is not null) return;
        EndStroke();
        Canvas.ReleaseMouseCapture();
    }

    private void EndStroke()
    {
        var s = _builder.End();
        if (s is not null) _page.Strokes.Add(s);
        Status.Text = $"획 {_page.Strokes.Count}개 · 마지막 획 점 {s?.Points.Count ?? 0}개";
        Canvas.InvalidateVisual();
    }

    // ---- 렌더링 ----
    private void OnPaintSurface(object? sender, SKPaintSurfaceEventArgs e)
    {
        // SKElement는 물리 픽셀로 그리므로 WPF 좌표(DIP)와의 배율을 맞춘다.
        _dpiScale = Canvas.ActualWidth > 0 ? (float)(e.Info.Width / Canvas.ActualWidth) : 1f;
        _layout = PageLayout.Fit(e.Info.Width, e.Info.Height, 16f * _dpiScale);
        _renderer.Render(e.Surface.Canvas, _page, _layout, _builder.Current);
    }

    // ---- 도구 막대 ----
    private void OnBrushChanged(object sender, SelectionChangedEventArgs e)
    {
        if (BrushBox.SelectedItem is BrushKind b)
        {
            _builder.Brush = b;
            _builder.Color = b == BrushKind.Highlighter ? 0xFFFFD400 : 0xFF1A2A6C;
        }
    }

    private void OnWidthChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        _builder.BaseWidthMm = (float)e.NewValue;
        if (WidthLabel is not null) WidthLabel.Text = e.NewValue.ToString("0.0");
    }

    private void OnUndo(object sender, RoutedEventArgs e)
    {
        if (_page.Strokes.Count > 0) _page.Strokes.RemoveAt(_page.Strokes.Count - 1);
        Canvas.InvalidateVisual();
    }

    private void OnClear(object sender, RoutedEventArgs e)
    {
        _page.Strokes.Clear();
        Canvas.InvalidateVisual();
    }
}
