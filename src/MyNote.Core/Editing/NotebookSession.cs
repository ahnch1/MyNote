using MyNote.Core.Model;

namespace MyNote.Core.Editing;

/// <summary>
/// 노트북의 페이지 이동·추가·삭제 (기획서 3.5). 편집은 EditorSession 하나를 페이지마다 바꿔 끼워 쓰고,
/// 실행 취소 기록은 페이지별로 보관한다.
/// </summary>
public sealed class NotebookSession : IDisposable
{
    private readonly Dictionary<Page, UndoStack> _histories = new();
    private (Page Page, int Index)? _lastDeleted;

    public NotebookSession(Notebook notebook, int pageIndex = 0)
    {
        Notebook = notebook;
        Show(Math.Clamp(pageIndex, 0, notebook.Pages.Count - 1));
    }

    public EditorSession Editor { get; } = new();
    public Notebook Notebook { get; private set; }
    public int CurrentIndex { get; private set; }
    public Page CurrentPage => Notebook.Pages[CurrentIndex];
    public int PageCount => Notebook.Pages.Count;
    public bool IsFirstPage => CurrentIndex == 0;
    public bool IsLastPage => CurrentIndex == PageCount - 1;
    public bool CanDeletePage => PageCount > 1 && !Editor.IsBusy;

    /// <summary>직전에 지운 페이지를 되돌릴 수 있음 (다른 페이지 구조 변경 전까지).</summary>
    public bool CanUndoDelete => _lastDeleted is not null;

    /// <summary>현재 페이지, 페이지 수, 날짜 등 아래쪽 막대에 보이는 상태가 바뀔 때.</summary>
    public event Action? PagesChanged;

    /// <summary>다른 노트북을 연다.</summary>
    public void Open(Notebook notebook, int pageIndex = 0)
    {
        Notebook = notebook;
        _histories.Clear();
        _lastDeleted = null;
        Show(Math.Clamp(pageIndex, 0, notebook.Pages.Count - 1));
    }

    public bool GoTo(int index, bool animate = true)
    {
        if (index < 0 || index >= PageCount || index == CurrentIndex || Editor.IsBusy) return false;
        if (animate) Editor.BeginPageTransition(index - CurrentIndex);
        Show(index);
        return true;
    }

    public bool Next() => GoTo(CurrentIndex + 1);
    public bool Prev() => GoTo(CurrentIndex - 1);

    /// <summary>현재 페이지 뒤에 새 페이지를 넣고 그리로 이동한다.</summary>
    public void AddPageAfterCurrent()
    {
        if (Editor.IsBusy) return;
        Notebook.Pages.Insert(CurrentIndex + 1, Notebook.NewPage());
        _lastDeleted = null;
        GoTo(CurrentIndex + 1);
    }

    public bool DeleteCurrentPage() => DeletePage(CurrentIndex);

    /// <summary>
    /// 페이지 하나를 지운다 (페이지 목록에서도 쓴다). 지운 페이지가 현재 페이지면 그 자리의 페이지를,
    /// 아니면 보던 페이지를 계속 보여 준다. 직후에는 <see cref="UndoDelete"/>로 되돌릴 수 있다.
    /// </summary>
    public bool DeletePage(int index)
    {
        if (!CanDeletePage || index < 0 || index >= PageCount) return false;
        var current = CurrentPage;
        var page = Notebook.Pages[index];
        Notebook.Pages.RemoveAt(index);
        _lastDeleted = (page, index); // 실행 취소 기록은 남겨 둔다 (되돌리면 이어서 쓴다)
        Show(page == current ? Math.Min(index, PageCount - 1) : Notebook.Pages.IndexOf(current));
        return true;
    }

    /// <summary>페이지 순서 바꾸기 (페이지 목록). 보던 페이지는 그대로 보여 준다.</summary>
    public bool MovePage(int from, int to)
    {
        if (Editor.IsBusy || from < 0 || from >= PageCount || to < 0 || to >= PageCount || from == to) return false;
        var current = CurrentPage;
        var page = Notebook.Pages[from];
        Notebook.Pages.RemoveAt(from);
        Notebook.Pages.Insert(to, page);
        _lastDeleted = null; // 지운 자리가 달라졌으므로
        CurrentIndex = Notebook.Pages.IndexOf(current);
        PagesChanged?.Invoke();
        return true;
    }

    public bool UndoDelete()
    {
        if (_lastDeleted is not { } d || Editor.IsBusy) return false;
        var index = Math.Min(d.Index, PageCount);
        Notebook.Pages.Insert(index, d.Page);
        _lastDeleted = null;
        Show(index);
        return true;
    }

    /// <summary>
    /// 속지 적용. 이 페이지만 또는 모든 페이지에. 페이지마다 실행 취소 기록에 남는다.
    /// asDefault면 앞으로 추가하는 페이지에도 쓴다.
    /// </summary>
    public void ApplyUnderlay(Underlay underlay, bool allPages, bool asDefault)
    {
        if (Editor.IsBusy) return;
        if (allPages)
        {
            foreach (var page in Notebook.Pages)
            {
                if (page == CurrentPage || page.Underlay == underlay) continue;
                if (!_histories.TryGetValue(page, out var h)) _histories[page] = h = new UndoStack();
                h.Push(new UnderlayEdit(page.Underlay, underlay));
                page.Underlay = underlay;
            }
        }
        Editor.SetUnderlay(underlay);
        if (asDefault) Notebook.DefaultUnderlay = underlay;
        PagesChanged?.Invoke();
    }

    public void SetCover(Cover cover)
    {
        Notebook.Cover = cover;
        PagesChanged?.Invoke();
    }

    public void Rename(string title)
    {
        title = title.Trim();
        if (title.Length == 0 || title == Notebook.Title) return;
        Notebook.Title = title;
        PagesChanged?.Invoke();
    }

    public void SetPageDate(DateOnly date)
    {
        CurrentPage.Date = date;
        PagesChanged?.Invoke();
    }

    private void Show(int index)
    {
        CurrentIndex = index;
        var page = CurrentPage;
        if (!_histories.TryGetValue(page, out var history)) _histories[page] = history = new UndoStack();
        Editor.Load(page, history);
        PagesChanged?.Invoke();
    }

    public void Dispose() => Editor.Dispose();
}
