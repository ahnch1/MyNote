using System.IO.Compression;
using MyNote.Core.Editing;
using MyNote.Core.Model;
using MyNote.Core.Rendering;
using MyNote.Core.Storage;
using SkiaSharp;

namespace MyNote.Core.Tests;

/// <summary>7단계 .mnt 확장자, 9단계 내보내기 속지 옵션, 10단계 2페이지 펼침.</summary>
public sealed class Release1Tests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mynote_test_" + Guid.NewGuid().ToString("N")[..8]);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private string Notes => Path.Combine(_root, "notebooks");
    private string Work => Path.Combine(_root, "work");
    private NotebookLibrary NewLibrary() => new(Notes, Work);

    private static NotebookSession NewSession(int pages)
    {
        var nb = Notebook.CreateNew("t");
        for (var i = 1; i < pages; i++) nb.Pages.Add(nb.NewPage());
        return new NotebookSession(nb);
    }

    /// <summary>.dnote 시절 노트 파일을 만든다 (형식은 .mnt와 같다).</summary>
    private string WriteLegacyNote(string name, int strokes = 1)
    {
        Directory.CreateDirectory(Notes);
        var nb = Notebook.CreateNew(name);
        for (var i = 0; i < strokes; i++) nb.Pages[0].Strokes.Add(TestStrokes.Line(20, 100, y: 30 + i * 10));
        var path = Path.Combine(Notes, name + NotePackage.LegacyExtension);
        var tmpRoot = Path.Combine(_root, "legacy_work");
        var r = Workspace.OpenOrRecover(path, tmpRoot, name);
        r.Workspace.Pack(nb);
        Directory.Delete(tmpRoot, recursive: true);
        return path;
    }

    // ---------- 7단계: .mnt ----------

    [Fact]
    public void New_notes_use_the_mnt_extension()
    {
        var lib = NewLibrary();
        var r = lib.CreateNew("일기");
        Assert.EndsWith(".mnt", r.Workspace.SourcePath);
        Assert.True(File.Exists(r.Workspace.SourcePath));
    }

    [Fact]
    public void Legacy_dnote_files_are_renamed_to_mnt_and_still_open()
    {
        var old = WriteLegacyNote("옛 노트", strokes: 2);
        var lib = NewLibrary();

        Assert.False(File.Exists(old));
        var entry = Assert.Single(lib.List());
        Assert.EndsWith("옛 노트.mnt", entry.Path);
        Assert.Equal(2, lib.Open(entry.Path).Notebook.Pages[0].Strokes.Count);
    }

    [Fact]
    public void Legacy_rename_keeps_unpacked_work_and_last_opened_note()
    {
        var old = WriteLegacyNote("작업중");
        // 이전 버전에서 열어 쓰다가 묶기 전에 꺼진 상태 (작업 폴더에만 저장됨, 마지막으로 연 노트로 기억됨)
        var opened = Workspace.OpenOrRecover(old, Work);
        opened.Notebook.Pages[0].Strokes.Add(TestStrokes.Line(10, 50, y: 200));
        opened.Notebook.Pages[0].MarkChanged();
        opened.Workspace.Flush(opened.Notebook);
        File.WriteAllText(Path.Combine(Work, "app.json"),
            System.Text.Json.JsonSerializer.Serialize(new { lastOpenedPath = Path.GetFullPath(old), lastPageIndex = 0 }));

        var lib = NewLibrary();
        var mnt = Path.ChangeExtension(old, ".mnt");
        Assert.True(File.Exists(mnt));
        Assert.Equal(mnt, lib.LastOpenedPath);
        Assert.Equal(2, lib.OpenLastOrNew("x").Notebook.Pages[0].Strokes.Count);
    }

    [Fact]
    public void Legacy_rename_does_not_overwrite_an_existing_mnt()
    {
        var lib0 = NewLibrary();
        lib0.CreateNew("같은 이름");
        WriteLegacyNote("같은 이름", strokes: 3);

        var lib = NewLibrary();
        var list = lib.List();
        Assert.Equal(2, list.Count);
        Assert.All(list, e => Assert.EndsWith(".mnt", e.Path));
    }

    [Fact]
    public void Import_and_backup_accept_legacy_dnote()
    {
        var src = WriteLegacyNote("공유");
        var lib = new NotebookLibrary(Path.Combine(_root, "other"), Work);
        using (var fs = File.OpenRead(src))
            Assert.EndsWith(".mnt", lib.Import(fs));

        // .dnote가 든 이전 백업
        using var ms = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
            zip.CreateEntryFromFile(src, "공유.dnote");
        ms.Position = 0;
        Assert.Equal((1, 0), lib.RestoreBackup(ms));
    }

    [Fact]
    public void Settings_are_remembered_with_the_last_page()
    {
        var lib = NewLibrary();
        Assert.True(lib.ExportIncludePaper);
        Assert.False(lib.SpreadView);
        lib.ExportIncludePaper = false;
        lib.SpreadView = true;
        lib.CreateNew("a");
        lib.RememberPage(3);

        var again = NewLibrary();
        Assert.False(again.ExportIncludePaper);
        Assert.True(again.SpreadView);
        Assert.Equal(3, again.LastPageIndex);
    }

    // ---------- 9단계: 속지 포함 여부 ----------

    private static Page PaperPage()
    {
        var page = new Page { Underlay = Underlay.Defaults(UnderlayType.Lined).WithTexture(PaperTexture.Kraft) };
        page.Strokes.Add(TestStrokes.Line(20, 150, y: 100f));
        return page;
    }

    [Fact]
    public void Png_without_paper_is_transparent_except_ink()
    {
        using var with = SKBitmap.Decode(PageExporter.RenderPng(PaperPage(), 60));
        using var without = SKBitmap.Decode(PageExporter.RenderPng(PaperPage(), 60, includePaper: false));

        Assert.Equal(255, with.GetPixel(5, 5).Alpha);
        Assert.Equal(0, without.GetPixel(5, 5).Alpha);
        var y = (int)(100f / Page.HeightMm * without.Height);
        var ink = without.GetPixel(without.Width / 3, y);
        Assert.True(ink.Alpha > 128 && ink.Red < 128);
    }

    [Fact]
    public void Pdf_without_paper_differs_and_is_valid()
    {
        var pages = new List<Page> { PaperPage() };
        using var a = new MemoryStream();
        using var b = new MemoryStream();
        PageExporter.WritePdf(pages, a, "t");
        PageExporter.WritePdf(pages, b, "t", includePaper: false);
        Assert.StartsWith("%PDF", System.Text.Encoding.Latin1.GetString(b.ToArray()));
        Assert.True(b.Length < a.Length); // 속지 선·질감이 빠진다
    }

    // ---------- 10단계: 2페이지 펼침 ----------

    [Fact]
    public void Spread_places_even_pages_left_and_odd_pages_right()
    {
        // index 0 = 1쪽(오른쪽 혼자), 1·2 = 2·3쪽, 3·4 = 4·5쪽
        Assert.Equal(-1, NotebookSession.SpreadPartnerIndex(0, 5));
        Assert.Equal(2, NotebookSession.SpreadPartnerIndex(1, 5));
        Assert.Equal(1, NotebookSession.SpreadPartnerIndex(2, 5));
        Assert.Equal(-1, NotebookSession.SpreadPartnerIndex(5, 6)); // 마지막 짝수 쪽은 혼자 왼쪽
        Assert.True(NotebookSession.IsLeftInSpread(1));
        Assert.False(NotebookSession.IsLeftInSpread(2));
        Assert.Equal(3, NotebookSession.SpreadStart(4));
    }

    [Fact]
    public void Spread_turns_two_pages_at_a_time()
    {
        var s = NewSession(6);
        s.SetSpreadMode(true);
        Assert.Equal((0, 0), s.VisiblePages);
        Assert.Equal(SpreadSlot.Right, s.Editor.Slot);
        Assert.Null(s.Editor.Partner);

        Assert.True(s.Next());
        Assert.Equal(1, s.CurrentIndex);
        Assert.Equal((1, 2), s.VisiblePages);
        Assert.Equal(SpreadSlot.Left, s.Editor.Slot);
        Assert.Same(s.Notebook.Pages[2], s.Editor.Partner);

        Assert.True(s.Next());
        Assert.Equal((3, 4), s.VisiblePages);
        Assert.True(s.Next());
        Assert.Equal((5, 5), s.VisiblePages);
        Assert.True(s.IsLastPage);
        Assert.False(s.Next());

        Assert.True(s.Prev());
        Assert.Equal(3, s.CurrentIndex);
        s.GoTo(2, animate: false);
        Assert.True(s.Prev());
        Assert.Equal(0, s.CurrentIndex);
        Assert.False(s.Prev());
    }

    [Fact]
    public void Pen_on_the_other_page_makes_it_current_and_writes_there()
    {
        var s = NewSession(3);
        s.SetSpreadMode(true);
        s.GoTo(1, animate: false); // 2쪽(왼쪽) · 3쪽(오른쪽)
        using (var surface = SKSurface.Create(new SKImageInfo(1600, 1000))) s.Editor.Render(surface.Canvas, 1600, 1000, 10);

        var right = s.Notebook.Pages[2];
        // 오른쪽 쪽 위에서 쓰기
        s.Editor.PointerDown(PointerKind.Pen, 1100, 400, 0, 0.5f);
        s.Editor.PointerMove(1200, 450, 30, 0.5f);
        s.Editor.PointerUp();

        Assert.Equal(2, s.CurrentIndex);
        Assert.Same(right, s.Editor.Page);
        Assert.Equal(SpreadSlot.Right, s.Editor.Slot);
        Assert.Single(right.Strokes);
        Assert.Empty(s.Notebook.Pages[1].Strokes);
        Assert.All(right.Strokes[0].Points, p => Assert.InRange(p.X, 0, Page.WidthMm));

        // 손가락은 쪽을 바꾸지 않는다
        Assert.False(s.Editor.PointerDown(PointerKind.Touch, 300, 400, 100, 1f));
        Assert.Equal(2, s.CurrentIndex);
    }

    [Fact]
    public void Adding_a_page_in_spread_goes_after_the_spread()
    {
        var s = NewSession(3);
        s.SetSpreadMode(true);
        s.GoTo(1, animate: false);
        var right = s.Notebook.Pages[2];
        s.AddPageAfterCurrent();
        Assert.Equal(3, s.CurrentIndex);
        Assert.Same(right, s.Notebook.Pages[2]);
    }

    [Fact]
    public void Leaving_spread_returns_to_single_page()
    {
        var s = NewSession(3);
        s.SetSpreadMode(true);
        s.GoTo(1, animate: false);
        s.SetSpreadMode(false);
        Assert.Equal(SpreadSlot.Single, s.Editor.Slot);
        Assert.Null(s.Editor.Partner);
        Assert.True(s.Next());
        Assert.Equal(2, s.CurrentIndex);
    }

    [Fact]
    public void Spread_layout_puts_two_pages_side_by_side()
    {
        var (l, r) = PageLayout.FitSpread(2000, 1000, 10, 10);
        Assert.Equal(l.Scale, r.Scale);
        Assert.True(l.PageRectPx.Right <= r.PageRectPx.Left);
        Assert.InRange(r.PageRectPx.Left - l.PageRectPx.Right, 9.9f, 10.1f);
        Assert.InRange(l.PageRectPx.Height, 979f, 981f); // 높이에 맞춘다
    }
}
