using MyNote.Core.Model;

namespace MyNote.Core.Geometry;

public static class HitTest
{
    /// <summary>지우개 원(mm)이 획에 닿는지. 획 단위 삭제에 쓴다.</summary>
    public static bool Hits(Stroke stroke, float x, float y, float radiusMm)
    {
        var pts = stroke.Points;
        if (pts.Count == 0) return false;

        // 굵기 변화(필압·기울기)를 감안해 기본 굵기보다 조금 넉넉하게 본다.
        var tol = radiusMm + stroke.BaseWidthMm * 0.6f;
        var tol2 = tol * tol;

        if (pts.Count == 1) return DistSq(pts[0].X, pts[0].Y, x, y) <= tol2;

        for (var i = 1; i < pts.Count; i++)
            if (SegmentDistSq(x, y, pts[i - 1].X, pts[i - 1].Y, pts[i].X, pts[i].Y) <= tol2)
                return true;
        return false;
    }

    public static float SegmentDistSq(float px, float py, float ax, float ay, float bx, float by)
    {
        var dx = bx - ax;
        var dy = by - ay;
        var len2 = dx * dx + dy * dy;
        var t = len2 <= 0f ? 0f : Math.Clamp(((px - ax) * dx + (py - ay) * dy) / len2, 0f, 1f);
        return DistSq(px, py, ax + dx * t, ay + dy * t);
    }

    private static float DistSq(float ax, float ay, float bx, float by) => (bx - ax) * (bx - ax) + (by - ay) * (by - ay);
}
