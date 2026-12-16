using MyNote.Core.Model;
using SkiaSharp;

namespace MyNote.Core.Rendering;

/// <summary>
/// 기획서 3.4: 갤러리·파일의 PNG·JPG·WEBP를 노트에 넣을 형태로 바꾼다.
/// - 사진의 EXIF 방향을 반영해 똑바로 세운다.
/// - 긴 변이 2480px(A4 긴 변 기준 약 210dpi)보다 크면 줄인다.
/// - WebP로 저장한다.
/// </summary>
public static class ImageImport
{
    public const int MaxLongSidePx = 2480;
    public const int WebpQuality = 90;

    public static ImageAsset Import(byte[] data)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(data)) ?? throw new InvalidDataException("지원하지 않는 이미지 형식입니다. (PNG, JPG, WEBP)");
        using var source = SKBitmap.Decode(codec) ?? throw new InvalidDataException("이미지를 읽을 수 없습니다.");

        var origin = codec.EncodedOrigin;
        var swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var ow = swap ? source.Height : source.Width; // 똑바로 세운 크기
        var oh = swap ? source.Width : source.Height;
        var scale = MathF.Min(1f, (float)MaxLongSidePx / Math.Max(ow, oh));
        var tw = Math.Max(1, (int)MathF.Round(ow * scale));
        var th = Math.Max(1, (int)MathF.Round(oh * scale));

        using var surface = SKSurface.Create(new SKImageInfo(tw, th, SKColorType.Rgba8888, SKAlphaType.Premul))
                            ?? throw new InvalidOperationException("이미지 변환용 화면을 만들 수 없습니다.");
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        canvas.Scale((float)tw / ow, (float)th / oh);
        ApplyOrigin(canvas, origin, ow, oh);
        using (var img = SKImage.FromBitmap(source))
            canvas.DrawImage(img, 0, 0, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));

        using var snapshot = surface.Snapshot();
        using var encoded = snapshot.Encode(SKEncodedImageFormat.Webp, WebpQuality);
        var name = "img_" + Guid.NewGuid().ToString("N")[..8] + ".webp";
        return new ImageAsset(name, encoded.ToArray(), tw, th);
    }

    /// <summary>EXIF 방향(1~8)대로 원본 좌표를 똑바로 세운 좌표(ow × oh)로 옮긴다.</summary>
    private static void ApplyOrigin(SKCanvas c, SKEncodedOrigin origin, int ow, int oh)
    {
        switch (origin)
        {
            case SKEncodedOrigin.TopRight: c.Translate(ow, 0); c.Scale(-1, 1); break;
            case SKEncodedOrigin.BottomRight: c.Translate(ow, oh); c.RotateDegrees(180); break;
            case SKEncodedOrigin.BottomLeft: c.Translate(0, oh); c.Scale(1, -1); break;
            case SKEncodedOrigin.LeftTop: c.Scale(-1, 1); c.RotateDegrees(90); break;
            case SKEncodedOrigin.RightTop: c.Translate(ow, 0); c.RotateDegrees(90); break;
            case SKEncodedOrigin.RightBottom: c.Translate(ow, oh); c.Scale(1, -1); c.RotateDegrees(90); break;
            case SKEncodedOrigin.LeftBottom: c.Translate(0, oh); c.RotateDegrees(-90); break;
        }
    }

    /// <summary>처음 넣을 때 크기·위치: 가로 120mm·세로 150mm 안에 맞춰 지정한 점 가운데에.</summary>
    public static ImagePlacement InitialPlacement(ImageAsset asset, SKPoint centerMm)
    {
        const float maxW = 120f, maxH = 150f;
        var aspect = (float)asset.PixelWidth / asset.PixelHeight;
        var w = maxW;
        var h = w / aspect;
        if (h > maxH)
        {
            h = maxH;
            w = h * aspect;
        }
        return ImagePlacement.FromCenter(centerMm, w, h, 0f);
    }
}
