using MyNote.Core.Geometry;
using MyNote.Core.Model;
using SkiaSharp;

namespace MyNote.Core.Rendering;

/// <summary>
/// 노트북 커버 (기획서 6.1). 페이지와 같은 A4 비율의 mm 좌표(210×297)로 그리므로 크기와 상관없이 모양이 같다.
/// 가죽·천 질감은 고정 시드 난수로 그려 기기마다 같다.
/// </summary>
public static class CoverRenderer
{
    private const float W = Page.WidthMm, H = Page.HeightMm, Spine = 14f;
    private static readonly SKSamplingOptions Sampling = new(SKFilterMode.Linear, SKMipmapMode.Linear);

    public static void Draw(SKCanvas c, Cover cover, string title, int year)
    {
        c.Save();
        using (var clip = new SKPathBuilder())
        {
            clip.AddRoundRect(new SKRoundRect(new SKRect(0, 0, W, H), 4f));
            using var p = clip.Detach();
            c.ClipPath(p, antialias: true);
        }

        var baseColor = new SKColor(cover.Color);
        var pattern = new SKColor(cover.PatternColor);
        using (var fill = new SKPaint { Color = baseColor })
            c.DrawRect(0, 0, W, H, fill);

        switch (cover.Style)
        {
            case CoverStyle.Stripe: Stripes(c, pattern); break;
            case CoverStyle.Dot: Dots(c, pattern); break;
            case CoverStyle.Check: Check(c, pattern); break;
            case CoverStyle.Leather: Leather(c, baseColor); break;
            case CoverStyle.Cloth: Cloth(c, baseColor); break;
            case CoverStyle.Image when cover.Image is { } img: CoverImage(c, img.Image); break;
        }

        SpineShade(c);
        Label(c, cover, title, year);
        c.Restore();
    }

    // ---------------- 무늬 ----------------

    private static void Stripes(SKCanvas c, SKColor color)
    {
        using var p = new SKPaint { Color = color.WithAlpha(150), IsAntialias = true };
        for (var x = Spine + 6f; x < W; x += 16f) c.DrawRect(x, 0, 6f, H, p);
    }

    private static void Dots(SKCanvas c, SKColor color)
    {
        using var p = new SKPaint { Color = color.WithAlpha(190), IsAntialias = true };
        var row = 0;
        for (var y = 8f; y < H + 6f; y += 13f, row++)
            for (var x = Spine + (row % 2 == 0 ? 6f : 12.5f); x < W + 6f; x += 13f)
                c.DrawCircle(x, y, 2.6f, p);
    }

    // 깅엄 체크: 반투명 가로·세로 띠가 겹치는 곳이 더 진해진다
    private static void Check(SKCanvas c, SKColor color)
    {
        using var p = new SKPaint { Color = color.WithAlpha(95) };
        for (var x = Spine; x < W; x += 20f) c.DrawRect(x, 0, 10f, H, p);
        for (var y = 0f; y < H; y += 20f) c.DrawRect(Spine, y, W, 10f, p);
    }

    /// <summary>가죽: 잔 주름 알갱이, 가장자리 어둡게, 바느질 선.</summary>
    private static void Leather(SKCanvas c, SKColor baseColor)
    {
        var rng = new Rng(20261216);
        using var dark = new SKPathBuilder();
        using var light = new SKPathBuilder();
        for (var i = 0; i < 9000; i++)
        {
            var x = rng.NextFloat() * W;
            var y = rng.NextFloat() * H;
            var r = 0.25f + rng.NextFloat() * 0.65f;
            (rng.NextFloat() < 0.6f ? dark : light).AddCircle(x, y, r);
        }
        using (var dp = dark.Detach())
        using (var paint = new SKPaint { Color = SKColors.Black.WithAlpha(34), IsAntialias = true })
            c.DrawPath(dp, paint);
        using (var lp = light.Detach())
        using (var paint = new SKPaint { Color = SKColors.White.WithAlpha(20), IsAntialias = true })
            c.DrawPath(lp, paint);

        Vignette(c, 90);

        using var stitch = new SKPaint
        {
            Color = Lighten(baseColor, 0.45f).WithAlpha(200),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 0.7f,
            IsAntialias = true,
            PathEffect = SKPathEffect.CreateDash([3.2f, 2.2f], 0),
        };
        c.DrawRoundRect(new SKRect(Spine + 5f, 6f, W - 6f, H - 6f), 3f, 3f, stitch);
    }

    /// <summary>천: 가로·세로 실이 엇갈린 결과 약간의 얼룩.</summary>
    private static void Cloth(SKCanvas c, SKColor baseColor)
    {
        using var warp = new SKPaint { Color = SKColors.Black.WithAlpha(24), StrokeWidth = 0.35f };
        using var weft = new SKPaint { Color = SKColors.White.WithAlpha(22), StrokeWidth = 0.35f };
        for (var y = 0.4f; y < H; y += 0.9f) c.DrawLine(0, y, W, y, warp);
        for (var x = 0.4f; x < W; x += 0.9f) c.DrawLine(x, 0, x, H, weft);

        var rng = new Rng(7);
        using var slub = new SKPaint { Color = SKColors.Black.WithAlpha(18), StrokeWidth = 0.5f, IsAntialias = true };
        for (var i = 0; i < 260; i++)
        {
            var x = rng.NextFloat() * W;
            var y = rng.NextFloat() * H;
            c.DrawLine(x, y, x + 3f + rng.NextFloat() * 8f, y, slub);
        }
        Vignette(c, 50);
    }

    /// <summary>사용자 이미지: 비율을 유지한 채 커버를 꽉 채우고 넘치는 부분은 자른다.</summary>
    private static void CoverImage(SKCanvas c, SKImage img)
    {
        var scale = MathF.Max(W / img.Width, H / img.Height);
        var w = img.Width * scale;
        var h = img.Height * scale;
        c.DrawImage(img, new SKRect((W - w) / 2f, (H - h) / 2f, (W + w) / 2f, (H + h) / 2f), Sampling);
    }

    private static void Vignette(SKCanvas c, byte alpha)
    {
        using var shader = SKShader.CreateRadialGradient(new SKPoint(W / 2f, H / 2f), H * 0.75f,
            [SKColors.Transparent, SKColors.Black.WithAlpha(alpha)], [0.55f, 1f], SKShaderTileMode.Clamp);
        using var p = new SKPaint { Shader = shader };
        c.DrawRect(0, 0, W, H, p);
    }

    /// <summary>책등: 왼쪽 띠를 어둡게, 접히는 곳에 밝은 선.</summary>
    private static void SpineShade(SKCanvas c)
    {
        using var shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(Spine, 0),
            [SKColors.Black.WithAlpha(90), SKColors.Black.WithAlpha(30)], SKShaderTileMode.Clamp);
        using var p = new SKPaint { Shader = shader };
        c.DrawRect(0, 0, Spine, H, p);
        using var hinge = new SKPaint { Color = SKColors.White.WithAlpha(45), StrokeWidth = 0.6f, IsAntialias = true };
        c.DrawLine(Spine + 0.4f, 0, Spine + 0.4f, H, hinge);
    }

    // ---------------- 라벨 ----------------

    private static void Label(SKCanvas c, Cover cover, string title, int year)
    {
        var cx = Spine + (W - Spine) / 2f;
        var cy = cover.Label switch { LabelPosition.Top => 62f, LabelPosition.Bottom => 228f, _ => 138f };
        const float plateW = 150f, maxTextW = 132f;
        var plateH = cover.ShowYear ? 50f : 36f;
        var plate = new SKRect(cx - plateW / 2f, cy - plateH / 2f, cx + plateW / 2f, cy + plateH / 2f);
        var labelColor = new SKColor(cover.LabelColor);

        // 사진·무늬 위에서도 읽히도록 라벨 바탕을 깐다. 글자색이 밝으면 어두운 바탕, 어두우면 밝은 바탕.
        var lightText = labelColor.Red * 0.3f + labelColor.Green * 0.59f + labelColor.Blue * 0.11f > 140f;
        if (cover.Style is not (CoverStyle.Solid or CoverStyle.Leather or CoverStyle.Cloth))
        {
            using var bg = new SKPaint { Color = (lightText ? SKColors.Black.WithAlpha(110) : SKColors.White.WithAlpha(190)), IsAntialias = true };
            c.DrawRoundRect(plate, 3f, 3f, bg);
        }
        using var frame = new SKPaint { Color = labelColor.WithAlpha(170), Style = SKPaintStyle.Stroke, StrokeWidth = 0.7f, IsAntialias = true };
        c.DrawRoundRect(plate, 3f, 3f, frame);
        var inner = plate;
        inner.Inflate(-2.2f, -2.2f);
        frame.StrokeWidth = 0.35f;
        c.DrawRoundRect(inner, 2f, 2f, frame);

        using var text = new SKPaint { Color = labelColor, IsAntialias = true };
        using var font = new SKFont(Fonts.Bold, 14f) { Subpixel = true };
        var t = string.IsNullOrWhiteSpace(title) ? "새 노트" : title.Trim();
        while (font.Size > 7f && font.MeasureText(t) > maxTextW) font.Size -= 0.5f;
        t = Ellipsize(t, font, maxTextW);
        var titleY = cover.ShowYear ? cy + 1f : cy + font.Size * 0.36f;
        c.DrawText(t, cx, titleY, SKTextAlign.Center, font, text);

        if (cover.ShowYear)
        {
            using var yf = new SKFont(Fonts.Regular, 6.5f);
            c.DrawText(year.ToString(), cx, cy + 16f, SKTextAlign.Center, yf, text);
        }
    }

    private static string Ellipsize(string s, SKFont font, float maxW)
    {
        if (font.MeasureText(s) <= maxW) return s;
        while (s.Length > 1 && font.MeasureText(s + "…") > maxW) s = s[..^1];
        return s + "…";
    }

    private static SKColor Lighten(SKColor c, float t) => new(
        (byte)(c.Red + (255 - c.Red) * t), (byte)(c.Green + (255 - c.Green) * t), (byte)(c.Blue + (255 - c.Blue) * t));

    // ---------------- 출력 ----------------

    /// <summary>책장·표지 편집 화면용 PNG (배경 투명, 모서리 둥글게).</summary>
    public static byte[] RenderPng(Cover cover, string title, int year, int widthPx)
    {
        var scale = widthPx / W;
        var heightPx = (int)MathF.Ceiling(H * scale);
        using var surface = SKSurface.Create(new SKImageInfo(widthPx, heightPx, SKColorType.Rgba8888, SKAlphaType.Premul));
        surface.Canvas.Clear(SKColors.Transparent);
        surface.Canvas.Scale(scale);
        Draw(surface.Canvas, cover, title, year);
        using var img = surface.Snapshot();
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>커버로 쓸 사용자 이미지: 줄이고 방향을 바로잡아 WebP로.</summary>
    public static ImageAsset ImportImage(byte[] data) => ImageImport.Import(data);
}
