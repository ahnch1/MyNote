using MyNote.Core.Model;

namespace MyNote.Core.Geometry;

/// <summary>
/// 기획서 3.3: 표본점을 선 타입에 따라 대시 구간(runs)과 점(dots)으로 나눈다.
/// 무늬는 경로 길이 기준으로 배치하므로 곡선에서도 간격이 일정하고, 대시는 경로를 따라 꺾인다.
/// </summary>
public static class LinePattern
{
    private const float MinElementMm = 0.05f;

    public sealed record Result(List<List<Sample>> Runs, List<Sample> Dots);

    public static Result Split(List<Sample> samples, LineStyle style, float baseWidthMm)
    {
        if (style.Type == LineType.Solid || samples.Count < 2)
            return new([samples], []);

        var dash = MathF.Max(MinElementMm, style.DashLength * baseWidthMm);
        var gap = MathF.Max(MinElementMm, style.Gap * baseWidthMm);
        var dot = MathF.Max(MinElementMm, style.DotSize * baseWidthMm);

        // 무늬 한 주기: (요소 종류, 길이)
        (bool isDot, float len, bool draw)[] cycle = style.Type switch
        {
            LineType.DotFollow => [(true, dot, true), (false, gap, false)],
            LineType.DashFollow => [(false, dash, true), (false, gap, false)],
            _ => [(false, dash, true), (false, gap, false), (true, dot, true), (false, gap, false)],
        };

        var runs = new List<List<Sample>>();
        var dots = new List<Sample>();
        var total = samples[^1].Dist;
        var pos = 0f;
        for (var k = 0; pos < total; k = (k + 1) % cycle.Length)
        {
            var (isDot, len, draw) = cycle[k];
            if (draw)
            {
                if (isDot)
                {
                    var center = pos + len / 2f;
                    if (center <= total)
                    {
                        var s = At(samples, center);
                        // 점 지름 = DotSize × 해당 위치 굵기
                        dots.Add(s with { Width = s.Width * style.DotSize });
                    }
                }
                else
                {
                    runs.Add(Slice(samples, pos, MathF.Min(pos + len, total)));
                }
            }
            pos += len;
        }

        return new(runs, dots);
    }

    /// <summary>경로 길이 d 위치의 표본점 (선형 보간).</summary>
    public static Sample At(List<Sample> s, float d)
    {
        if (d <= s[0].Dist) return s[0];
        if (d >= s[^1].Dist) return s[^1];

        int lo = 0, hi = s.Count - 1;
        while (hi - lo > 1)
        {
            var mid = (lo + hi) / 2;
            if (s[mid].Dist <= d) lo = mid; else hi = mid;
        }

        var a = s[lo];
        var b = s[hi];
        var span = b.Dist - a.Dist;
        var t = span <= 0f ? 0f : (d - a.Dist) / span;
        return new Sample(
            a.X + (b.X - a.X) * t,
            a.Y + (b.Y - a.Y) * t,
            a.Width + (b.Width - a.Width) * t,
            a.Pressure + (b.Pressure - a.Pressure) * t,
            a.Tilt + (b.Tilt - a.Tilt) * t,
            d,
            a.Speed + (b.Speed - a.Speed) * t);
    }

    /// <summary>경로 길이 [d0, d1] 구간의 표본점.</summary>
    public static List<Sample> Slice(List<Sample> s, float d0, float d1)
    {
        var run = new List<Sample> { At(s, d0) };
        foreach (var p in s)
            if (p.Dist > d0 && p.Dist < d1) run.Add(p);
        if (d1 > d0) run.Add(At(s, d1));
        return run;
    }
}
