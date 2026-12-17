using MyNote.Core.Editing;
using MyNote.Core.Model;
using MyNote.Core.Rendering;
using MyNote.Core.Storage;
using SkiaSharp;

namespace MyNote.Core.Tests;

/// <summary>6단계: 페이지 목록(이동·순서·삭제), 노트 삭제, 내보내기, 백업.</summary>
public sealed class FinishingTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mynote_test_" + Guid.NewGuid().ToString("N")[..8]);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private NotebookLibrary NewLibrary() => new(Path.Combine(_root, "notebooks"), Path.Combine(_root, "work"));

    private static NotebookSession NewSession(int pages)
    {
        var nb = Notebook.CreateNew("t");
        for (var i = 1; i < pages; i++) nb.Pages.Add(nb.NewPage());
        return new NotebookSession(nb);
    }

    // ---------- 페이지 목록 ----------

    [Fact]
    public void Deleting_another_page_keeps_showing_the_current_page()
    {
        var s = NewSession(4);
        s.GoTo(2, animate: false);
        var current = s.CurrentPage;
        var victim = s.Notebook.Pages[0];

        Assert.True(s.DeletePage(0));
        Assert.Same(current, s.CurrentPage);
        Assert.Equal(1, s.CurrentIndex);
        Assert.Same(current, s.Editor.Page);

        Assert.True(s.UndoDelete());
        Assert.Same(victim, s.Notebook.Pages[0]);
    }

    [Fact]
    public void Deleted_page_keeps_its_undo_history_when_restored()
    {
        var s = NewSession(2);
        using (var surface = SKSurface.Create(new SKImageInfo(800, 1100))) s.Editor.Render(surface.Canvas, 800, 1100, 0);
        s.Editor.PointerDown(PointerKind.Pen, 100, 100, 0, 0.5f);
        s.Editor.PointerMove(300, 200, 50, 0.5f);
        s.Editor.PointerUp();
        Assert.True(s.Editor.CanUndo);

        s.DeleteCurrentPage();
        s.UndoDelete();
        Assert.True(s.Editor.CanUndo);
    }

    [Fact]
    public void Move_page_reorders_and_follows_the_current_page()
    {
        var s = NewSession(4);
        var pages = s.Notebook.Pages.ToList();
        s.GoTo(1, animate: false);

        Assert.True(s.MovePage(1, 3));
        Assert.Equal(new[] { pages[0], pages[2], pages[3], pages[1] }, s.Notebook.Pages);
        Assert.Equal(3, s.CurrentIndex);
        Assert.Same(pages[1], s.CurrentPage);

        Assert.True(s.MovePage(0, 2));
        Assert.Same(pages[1], s.CurrentPage);
        Assert.False(s.MovePage(0, 0));
        Assert.False(s.MovePage(0, 9));
    }

    [Fact]
    public void Moved_pages_are_saved_in_order()
    {
        var lib = NewLibrary();
        var r = lib.CreateNew("순서");
        var s = new NotebookSession(r.Notebook);
        s.AddPageAfterCurrent();
        s.AddPageAfterCurrent();
        var ids = s.Notebook.Pages.Select(p => p.Id).ToList();
        s.MovePage(2, 0);
        r.Workspace.Pack(s.Notebook);

        var back = DnotePackage.Read(r.Workspace.SourcePath);
        Assert.Equal(new[] { ids[2], ids[0], ids[1] }, back.Pages.Select(p => p.Id));
    }

    [Fact]
    public void Thumbnail_cache_reuses_until_page_changes()
    {
        var cache = new ThumbnailCache();
        var page = new Page();
        var a = cache.GetPng(page, 120);
        Assert.Same(a, cache.GetPng(page, 120));
        page.Strokes.Add(TestStrokes.Line(20, 150));
        page.MarkChanged();
        Assert.NotSame(a, cache.GetPng(page, 120));
    }

    // ---------- 노트 삭제 ----------

    [Fact]
    public void Deleted_notebook_leaves_the_shelf_and_can_be_restored()
    {
        var lib = NewLibrary();
        var a = lib.CreateNew("가");
        a.Notebook.Pages[0].Strokes.Add(TestStrokes.Line(20, 120));
        a.Notebook.Pages[0].MarkChanged();
        a.Workspace.Pack(a.Notebook);
        var b = lib.CreateNew("나");
        Assert.Equal(2, lib.List().Count);

        var deleted = lib.Delete(a.Workspace.SourcePath);
        Assert.Equal("가", deleted.Title);
        Assert.Single(lib.List());
        Assert.False(File.Exists(a.Workspace.SourcePath));
        Assert.False(Directory.Exists(a.Workspace.WorkDir));
        Assert.True(File.Exists(deleted.TrashPath));

        var path = lib.Restore(deleted);
        Assert.Equal(a.Workspace.SourcePath, path);
        Assert.Single(DnotePackage.Read(path).Pages[0].Strokes);
        Assert.Equal(2, lib.List().Count);
    }

    [Fact]
    public void Deleting_the_last_opened_notebook_forgets_it()
    {
        var lib = NewLibrary();
        var a = lib.CreateNew("가");
        lib.Delete(a.Workspace.SourcePath);
        Assert.Null(lib.LastOpenedPath);
        Assert.Null(NewLibrary().LastOpenedPath);
    }

    [Fact]
    public void Restore_does_not_overwrite_a_new_note_with_the_same_name()
    {
        var lib = NewLibrary();
        var a = lib.CreateNew("가");
        var deleted = lib.Delete(a.Workspace.SourcePath);
        lib.CreateNew("가");
        var path = lib.Restore(deleted);
        Assert.NotEqual(a.Workspace.SourcePath, path);
        Assert.Equal(2, lib.List().Count);
    }

    [Fact]
    public void Old_trash_is_purged()
    {
        var lib = NewLibrary();
        var deleted = lib.Delete(lib.CreateNew("가").Workspace.SourcePath);
        File.SetLastWriteTime(deleted.TrashPath, DateTime.Now - NotebookLibrary.TrashKeep - TimeSpan.FromDays(1));
        NewLibrary(); // 열 때 비운다
        Assert.False(File.Exists(deleted.TrashPath));
    }

    // ---------- 백업 ----------

    [Fact]
    public void Backup_roundtrips_all_notebooks_without_overwriting()
    {
        var lib = NewLibrary();
        lib.CreateNew("가");
        var b = lib.CreateNew("나");
        b.Notebook.Pages[0].Strokes.Add(TestStrokes.Line(20, 120));
        b.Notebook.Pages[0].MarkChanged();
        b.Workspace.Pack(b.Notebook);

        using var ms = new MemoryStream();
        Assert.Equal(2, lib.CreateBackup(ms));

        var other = new NotebookLibrary(Path.Combine(_root, "nb2"), Path.Combine(_root, "work2"));
        ms.Position = 0;
        Assert.Equal((2, 0), other.RestoreBackup(ms));
        var entries = other.List();
        Assert.Equal(new[] { "가", "나" }, entries.Select(e => e.Title).Order());
        Assert.Single(DnotePackage.Read(entries.Single(e => e.Title == "나").Path).Pages[0].Strokes);

        // 같은 백업을 다시 풀면 기존 노트를 덮어쓰지 않고 다른 이름으로 둔다
        ms.Position = 0;
        other.RestoreBackup(ms);
        Assert.Equal(4, other.List().Count);
    }

    [Fact]
    public void Broken_entries_in_backup_are_skipped()
    {
        using var ms = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            using var w = new StreamWriter(zip.CreateEntry("망가진.dnote").Open());
            w.Write("not a zip");
        }
        ms.Position = 0;
        Assert.Equal((0, 1), NewLibrary().RestoreBackup(ms));
    }

    // ---------- 내보내기 ----------

    [Fact]
    public void Pdf_has_one_a4_page_per_page()
    {
        var nb = Notebook.CreateNew("pdf");
        nb.Pages.Add(nb.NewPage());
        nb.Pages[0].Strokes.Add(TestStrokes.Line(20, 150, brush: BrushKind.SpraySplatter));
        nb.Pages[1].Strokes.Add(TestStrokes.Line(20, 150, brush: BrushKind.NibConcave));

        using var ms = new MemoryStream();
        PageExporter.WritePdf(nb.Pages, ms, nb.Title);
        var text = System.Text.Encoding.Latin1.GetString(ms.ToArray());
        Assert.StartsWith("%PDF", text);
        Assert.Contains("/Count 2", text);
        Assert.Contains("/MediaBox [0 0 595.2", text); // A4 (pt)
    }

    [Fact]
    public void Png_matches_dpi_and_shows_ink()
    {
        var page = new Page();
        page.Strokes.Add(TestStrokes.Line(20, 150, y: 100f));
        var png = PageExporter.RenderPng(page, 100);
        using var bmp = SKBitmap.Decode(png);
        Assert.Equal(PageExporter.PngSize(100), new SKSizeI(bmp.Width, bmp.Height));
        Assert.Equal(827, bmp.Width);
        var y = (int)(100f / Page.HeightMm * bmp.Height);
        Assert.True(bmp.GetPixel(bmp.Width / 3, y).Red < 128);
    }

    [Fact]
    public void Png_file_names_are_numbered_and_safe()
    {
        Assert.Equal("a_b_03.png", PageExporter.PngFileName("a/b", 3, 12));
        Assert.Equal("노트_007.png", PageExporter.PngFileName("노트", 7, 120));
    }
}
