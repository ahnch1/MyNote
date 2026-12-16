namespace MyNote.Core.Brushes;

/// <summary>
/// 캘리그라피 펜촉 모양 (기획서 3.1: 펜촉 모양을 경로를 따라 이어 찍기).
/// 펜촉 너비를 1로 둔 좌표(x: 펜촉 날 방향 -0.5..0.5, y: 두께 방향)의 <b>볼록 다각형</b> 묶음이다.
/// 볼록 조각마다 이웃한 두 표본점의 펜촉을 감싸는 볼록 껍질을 이어 붙이면 펜촉이 지나간 자리가 빈틈없이 채워진다.
/// 오목한 펜촉(Concave, Bow, Wave, Comb)은 볼록 조각 여러 개로 나눈다.
/// </summary>
/// <param name="Grit">거친 질감(잉크가 덜 묻은 점) 정도 0..1</param>
public sealed record NibShape(string Id, IReadOnlyList<(float X, float Y)[]> Parts, float Grit = 0f)
{
    public static NibShape Rect(string id, float halfThickness, float grit = 0f) =>
        new(id, [[(-0.5f, -halfThickness), (0.5f, -halfThickness), (0.5f, halfThickness), (-0.5f, halfThickness)]], grit);

    /// <summary>모서리를 깎은 납작 펜촉.</summary>
    public static NibShape Chisel(string id, float halfThickness)
    {
        var c = halfThickness * 0.6f;
        return new(id, [[(-0.5f, -halfThickness + c), (-0.5f + c, -halfThickness), (0.5f - c, -halfThickness), (0.5f, -halfThickness + c),
            (0.5f, halfThickness - c), (0.5f - c, halfThickness), (-0.5f + c, halfThickness), (-0.5f, halfThickness - c)]]);
    }

    /// <summary>가운데가 잘록한 펜촉: 양 끝이 두껍고 가운데가 얇다.</summary>
    public static NibShape Concave(string id, float endHalf, float waistHalf, float grit = 0f) =>
        new(id,
        [
            [(-0.5f, -endHalf), (0f, -waistHalf), (0f, waistHalf), (-0.5f, endHalf)],
            [(0f, -waistHalf), (0.5f, -endHalf), (0.5f, endHalf), (0f, waistHalf)],
        ], grit);

    public static NibShape Ellipse(string id, float halfThickness, int segments = 20)
    {
        var pts = new (float, float)[segments];
        for (var i = 0; i < segments; i++)
        {
            var a = i * MathF.Tau / segments;
            pts[i] = (0.5f * MathF.Cos(a), halfThickness * MathF.Sin(a));
        }
        return new(id, [pts]);
    }

    /// <summary>곡선을 따라 두께 thickness인 띠 (짧은 사각형 조각들).</summary>
    public static NibShape Curve(string id, Func<float, float> y, float thickness, int pieces)
    {
        var parts = new List<(float, float)[]>();
        var h = thickness / 2f;
        for (var i = 0; i < pieces; i++)
        {
            float x0 = -0.5f + (float)i / pieces, x1 = -0.5f + (float)(i + 1) / pieces;
            float y0 = y(x0), y1 = y(x1);
            float dx = x1 - x0, dy = y1 - y0, len = MathF.Sqrt(dx * dx + dy * dy);
            float ux = dx / len, uy = dy / len, nx = -uy * h, ny = ux * h;
            // 이음매에 틈이 생기지 않도록 양 끝을 두께 절반만큼 늘린다
            float ax = x0 - ux * h, ay = y0 - uy * h, bx = x1 + ux * h, by = y1 + uy * h;
            parts.Add([(ax - nx, ay - ny), (bx - nx, by - ny), (bx + nx, by + ny), (ax + nx, ay + ny)]);
        }
        return new(id, parts);
    }

    /// <summary>빗 모양: 작은 점 여러 개가 나란히 (평행선이 그려진다).</summary>
    public static NibShape Comb(string id, int teeth, float radius)
    {
        var parts = new List<(float, float)[]>();
        for (var t = 0; t < teeth; t++)
        {
            var cx = -0.5f + radius + (1f - 2f * radius) * t / (teeth - 1);
            var pts = new (float, float)[10];
            for (var i = 0; i < pts.Length; i++)
            {
                var a = i * MathF.Tau / pts.Length;
                pts[i] = (cx + radius * MathF.Cos(a), radius * MathF.Sin(a));
            }
            parts.Add(pts);
        }
        return new(id, parts);
    }
}
