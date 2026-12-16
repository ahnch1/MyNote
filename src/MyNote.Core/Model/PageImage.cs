using SkiaSharp;

namespace MyNote.Core.Model;

/// <summary>
/// 노트 파일 안에 복사해 둔 이미지 (assets/img_{id}.webp). 원본을 지워도 노트는 유지된다.
/// 한 번 만들면 바뀌지 않으므로 여러 페이지가 같은 자산을 가리켜도 된다.
/// </summary>
public sealed class ImageAsset
{
    private SKImage? _image;

    public ImageAsset(string name, byte[] data, int pixelWidth, int pixelHeight)
    {
        Name = name;
        Data = data;
        PixelWidth = pixelWidth;
        PixelHeight = pixelHeight;
    }

    /// <summary>assets/ 안의 파일 이름 (예: img_1a2b3c4d.webp)</summary>
    public string Name { get; }

    /// <summary>인코딩된 파일 내용</summary>
    public byte[] Data { get; }

    public int PixelWidth { get; }
    public int PixelHeight { get; }

    /// <summary>처음 그릴 때 디코딩한다.</summary>
    public SKImage Image => _image ??= SKImage.FromEncodedData(Data) ?? throw new InvalidDataException($"이미지를 읽을 수 없습니다: {Name}");

    public static ImageAsset FromFile(string name, byte[] data)
    {
        using var codec = SKCodec.Create(new SKMemoryStream(data)) ?? throw new InvalidDataException($"이미지를 읽을 수 없습니다: {name}");
        return new ImageAsset(name, data, codec.Info.Width, codec.Info.Height);
    }
}

/// <summary>
/// 페이지 위 이미지 배치 (mm). X·Y는 회전 전 사각형의 왼쪽 위, 회전은 가운데를 기준으로 한 각도(도).
/// 실행 취소를 위해 바꿀 수 없는 값으로 둔다.
/// </summary>
public readonly record struct ImagePlacement(float X, float Y, float W, float H, float Rotation)
{
    public SKPoint Center => new(X + W / 2f, Y + H / 2f);

    public static ImagePlacement FromCenter(SKPoint c, float w, float h, float rotation) =>
        new(c.X - w / 2f, c.Y - h / 2f, w, h, rotation);
}

public sealed class PageImage(ImageAsset asset, ImagePlacement placement)
{
    public ImageAsset Asset { get; } = asset;
    public ImagePlacement Placement { get; set; } = placement;
}
