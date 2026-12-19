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
        Editor.PartnerTouched += () =>
        {
            var j = SpreadPartnerIndex(CurrentIndex, PageCount);
            if (SpreadMode && j >= 0) Show(j);
        };
        Show(Math.Clamp(pageIndex, 0, notebook.Pages.Count - 1));
    }

    public EditorSession Editor { get; } = new();
    public Notebook Notebook { get; private set; }
    public int CurrentIndex { get; private set; }
    public Page CurrentPage => Notebook.Pages[CurrentIndex];
    public int PageCount => Notebook.Pages.Count;
    public bool IsFirstPage => CurrentIndex == 0;

    /// <summary>더 넘길 페이지가 없음 (펼침에서는 마지막 펼침).</summary>
    public bool IsLastPage => NextIndex() >= PageCount;

    // ---------------- 2페이지 펼침 (기획서 3.5) ----------------
    // 책처럼 1쪽은 오른쪽에 혼자, 그 뒤로 왼쪽 = 짝수 쪽, 오른쪽 = 홀수 쪽 (2·3쪽, 4·5쪽 …). index는 0부터.

    /// <summary>가로 화면 2페이지 펼침. 넘김은 두 페이지 단위이고, 펜이 닿은 쪽이 현재 페이지가 된다.</summary>
    public bool SpreadMode { get; private set; }

    public void SetSpreadMode(bool on)
    {
        if (SpreadMode == on) return;
        SpreadMode = on;
        UpdateSpread();
        PagesChanged?.Invoke();
    }

    /// <summary>펼침에서 왼쪽에 놓이는 쪽인지 (짝수 쪽 = 홀수 index).</summary>
    public static bool IsLeftInSpread(int index) => index % 2 == 1;

    /// <summary>같이 펼쳐지는 쪽의 index. 없으면 -1.</summary>
    public static int SpreadPartnerIndex(int index, int count)
    {
        var j = IsLeftInSpread(index) ? index + 1 : index - 1;
        return j >= 0 && j < count ? j : -1;
    }

    /// <summary>index가 속한 펼침의 첫 쪽 (1쪽은 혼자, 그다음은 왼쪽 쪽).</summary>
    public static int SpreadStart(int index) => index == 0 ? 0 : IsLeftInSpread(index) ? index : index - 1;

    /// <summary>지금 보이는 쪽 범위 (index). 한 페이지 보기면 같은 값.</summary>
    public (int First, int Last) VisiblePages
    {
        get
        {
            if (!SpreadMode) return (CurrentIndex, CurrentIndex);
            var j = SpreadPartnerIndex(CurrentIndex, PageCount);
            return j < 0 ? (CurrentIndex, CurrentIndex) : (Math.Min(CurrentIndex, j), Math.Max(CurrentIndex, j));
        }
    }

    private int NextIndex()
    {
        if (!SpreadMode) return CurrentIndex + 1;
        var start = SpreadStart(CurrentIndex);
        return start == 0 ? 1 : start + 2;
    }

    private int PrevIndex()
    {
        if (!SpreadMode) return CurrentIndex - 1;
        var start = SpreadStart(CurrentIndex);
        return start <= 1 ? start - 1 : start - 2;
    }

    private void UpdateSpread()
    {
        if (!SpreadMode)
        {
            Editor.SetSpread(SpreadSlot.Single, null);
            return;
        }
        var j = SpreadPartnerIndex(CurrentIndex, PageCount);
        Editor.SetSpread(IsLeftInSpread(CurrentIndex) ? SpreadSlot.Left : SpreadSlot.Right, j >= 0 ? Notebook.Pages[j] : null);
    }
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
        // 펼침에서 같은 펼침 안의 쪽으로 옮길 때는 넘기지 않는다
        var sameSpread = SpreadMode && SpreadStart(index) == SpreadStart(CurrentIndex);
        if (animate && !sameSpread) Editor.BeginPageTransition(index - CurrentIndex);
        Show(index);
        return true;
    }

    /// <summary>다음 페이지 (펼침에서는 다음 펼침의 왼쪽 쪽).</summary>
    public bool Next() => GoTo(NextIndex());

    /// <summary>이전 페이지 (펼침에서는 이전 펼침의 첫 쪽).</summary>
    public bool Prev() => GoTo(PrevIndex());

    /// <summary>현재 페이지 뒤에 새 페이지를 넣고 그리로 이동한다. 펼침에서는 지금 펼침 뒤에 넣는다.</summary>
    public void AddPageAfterCurrent()
    {
        if (Editor.IsBusy) return;
        var at = SpreadMode ? VisiblePages.Last + 1 : CurrentIndex + 1;
        Notebook.Pages.Insert(at, Notebook.NewPage());
        _lastDeleted = null;
        GoTo(at);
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
        UpdateSpread();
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
        UpdateSpread();
        PagesChanged?.Invoke();
    }

    public void Dispose() => Editor.Dispose();
}
