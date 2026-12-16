namespace MyNote.Core.Editing;

public static class ColorUtil
{
    /// <summary>HSV(h 0~360, s·v 0~1) → 불투명 ARGB.</summary>
    public static uint FromHsv(float h, float s, float v)
    {
        h = ((h % 360f) + 360f) % 360f;
        s = Math.Clamp(s, 0f, 1f);
        v = Math.Clamp(v, 0f, 1f);
        var c = v * s;
        var x = c * (1f - MathF.Abs(h / 60f % 2f - 1f));
        var m = v - c;
        var (r, g, b) = (int)(h / 60f) switch
        {
            0 => (c, x, 0f),
            1 => (x, c, 0f),
            2 => (0f, c, x),
            3 => (0f, x, c),
            4 => (x, 0f, c),
            _ => (c, 0f, x),
        };
        return 0xFF000000u | (To8(r + m) << 16) | (To8(g + m) << 8) | To8(b + m);
    }

    public static (float H, float S, float V) ToHsv(uint argb)
    {
        var r = ((argb >> 16) & 0xFF) / 255f;
        var g = ((argb >> 8) & 0xFF) / 255f;
        var b = (argb & 0xFF) / 255f;
        var max = MathF.Max(r, MathF.Max(g, b));
        var min = MathF.Min(r, MathF.Min(g, b));
        var d = max - min;
        float h = 0f;
        if (d > 0f)
        {
            if (max == r) h = 60f * (((g - b) / d) % 6f);
            else if (max == g) h = 60f * ((b - r) / d + 2f);
            else h = 60f * ((r - g) / d + 4f);
        }
        if (h < 0f) h += 360f;
        return (h, max <= 0f ? 0f : d / max, max);
    }

    private static uint To8(float f) => (uint)Math.Clamp((int)MathF.Round(f * 255f), 0, 255);
}
