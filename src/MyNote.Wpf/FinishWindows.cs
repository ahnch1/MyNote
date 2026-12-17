using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MyNote.Core.Editing;
using MyNote.Core.Rendering;
using MyNote.Core.Storage;

namespace MyNote.Wpf;

/// <summary>
/// 책장 (기획서 4장 화면 1): 노트 커버 격자. 누르면 열고, 카드 아래 버튼으로 삭제한다.
/// 삭제는 창 안에서 바로 되돌릴 수 있다.
/// </summary>
internal sealed class ShelfWindow
{
    private readonly Window _w;
    private readonly WrapPanel _shelf = new() { Margin = new Thickness(12) };
    private readonly TextBlock _count = new() { VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.Muted };
    private readonly Border _undoBar;
    private readonly TextBlock _undoText = new() { Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
    private readonly Func<IReadOnlyList<NotebookEntry>> _list;
    private readonly Func<string> _currentPath;
    private readonly Func<NotebookEntry, string?> _delete;
    private readonly Func<bool> _undoDelete;

    public string? SelectedPath { get; private set; }
    public bool CreateNew { get; private set; }

    /// <param name="delete">확인하고 지운다. 지웠으면 노트 제목, 아니면 null.</param>
    /// <param name="undoDelete">방금 지운 노트를 되살린다.</param>
    public ShelfWindow(Window owner, Func<IReadOnlyList<NotebookEntry>> list, Func<string> currentPath,
        Func<NotebookEntry, string?> delete, Func<bool> undoDelete)
    {
        _list = list;
        _currentPath = currentPath;
        _delete = delete;
        _undoDelete = undoDelete;

        _w = Ui.NewWindow(owner, "책장");
        _w.SizeToContent = SizeToContent.Manual;
        _w.ResizeMode = ResizeMode.CanResize;
        _w.Width = 900;
        _w.Height = 660;

        var add = new Button { Content = "＋ 새 노트", Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(4) };
        add.Click += (_, _) => { CreateNew = true; _w.DialogResult = true; };
        var close = new Button { Content = "닫기", IsCancel = true, Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(4) };
        var bar = new DockPanel { Margin = new Thickness(12, 8, 12, 8) };
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { add, close } };
        DockPanel.SetDock(right, Dock.Right);
        bar.Children.Add(right);
        bar.Children.Add(_count);

        var undo = new Button { Content = "되돌리기", Margin = new Thickness(14, 0, 0, 0), Padding = new Thickness(10, 3, 10, 3) };
        undo.Click += (_, _) =>
        {
            _undoBar!.Visibility = Visibility.Collapsed;
            if (_undoDelete()) Rebuild();
        };
        _undoBar = new Border
        {
            Background = Ui.Frozen(Color.FromRgb(0x3A, 0x3A, 0x3A)), Padding = new Thickness(10, 5, 10, 5), Visibility = Visibility.Collapsed,
            Child = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { _undoText, undo } },
        };

        var root = new DockPanel();
        DockPanel.SetDock(bar, Dock.Bottom);
        DockPanel.SetDock(_undoBar, Dock.Bottom);
        root.Children.Add(bar);
        root.Children.Add(_undoBar);
        root.Children.Add(new ScrollViewer { Content = _shelf, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        _w.Content = root;
        Rebuild();
    }

    private void Rebuild()
    {
        var entries = _list();
        _count.Text = $"노트 {entries.Count}권";
        _shelf.Children.Clear();
        foreach (var e in entries)
        {
            var entry = e;
            var current = string.Equals(Path.GetFullPath(e.Path), _currentPath(), StringComparison.OrdinalIgnoreCase);
            var card = new StackPanel { Width = 150 };
            card.Children.Add(new Image { Source = Ui.Png(CoverRenderer.RenderPng(e.Cover, e.Title, e.CoverYear, 300)), Width = 150 });
            card.Children.Add(new TextBlock { Text = e.Title, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 6, 0, 0), FontWeight = current ? FontWeights.Bold : FontWeights.Normal });
            card.Children.Add(new TextBlock { Text = $"{e.PageCount}쪽 · {e.Modified:yyyy-MM-dd}", Foreground = Ui.Muted, FontSize = 11 });
            var open = new Button
            {
                Content = card, Padding = new Thickness(8), Background = Brushes.Transparent,
                BorderBrush = current ? Ui.Accent : Brushes.Transparent, BorderThickness = new Thickness(2), Focusable = false,
                ToolTip = current ? "지금 연 노트" : "열기",
            };
            open.Click += (_, _) => { SelectedPath = entry.Path; _w.DialogResult = true; };

            var delete = new Button
            {
                Content = "삭제", HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(8, 1, 8, 1),
                Margin = new Thickness(0, 2, 8, 0), Focusable = false, Foreground = Ui.Muted, ToolTip = "노트 삭제 (휴지통에 30일 보관)",
            };
            delete.Click += (_, _) =>
            {
                if (_delete(entry) is not { } title) return;
                _undoText.Text = $"'{title}' 노트를 삭제했습니다.";
                _undoBar.Visibility = Visibility.Visible;
                Rebuild();
            };
            _shelf.Children.Add(new StackPanel { Margin = new Thickness(10), Children = { open, delete } });
        }
    }

    public bool ShowDialog() => _w.ShowDialog() == true;
}

/// <summary>
/// 페이지 목록 (기획서 3.5, 4장 화면 3): 미리보기 격자. 누르면 그 쪽으로 가고, 카드 아래 버튼으로 순서를 바꾸거나 지운다.
/// </summary>
internal sealed class PageListWindow
{
    private const int ThumbWidth = 150;

    private readonly Window _w;
    private readonly WrapPanel _grid = new() { Margin = new Thickness(12) };
    private readonly TextBlock _count = new() { VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.Muted };
    private readonly NotebookSession _nb;
    private readonly ThumbnailCache _thumbs;
    private readonly int _thumbPx;

    /// <summary>창에서 페이지를 지웠음 (닫은 뒤 되돌리기 막대를 보여 준다).</summary>
    public bool DeletedPage { get; private set; }

    public PageListWindow(Window owner, NotebookSession nb, ThumbnailCache thumbs, double dpiScale)
    {
        _nb = nb;
        _thumbs = thumbs;
        _thumbPx = (int)Math.Ceiling(ThumbWidth * Math.Max(1, dpiScale));

        _w = Ui.NewWindow(owner, $"페이지 목록 · {nb.Notebook.Title}");
        _w.SizeToContent = SizeToContent.Manual;
        _w.ResizeMode = ResizeMode.CanResize;
        _w.Width = 940;
        _w.Height = 760;

        var close = new Button { Content = "닫기", IsCancel = true, Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(4) };
        var bar = new DockPanel { Margin = new Thickness(12, 8, 12, 8) };
        DockPanel.SetDock(close, Dock.Right);
        bar.Children.Add(close);
        bar.Children.Add(_count);

        var root = new DockPanel();
        DockPanel.SetDock(bar, Dock.Bottom);
        root.Children.Add(bar);
        root.Children.Add(new ScrollViewer { Content = _grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        _w.Content = root;
        Rebuild();
    }

    private void Rebuild()
    {
        _thumbs.Trim(_nb.Notebook.Pages);
        _count.Text = $"{_nb.PageCount}쪽 · 누르면 그 쪽으로 갑니다";
        _grid.Children.Clear();
        for (var i = 0; i < _nb.PageCount; i++)
        {
            var index = i;
            var page = _nb.Notebook.Pages[i];
            var current = i == _nb.CurrentIndex;

            var card = new StackPanel { Width = ThumbWidth };
            card.Children.Add(new Border
            {
                BorderBrush = Ui.Frozen(Color.FromRgb(0xDD, 0xD6, 0xCA)), BorderThickness = new Thickness(1),
                Child = new Image { Source = Ui.Png(_thumbs.GetPng(page, _thumbPx)), Width = ThumbWidth },
            });
            card.Children.Add(new TextBlock
            {
                Text = $"{i + 1}쪽 · {page.Date:yyyy-MM-dd}", Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Center,
                FontWeight = current ? FontWeights.Bold : FontWeights.Normal,
            });
            var go = new Button
            {
                Content = card, Padding = new Thickness(6), Background = Brushes.Transparent, Focusable = false,
                BorderBrush = current ? Ui.Accent : Brushes.Transparent, BorderThickness = new Thickness(2),
                ToolTip = current ? "지금 보는 쪽" : $"{i + 1}쪽으로 가기",
            };
            go.Click += (_, _) => { _nb.GoTo(index, animate: false); _w.DialogResult = true; };

            var tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) };
            tools.Children.Add(Tool("◀", "앞으로", i > 0, () => _nb.MovePage(index, index - 1)));
            tools.Children.Add(Tool("▶", "뒤로", i < _nb.PageCount - 1, () => _nb.MovePage(index, index + 1)));
            tools.Children.Add(Tool("삭제", "이 쪽 삭제", _nb.CanDeletePage, () => ConfirmDelete(index)));
            _grid.Children.Add(new StackPanel { Margin = new Thickness(8), Children = { go, tools } });
        }
    }

    private Button Tool(string text, string tip, bool enabled, Func<bool> action)
    {
        var b = new Button { Content = text, ToolTip = tip, IsEnabled = enabled, Padding = new Thickness(8, 1, 8, 1), Margin = new Thickness(2, 0, 2, 0), Focusable = false };
        b.Click += (_, _) => { if (action()) Rebuild(); };
        return b;
    }

    private bool ConfirmDelete(int index)
    {
        if (MessageBox.Show(_w, $"{index + 1}쪽을 삭제할까요?\n삭제한 직후에는 되돌릴 수 있습니다.", "페이지 삭제",
                MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK)
            return false;
        if (!_nb.DeletePage(index)) return false;
        DeletedPage = true;
        return true;
    }

    public void ShowDialog() => _w.ShowDialog();
}
