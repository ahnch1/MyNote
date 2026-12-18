using System.IO.Compression;
using System.Text;
using MyNote.Core.Editing;
using MyNote.Core.Model;
using MyNote.Core.Rendering;
using MyNote.Core.Storage;
using SkiaSharp;

namespace MyNote.Core.Tests;

public sealed class DecorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mynote_decor_" + Guid.NewGuid().ToString("N")[..8]);
    private string NotePath(string name) => Path.Combine(_root, "notes", name + ".dnote");
    private string Work => Path.Combine(_root, "work");
    private static readonly DateOnly Day = new(2026, 12, 16);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* 무시 */ }
    }

    private static byte[] Png(int w, int h, SKColor color)
    {
        using var s = SKSurface.Create(new SKImageInfo(w, h));
        s.Canvas.Clear(color);
        using var img = s.Snapshot();
        using var d = img.Encode(SKEncodedImageFormat.Png, 100);
        return d.ToArray();
    }

    private static SKBitmap Decode(byte[] png) => SKBitmap.Decode(png);

    // ---------------- 속지 ----------------

    [Fact]
    public void Every_underlay_renders_differently()
    {
        var images = Underlay.Types.Select(t => UnderlayRenderer.RenderPng(Underlay.Defaults(t.Type), Day, 300)).ToList();
        Assert.Equal(Enum.GetValues<UnderlayType>().Length, images.Count); // 고르기 목록에 빠진 종류가 없음
        Assert.Equal(images.Count, images.Select(Convert.ToBase64String).Distinct().Count());

        // 무지 말고는 무언가 그려진다
        foreach (var (png, (type, _)) in images.Zip(Underlay.Types))
        {
            using var bmp = Decode(png);
            var paper = new SKColor(Underlay.Defaults(type).PaperColor);
            var inked = 0;
            for (var y = 10; y < bmp.Height - 10; y++)
                for (var x = 10; x < bmp.Width - 10; x++)
                    if (bmp.GetPixel(x, y) != paper) inked++;
            if (type == UnderlayType.Blank) Assert.Equal(0, inked);
            else Assert.True(inked > 100, $"{type}: {inked}");
        }
    }

    [Fact]
    public void Underlay_options_change_the_drawing()
    {
        string R(Underlay u) => Convert.ToBase64String(UnderlayRenderer.RenderPng(u, Day, 200));
        var lined = Underlay.Defaults(UnderlayType.Lined);
        Assert.NotEqual(R(lined), R(lined with { LineGapMm = 10 }));
        var diary = Underlay.Defaults(UnderlayType.PictureDiary);
        Assert.NotEqual(R(diary), R(diary with { PictureRatio = 0.6f }));
        Assert.NotEqual(R(diary), R(diary with { CellMm = 22 }));
        var ms = Underlay.Defaults(UnderlayType.Manuscript);
        Assert.NotEqual(R(ms), R(ms with { LineColor = Underlay.ManuscriptGray }));
    }

    [Fact]
    public void Out_of_range_values_are_clamped()
    {
        var u = new Underlay(UnderlayType.PictureDiary, PictureRatio: 5, CellMm: float.NaN).Clamped();
        Assert.Equal(Underlay.MaxPictureRatio, u.PictureRatio);
        Assert.Equal(17.5f, u.CellMm);
        var g = new Underlay(UnderlayType.Grid, LineGapMm: 0).Clamped();
        Assert.Equal(Underlay.GapRange(UnderlayType.Grid)!.Value.Min, g.LineGapMm);
    }

    [Fact]
    public void Changing_type_keeps_paper_color()
    {
        var u = new Underlay(PaperColor: 0xFFFBF3E2).WithType(UnderlayType.Manuscript);
        Assert.Equal(0xFFFBF3E2, u.PaperColor);
        Assert.Equal(Underlay.ManuscriptRed, u.LineColor);
    }

    private static NotebookSession ThreePageSession(out Notebook nb)
    {
        nb = Notebook.CreateNew("t");
        nb.Pages.Add(nb.NewPage());
        nb.Pages.Add(nb.NewPage());
        nb.Pages[1].Strokes.Add(TestStrokes.Line(10, 50, 20));
        return new NotebookSession(nb, 1);
    }

    [Fact]
    public void Apply_to_this_page_only_keeps_ink_and_undoes()
    {
        var s = ThreePageSession(out var nb);
        var college = Underlay.Defaults(UnderlayType.College);
        s.ApplyUnderlay(college, allPages: false, asDefault: false);
        Assert.Equal(college, nb.Pages[1].Underlay);
        Assert.Equal(UnderlayType.Lined, nb.Pages[0].Underlay.Type);
        Assert.Single(nb.Pages[1].Strokes); // 필기는 그대로

        s.Editor.Undo();
        Assert.Equal(UnderlayType.Lined, nb.Pages[1].Underlay.Type);
    }

    [Fact]
    public void Apply_to_all_pages_and_default_for_new_pages()
    {
        var s = ThreePageSession(out var nb);
        var diary = Underlay.Defaults(UnderlayType.PictureDiary) with { CellMm = 12 };
        s.ApplyUnderlay(diary, allPages: true, asDefault: true);
        Assert.All(nb.Pages, p => Assert.Equal(diary, p.Underlay));

        s.AddPageAfterCurrent();
        Assert.Equal(diary, s.CurrentPage.Underlay);

        // 다른 페이지도 그 페이지에서 실행 취소된다
        s.GoTo(0, animate: false);
        s.Editor.Undo();
        Assert.Equal(UnderlayType.Lined, nb.Pages[0].Underlay.Type);
    }

    [Fact]
    public void Underlays_and_default_survive_save_and_reopen()
    {
        var (ws, nb, _) = Workspace.OpenOrRecover(NotePath("u"), Work);
        nb.Pages[0].Underlay = Underlay.Defaults(UnderlayType.PictureDiary) with { PictureRatio = 0.3f, CellMm = 12, PaperColor = 0xFFFBF3E2 };
        nb.Pages.Add(new Page { Underlay = Underlay.Defaults(UnderlayType.Manuscript) with { LineColor = Underlay.ManuscriptGray } });
        nb.DefaultUnderlay = Underlay.Defaults(UnderlayType.College) with { LineGapMm = 7 };
        ws.Pack(nb);

        var back = DnotePackage.Read(NotePath("u"));
        Assert.Equal(nb.Pages[0].Underlay, back.Pages[0].Underlay);
        Assert.Equal(nb.Pages[1].Underlay, back.Pages[1].Underlay);
        Assert.Equal(nb.DefaultUnderlay, back.DefaultUnderlay);
    }

    // ---------------- 속지 재질 ----------------

    [Fact]
    public void Paper_textures_are_deterministic_differ_and_keep_texture_on_any_color()
    {
        string R(PaperTexture t, uint color) => Convert.ToBase64String(PaperRenderer.RenderSwatchPng(t, color, 30f, 160));
        Assert.Equal(Enum.GetValues<PaperTexture>().Length, PaperTextures.All.Count); // 고르기 목록에 빠진 재질이 없음

        var all = PaperTextures.All.Select(x => R(x.Texture, 0xFFF4F1EA)).ToList();
        Assert.Equal(all.Count, all.Distinct().Count());
        Assert.Equal(R(PaperTexture.Hanji, 0xFFF4F1EA), R(PaperTexture.Hanji, 0xFFF4F1EA));

        // 질감이 있는 재질은 단색이 아니다 (색을 바꿔도)
        foreach (var color in new uint[] { 0xFFF4F1EA, 0xFFE8F0F6, 0xFFD8C3A5 })
            foreach (var (t, _, _) in PaperTextures.All.Where(x => x.Texture != PaperTexture.None))
            {
                using var bmp = Decode(PaperRenderer.RenderSwatchPng(t, color, 30f, 160));
                var distinct = new HashSet<SKColor>();
                for (var y = 10; y < 150; y += 3)
                    for (var x = 10; x < 150; x += 3)
                        distinct.Add(bmp.GetPixel(x, y));
                Assert.True(distinct.Count > 8, $"{t} on {color:X8}: {distinct.Count}");
            }
    }

    [Fact]
    public void Picking_a_texture_sets_its_color_and_changing_type_keeps_it()
    {
        var u = Underlay.Defaults(UnderlayType.Lined).WithTexture(PaperTexture.Kraft);
        Assert.Equal(PaperTexture.Kraft, u.Texture);
        Assert.Equal(PaperTextures.DefaultColor(PaperTexture.Kraft), u.PaperColor);

        var recolored = u with { PaperColor = 0xFFE8F0F6 };
        var grid = recolored.WithType(UnderlayType.Grid);
        Assert.Equal(PaperTexture.Kraft, grid.Texture);
        Assert.Equal(0xFFE8F0F6, grid.PaperColor);
    }

    [Fact]
    public void Paper_texture_survives_save_and_unknown_texture_opens_as_plain()
    {
        var (ws, nb, _) = Workspace.OpenOrRecover(NotePath("t"), Work);
        nb.Pages[0].Underlay = Underlay.Defaults(UnderlayType.Checklist).WithTexture(PaperTexture.Linen) with { PaperColor = 0xFFEEEAF4 };
        nb.DefaultUnderlay = Underlay.Defaults(UnderlayType.Blank).WithTexture(PaperTexture.Dak);
        ws.Pack(nb);
        var back = DnotePackage.Read(NotePath("t"));
        Assert.Equal(nb.Pages[0].Underlay, back.Pages[0].Underlay);
        Assert.Equal(nb.DefaultUnderlay, back.DefaultUnderlay);

        var dir = Path.Combine(_root, "future");
        Directory.CreateDirectory(Path.Combine(dir, "pages"));
        File.WriteAllText(Path.Combine(dir, "manifest.json"),
            """{ "formatVersion": 1, "id": "nb_2", "title": "다음 버전", "createdAt": "2026-12-01T00:00:00+09:00", "defaultUnderlay": "lined", "pageOrder": ["p_1"] }""");
        File.WriteAllText(Path.Combine(dir, "pages", "p_1.json"),
            """{ "id": "p_1", "date": "2026-12-01", "underlay": { "type": "lined", "lineGapMm": 10, "texture": "papyrus" }, "images": [], "inkFile": "p_1.ink" }""");
        Assert.Equal(PaperTexture.None, NotebookSerializer.Read(new DirectoryEntrySource(dir)).Pages[0].Underlay.Texture);
    }

    [Fact]
    public void Files_from_stage_two_open_with_type_defaults()
    {
        // 2단계 형식: 기본 속지는 종류 이름만, 그림일기 조절값 없음
        var dir = Path.Combine(_root, "old");
        Directory.CreateDirectory(Path.Combine(dir, "pages"));
        File.WriteAllText(Path.Combine(dir, "manifest.json"),
            """{ "formatVersion": 1, "id": "nb_1", "title": "옛 노트", "createdAt": "2026-12-01T00:00:00+09:00", "defaultUnderlay": "college", "pageOrder": ["p_1"] }""");
        File.WriteAllText(Path.Combine(dir, "pages", "p_1.json"),
            """{ "id": "p_1", "date": "2026-12-01", "underlay": { "type": "pictureDiary", "lineGapMm": 8 }, "images": [], "inkFile": "p_1.ink" }""");
        var nb = NotebookSerializer.Read(new DirectoryEntrySource(dir));
        Assert.Equal(Underlay.Defaults(UnderlayType.College), nb.DefaultUnderlay);
        Assert.Equal(0.56f, nb.Pages[0].Underlay.PictureRatio);
        Assert.Equal(new Cover(), nb.Cover); // cover.json 없음
    }

    // ---------------- 커버 ----------------

    [Fact]
    public void Cover_rendering_is_deterministic_and_styles_differ()
    {
        string R(Cover c) => Convert.ToBase64String(CoverRenderer.RenderPng(c, "일기장", 2026, 210));
        Assert.Equal(R(new Cover(CoverStyle.Leather)), R(new Cover(CoverStyle.Leather)));
        var all = Cover.Styles.Where(s => s.Style != CoverStyle.Image).Select(s => R(new Cover(s.Style))).ToList();
        Assert.Equal(all.Count, all.Distinct().Count());
        Assert.NotEqual(R(new Cover()), R(new Cover(Label: LabelPosition.Top)));
        Assert.NotEqual(R(new Cover()), R(new Cover(ShowYear: false)));
    }

    [Fact]
    public void Cover_draws_user_image()
    {
        var img = CoverRenderer.ImportImage(Png(400, 300, SKColors.Red));
        using var bmp = Decode(CoverRenderer.RenderPng(new Cover(CoverStyle.Image, Image: img, Label: LabelPosition.Bottom), "x", 2026, 210));
        var p = bmp.GetPixel(150, 40); // 라벨·책등에서 먼 곳
        Assert.True(p.Red > 200 && p.Green < 60);
    }

    [Fact]
    public void Cover_title_and_image_survive_save_and_old_image_is_removed()
    {
        var path = NotePath("c");
        var (ws, nb, _) = Workspace.OpenOrRecover(path, Work);
        var session = new NotebookSession(nb);
        var first = CoverRenderer.ImportImage(Png(100, 100, SKColors.Blue));
        session.SetCover(new Cover(CoverStyle.Image, LabelColor: 0xFF2B2B2B, Label: LabelPosition.Top, ShowYear: false, Year: 2025, Image: first));
        session.Rename("여행 일기");
        ws.Pack(nb);

        var second = CoverRenderer.ImportImage(Png(100, 100, SKColors.Green));
        session.SetCover(nb.Cover with { Image = second });
        ws.Pack(nb);

        using (var zip = ZipFile.OpenRead(path))
        {
            var coverFiles = zip.Entries.Where(e => e.FullName.StartsWith("cover/")).Select(e => e.FullName).ToList();
            Assert.Equal(["cover/cover.json", "cover/" + second.Name], coverFiles.Order().ToList());
        }

        var back = DnotePackage.Read(path);
        Assert.Equal("여행 일기", back.Title);
        Assert.Equal(CoverStyle.Image, back.Cover.Style);
        Assert.Equal(LabelPosition.Top, back.Cover.Label);
        Assert.False(back.Cover.ShowYear);
        Assert.Equal(2025, back.CoverYear);
        Assert.Equal(second.Data, back.Cover.Image!.Data);

        var entry = Assert.Single(new NotebookLibrary(Path.GetDirectoryName(path)!, Work).List());
        Assert.Equal("여행 일기", entry.Title);
        Assert.Equal(CoverStyle.Image, entry.Cover.Style);
    }

    [Fact]
    public void Broken_cover_falls_back_to_default()
    {
        var path = NotePath("b");
        var (ws, nb, _) = Workspace.OpenOrRecover(path, Work);
        nb.Cover = new Cover(CoverStyle.Image, Image: CoverRenderer.ImportImage(Png(50, 50, SKColors.Red)));
        ws.Pack(nb);
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Update))
            zip.Entries.First(e => e.FullName.StartsWith("cover/img_")).Delete();
        Assert.Equal(CoverStyle.Solid, DnotePackage.Read(path).Cover.Style); // 이미지가 없으면 단색

        using (var zip = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            zip.GetEntry(DnoteEntries.Cover)!.Delete();
            using var w = zip.CreateEntry(DnoteEntries.Cover).Open();
            w.Write(Encoding.UTF8.GetBytes("{ not json"));
        }
        Assert.Equal(new Cover(), DnotePackage.Read(path).Cover);
    }
}
