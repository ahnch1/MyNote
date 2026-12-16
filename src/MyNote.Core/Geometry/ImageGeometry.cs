using MyNote.Core.Model;
using SkiaSharp;

namespace MyNote.Core.Geometry;

/// <summary>회전한 이미지 사각형의 판정과 변형 (mm).</summary>
public static class ImageGeometry
{
    public const float MinSizeMm = 5f;

    /// <summary>모서리 순서: 왼쪽 위, 오른쪽 위, 오른쪽 아래, 왼쪽 아래 (회전 전 기준)</summary>
    private static readonly (float Sx, float Sy)[] CornerSigns = [(-1, -1), (1, -1), (1, 1), (-1, 1)];

    public static SKPoint ToLocal(ImagePlacement p, SKPoint world)
    {
        var c = p.Center;
        return Rotate(new SKPoint(world.X - c.X, world.Y - c.Y), -p.Rotation);
    }

    public static SKPoint ToWorld(ImagePlacement p, SKPoint local)
    {
        var c = p.Center;
        var r = Rotate(local, p.Rotation);
        return new SKPoint(c.X + r.X, c.Y + r.Y);
    }

    public static bool Contains(ImagePlacement p, SKPoint world, float marginMm = 0f)
    {
        var l = ToLocal(p, world);
        return MathF.Abs(l.X) <= p.W / 2f + marginMm && MathF.Abs(l.Y) <= p.H / 2f + marginMm;
    }

    public static SKPoint Corner(ImagePlacement p, int i) =>
        ToWorld(p, new SKPoint(CornerSigns[i].Sx * p.W / 2f, CornerSigns[i].Sy * p.H / 2f));

    /// <summary>회전 손잡이: 위쪽 가운데에서 offsetMm만큼 바깥.</summary>
    public static SKPoint RotateHandle(ImagePlacement p, float offsetMm) => ToWorld(p, new SKPoint(0, -p.H / 2f - offsetMm));

    public static ImagePlacement Move(ImagePlacement p, float dx, float dy) => p with { X = p.X + dx, Y = p.Y + dy };

    /// <summary>
    /// 모서리 i를 끌어 크기를 바꾼다. 반대쪽 모서리를 고정하고 가로세로 비율을 유지한다.
    /// </summary>
    public static ImagePlacement ResizeFromCorner(ImagePlacement start, int corner, SKPoint world)
    {
        var (sx, sy) = CornerSigns[corner];
        var anchor = new SKPoint(-sx * start.W / 2f, -sy * start.H / 2f);   // 반대쪽 모서리 (지역 좌표)
        var diag = new SKPoint(sx * start.W, sy * start.H);                  // 고정점 → 끄는 모서리
        var l = ToLocal(start, world);
        var v = new SKPoint(l.X - anchor.X, l.Y - anchor.Y);
        var s = (v.X * diag.X + v.Y * diag.Y) / (diag.X * diag.X + diag.Y * diag.Y);
        s = MathF.Max(s, MinSizeMm / MathF.Min(start.W, start.H));

        var newCenterLocal = new SKPoint(anchor.X + diag.X * s / 2f, anchor.Y + diag.Y * s / 2f);
        return ImagePlacement.FromCenter(ToWorld(start, newCenterLocal), start.W * s, start.H * s, start.Rotation);
    }

    /// <summary>가운데에서 손잡이 방향으로 회전. 0·90·180·270° 근처(±4°)에서는 딱 맞춘다.</summary>
    public static ImagePlacement RotateToward(ImagePlacement start, SKPoint world)
    {
        var c = start.Center;
        var deg = MathF.Atan2(world.Y - c.Y, world.X - c.X) * 180f / MathF.PI + 90f;
        deg = ((deg % 360f) + 360f) % 360f;
        var snapped = MathF.Round(deg / 90f) * 90f;
        if (MathF.Abs(deg - snapped) <= 4f) deg = snapped % 360f;
        return start with { Rotation = deg };
    }

    private static SKPoint Rotate(SKPoint v, float degrees)
    {
        var r = degrees * MathF.PI / 180f;
        var cos = MathF.Cos(r);
        var sin = MathF.Sin(r);
        return new SKPoint(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
    }
}
