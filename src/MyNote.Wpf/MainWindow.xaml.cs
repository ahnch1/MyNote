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
using MyNote.Core.Storage;
using Microsoft.Win32;
using SkiaSharp.Views.Desktop;
using System.Windows.Threading;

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

    private readonly NotebookLibrary _library;
    private readonly NotebookSession _nb;
    private Workspace _ws;
    private string? _notice;
    private DeletedNotebook? _deletedNote;
    private readonly ThumbnailCache _thumbs = new();
    private readonly DispatcherTimer _autosave = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private readonly DispatcherTimer _undoDeleteTimer = new() { Interval = TimeSpan.FromSeconds(6) };

    private EditorSession _session => _nb.Editor;
    private readonly Dictionary<BrushCategory, ToggleButton> _categoryButtons = new();
    private readonly List<(Border Swatch, uint Color)> _paletteSwatches = new();
    private readonly List<ToggleButton> _favoriteButtons = new();
    private float _dpiScale = 1f;
    private long _lastInputMs;
    private bool _syncing;

    public MainWindow()
    {
        // 노트는 문서\MyNote, 작업 폴더는 %LOCALAPPDATA%\MyNote\work
        _library = new NotebookLibrary(
            System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MyNote"),
            System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MyNote", "work"));
        var opened = _library.OpenLastOrNew("내 노트");
        _ws = opened.Workspace;
        _nb = new NotebookSession(opened.Notebook, _library.LastPageIndex);
        ToolSettingsStore.Load(_session.Tools, ToolsPath); // 지난번 도구·색·즐겨찾기·감도
        if (opened.Recovered) _notice = "지난번에 묶지 못한 내용을 복구했습니다.";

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
        Canvas.Drop += OnCanvasDrop;
        Canvas.DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };

        _session.Invalidated += () => Canvas.InvalidateVisual();
        _session.StateChanged += RefreshUi;
        _session.StateChanged += ScheduleSave;
        _nb.PagesChanged += () =>
        {
            RefreshPageBar();
            RefreshUi();
            ScheduleSave();
            _library.RememberPage(_nb.CurrentIndex);
        };

        _autosave.Tick += (_, _) => { _autosave.Stop(); SaveWork(); };
        _undoDeleteTimer.Tick += (_, _) => { _undoDeleteTimer.Stop(); UndoDeleteBar.Visibility = Visibility.Collapsed; };
        CompositionTarget.Rendering += (_, _) => { if (_session.IsAnimating) Canvas.InvalidateVisual(); };
        Closing += (_, _) => { _autosave.Stop(); PackNow(); SaveTools(); };
        Closed += (_, _) => _nb.Dispose();
        Canvas.SizeChanged += (_, _) => ApplyOrientation();

        RefreshUi();
        RefreshPageBar();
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

        for (var i = 0; i < ToolSettings.FavoriteCount; i++)
        {
            var slot = i;
            var fav = new ToggleButton { MinWidth = 34, FontSize = 14 };
            fav.Click += (_, _) => OnFavoriteClick(slot);
            fav.MouseRightButtonUp += (_, e) => { ShowFavoriteMenu(slot, fav); e.Handled = true; };
            _favoriteButtons.Add(fav);
            FavoriteBar.Children.Add(fav);
        }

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
        // 현재 브러시 종류에 맞는 조절값만 보인다
        var nib = SettingGroup("펜촉 (현재 브러시)", () => t.CurrentInfo.Mode == RenderMode.Nib);
        AddSetting("펜촉 각도(°)", BrushCatalog.MinNibAngle, BrushCatalog.MaxNibAngle, () => t.Current.NibAngleDeg, v => t.SetNibAngle((float)v), "0", nib);

        var spray = SettingGroup("스프레이 (현재 브러시, 배수)", () => t.CurrentInfo.Mode == RenderMode.Spray);
        AddSetting("밀도", SprayOptions.MinDensity, SprayOptions.MaxDensity, () => t.Current.Spray.Density, v => t.SetSpray(t.Current.Spray with { Density = (float)v }), "0.00", spray);
        AddSetting("입자 크기", SprayOptions.MinParticle, SprayOptions.MaxParticle, () => t.Current.Spray.ParticleSize, v => t.SetSpray(t.Current.Spray with { ParticleSize = (float)v }), "0.00", spray);
        AddSetting("흩어짐", SprayOptions.MinScatter, SprayOptions.MaxScatter, () => t.Current.Spray.Scatter, v => t.SetSpray(t.Current.Spray with { Scatter = (float)v }), "0.00", spray);
        AddSetting("불투명도", SprayOptions.MinOpacity, SprayOptions.MaxOpacity, () => t.Current.Spray.Opacity, v => t.SetSpray(t.Current.Spray with { Opacity = (float)v }), "0.00", spray);

        var wet = SettingGroup("번짐 (수채화 붓·붓펜)", () => t.CurrentInfo.SupportsWater);
        AddSetting("물의 양", BrushCatalog.MinWater, BrushCatalog.MaxWater, () => t.Current.Water, v => t.SetWater((float)v), "0%", wet);

        var line = SettingGroup("선 타입 무늬 (현재 브러시, 굵기 배수)", () => t.CurrentInfo.SupportsLinePattern);
        AddSetting("대시 길이", 1, 12, () => t.Current.Line.DashLength, v => t.SetLineStyle(t.Current.Line with { DashLength = (float)v }), "0.0", line);
        AddSetting("간격", 1, 10, () => t.Current.Line.Gap, v => t.SetLineStyle(t.Current.Line with { Gap = (float)v }), "0.0", line);
        AddSetting("점 크기", 0.5, 3, () => t.Current.Line.DotSize, v => t.SetLineStyle(t.Current.Line with { DotSize = (float)v }), "0.0", line);
    }

    private readonly List<Action> _settingRefreshers = new();

    /// <summary>제목이 있는 조절값 묶음. visible이 거짓이면 숨긴다.</summary>
    private StackPanel SettingGroup(string title, Func<bool> visible)
    {
        var group = new StackPanel();
        group.Children.Add(new TextBlock
        {
            Text = title,
            Margin = new Thickness(0, 10, 0, 2),
            Foreground = new SolidColorBrush(Color.FromRgb(0x77, 0x6F, 0x64)),
        });
        SettingsPanel.Children.Add(group);
        _settingRefreshers.Add(() => group.Visibility = visible() ? Visibility.Visible : Visibility.Collapsed);
        return group;
    }

    private void AddSetting(string name, double min, double max, Func<float> get, Action<double> set, string fmt, Panel? target = null)
    {
        target ??= SettingsPanel;
        var label = new TextBlock();
        var slider = new Slider { Minimum = min, Maximum = max, Focusable = false };
        slider.ValueChanged += (_, e) =>
        {
            label.Text = $"{name}: {e.NewValue.ToString(fmt)}";
            if (!_syncing) set(e.NewValue);
        };
        target.Children.Add(label);
        target.Children.Add(slider);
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
            var imageMode = t.ActiveTool == Tool.Image;
            var brushMode = t.ActiveTool == Tool.Brush;

            for (var i = 0; i < _favoriteButtons.Count; i++)
            {
                var f = t.Favorites[i];
                var b = _favoriteButtons[i];
                b.Content = f is null ? $"☆{i + 1}" : $"★{i + 1}";
                b.Foreground = f is null ? Brushes.Gray : new SolidColorBrush(ToWpf(f.Color));
                b.IsChecked = t.IsFavoriteActive(i);
                b.ToolTip = f is null
                    ? $"즐겨찾기 {i + 1}: 비어 있음 (클릭하면 지금 브러시를 넣습니다)"
                    : $"즐겨찾기 {i + 1}: {BrushCatalog.Get(f.Brush).Name} {f.WidthMm:0.0}mm (오른쪽 클릭: 바꾸기·비우기)";
            }

            foreach (var (cat, btn) in _categoryButtons)
            {
                btn.IsChecked = brushMode && cat == t.ActiveCategory;
                var info = BrushCatalog.GetCategory(cat);
                if (info.Brushes.Count > 1) btn.ToolTip = $"{info.Name}: {BrushCatalog.Get(t.BrushFor(cat)).Name} (다시 누르면 목록)";
            }
            EraserButton.IsChecked = eraser;
            ImageModeButton.IsChecked = imageMode;
            DeleteImageButton.IsEnabled = _session.SelectedImage is not null;
            WidthSlider.IsEnabled = !imageMode;

            LineTypeBox.IsEnabled = brushMode && t.CurrentInfo.SupportsLinePattern; // 스프레이는 무늬 없음 (기획서 3.3)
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

            var water = brushMode && t.CurrentInfo.SupportsWater;
            WaterBar.Visibility = water ? Visibility.Visible : Visibility.Collapsed;
            if (water) WaterSlider.Value = t.Current.Water;
            WaterLabel.Text = $"{WaterSlider.Value:0%}";

            foreach (var (sw, c) in _paletteSwatches)
                sw.BorderBrush = brushMode && c == t.Current.Color ? Brushes.DimGray : Brushes.Transparent;

            RecentBar.Children.Clear();
            foreach (var c in t.RecentColors) RecentBar.Children.Add(MakeSwatch(c));

            UndoButton.IsEnabled = _session.CanUndo;
            RedoButton.IsEnabled = _session.CanRedo;

            foreach (var r in _settingRefreshers) r();

            var tool = eraser ? "지우개" : imageMode ? "이미지 편집" : t.CurrentInfo.Name;
            Status.Text = (_notice is null ? "" : _notice + "   |   ")
                          + $"{tool} · 획 {_session.Page.Strokes.Count}개 · 마지막 필압 {_session.LastPressure:0.00}"
                          + "   |   1~6 분류, E 지우개, Ctrl+L 페이지 목록, Ctrl+Z/Y, PageUp/PageDown 넘김";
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

    // ---------- 즐겨찾기 (기획서 3.1) ----------

    private void OnFavoriteClick(int slot)
    {
        var t = _session.Tools;
        if (t.Favorites[slot] is not null) t.ApplyFavorite(slot);
        else if (t.SaveFavorite(slot)) _notice = $"즐겨찾기 {slot + 1}에 {t.CurrentInfo.Name}을(를) 넣었습니다.";
        else _notice = "브러시를 고른 뒤 눌러 즐겨찾기에 넣으세요.";
        RefreshUi(); // 토글 상태를 되돌린다
    }

    private void ShowFavoriteMenu(int slot, FrameworkElement anchor)
    {
        var t = _session.Tools;
        var menu = new ContextMenu { PlacementTarget = anchor };
        var save = new MenuItem { Header = "지금 도구로 바꾸기", IsEnabled = t.ActiveTool == Tool.Brush };
        save.Click += (_, _) => t.SaveFavorite(slot);
        var clear = new MenuItem { Header = "비우기", IsEnabled = t.Favorites[slot] is not null };
        clear.Click += (_, _) => t.ClearFavorite(slot);
        menu.Items.Add(save);
        menu.Items.Add(clear);
        menu.IsOpen = true;
    }

    private void OnWaterChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (WaterLabel is not null) WaterLabel.Text = $"{e.NewValue:0%}";
        if (!_syncing) _session.Tools.SetWater((float)e.NewValue);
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
        if (Keyboard.FocusedElement is TextBox) return; // 날짜 입력 중
        var ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        var shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        if (ctrl && e.Key == Key.Z && !shift) _session.Undo();
        else if (ctrl && (e.Key == Key.Y || (e.Key == Key.Z && shift))) _session.Redo();
        else if (!ctrl && e.Key == Key.E) _session.Tools.SelectEraser();
        else if (!ctrl && e.Key == Key.I) _session.Tools.SelectImageMode();
        else if (ctrl && e.Key == Key.V) PasteImage();
        else if (ctrl && e.Key == Key.L) OnPageList(this, e);
        else if (ctrl && e.Key == Key.D) ToggleSpread();
        else if (e.Key is Key.Delete or Key.Back && _session.SelectedImage is not null) _session.DeleteSelectedImage();
        else if (!ctrl && e.Key is >= Key.D1 and <= Key.D6) // 분류: 펜, 연필, 붓, 펜촉, 스프레이, 형광펜
            _session.Tools.SelectBrush(_session.Tools.BrushFor(BrushCatalog.Categories[e.Key - Key.D1].Category));
        else if (e.Key is Key.PageDown or Key.Right) OnNextPage(this, e);
        else if (e.Key is Key.PageUp or Key.Left) OnPrevPage(this, e);
        else return;
        e.Handled = true;
    }

    // ================= 이미지 =================

    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".webp"];

    private void OnImageModeClick(object sender, RoutedEventArgs e)
    {
        _session.Tools.SelectImageMode();
        RefreshUi(); // 이미 이미지 모드일 때 눌러도 체크 상태를 되돌린다
    }

    private void OnDeleteImage(object sender, RoutedEventArgs e) => _session.DeleteSelectedImage();

    private void OnInsertImage(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "이미지 (*.png;*.jpg;*.jpeg;*.webp)|*.png;*.jpg;*.jpeg;*.webp" };
        if (dlg.ShowDialog(this) == true) InsertImageFile(dlg.FileName);
    }

    private void OnCanvasDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
        foreach (var f in files.Where(f => ImageExtensions.Contains(Path.GetExtension(f).ToLowerInvariant())))
            InsertImageFile(f);
    }

    private void InsertImageFile(string path)
    {
        try { InsertImageBytes(File.ReadAllBytes(path)); }
        catch (Exception ex) { ShowError("이미지를 넣을 수 없습니다.", ex); }
    }

    /// <summary>클립보드의 그림(캡처 도구 등) 또는 이미지 파일을 붙여 넣는다.</summary>
    private void PasteImage()
    {
        try
        {
            if (Clipboard.ContainsFileDropList())
            {
                foreach (var f in Clipboard.GetFileDropList().Cast<string>().Where(f => ImageExtensions.Contains(Path.GetExtension(f).ToLowerInvariant())))
                    InsertImageFile(f);
            }
            else if (Clipboard.GetImage() is { } bmp)
            {
                var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                using var ms = new MemoryStream();
                enc.Save(ms);
                InsertImageBytes(ms.ToArray());
            }
        }
        catch (Exception ex) { ShowError("붙여 넣을 수 없습니다.", ex); }
    }

    private void InsertImageBytes(byte[] data)
    {
        if (_session.IsBusy) return;
        _session.InsertImage(data);
    }

    // ================= 페이지 =================

    private void RefreshPageBar()
    {
        Title = $"{_nb.Notebook.Title} — MyNote (WPF 테스트)";
        var (first, last) = _nb.VisiblePages;
        PageLabel.Content = first == last ? $"{first + 1} / {_nb.PageCount}" : $"{first + 1}–{last + 1} / {_nb.PageCount}";
        SpreadButton.IsChecked = _nb.SpreadMode;
        PrevButton.IsEnabled = !_nb.IsFirstPage;
        DeletePageButton.IsEnabled = _nb.CanDeletePage;
        if (!_nb.CanUndoDelete) UndoDeleteBar.Visibility = Visibility.Collapsed;

        _syncing = true;
        PageDate.SelectedDate = _nb.CurrentPage.Date.ToDateTime(TimeOnly.MinValue);
        _syncing = false;
    }

    private void OnPrevPage(object sender, RoutedEventArgs e) => _nb.Prev();

    // ---------- 2페이지 펼침 (기획서 3.5, 8장 10단계) ----------

    /// <summary>캔버스가 가로로 넓으면(태블릿 가로 화면과 같게) 펼침 버튼을 보이고 기억한 설정을 쓴다.</summary>
    private bool IsLandscape => Canvas.ActualWidth > Canvas.ActualHeight;

    private void ApplyOrientation()
    {
        SpreadButton.Visibility = IsLandscape ? Visibility.Visible : Visibility.Collapsed;
        if (!_session.IsBusy) _nb.SetSpreadMode(IsLandscape && _library.SpreadView);
        RefreshPageBar();
    }

    private void OnSpreadClick(object sender, RoutedEventArgs e) => ToggleSpread();

    private void ToggleSpread()
    {
        if (IsLandscape && !_session.IsBusy)
        {
            _library.SpreadView = !_nb.SpreadMode;
            _nb.SetSpreadMode(_library.SpreadView);
        }
        RefreshPageBar();
    }

    /// <summary>마지막 페이지에서 한 번 더 넘기면 페이지 추가를 제안한다 (기획서 3.5).</summary>
    private void OnNextPage(object sender, RoutedEventArgs e)
    {
        if (!_nb.IsLastPage)
        {
            _nb.Next();
            return;
        }
        if (MessageBox.Show(this, "마지막 페이지입니다. 새 페이지를 추가할까요?", "페이지 추가",
                MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            _nb.AddPageAfterCurrent();
    }

    private void OnAddPage(object sender, RoutedEventArgs e) => _nb.AddPageAfterCurrent();

    private void OnDeletePage(object sender, RoutedEventArgs e)
    {
        if (!_nb.CanDeletePage) return;
        if (MessageBox.Show(this, $"{_nb.CurrentIndex + 1}쪽을 삭제할까요?\n삭제한 직후에는 되돌릴 수 있습니다.", "페이지 삭제",
                MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK)
            return;
        if (_nb.DeleteCurrentPage()) ShowUndoDeleteBar();
    }

    private void ShowUndoDeleteBar()
    {
        UndoDeleteBar.Visibility = Visibility.Visible;
        _undoDeleteTimer.Stop();
        _undoDeleteTimer.Start();
    }

    /// <summary>페이지 목록 (기획서 4장 화면 3): 미리보기 격자에서 이동·순서 바꾸기·삭제.</summary>
    private void OnPageList(object sender, RoutedEventArgs e)
    {
        if (_session.IsBusy) return;
        var dlg = new PageListWindow(this, _nb, _thumbs, _dpiScale);
        dlg.ShowDialog();
        if (dlg.DeletedPage && _nb.CanUndoDelete) ShowUndoDeleteBar();
    }

    private void OnUndoDelete(object sender, RoutedEventArgs e)
    {
        _nb.UndoDelete();
        UndoDeleteBar.Visibility = Visibility.Collapsed;
    }

    private void OnPageDateChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncing || PageDate.SelectedDate is not { } d) return;
        _nb.SetPageDate(DateOnly.FromDateTime(d));
    }

    // ================= 노트 파일 =================

    private const string FileFilter = "MyNote 노트 (*.mnt)|*.mnt";

    /// <summary>열기에서는 이전 확장자(.dnote)도 고를 수 있다 (8장 7단계).</summary>
    private const string OpenFilter = "MyNote 노트 (*.mnt;*.dnote)|*.mnt;*.dnote";

    /// <summary>바뀐 페이지를 작업 폴더에 저장 (획을 끝내고 잠시 뒤).</summary>
    private void ScheduleSave()
    {
        _autosave.Stop();
        _autosave.Start();
    }

    private void SaveWork()
    {
        try { _ws.Flush(_nb.Notebook); }
        catch (Exception ex) { ShowError("자동 저장에 실패했습니다.", ex); }
        SaveTools();
    }

    private string ToolsPath => System.IO.Path.Combine(_library.WorkRoot, ToolSettingsStore.FileName);

    private void SaveTools()
    {
        try { ToolSettingsStore.Save(_session.Tools, ToolsPath); }
        catch (Exception) { /* 다음 저장 때 다시 */ }
    }

    /// <summary>.mnt로 묶기 (노트를 닫거나 바꿀 때).</summary>
    private bool PackNow()
    {
        try
        {
            _ws.Pack(_nb.Notebook);
            return true;
        }
        catch (Exception ex)
        {
            ShowError("노트 파일을 저장하지 못했습니다. 작업 내용은 다음 실행 때 복구됩니다.", ex);
            return false;
        }
    }

    private void SwitchNotebook(Func<OpenResult> open, Action<Notebook>? afterOpen = null)
    {
        if (_session.IsBusy) return;
        _autosave.Stop();
        PackNow();
        try
        {
            var r = open();
            _ws = r.Workspace;
            afterOpen?.Invoke(r.Notebook);
            _notice = r.Recovered ? "지난번에 묶지 못한 내용을 복구했습니다." : null;
            _nb.Open(r.Notebook);
        }
        catch (Exception ex)
        {
            ShowError("노트를 열 수 없습니다.", ex);
        }
    }

    // ================= 꾸미기 (기획서 4단계) =================

    private void OnShelf(object sender, RoutedEventArgs e)
    {
        if (!PackNow()) return; // 책장의 쪽수·커버가 최신이 되도록
        var shelf = new ShelfWindow(this, _library.List, () => _ws.SourcePath, DeleteNotebook, UndoDeleteNotebook);
        if (!shelf.ShowDialog()) return;
        if (shelf.CreateNew) OnNewNotebook(sender, e);
        else if (shelf.SelectedPath is { } path && !string.Equals(System.IO.Path.GetFullPath(path), _ws.SourcePath, StringComparison.OrdinalIgnoreCase))
            SwitchNotebook(() => _library.Open(path));
    }

    /// <summary>
    /// 노트 삭제 (기획서 3.5 노트북 관리). 확인 후 휴지통으로 옮긴다. 지금 연 노트면 다른 노트(없으면 새 노트)를 먼저 연다.
    /// </summary>
    /// <returns>지운 노트 제목, 지우지 않았으면 null</returns>
    private string? DeleteNotebook(NotebookEntry entry)
    {
        if (MessageBox.Show(this, $"'{entry.Title}' 노트({entry.PageCount}쪽)를 삭제할까요?\n휴지통에 30일 동안 보관되며, 바로 되돌릴 수 있습니다.",
                "노트 삭제", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK)
            return null;

        var full = System.IO.Path.GetFullPath(entry.Path);
        if (string.Equals(full, _ws.SourcePath, StringComparison.OrdinalIgnoreCase))
        {
            if (_session.IsBusy) return null;
            var next = _library.List().FirstOrDefault(x => !string.Equals(System.IO.Path.GetFullPath(x.Path), full, StringComparison.OrdinalIgnoreCase));
            SwitchNotebook(() => next is null ? _library.CreateNew("내 노트") : _library.Open(next.Path));
            if (string.Equals(full, _ws.SourcePath, StringComparison.OrdinalIgnoreCase)) return null; // 다른 노트를 열지 못함
        }

        try
        {
            _deletedNote = _library.Delete(full);
            return _deletedNote.Title;
        }
        catch (Exception ex)
        {
            ShowError("노트를 삭제하지 못했습니다.", ex);
            return null;
        }
    }

    private bool UndoDeleteNotebook()
    {
        if (_deletedNote is not { } d) return false;
        try
        {
            _library.Restore(d);
            _deletedNote = null;
            return true;
        }
        catch (Exception ex)
        {
            ShowError("노트를 되돌리지 못했습니다.", ex);
            return false;
        }
    }

    // ================= 내보내기·백업 (기획서 8장 6단계) =================

    private void OnExportMenu(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = ExportButton, Placement = PlacementMode.Top };
        void Add(string header, Action action)
        {
            var item = new MenuItem { Header = header };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        Add("PDF로 내보내기 (모든 페이지)…", ExportPdf);
        Add("PNG로 내보내기 (이 페이지)…", ExportPng);
        Add("PNG로 내보내기 (모든 페이지)…", ExportAllPng);
        menu.Items.Add(new Separator());
        Add("백업 만들기 (모든 노트)…", CreateBackup);
        Add("백업에서 가져오기…", RestoreBackup);
        menu.IsOpen = true;
    }

    /// <summary>속지(언더레이 + 재질) 포함 여부를 묻는다 (기획서 3.7). 기본값은 지난번 선택. 취소하면 null.</summary>
    private bool? AskIncludePaper(string title, string blankNote)
    {
        var r = MessageBox.Show(this,
            $"속지(언더레이 + 재질)를 포함할까요?\n\n예: 속지 + 재질 + 이미지 + 필기\n아니요: 이미지 + 필기만 ({blankNote})",
            title, MessageBoxButton.YesNoCancel, MessageBoxImage.Question,
            _library.ExportIncludePaper ? MessageBoxResult.Yes : MessageBoxResult.No);
        if (r == MessageBoxResult.Cancel) return null;
        _library.ExportIncludePaper = r == MessageBoxResult.Yes;
        return _library.ExportIncludePaper;
    }

    private void ExportPdf()
    {
        if (_session.IsBusy || AskIncludePaper("PDF로 내보내기", "흰 배경") is not { } paper) return;
        var dlg = new SaveFileDialog { Title = "PDF로 내보내기", Filter = "PDF (*.pdf)|*.pdf", FileName = PageExporter.SafeFileName(_nb.Notebook.Title) };
        if (dlg.ShowDialog(this) != true) return;
        RunExport(() =>
        {
            WriteFile(dlg.FileName, s => PageExporter.WritePdf(_nb.Notebook.Pages, s, _nb.Notebook.Title, paper));
            return $"PDF로 내보냈습니다 ({_nb.PageCount}쪽): {dlg.FileName}";
        });
    }

    private void ExportPng()
    {
        if (_session.IsBusy || AskIncludePaper("PNG로 내보내기", "투명 배경") is not { } paper) return;
        var dlg = new SaveFileDialog
        {
            Title = "PNG로 내보내기", Filter = "PNG (*.png)|*.png",
            FileName = PageExporter.PngFileName(_nb.Notebook.Title, _nb.CurrentIndex + 1, _nb.PageCount),
        };
        if (dlg.ShowDialog(this) != true) return;
        RunExport(() =>
        {
            File.WriteAllBytes(dlg.FileName, PageExporter.RenderPng(_nb.CurrentPage, includePaper: paper));
            return $"PNG로 내보냈습니다 ({PageExporter.DefaultPngDpi} dpi): {dlg.FileName}";
        });
    }

    private void ExportAllPng()
    {
        if (_session.IsBusy || AskIncludePaper("PNG로 내보내기", "투명 배경") is not { } paper) return;
        var dlg = new OpenFolderDialog { Title = "PNG를 저장할 폴더" };
        if (dlg.ShowDialog(this) != true) return;
        var pages = _nb.Notebook.Pages;
        var names = pages.Select((_, i) => System.IO.Path.Combine(dlg.FolderName, PageExporter.PngFileName(_nb.Notebook.Title, i + 1, pages.Count))).ToList();
        var existing = names.Count(File.Exists);
        if (existing > 0 && MessageBox.Show(this, $"같은 이름의 파일 {existing}개를 덮어쓸까요?", "PNG로 내보내기",
                MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
            return;
        RunExport(() =>
        {
            for (var i = 0; i < pages.Count; i++) File.WriteAllBytes(names[i], PageExporter.RenderPng(pages[i], includePaper: paper));
            return $"PNG {pages.Count}장을 내보냈습니다: {dlg.FolderName}";
        });
    }

    private void CreateBackup()
    {
        if (!PackNow()) return; // 지금 노트도 최신 상태로 담는다
        var dlg = new SaveFileDialog { Title = "백업 만들기", Filter = "백업 (*.zip)|*.zip", FileName = _library.BackupFileName(DateTime.Now) };
        if (dlg.ShowDialog(this) != true) return;
        RunExport(() =>
        {
            var count = 0;
            WriteFile(dlg.FileName, s => count = _library.CreateBackup(s));
            return $"노트 {count}권을 백업했습니다: {dlg.FileName}";
        });
    }

    private void RestoreBackup()
    {
        var dlg = new OpenFileDialog { Title = "백업에서 가져오기", Filter = "백업 (*.zip)|*.zip" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            using var fs = File.OpenRead(dlg.FileName);
            var (restored, skipped) = _library.RestoreBackup(fs);
            MessageBox.Show(this, $"노트 {restored}권을 가져왔습니다." + (skipped > 0 ? $"\n읽을 수 없는 노트 {skipped}개는 건너뛰었습니다." : "")
                + "\n이미 있던 노트는 그대로 두고, 같은 이름은 번호를 붙였습니다. 책장에서 열 수 있습니다.", "백업에서 가져오기");
        }
        catch (Exception ex)
        {
            ShowError("백업 파일을 읽을 수 없습니다.", ex);
        }
    }

    private void RunExport(Func<string> work)
    {
        var old = Cursor;
        Cursor = Cursors.Wait;
        try
        {
            _notice = work();
            RefreshUi();
        }
        catch (Exception ex)
        {
            ShowError("내보내지 못했습니다.", ex);
        }
        finally
        {
            Cursor = old;
        }
    }

    /// <summary>임시 파일에 다 쓴 뒤 바꿔 넣어, 실패해도 반쯤 쓴 파일이 남지 않게 한다.</summary>
    private static void WriteFile(string path, Action<Stream> write)
    {
        var tmp = path + ".tmp";
        try
        {
            using (var fs = File.Create(tmp)) write(fs);
            File.Move(tmp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    private void OnCover(object sender, RoutedEventArgs e)
    {
        var nb = _nb.Notebook;
        var dlg = new CoverWindow(this, nb.Cover, nb.Title, nb.CreatedAt.Year);
        if (!dlg.ShowDialog()) return;
        _nb.SetCover(dlg.Result);
        _nb.Rename(dlg.TitleText);
    }

    private void OnUnderlay(object sender, RoutedEventArgs e)
    {
        if (_session.IsBusy) return;
        var dlg = new UnderlayWindow(this, _nb.CurrentPage.Underlay, _nb.CurrentPage.Date);
        if (dlg.ShowDialog()) _nb.ApplyUnderlay(dlg.Result, dlg.AllPages, dlg.AsDefault);
    }

    private void OnNewNotebook(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "새 노트",
            Filter = FileFilter,
            InitialDirectory = _library.NotebooksDir,
            FileName = System.IO.Path.GetFileNameWithoutExtension(_library.UniquePath("새 노트")),
            OverwritePrompt = false, // 이미 있는 파일을 고르면 덮어쓰지 않고 그 노트를 연다
        };
        if (dlg.ShowDialog(this) == true) SwitchNotebook(() => _library.Open(dlg.FileName));
    }

    private void OnOpenNotebook(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "노트 열기", Filter = OpenFilter, InitialDirectory = _library.NotebooksDir };
        if (dlg.ShowDialog(this) == true) SwitchNotebook(() => _library.Open(dlg.FileName));
    }

    private void OnSaveAs(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "다른 이름으로 저장",
            Filter = FileFilter,
            InitialDirectory = System.IO.Path.GetDirectoryName(_ws.SourcePath),
            FileName = System.IO.Path.GetFileNameWithoutExtension(_ws.SourcePath) + " 사본",
        };
        if (dlg.ShowDialog(this) != true) return;
        var dest = System.IO.Path.GetFullPath(dlg.FileName);
        if (string.Equals(dest, _ws.SourcePath, StringComparison.OrdinalIgnoreCase)) return;
        if (!PackNow()) return;

        var source = _ws.SourcePath;
        SwitchNotebook(() =>
        {
            System.IO.File.Copy(source, dest, overwrite: true);
            return _library.Open(dest);
        }, nb => nb.Title = System.IO.Path.GetFileNameWithoutExtension(dest));
        ScheduleSave();
    }

    private void ShowError(string message, Exception ex) =>
        MessageBox.Show(this, $"{message}\n\n{ex.Message}", "MyNote", MessageBoxButton.OK, MessageBoxImage.Error);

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
