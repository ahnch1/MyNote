using MyNote.Core.Brushes;
using MyNote.Core.Model;

namespace MyNote.Core.Geometry;

/// <summary>렌더링용 표본점. Dist는 획 시작부터의 경로 길이(mm), Speed는 완만하게 만든 펜 속도(mm/ms).</summary>
public readonly record struct Sample(float X, float Y, float Width, float Pressure, float Tilt, float Dist, float Speed = 0f);

/// <summary>
/// 원본 입력점을 렌더링용 표본점으로 바꾼다.
/// 1) 너무 가까운 점 정리 2) 점마다 굵기 계산(필압·속도·기울기, 완만화)
/// 3) Catmull-Rom 보간으로 곡선을 매끄럽게 4) 붓펜은 시작·끝을 뾰족하게.
/// </summary>
public static class StrokeSampler
{
    private const float MinPointGapMm = 0.05f;
    private const float SubdivideStepMm = 0.35f;
    private const float MinWidthMm = 0.02f;

    public static List<Sample> Build(Stroke stroke, bool finished = true)
    {
        var info = BrushCatalog.Get(stroke.Brush);
        var model = WidthModel.For(info, stroke.PressureSensitivity, stroke.SpeedStrength);
        var raw = Dedupe(stroke.Points);
        var result = new List<Sample>(raw.Count * 2);
        if (raw.Count == 0) return result;

        // 2) 원본 점마다 굵기
        var widths = new float[raw.Count];
        var speeds = new float[raw.Count];
        float speed = 0f, prevW = 0f;
        for (var i = 0; i < raw.Count; i++)
        {
            if (i > 0)
            {
                var dt = raw[i].TimeMs - raw[i - 1].TimeMs;
                if (dt > 0)
                {
                    var v = Dist(raw[i - 1], raw[i]) / dt;
                    speed = i == 1 ? v : speed * 0.65f + v * 0.35f;
                }
            }

            var w = stroke.BaseWidthMm
                    * model.PressureFactor(raw[i].Pressure)
                    * model.SpeedFactor(speed)
                    * TiltFactor(info, raw[i].TiltRad);
            w = model.Smooth(prevW, w);
            widths[i] = prevW = w;
            speeds[i] = speed;
        }

        var p0 = raw[0];
        result.Add(new Sample(p0.X, p0.Y, widths[0], p0.Pressure, p0.TiltRad, 0f, speeds[0]));

        // 3) Catmull-Rom 보간
        float dist = 0f, lastX = p0.X, lastY = p0.Y;
        for (var i = 0; i < raw.Count - 1; i++)
        {
            var a = raw[Math.Max(i - 1, 0)];
            var b = raw[i];
            var c = raw[i + 1];
            var d = raw[Math.Min(i + 2, raw.Count - 1)];
            var steps = Math.Clamp((int)MathF.Ceiling(Dist(b, c) / SubdivideStepMm), 1, 24);

            for (var s = 1; s <= steps; s++)
            {
                var t = (float)s / steps;
                var x = CatmullRom(a.X, b.X, c.X, d.X, t);
                var y = CatmullRom(a.Y, b.Y, c.Y, d.Y, t);
                dist += MathF.Sqrt((x - lastX) * (x - lastX) + (y - lastY) * (y - lastY));
                lastX = x;
                lastY = y;
                result.Add(new Sample(x, y,
                    Lerp(widths[i], widths[i + 1], t),
                    Lerp(b.Pressure, c.Pressure, t),
                    Lerp(b.TiltRad, c.TiltRad, t),
                    dist,
                    Lerp(speeds[i], speeds[i + 1], t)));
            }
        }

        // 4) 시작·끝 뾰족하게
        if (info.TaperWidths > 0f) ApplyTaper(result, MathF.Max(1.5f, info.TaperWidths * stroke.BaseWidthMm), finished);

        for (var i = 0; i < result.Count; i++)
            if (result[i].Width < MinWidthMm) result[i] = result[i] with { Width = MinWidthMm };

        return result;
    }

    /// <summary>연필은 기울이면 넓게 칠한다 (최대 3배).</summary>
    private static float TiltFactor(BrushInfo info, float tiltRad) =>
        info.Mode == RenderMode.Pencil ? 1f + 2f * Math.Clamp(tiltRad / 1.2f, 0f, 1f) : 1f;

    private static void ApplyTaper(List<Sample> s, float taperMm, bool finished)
    {
        var total = s[^1].Dist;
        var len = MathF.Min(taperMm, total * 0.4f);
        if (len <= 0f) return;

        for (var i = 0; i < s.Count; i++)
        {
            var f = 1f;
            var d = s[i].Dist;
            if (d < len) f = MathF.Min(f, 0.15f + 0.85f * MathF.Sqrt(d / len));
            // 쓰는 중에는 끝을 뾰족하게 하지 않는다 (펜을 떼는 순간 적용)
            if (finished && total - d < len) f = MathF.Min(f, 0.15f + 0.85f * MathF.Sqrt((total - d) / len));
            s[i] = s[i] with { Width = s[i].Width * f };
        }
    }

    private static List<InkPoint> Dedupe(List<InkPoint> pts)
    {
        var list = new List<InkPoint>(pts.Count);
        foreach (var p in pts)
        {
            if (list.Count > 0 && Dist(list[^1], p) < MinPointGapMm)
            {
                // 위치는 그대로 두고 필압·기울기만 최신값으로
                list[^1] = list[^1] with { Pressure = MathF.Max(list[^1].Pressure, p.Pressure), TiltRad = p.TiltRad };
                continue;
            }
            list.Add(p);
        }
        return list;
    }

    private static float Dist(InkPoint a, InkPoint b) =>
        MathF.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    private static float CatmullRom(float p0, float p1, float p2, float p3, float t)
    {
        var t2 = t * t;
        var t3 = t2 * t;
        return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
    }
}
