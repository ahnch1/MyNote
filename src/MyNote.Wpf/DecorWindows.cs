using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MyNote.Core.Model;
using MyNote.Core.Rendering;
using MyNote.Core.Storage;

namespace MyNote.Wpf;

/// <summary>꾸미기 창들(책장·표지·속지)이 같이 쓰는 도우미.</summary>
internal static class Ui
{
    public static readonly Brush Accent = Frozen(Color.FromRgb(0x38, 0x61, 0x56));
    public static readonly Brush Muted = Frozen(Color.FromRgb(0x77, 0x6F, 0x64));
    public static readonly Brush Back = Frozen(Color.FromRgb(0xF3, 0xF1, 0xEC));

    public static Brush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    public static Color ToWpf(uint argb) => Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    public static BitmapImage Png(byte[] png)
    {
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.StreamSource = new MemoryStream(png);
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    public static TextBlock Title(string text) => new()
    {
        Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 4), Foreground = Muted,
    };

    /// <summary>둥근 색 견본 줄. selected는 현재 색, onPick은 고를 때.</summary>
    public static WrapPanel Swatches(IEnumerable<uint> colors, uint selected, Action<uint> onPick)
    {
        var panel = new WrapPanel();
        foreach (var c in colors)
        {
            var color = c;
            var dot = new Border
            {
                Width = 26, Height = 26, Margin = new Thickness(3), CornerRadius = new CornerRadius(13),
                Background = Frozen(ToWpf(c)), Cursor = System.Windows.Input.Cursors.Hand,
                BorderThickness = new Thickness(c == selected ? 3 : 1),
                BorderBrush = c == selected ? Accent : Frozen(Color.FromRgb(0xCC, 0xC6, 0xBC)),
            };
            dot.MouseLeftButtonUp += (_, _) => onPick(color);
            panel.Children.Add(dot);
        }
        return panel;
    }

    /// <summary>그림과 이름이 있는 고르기 단추.</summary>
    public static ToggleButton Choice(ImageSource? image, string name, bool selected, double imageWidth, Action onClick)
    {
        var stack = new StackPanel();
        if (image is not null) stack.Children.Add(new Image { Source = image, Width = imageWidth, Margin = new Thickness(0, 0, 0, 4) });
        stack.Children.Add(new TextBlock { Text = name, HorizontalAlignment = HorizontalAlignment.Center });
        var b = new ToggleButton { Content = stack, IsChecked = selected, Margin = new Thickness(3), Padding = new Thickness(6), Focusable = false };
        b.Click += (_, _) => onClick();
        return b;
    }

    public static StackPanel Buttons(Window w, string okText, Action onOk)
    {
        var ok = new Button { Content = okText, IsDefault = true, MinWidth = 90, Margin = new Thickness(4), Padding = new Thickness(10, 4, 10, 4) };
        ok.Click += (_, _) => { onOk(); w.DialogResult = true; };
        var cancel = new Button { Content = "취소", IsCancel = true, MinWidth = 90, Margin = new Thickness(4), Padding = new Thickness(10, 4, 10, 4) };
        return new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0), Children = { ok, cancel } };
    }

    public static Window NewWindow(Window owner, string title) => new()
    {
        Title = title, Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner,
        SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize, Background = Back,
        ShowInTaskbar = false,
    };
}

/// <summary>속지 고르기 (기획서 6.2): 5종, 종류별 조절값, 종이색, 적용 범위.</summary>
internal sealed class UnderlayWindow
{
    private readonly Window _w;
    private readonly DateOnly _date;
    private readonly Image _preview = new() { Width = 300 };
    private readonly StackPanel _right = new() { Width = 560 };
    private Underlay _u;

    public Underlay Result => _u;
    public bool AllPages { get; private set; }
    public bool AsDefault { get; private set; }

    public UnderlayWindow(Window owner, Underlay current, DateOnly date)
    {
        _u = current;
        _date = date;
        _w = Ui.NewWindow(owner, "속지");
        var root = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(16) };
        root.Children.Add(new Border { Child = _preview, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 18, 0) });
        root.Children.Add(_right);
        _w.Content = root;
        Rebuild();
    }

    public bool ShowDialog() => _w.ShowDialog() == true;

    private void Set(Underlay u)
    {
        _u = u.Clamped();
        Rebuild();
    }

    private void Rebuild()
    {
        _preview.Source = Ui.Png(UnderlayRenderer.RenderPng(_u, _date, 600));
        _right.Children.Clear();

        _right.Children.Add(Ui.Title("종류"));
        var types = new WrapPanel();
        foreach (var (type, name) in Underlay.Types)
        {
            var t = type;
            var thumb = Ui.Png(UnderlayRenderer.RenderPng(_u.Type == t ? _u : _u.WithType(t), _date, 110));
            types.Children.Add(Ui.Choice(thumb, name, _u.Type == t, 55, () => Set(_u.Type == t ? _u : _u.WithType(t))));
        }
        _right.Children.Add(types);

        if (Underlay.GapRange(_u.Type) is { } gap)
            AddSlider(gap.Name, gap.Min, gap.Max, _u.LineGapMm, "0.0 mm", v => _u with { LineGapMm = v });
        if (_u.Type == UnderlayType.PictureDiary)
        {
            AddSlider("그림 영역", Underlay.MinPictureRatio, Underlay.MaxPictureRatio, _u.PictureRatio, "P0", v => _u with { PictureRatio = v });
            AddSlider("글 칸 크기", Underlay.MinCellMm, Underlay.MaxCellMm, _u.CellMm, "0.0 mm", v => _u with { CellMm = v });
        }
        if (_u.Type == UnderlayType.Manuscript)
        {
            _right.Children.Add(Ui.Title("선 색"));
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var (name, color) in Underlay.ManuscriptColors)
            {
                var c = color;
                var rb = new RadioButton { Content = name, IsChecked = _u.LineColor == c, Margin = new Thickness(0, 0, 16, 0), Foreground = Ui.Frozen(Ui.ToWpf(c)), FontWeight = FontWeights.SemiBold };
                rb.Checked += (_, _) => Set(_u with { LineColor = c });
                row.Children.Add(rb);
            }
            _right.Children.Add(row);
        }
        else if (Underlay.HasLineColor(_u.Type))
        {
            _right.Children.Add(Ui.Title("선 색"));
            _right.Children.Add(Ui.Swatches(Underlay.LineColors.Select(x => x.Color), _u.LineColor, c => Set(_u with { LineColor = c })));
        }

        _right.Children.Add(Ui.Title("종이색"));
        _right.Children.Add(Ui.Swatches(Underlay.PaperColors.Select(x => x.Color), _u.PaperColor, c => Set(_u with { PaperColor = c })));

        _right.Children.Add(Ui.Title("적용"));
        var page = new RadioButton { Content = "이 페이지", IsChecked = !AllPages, Margin = new Thickness(0, 0, 16, 0) };
        var all = new RadioButton { Content = "모든 페이지", IsChecked = AllPages };
        page.Checked += (_, _) => AllPages = false;
        all.Checked += (_, _) => AllPages = true;
        _right.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { page, all } });
        var def = new CheckBox { Content = "새로 추가하는 페이지에도 사용", IsChecked = AsDefault, Margin = new Thickness(0, 6, 0, 0) };
        def.Checked += (_, _) => AsDefault = true;
        def.Unchecked += (_, _) => AsDefault = false;
        _right.Children.Add(def);
        _right.Children.Add(new TextBlock { Text = "속지를 바꿔도 필기와 이미지는 그대로 남습니다. 실행 취소할 수 있습니다.", Foreground = Ui.Muted, Margin = new Thickness(0, 8, 0, 0) });

        _right.Children.Add(Ui.Buttons(_w, "적용", () => { }));
    }

    private void AddSlider(string title, float min, float max, float value, string format, Func<float, Underlay> make)
    {
        _right.Children.Add(Ui.Title(title));
        var label = new TextBlock { Width = 60, VerticalAlignment = VerticalAlignment.Center, Text = value.ToString(format) };
        var slider = new Slider { Minimum = min, Maximum = max, Value = value, Width = 300, VerticalAlignment = VerticalAlignment.Center };
        slider.ValueChanged += (_, e) => label.Text = ((float)e.NewValue).ToString(format);
        // 끌기를 마치면 다시 그린다 (끄는 동안 다시 만들면 슬라이더를 놓친다)
        slider.PreviewMouseLeftButtonUp += (_, _) => Set(make((float)slider.Value));
        slider.LostKeyboardFocus += (_, _) => { if (MathF.Abs((float)slider.Value - value) > 1e-4f) Set(make((float)slider.Value)); };
        _right.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { slider, label } });
    }
}

/// <summary>표지 꾸미기 (기획서 6.1): 제목, 스타일·색, 사진, 라벨 위치·색, 연도.</summary>
internal sealed class CoverWindow
{
    private readonly Window _w;
    private readonly int _createdYear;
    private readonly Image _preview = new() { Width = 260 };
    private readonly StackPanel _right = new() { Width = 520 };
    private readonly TextBox _title;
    private Cover _c;

    public Cover Result => _c;
    public string TitleText => _title.Text;

    public CoverWindow(Window owner, Cover current, string title, int createdYear)
    {
        _c = current;
        _createdYear = createdYear;
        _w = Ui.NewWindow(owner, "표지 꾸미기");
        _title = new TextBox { Text = title, Width = 320, FontSize = 15, Padding = new Thickness(4, 2, 4, 2), HorizontalAlignment = HorizontalAlignment.Left };
        _title.TextChanged += (_, _) => RefreshPreview();
        var root = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(16) };
        root.Children.Add(new Border { Child = _preview, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 18, 0) });
        root.Children.Add(_right);
        _w.Content = root;
        Rebuild();
    }

    public bool ShowDialog() => _w.ShowDialog() == true;

    private int Year => _c.Year ?? _createdYear;

    private void Set(Cover c)
    {
        _c = c;
        Rebuild();
    }

    private void RefreshPreview() => _preview.Source = Ui.Png(CoverRenderer.RenderPng(_c, _title.Text, Year, 520));

    private void Rebuild()
    {
        RefreshPreview();
        _right.Children.Clear();

        _right.Children.Add(Ui.Title("제목"));
        _right.Children.Add(_title);

        _right.Children.Add(Ui.Title("스타일"));
        var styles = new WrapPanel();
        foreach (var (style, name) in Cover.Styles)
        {
            var s = style;
            if (s == CoverStyle.Image && _c.Image is null)
            {
                var pick = new Button { Content = "사진\n고르기…", Margin = new Thickness(3), Padding = new Thickness(8), Focusable = false, Width = 62 };
                pick.Click += (_, _) => PickImage();
                styles.Children.Add(pick);
                continue;
            }
            var thumb = Ui.Png(CoverRenderer.RenderPng(_c with { Style = s }, "", Year, 96));
            styles.Children.Add(Ui.Choice(thumb, name, _c.Style == s, 48, () => Set(_c with { Style = s })));
        }
        _right.Children.Add(styles);

        if (_c.Style == CoverStyle.Image)
        {
            var change = new Button { Content = "다른 사진 고르기…", HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 4, 0, 0) };
            change.Click += (_, _) => PickImage();
            _right.Children.Add(change);
        }
        else
        {
            _right.Children.Add(Ui.Title("바탕색"));
            _right.Children.Add(Ui.Swatches(Cover.Colors, _c.Color, c => Set(_c with { Color = c })));
            if (_c.Style is CoverStyle.Stripe or CoverStyle.Dot or CoverStyle.Check)
            {
                _right.Children.Add(Ui.Title("무늬색"));
                _right.Children.Add(Ui.Swatches(Cover.Colors, _c.PatternColor, c => Set(_c with { PatternColor = c })));
            }
        }

        _right.Children.Add(Ui.Title("라벨 위치"));
        var pos = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (p, name) in new[] { (LabelPosition.Top, "위"), (LabelPosition.Center, "가운데"), (LabelPosition.Bottom, "아래") })
        {
            var lp = p;
            var rb = new RadioButton { Content = name, IsChecked = _c.Label == lp, Margin = new Thickness(0, 0, 16, 0) };
            rb.Checked += (_, _) => Set(_c with { Label = lp });
            pos.Children.Add(rb);
        }
        _right.Children.Add(pos);

        _right.Children.Add(Ui.Title("글자색"));
        _right.Children.Add(Ui.Swatches(Cover.LabelColors, _c.LabelColor, c => Set(_c with { LabelColor = c })));

        _right.Children.Add(Ui.Title("연도"));
        var show = new CheckBox { Content = "표시", IsChecked = _c.ShowYear, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        show.Checked += (_, _) => Set(_c with { ShowYear = true });
        show.Unchecked += (_, _) => Set(_c with { ShowYear = false });
        var year = new TextBox { Text = Year.ToString(), Width = 70, IsEnabled = _c.ShowYear, VerticalAlignment = VerticalAlignment.Center };
        year.LostKeyboardFocus += (_, _) =>
        {
            if (int.TryParse(year.Text, out var y) && y is > 0 and < 10000 && y != Year) Set(_c with { Year = y == _createdYear ? null : y });
        };
        _right.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { show, year } });

        _right.Children.Add(Ui.Buttons(_w, "적용", () => { }));
    }

    private void PickImage()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "이미지 (*.png;*.jpg;*.jpeg;*.webp)|*.png;*.jpg;*.jpeg;*.webp" };
        if (dlg.ShowDialog(_w) != true) return;
        try
        {
            var asset = CoverRenderer.ImportImage(File.ReadAllBytes(dlg.FileName));
            Set(_c with { Style = CoverStyle.Image, Image = asset, LabelColor = 0xFFFFFFFF });
        }
        catch (Exception ex)
        {
            MessageBox.Show(_w, $"이미지를 쓸 수 없습니다.\n\n{ex.Message}", "MyNote", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}

/// <summary>책장 (기획서 4장 화면 1): 노트북 커버를 나열. 누르면 연다.</summary>
internal sealed class ShelfWindow
{
    private readonly Window _w;

    public string? SelectedPath { get; private set; }
    public bool CreateNew { get; private set; }

    public ShelfWindow(Window owner, IReadOnlyList<NotebookEntry> entries, string currentPath)
    {
        _w = Ui.NewWindow(owner, "책장");
        _w.SizeToContent = SizeToContent.Manual;
        _w.ResizeMode = ResizeMode.CanResize;
        _w.Width = 900;
        _w.Height = 640;

        var shelf = new WrapPanel { Margin = new Thickness(12) };
        foreach (var e in entries)
        {
            var entry = e;
            var current = string.Equals(Path.GetFullPath(e.Path), currentPath, StringComparison.OrdinalIgnoreCase);
            var card = new StackPanel { Width = 150 };
            card.Children.Add(new Image { Source = Ui.Png(CoverRenderer.RenderPng(e.Cover, e.Title, e.CoverYear, 300)), Width = 150 });
            card.Children.Add(new TextBlock { Text = e.Title, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 6, 0, 0), FontWeight = current ? FontWeights.Bold : FontWeights.Normal });
            card.Children.Add(new TextBlock { Text = $"{e.PageCount}쪽 · {e.Modified:yyyy-MM-dd}", Foreground = Ui.Muted, FontSize = 11 });
            var b = new Button
            {
                Content = card, Margin = new Thickness(10), Padding = new Thickness(8), Background = Brushes.Transparent,
                BorderBrush = current ? Ui.Accent : Brushes.Transparent, BorderThickness = new Thickness(2), Focusable = false,
                ToolTip = current ? "지금 연 노트" : "열기",
            };
            b.Click += (_, _) => { SelectedPath = entry.Path; _w.DialogResult = true; };
            shelf.Children.Add(b);
        }

        var add = new Button { Content = "＋ 새 노트", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(4) };
        add.Click += (_, _) => { CreateNew = true; _w.DialogResult = true; };
        var close = new Button { Content = "닫기", IsCancel = true, Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(4) };
        var bar = new DockPanel { Margin = new Thickness(12, 8, 12, 8) };
        bar.Children.Add(new TextBlock { Text = $"노트 {entries.Count}권", VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.Muted });
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { add, close } };
        DockPanel.SetDock(right, Dock.Right);
        bar.Children.Insert(0, right);

        var root = new DockPanel();
        DockPanel.SetDock(bar, Dock.Bottom);
        root.Children.Add(bar);
        root.Children.Add(new ScrollViewer { Content = shelf, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        _w.Content = root;
    }

    public bool ShowDialog() => _w.ShowDialog() == true;
}
