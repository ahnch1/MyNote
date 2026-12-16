using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MyNote.Core.Brushes;
using MyNote.Core.Editing;
using MyNote.Core.Model;
using MyNote.Core.Rendering;
using SkiaSharp.Views.Desktop;

namespace MyNote.Wpf;

/// <summary>
/// Android 앱과 같은 MyNote.Core 편집 세션을 Windows에서 확인하기 위한 테스트 호스트.
/// - 스타일러스: 필압·기울기 사용, 펜 뒤쪽은 지우개
/// - 마우스: 필압 0.5 고정 (펜 대용)
/// - 터치: 필기 안 함 (기획서 3.6)
/// </summary>
public partial class MainWindow : Window
{
    private static readonly (LineType Type, string Name)[] LineTypes =
    [
        (LineType.Solid, "실선"),
        (LineType.DotFollow, "• 점선"),
        (LineType.DashFollow, "— 대시"),
        (LineType.DashDotFollow, "—• 대시-점"),
    ];

    private readonly EditorSession _session = new();
    private readonly Dictionary<BrushCategory, ToggleButton> _categoryButtons = new();
    private readonly List<(Border Swatch, uint Color)> _paletteSwatches = new();
    private float _dpiScale = 1f;
    private long _lastInputMs;
    private bool _syncing;

    public MainWindow()
    {
        InitializeComponent();
        BuildToolbar();
        BuildSettings();

        Canvas.StylusDown += OnStylusDown;
        Canvas.StylusMove += OnStylusMove;
        Canvas.StylusUp += OnStylusUp;
        Canvas.MouseLeftButtonDown += OnMouseDown;
        Canvas.MouseMove += OnMouseMove;
        Canvas.MouseLeftButtonUp += OnMouseUp;
        KeyDown += OnKeyDown;

        _session.Invalidated += () => Canvas.InvalidateVisual();
        _session.StateChanged += RefreshUi;
        Closed += (_, _) => _session.Dispose();
        RefreshUi();
    }

    // ================= 도구 막대 =================

    private void BuildToolbar()
    {
        // 도구 막대에는 분류만 둔다. 이미 선택된 분류를 다시 누르면 그 안의 브러시 목록을 연다.
        foreach (var c in BrushCatalog.Categories)
        {
            var btn = new ToggleButton
            {
                Content = IconContent(c.IconKey, c.Brushes.Count > 1),
                IsEnabled = c.IsAvailable,
                ToolTip = c.IsAvailable ? c.Name : $"{c.Name} ({c.PlannedStage} 예정)",
            };
            if (!c.IsAvailable) btn.Opacity = 0.35;
            btn.Click += (_, _) => OnCategoryClick(c, btn);
            _categoryButtons[c.Category] = btn;
            BrushButtons.Children.Add(btn);
        }
        EraserButton.Content = IconContent(BrushCatalog.EraserIconKey, false);

        foreach (var (_, name) in LineTypes) LineTypeBox.Items.Add(name);

        foreach (var c in ToolSettings.Palette)
        {
            var sw = MakeSwatch(c);
            _paletteSwatches.Add((sw, c));
            PaletteBar.Children.Add(sw);
        }
    }

    private Border MakeSwatch(uint color)
    {
        var sw = new Border
        {
            Width = 22,
            Height = 22,
            Margin = new Thickness(1.5, 0, 1.5, 0),
            CornerRadius = new CornerRadius(11),
            Background = new SolidColorBrush(ToWpf(color)),
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(2.5),
            Cursor = Cursors.Hand,
            ToolTip = $"#{color & 0xFFFFFF:X6}",
        };
        sw.MouseLeftButtonUp += (_, _) => _session.Tools.SetColor(color);
        return sw;
    }

    private void BuildSettings()
    {
        var t = _session.Tools;
        AddSetting("필압 감도", 0.5, 2, () => t.PressureSensitivity, v => t.SetPressureSensitivity((float)v), "0.00");
        AddSetting("속도 반영 강도", 0, 1, () => t.SpeedStrength, v => t.SetSpeedStrength((float)v), "0.00");
        SettingsPanel.Children.Add(new TextBlock
        {
            Text = "선 타입 무늬 (현재 브러시, 굵기 배수)",
            Margin = new Thickness(0, 10, 0, 2),
            Foreground = new SolidColorBrush(Color.FromRgb(0x77, 0x6F, 0x64)),
        });
        AddSetting("대시 길이", 1, 12, () => t.Current.Line.DashLength, v => t.SetLineStyle(t.Current.Line with { DashLength = (float)v }), "0.0");
        AddSetting("간격", 1, 10, () => t.Current.Line.Gap, v => t.SetLineStyle(t.Current.Line with { Gap = (float)v }), "0.0");
        AddSetting("점 크기", 0.5, 3, () => t.Current.Line.DotSize, v => t.SetLineStyle(t.Current.Line with { DotSize = (float)v }), "0.0");
    }

    private readonly List<Action> _settingRefreshers = new();

    private void AddSetting(string name, double min, double max, Func<float> get, Action<double> set, string fmt)
    {
        var label = new TextBlock();
        var slider = new Slider { Minimum = min, Maximum = max, Focusable = false };
        slider.ValueChanged += (_, e) =>
        {
            label.Text = $"{name}: {e.NewValue.ToString(fmt)}";
            if (!_syncing) set(e.NewValue);
        };
        SettingsPanel.Children.Add(label);
        SettingsPanel.Children.Add(slider);
        _settingRefreshers.Add(() =>
        {
            slider.Value = get();
            label.Text = $"{name}: {slider.Value.ToString(fmt)}";
        });
    }

    /// <summary>세션 상태를 도구 막대에 반영한다.</summary>
    private void RefreshUi()
    {
        _syncing = true;
        try
        {
            var t = _session.Tools;
            var eraser = t.ActiveTool == Tool.Eraser;

            foreach (var (cat, btn) in _categoryButtons)
            {
                btn.IsChecked = !eraser && cat == t.ActiveCategory;
                var info = BrushCatalog.GetCategory(cat);
                if (info.Brushes.Count > 1) btn.ToolTip = $"{info.Name}: {BrushCatalog.Get(t.BrushFor(cat)).Name} (다시 누르면 목록)";
            }
            EraserButton.IsChecked = eraser;

            LineTypeBox.IsEnabled = !eraser;
            LineTypeBox.SelectedIndex = Array.FindIndex(LineTypes, x => x.Type == t.Current.Line.Type);

            if (eraser)
            {
                WidthTitle.Text = "지우개";
                WidthSlider.Minimum = ToolSettings.MinEraserMm;
                WidthSlider.Maximum = ToolSettings.MaxEraserMm;
                WidthSlider.Value = t.EraserRadiusMm;
            }
            else
            {
                WidthTitle.Text = "굵기";
                WidthSlider.Minimum = t.CurrentInfo.MinWidthMm;
                WidthSlider.Maximum = t.CurrentInfo.MaxWidthMm;
                WidthSlider.Value = t.Current.WidthMm;
            }
            WidthLabel.Text = $"{WidthSlider.Value:0.0}mm";

            foreach (var (sw, c) in _paletteSwatches)
                sw.BorderBrush = !eraser && c == t.Current.Color ? Brushes.DimGray : Brushes.Transparent;

            RecentBar.Children.Clear();
            foreach (var c in t.RecentColors) RecentBar.Children.Add(MakeSwatch(c));

            UndoButton.IsEnabled = _session.CanUndo;
            RedoButton.IsEnabled = _session.CanRedo;

            foreach (var r in _settingRefreshers) r();

            var tool = eraser ? "지우개" : t.CurrentInfo.Name;
            Status.Text = $"{tool} · 획 {_session.Page.Strokes.Count}개 · 마지막 필압 {_session.LastPressure:0.00}"
                          + "   |   1~6 브러시, E 지우개, Ctrl+Z/Y";
        }
        finally
        {
            _syncing = false;
        }
    }

    private void OnEraserClick(object sender, RoutedEventArgs e)
    {
        _session.Tools.SelectEraser();
        RefreshUi();
    }

    private void OnCategoryClick(CategoryInfo c, ToggleButton btn)
    {
        var t = _session.Tools;
        if (t.ActiveTool == Tool.Brush && t.ActiveCategory == c.Category && c.Brushes.Count > 1)
            ShowBrushList(c, btn);
        else
            t.SelectBrush(t.BrushFor(c.Category));
        RefreshUi(); // ToggleButton이 스스로 바꾼 체크 상태를 세션 상태로 되돌린다
    }

    /// <summary>분류 안 브러시를 실제 렌더러로 그린 견본과 함께 보여준다.</summary>
    private void ShowBrushList(CategoryInfo c, UIElement anchor)
    {
        BrushList.Children.Clear();
        foreach (var kind in c.Brushes)
        {
            var info = BrushCatalog.Get(kind);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new Image
            {
                Source = FromPng(BrushPreview.RenderPng(kind, _session.Tools.Get(kind), 360, 90)),
                Width = 160,
                Height = 40,
            });
            row.Children.Add(new TextBlock { Text = info.Name, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 6, 0), FontSize = 14 });

            var item = new Button
            {
                Content = row,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 2, 0, 2),
                Background = kind == _session.Tools.ActiveBrush ? new SolidColorBrush(Color.FromRgb(0xD6, 0xE6, 0xDF)) : Brushes.White,
                BorderBrush = Brushes.Transparent,
            };
            item.Click += (_, _) =>
            {
                _session.Tools.SelectBrush(kind);
                BrushPopup.IsOpen = false;
            };
            BrushList.Children.Add(item);
        }
        BrushPopup.PlacementTarget = anchor;
        BrushPopup.IsOpen = true;
    }

    private static UIElement IconContent(string key, bool hasList)
    {
        var grid = new Grid { Width = 34, Height = 34 };
        var img = new Image { Source = ToolIcon(key), Width = 30, Height = 30 };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        grid.Children.Add(img);
        if (hasList)
            grid.Children.Add(new TextBlock
            {
                Text = "▾",
                FontSize = 9,
                Foreground = Brushes.DimGray,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
            });
        return grid;
    }

    private static readonly Dictionary<string, BitmapImage> IconCache = new();

    private static BitmapImage ToolIcon(string key)
    {
        if (!IconCache.TryGetValue(key, out var bmp))
        {
            bmp = new BitmapImage(new Uri($"pack://application:,,,/Assets/tools/tool_{key}.png"));
            bmp.Freeze();
            IconCache[key] = bmp;
        }
        return bmp;
    }

    private static BitmapImage FromPng(byte[] png)
    {
        var bmp = new BitmapImage();
        using var ms = new MemoryStream(png);
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.StreamSource = ms;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    private void OnLineTypeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || LineTypeBox.SelectedIndex < 0) return;
        _session.Tools.SetLineType(LineTypes[LineTypeBox.SelectedIndex].Type);
    }

    private void OnWidthChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (WidthLabel is not null) WidthLabel.Text = $"{e.NewValue:0.0}mm";
        if (!_syncing) _session.Tools.SetWidth((float)e.NewValue);
    }

    private void OnUndo(object sender, RoutedEventArgs e) => _session.Undo();
    private void OnRedo(object sender, RoutedEventArgs e) => _session.Redo();
    private void OnClear(object sender, RoutedEventArgs e) => _session.ClearPage();

    private void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        RefreshUi();
        SettingsPopup.IsOpen = true;
    }

    private void OnCustomColorClick(object sender, RoutedEventArgs e)
    {
        var (h, s, v) = ColorUtil.ToHsv(_session.Tools.Current.Color);
        HueSlider.Value = h;
        SatSlider.Value = s;
        ValSlider.Value = v;
        ColorPopup.IsOpen = true;
    }

    private uint CustomColor => ColorUtil.FromHsv((float)HueSlider.Value, (float)SatSlider.Value, (float)ValSlider.Value);

    private void OnHsvChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (ColorPreview is not null) ColorPreview.Background = new SolidColorBrush(ToWpf(CustomColor));
    }

    private void OnApplyCustomColor(object sender, RoutedEventArgs e)
    {
        _session.Tools.SetColor(CustomColor);
        ColorPopup.IsOpen = false;
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        var ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        var shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        if (ctrl && e.Key == Key.Z && !shift) _session.Undo();
        else if (ctrl && (e.Key == Key.Y || (e.Key == Key.Z && shift))) _session.Redo();
        else if (!ctrl && e.Key == Key.E) _session.Tools.SelectEraser();
        else if (!ctrl && e.Key is >= Key.D1 and <= Key.D6) _session.Tools.SelectBrush((BrushKind)(e.Key - Key.D1));
        else return;
        e.Handled = true;
    }

    private static Color ToWpf(uint argb) =>
        Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    // ================= 스타일러스 =================

    private static PointerKind KindOf(StylusDevice? d) => d switch
    {
        null => PointerKind.Mouse,
        { TabletDevice.Type: TabletDeviceType.Touch } => PointerKind.Touch,
        { Inverted: true } => PointerKind.PenEraser,
        _ => PointerKind.Pen,
    };

    /// <summary>StylusPoint 기울기(0.01° 단위의 X/Y 기울기) → 라디안. 지원하지 않는 펜이면 0.</summary>
    private static float TiltOf(StylusPoint p)
    {
        var d = p.Description;
        if (!d.HasProperty(StylusPointProperties.XTiltOrientation) || !d.HasProperty(StylusPointProperties.YTiltOrientation))
            return 0f;
        var x = p.GetPropertyValue(StylusPointProperties.XTiltOrientation) / 100f;
        var y = p.GetPropertyValue(StylusPointProperties.YTiltOrientation) / 100f;
        return MathF.Min(90f, MathF.Sqrt(x * x + y * y)) * MathF.PI / 180f;
    }

    private void OnStylusDown(object sender, StylusDownEventArgs e)
    {
        var pts = e.GetStylusPoints(Canvas);
        if (pts.Count == 0) return;
        var p = pts[0];
        if (!_session.PointerDown(KindOf(e.StylusDevice), Px(p.X), Px(p.Y), e.Timestamp, p.PressureFactor, TiltOf(p)))
            return; // 터치는 처리하지 않음

        _lastInputMs = e.Timestamp;
        Canvas.CaptureStylus();
        e.Handled = true;
        RefreshUi();
    }

    private void OnStylusMove(object sender, StylusEventArgs e)
    {
        if (!_session.IsBusy) return;
        FeedPoints(e.GetStylusPoints(Canvas), e.Timestamp);
        e.Handled = true;
    }

    private void OnStylusUp(object sender, StylusEventArgs e)
    {
        if (!_session.IsBusy) return;
        FeedPoints(e.GetStylusPoints(Canvas), e.Timestamp);
        _session.PointerUp();
        Canvas.ReleaseStylusCapture();
        e.Handled = true;
    }

    /// <summary>한 이벤트에 묶여 온 점들은 시각을 고르게 나눠 속도 계산이 튀지 않게 한다.</summary>
    private void FeedPoints(StylusPointCollection pts, long timestamp)
    {
        var n = pts.Count;
        for (var i = 0; i < n; i++)
        {
            var t = _lastInputMs + (timestamp - _lastInputMs) * (i + 1) / n;
            _session.PointerMove(Px(pts[i].X), Px(pts[i].Y), t, pts[i].PressureFactor, TiltOf(pts[i]));
        }
        _lastInputMs = timestamp;
    }

    // ================= 마우스 (스타일러스·터치에서 승격된 이벤트는 제외) =================

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.StylusDevice is not null) return;
        var p = e.GetPosition(Canvas);
        if (_session.PointerDown(PointerKind.Mouse, Px(p.X), Px(p.Y), e.Timestamp, 0.5f))
            Canvas.CaptureMouse();
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (e.StylusDevice is not null || !_session.IsBusy) return;
        var p = e.GetPosition(Canvas);
        _session.PointerMove(Px(p.X), Px(p.Y), e.Timestamp, 0.5f);
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.StylusDevice is not null || !_session.IsBusy) return;
        _session.PointerUp();
        Canvas.ReleaseMouseCapture();
    }

    // ================= 렌더링 =================

    /// <summary>WPF 좌표(DIP) → SKElement 물리 픽셀.</summary>
    private float Px(double dip) => (float)dip * _dpiScale;

    private void OnPaintSurface(object? sender, SKPaintSurfaceEventArgs e)
    {
        _dpiScale = Canvas.ActualWidth > 0 ? (float)(e.Info.Width / Canvas.ActualWidth) : 1f;
        _session.Render(e.Surface.Canvas, e.Info.Width, e.Info.Height, 16f * _dpiScale);
    }
}
