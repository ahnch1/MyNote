using MyNote.Core.Model;
using SkiaSharp;

namespace MyNote.Core.Rendering;

/// <summary>
/// PDF·PNG 내보내기 (기획서 3.7, 8장 6·9단계). 화면과 같은 PageRenderer.DrawPage로 그린다.
/// 속지를 넣으면 언더레이 + 재질(색) + 이미지 + 필기, 빼면 이미지 + 필기만 (PNG는 배경 투명, PDF는 흰 배경).
/// </summary>
public static class PageExporter
{
    /// <summary>A4 한 쪽 = 595×842 pt (1 pt = 1/72 inch).</summary>
    private const float PtPerMm = 72f / 25.4f;

    public const int DefaultPngDpi = 200;

    private static readonly SKPaint WhitePaint = new() { Color = SKColors.White, Style = SKPaintStyle.Fill };

    /// <summary>
    /// 페이지들을 A4 PDF로 쓴다. 획·속지는 벡터로 들어가고, 질감·입자처럼 레이어를 쓰는 부분은 Skia가 알아서 처리한다.
    /// </summary>
    public static void WritePdf(IReadOnlyList<Page> pages, Stream output, string title, bool includePaper = true)
    {
        if (pages.Count == 0) throw new ArgumentException("내보낼 페이지가 없습니다.", nameof(pages));
        var meta = new SKDocumentPdfMetadata
        {
            Title = title,
            Creator = "MyNote",
            Producer = "MyNote",
            Creation = DateTime.Now,
            Modified = DateTime.Now,
            RasterDpi = 300,
        };
        using var wstream = new SKManagedWStream(output);
        using var doc = SKDocument.CreatePdf(wstream, meta) ?? throw new InvalidOperationException("PDF를 만들 수 없습니다.");
        foreach (var page in pages)
        {
            var canvas = doc.BeginPage(Page.WidthMm * PtPerMm, Page.HeightMm * PtPerMm);
            canvas.Scale(PtPerMm);
            if (!includePaper) canvas.DrawRect(new SKRect(0, 0, Page.WidthMm, Page.HeightMm), WhitePaint);
            PageRenderer.DrawPage(canvas, page, includePaper);
            doc.EndPage();
        }
        doc.Close();
    }

    /// <summary>PNG 크기 (픽셀)</summary>
    public static SKSizeI PngSize(int dpi) => new(
        (int)MathF.Round(Page.WidthMm / 25.4f * dpi),
        (int)MathF.Round(Page.HeightMm / 25.4f * dpi));

    public static byte[] RenderPng(Page page, int dpi = DefaultPngDpi, bool includePaper = true)
    {
        var size = PngSize(dpi);
        using var surface = SKSurface.Create(new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul))
            ?? throw new InvalidOperationException("이미지를 만들 수 없습니다.");
        var canvas = surface.Canvas;
        canvas.Clear(includePaper ? SKColors.White : SKColors.Transparent);
        canvas.Scale(size.Width / Page.WidthMm);
        PageRenderer.DrawPage(canvas, page, includePaper);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>파일 이름에 쓸 수 없는 문자를 바꾼다.</summary>
    public static string SafeFileName(string name)
    {
        var bad = Path.GetInvalidFileNameChars();
        var s = new string(name.Trim().Select(c => bad.Contains(c) ? '_' : c).ToArray());
        return string.IsNullOrWhiteSpace(s) ? "노트" : s;
    }

    /// <summary>"제목_003.png" 처럼 쪽 번호를 붙인 이름 (모든 페이지 PNG 내보내기).</summary>
    public static string PngFileName(string title, int pageNumber, int pageCount) =>
        $"{SafeFileName(title)}_{pageNumber.ToString().PadLeft(Math.Max(2, pageCount.ToString().Length), '0')}.png";
}
