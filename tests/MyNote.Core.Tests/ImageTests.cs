using System.IO.Compression;
using MyNote.Core.Editing;
using MyNote.Core.Geometry;
using MyNote.Core.Model;
using MyNote.Core.Rendering;
using MyNote.Core.Storage;
using SkiaSharp;

namespace MyNote.Core.Tests;

public sealed class ImageTests : IDisposable
{
    private const int W = 1000, H = 1414;
    private static readonly PageLayout Layout = PageLayout.Fit(W, H, 0);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mynote_img_" + Guid.NewGuid().ToString("N")[..8]);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* 무시 */ }
    }

    /// <summary>왼쪽 절반 빨강, 오른쪽 절반 파랑인 PNG.</summary>
    private static byte[] MakePng(int w, int h, SKEncodedImageFormat format = SKEncodedImageFormat.Png)
    {
        using var surface = SKSurface.Create(new SKImageInfo(w, h));
        surface.Canvas.Clear(SKColors.Blue);
        using var red = new SKPaint { Color = SKColors.Red };
        surface.Canvas.DrawRect(0, 0, w / 2f, h, red);
        using var img = surface.Snapshot();
        using var data = img.Encode(format, 95);
        return data.ToArray();
    }

    private static EditorSession NewSession()
    {
        var s = new EditorSession();
        using var surface = SKSurface.Create(new SKImageInfo(W, H));
        s.Render(surface.Canvas, W, H, 0);
        return s;
    }

    private static void Drag(EditorSession s, SKPoint fromMm, SKPoint toMm, PointerKind kind = PointerKind.Pen)
    {
        var a = Layout.ToPx(fromMm.X, fromMm.Y);
        var b = Layout.ToPx(toMm.X, toMm.Y);
        Assert.True(s.PointerDown(kind, a.X, a.Y, 0, 0.5f));
        s.PointerMove((a.X + b.X) / 2, (a.Y + b.Y) / 2, 8, 0.5f);
        s.PointerMove(b.X, b.Y, 16, 0.5f);
        s.PointerUp();
    }

    private static void AssertNear(float expected, float actual, float tol = 0.05f) =>
        Assert.InRange(actual, expected - tol, expected + tol);

    // ---------------- 가져오기 ----------------

    [Fact]
    public void Import_shrinks_large_images_and_keeps_aspect()
    {
        var asset = ImageImport.Import(MakePng(4000, 2000));
        Assert.Equal(ImageImport.MaxLongSidePx, asset.PixelWidth);
        Assert.Equal(1240, asset.PixelHeight);
        Assert.EndsWith(".webp", asset.Name);
        Assert.True(DnoteEntries.IsSafeAssetName(asset.Name));

        using var codec = SKCodec.Create(new SKMemoryStream(asset.Data));
        Assert.Equal(SKEncodedImageFormat.Webp, codec.EncodedFormat);

        // 내용도 그대로 (왼쪽 빨강, 오른쪽 파랑)
        using var bmp = SKBitmap.Decode(asset.Data);
        Assert.True(bmp.GetPixel(100, 600).Red > 200);
        Assert.True(bmp.GetPixel(2300, 600).Blue > 200);
    }

    [Fact]
    public void Import_keeps_small_images_and_accepts_jpeg()
    {
        var asset = ImageImport.Import(MakePng(300, 200, SKEncodedImageFormat.Jpeg));
        Assert.Equal((300, 200), (asset.PixelWidth, asset.PixelHeight));
    }

    [Fact]
    public void Import_rejects_non_images()
    {
        Assert.Throws<InvalidDataException>(() => ImageImport.Import("hello"u8.ToArray()));
    }

    [Fact]
    public void Initial_placement_fits_in_box_and_is_centered()
    {
        var asset = ImageImport.Import(MakePng(400, 1000)); // 세로로 긴 사진
        var p = ImageImport.InitialPlacement(asset, new SKPoint(105, 148.5f));
        AssertNear(150, p.H);
        AssertNear(60, p.W);
        AssertNear(105, p.Center.X);
        AssertNear(148.5f, p.Center.Y);
    }

    // ---------------- 기하 ----------------

    [Fact]
    public void Contains_respects_rotation()
    {
        var p = new ImagePlacement(0, 40, 100, 20, 90); // 가운데 (50,50), 세워져서 세로 100
        Assert.True(ImageGeometry.Contains(p, new SKPoint(50, 5)));
        Assert.False(ImageGeometry.Contains(p, new SKPoint(5, 50)));
    }

    [Fact]
    public void Resize_from_corner_keeps_opposite_corner_and_aspect()
    {
        var p = new ImagePlacement(10, 10, 40, 20, 30);
        var fixedCorner = ImageGeometry.Corner(p, 0);
        var dragged = ImageGeometry.Corner(p, 2);
        var c = p.Center;
        var target = new SKPoint(c.X + (dragged.X - c.X) * 3f, c.Y + (dragged.Y - c.Y) * 3f); // 고정점에서 두 배 거리

        var r = ImageGeometry.ResizeFromCorner(p, 2, target);
        AssertNear(80, r.W);
        AssertNear(40, r.H);
        AssertNear(30, r.Rotation);
        var after = ImageGeometry.Corner(r, 0);
        AssertNear(fixedCorner.X, after.X);
        AssertNear(fixedCorner.Y, after.Y);
    }

    [Fact]
    public void Resize_never_collapses_or_flips()
    {
        var p = new ImagePlacement(10, 10, 40, 20, 0);
        var r = ImageGeometry.ResizeFromCorner(p, 2, new SKPoint(0, 0)); // 반대쪽 너머로 끌어도
        Assert.True(r.H >= ImageGeometry.MinSizeMm - 0.01f);
        AssertNear(2f, r.W / r.H);
    }

    [Fact]
    public void Rotate_snaps_to_right_angles()
    {
        var p = new ImagePlacement(0, 0, 20, 20, 0); // 가운데 (10,10)
        AssertNear(90, ImageGeometry.RotateToward(p, new SKPoint(40, 11)).Rotation); // 2° 벗어나도 90°
        AssertNear(45, ImageGeometry.RotateToward(p, new SKPoint(30, -10)).Rotation, 0.5f);
        AssertNear(0, ImageGeometry.RotateToward(p, new SKPoint(11, -30)).Rotation);
    }

    // ---------------- 편집 모드 ----------------

    [Fact]
    public void Insert_selects_image_and_switches_to_image_mode()
    {
        var s = NewSession();
        var img = s.InsertImage(MakePng(800, 600));
        Assert.Same(img, s.SelectedImage);
        Assert.Equal(Tool.Image, s.Tools.ActiveTool);
        Assert.Single(s.Page.Images);

        s.Undo();
        Assert.Empty(s.Page.Images);
        Assert.Null(s.SelectedImage);
        s.Redo();
        Assert.Single(s.Page.Images);
    }

    [Fact]
    public void Pen_in_image_mode_moves_image_without_drawing_and_undo_restores()
    {
        var s = NewSession();
        var img = s.InsertImage(MakePng(800, 600));
        var before = img.Placement;
        var c = before.Center;

        Drag(s, c, new SKPoint(c.X + 20, c.Y - 10));
        Assert.Empty(s.Page.Strokes);
        AssertNear(before.X + 20, img.Placement.X, 0.3f);
        AssertNear(before.Y - 10, img.Placement.Y, 0.3f);

        s.Undo();
        Assert.Equal(before, img.Placement);
        Assert.Single(s.Page.Images); // 이동만 되돌린다
    }

    [Fact]
    public void Finger_moves_image_but_finger_outside_falls_through()
    {
        var s = NewSession();
        var img = s.InsertImage(MakePng(800, 600));
        var c = img.Placement.Center;
        Drag(s, c, new SKPoint(c.X + 5, c.Y), PointerKind.Touch);
        AssertNear(c.X + 5, img.Placement.Center.X, 0.3f);

        var outside = Layout.ToPx(5, 5);
        Assert.False(s.PointerDown(PointerKind.Touch, outside.X, outside.Y, 0, 1f)); // 넘김에 쓰도록
        Assert.Null(s.SelectedImage); // 빈 곳을 누르면 선택 해제
    }

    [Fact]
    public void Corner_handle_resizes_and_brush_mode_clears_selection()
    {
        var s = NewSession();
        var img = s.InsertImage(MakePng(800, 600));
        var w0 = img.Placement.W;
        var corner = ImageGeometry.Corner(img.Placement, 2);
        Drag(s, corner, new SKPoint(corner.X + 12, corner.Y + 9));
        Assert.True(img.Placement.W > w0 + 5);

        s.Tools.SelectBrush(BrushKind.BallPen);
        Assert.Null(s.SelectedImage);
    }

    [Fact]
    public void Delete_selected_image_can_be_undone()
    {
        var s = NewSession();
        s.InsertImage(MakePng(800, 600));
        s.DeleteSelectedImage();
        Assert.Empty(s.Page.Images);
        s.Undo();
        Assert.Single(s.Page.Images);
    }

    [Fact]
    public void Images_render_under_ink()
    {
        var s = NewSession();
        var img = s.InsertImage(MakePng(800, 600));
        img.Placement = new ImagePlacement(20, 20, 100, 75, 0);
        s.Tools.SelectBrush(BrushKind.BallPen);
        var a = Layout.ToPx(30, 40);
        var b = Layout.ToPx(110, 40);
        s.PointerDown(PointerKind.Pen, a.X, a.Y, 0, 1f);
        for (var i = 1; i <= 10; i++) s.PointerMove(a.X + (b.X - a.X) * i / 10, a.Y, i * 8, 1f);
        s.PointerUp();

        using var surface = SKSurface.Create(new SKImageInfo(W, H));
        s.Render(surface.Canvas, W, H, 0);
        using var snap = surface.Snapshot();
        using var bmp = SKBitmap.FromImage(snap);
        var onInk = Layout.ToPx(50, 40);
        var onImage = Layout.ToPx(50, 70);
        Assert.True(bmp.GetPixel((int)onInk.X, (int)onInk.Y).Red < 80);   // 검은 펜이 위
        Assert.True(bmp.GetPixel((int)onImage.X, (int)onImage.Y).Red > 200); // 빨간 이미지
    }

    // ---------------- 저장 ----------------

    [Fact]
    public void Images_survive_save_and_reopen_and_share_one_asset()
    {
        var path = Path.Combine(_root, "notes", "img.dnote");
        var work = Path.Combine(_root, "work");
        var (ws, nb, _) = Workspace.OpenOrRecover(path, work);

        var asset = ImageImport.Import(MakePng(640, 480));
        nb.Pages[0].Images.Add(new PageImage(asset, new ImagePlacement(10, 20, 64, 48, 15)));
        nb.Pages[0].Images.Add(new PageImage(asset, new ImagePlacement(100, 120, 32, 24, 0)));
        nb.Pages[0].MarkChanged();
        ws.Pack(nb);

        using (var zip = ZipFile.OpenRead(path))
            Assert.Single(zip.Entries, e => e.FullName.StartsWith("assets/"));

        var back = DnotePackage.Read(path);
        var imgs = back.Pages[0].Images;
        Assert.Equal(2, imgs.Count);
        Assert.Equal(new ImagePlacement(10, 20, 64, 48, 15), imgs[0].Placement);
        Assert.Same(imgs[0].Asset, imgs[1].Asset);
        Assert.Equal(asset.Data, imgs[0].Asset.Data);
    }

    [Fact]
    public void Unused_assets_are_removed_on_pack_and_restored_by_undo()
    {
        var path = Path.Combine(_root, "notes", "gc.dnote");
        var work = Path.Combine(_root, "work");
        var (ws, nb, _) = Workspace.OpenOrRecover(path, work);
        var session = new NotebookSession(nb);
        var editor = session.Editor;
        using (var surface = SKSurface.Create(new SKImageInfo(W, H))) editor.Render(surface.Canvas, W, H, 0);

        editor.InsertImage(MakePng(300, 300));
        ws.Pack(nb);
        editor.DeleteSelectedImage();
        ws.Pack(nb);
        using (var zip = ZipFile.OpenRead(path))
            Assert.DoesNotContain(zip.Entries, e => e.FullName.StartsWith("assets/"));

        editor.Undo();
        ws.Pack(nb);
        Assert.Single(DnotePackage.Read(path).Pages[0].Images);
    }

    [Fact]
    public void Missing_or_unsafe_asset_skips_only_that_image()
    {
        var path = Path.Combine(_root, "notes", "bad.dnote");
        var work = Path.Combine(_root, "work");
        var (ws, nb, _) = Workspace.OpenOrRecover(path, work);
        nb.Pages[0].Images.Add(new PageImage(ImageImport.Import(MakePng(50, 50)), new ImagePlacement(1, 1, 10, 10, 0)));
        nb.Pages[0].MarkChanged();
        ws.Pack(nb);

        // page json의 asset 이름을 경로 문자로 바꾸고, 존재하지 않는 이미지도 하나 추가
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Update))
        {
            var entry = zip.GetEntry(DnoteEntries.PageJson(nb.Pages[0].Id))!;
            string json;
            using (var r = new StreamReader(entry.Open())) json = r.ReadToEnd();
            var name = nb.Pages[0].Images[0].Asset.Name;
            json = json.Replace("\"images\": [", $"\"images\": [ {{ \"asset\": \"../../evil.webp\", \"w\": 5, \"h\": 5 }}, {{ \"asset\": \"img_missing.webp\", \"w\": 5, \"h\": 5 }},");
            entry.Delete();
            using var w = new StreamWriter(zip.CreateEntry(DnoteEntries.PageJson(nb.Pages[0].Id)).Open());
            w.Write(json);
        }

        var back = DnotePackage.Read(path);
        Assert.Single(back.Pages[0].Images);
    }
}
