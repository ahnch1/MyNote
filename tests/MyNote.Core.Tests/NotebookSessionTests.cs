using MyNote.Core.Editing;
using MyNote.Core.Model;

namespace MyNote.Core.Tests;

public class NotebookSessionTests
{
    private static NotebookSession NewSession(int pages = 1)
    {
        var nb = Notebook.CreateNew("t");
        for (var i = 1; i < pages; i++) nb.Pages.Add(nb.NewPage());
        return new NotebookSession(nb);
    }

    [Fact]
    public void Add_inserts_after_current_and_moves_there()
    {
        var s = NewSession(3);
        s.GoTo(1, animate: false);
        var before = s.Notebook.Pages.ToList();
        s.AddPageAfterCurrent();
        Assert.Equal(2, s.CurrentIndex);
        Assert.Equal(4, s.PageCount);
        Assert.Same(before[2], s.Notebook.Pages[3]);
        Assert.Same(s.CurrentPage, s.Editor.Page);
    }

    [Fact]
    public void Delete_and_undo_restores_same_page_at_same_place()
    {
        var s = NewSession(3);
        s.GoTo(1, animate: false);
        var page = s.CurrentPage;
        Assert.True(s.DeleteCurrentPage());
        Assert.Equal(2, s.PageCount);
        Assert.DoesNotContain(page, s.Notebook.Pages);

        Assert.True(s.UndoDelete());
        Assert.Same(page, s.Notebook.Pages[1]);
        Assert.Equal(1, s.CurrentIndex);
        Assert.False(s.CanUndoDelete);
    }

    [Fact]
    public void Last_page_cannot_be_deleted()
    {
        var s = NewSession(1);
        Assert.False(s.CanDeletePage);
        Assert.False(s.DeleteCurrentPage());
    }

    [Fact]
    public void Navigation_stops_at_ends()
    {
        var s = NewSession(2);
        Assert.False(s.Prev());
        Assert.True(s.Next());
        Assert.True(s.IsLastPage);
        Assert.False(s.Next());
    }

    [Fact]
    public void Undo_history_is_kept_per_page()
    {
        var s = NewSession(2);
        s.CurrentPage.Strokes.Add(new Stroke());
        s.Editor.History.Push(new AddStrokeEdit(s.CurrentPage.Strokes[0]));
        var firstHistory = s.Editor.History;

        s.Next();
        Assert.False(s.Editor.CanUndo);
        s.Prev();
        Assert.Same(firstHistory, s.Editor.History);
        Assert.True(s.Editor.CanUndo);
    }

    [Fact]
    public void Page_date_change_marks_page_dirty()
    {
        var s = NewSession();
        var v = s.CurrentPage.Version;
        s.SetPageDate(new DateOnly(2027, 3, 1));
        Assert.True(s.CurrentPage.Version > v);
    }
}
