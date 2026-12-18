using MyNote.Core.Geometry;
using MyNote.Core.Model;
using SkiaSharp;

namespace MyNote.Core.Rendering;

/// <summary>
/// 속지 재질 (기획서 6.3, doc/노트 배경 샘플). 재질마다 이음매 없는 타일을 고정 시드로 만들어 깐다.
/// 타일은 밝게 할 양(light)과 어둡게 할 양(dark) 두 장의 회색조 지도이고, 고른 종이색에 입혀 쓴다.
/// 그래서 색을 바꿔도 같은 질감이 나오고, 파일에는 재질 이름만 저장된다.
/// 블렌드 모드 대신 색을 미리 입힌 그림을 깔기 때문에 화면·PNG·PDF가 똑같이 나온다.
/// </summary>
public static class PaperRenderer
{
    /// <summary>타일 한 변의 픽셀 수와 mm (10 px/mm).</summary>
    private const int T = 512;
    public const float TileMm = 51.2f;

    private static readonly SKSamplingOptions Sampling = new(SKFilterMode.Linear, SKMipmapMode.None);

    private sealed record Maps(float[] Light, float[] Dark);

    private static readonly object Gate = new();
    private static readonly Dictionary<PaperTexture, Maps> MapCache = new();
    private static readonly Dictionary<(PaperTexture, uint), SKImage> TileCache = new();
    private static readonly Queue<(PaperTexture, uint)> TileOrder = new();
    private const int MaxTiles = 12;

    /// <summary>mm 좌표계 캔버스에 종이(색 + 질감)를 깐다.</summary>
    public static void Draw(SKCanvas canvas, PaperTexture texture, uint color, SKRect rect)
    {
        if (texture == PaperTexture.None)
        {
            using var fill = new SKPaint { Color = new SKColor(color), Style = SKPaintStyle.Fill };
            canvas.DrawRect(rect, fill);
            return;
        }
        var tile = Tile(texture, color);
        var scale = TileMm / T;
        using var shader = SKShader.CreateImage(tile, SKShaderTileMode.Repeat, SKShaderTileMode.Repeat, Sampling, SKMatrix.CreateScale(scale, scale));
        using var paint = new SKPaint { Shader = shader, Style = SKPaintStyle.Fill };
        canvas.DrawRect(rect, paint);
    }

    /// <summary>재질 고르기 칸의 미리보기 (실제 크기 sizeMm 정사각형을 widthPx로).</summary>
    public static byte[] RenderSwatchPng(PaperTexture texture, uint color, float sizeMm, int widthPx)
    {
        using var surface = SKSurface.Create(new SKImageInfo(widthPx, widthPx, SKColorType.Rgba8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        canvas.Scale(widthPx / sizeMm);
        Draw(canvas, texture, color, new SKRect(0, 0, sizeMm, sizeMm));
        using var border = new SKPaint { Color = new SKColor(0xFFCCC6BC), Style = SKPaintStyle.Stroke, StrokeWidth = sizeMm / widthPx };
        canvas.DrawRect(0, 0, sizeMm, sizeMm, border);
        using var img = surface.Snapshot();
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static SKImage Tile(PaperTexture texture, uint color)
    {
        lock (Gate)
        {
            if (TileCache.TryGetValue((texture, color), out var img)) return img;
            if (!MapCache.TryGetValue(texture, out var maps)) MapCache[texture] = maps = Build(texture);
            img = Colorize(maps, color);
            TileCache[(texture, color)] = img;
            TileOrder.Enqueue((texture, color));
            // 다른 스레드가 그리는 중일 수 있으므로 밀려난 그림은 해제하지 않고 GC에 맡긴다.
            if (TileOrder.Count > MaxTiles) TileCache.Remove(TileOrder.Dequeue());
            return img;
        }
    }

    /// <summary>c' = c·(1 − dark), 그다음 흰색 쪽으로 light만큼.</summary>
    private static SKImage Colorize(Maps m, uint color)
    {
        var baseColor = new SKColor(color);
        float r0 = baseColor.Red / 255f, g0 = baseColor.Green / 255f, b0 = baseColor.Blue / 255f;
        var px = new byte[T * T * 4];
        for (var i = 0; i < T * T; i++)
        {
            var k = 1f - Math.Clamp(m.Dark[i], 0f, 0.9f);
            var l = Math.Clamp(m.Light[i], 0f, 0.95f);
            px[i * 4] = ToByte(Lift(r0 * k, l));
            px[i * 4 + 1] = ToByte(Lift(g0 * k, l));
            px[i * 4 + 2] = ToByte(Lift(b0 * k, l));
            px[i * 4 + 3] = 255;
        }
        var info = new SKImageInfo(T, T, SKColorType.Rgba8888, SKAlphaType.Opaque);
        using var data = SKData.CreateCopy(px);
        return SKImage.FromPixels(info, data, info.RowBytes)!.ToRasterImage(true);

        static float Lift(float c, float l) => c + (1f - c) * l;
        static byte ToByte(float v) => (byte)Math.Clamp((int)MathF.Round(v * 255f), 0, 255);
    }

    // ---------------- 재질별 지도 ----------------

    private static Maps Build(PaperTexture t)
    {
        var light = new float[T * T];
        var dark = new float[T * T];
        var maps = new Maps(light, dark);
        switch (t)
        {
            case PaperTexture.Cream:
                // 매끄러운 고급 노트: 아주 옅은 입자만
                Field(maps, (x, y) => 0.012f * Fbm(11, 64, 2, x, y) + 0.008f * Grain(12, x, y));
                break;

            case PaperTexture.Drawing:
                // 매트한 굵은 입자 (빛을 받은 요철)
                Emboss(maps, Height(21, 64, 3), 0.018f);
                Field(maps, (x, y) => 0.01f * Grain(22, x, y));
                break;

            case PaperTexture.Watercolor:
                // 중목: 도화지보다 크고 깊은 요철
                Emboss(maps, Height(31, 20, 4), 0.04f);
                Field(maps, (x, y) => 0.015f * Fbm(32, 4, 2, x, y));
                break;

            case PaperTexture.Hanji:
                // 은은한 얼룩 + 길게 얽힌 섬유 (밝은 것과 황갈색이 섞임)
                Field(maps, (x, y) => 0.015f * Fbm(41, 8, 3, x, y) + 0.008f * Grain(42, x, y));
                Fibers(maps, seed: 43, count: 110, minLen: 40, maxLen: 240, minW: 1.2f, maxW: 3f, curl: 0.035f, lightShare: 0.7f, lightAmt: 0.45f, darkAmt: 0.04f);
                break;

            case PaperTexture.Dak:
                // 얼룩진 바탕 위에 흰 닥 섬유가 촘촘히 얽힘
                Field(maps, (x, y) => 0.11f * Fbm(51, 8, 4, x, y) + 0.03f * Grain(52, x, y));
                Fibers(maps, seed: 53, count: 900, minLen: 30, maxLen: 200, minW: 0.8f, maxW: 2.4f, curl: 0.05f, lightShare: 1f, lightAmt: 0.6f, darkAmt: 0f);
                break;

            case PaperTexture.Kraft:
                // 거친 섬유질과 티끌
                Field(maps, (x, y) => 0.05f * Fbm(61, 96, 3, x, y) + 0.03f * Grain(62, x, y) + 0.012f * Fbm(63, 8, 2, x, y));
                Fibers(maps, seed: 64, count: 1600, minLen: 8, maxLen: 50, minW: 0.7f, maxW: 1.4f, curl: 0.05f, lightShare: 0.5f, lightAmt: 0.2f, darkAmt: 0.08f);
                Specks(maps, seed: 65, count: 40, minR: 0.6f, maxR: 1.6f, amount: 0.45f);
                break;

            case PaperTexture.Recycled:
                // 매끈한 바탕에 갈색·회색 티끌
                Field(maps, (x, y) => 0.012f * Fbm(71, 96, 2, x, y) + 0.01f * Grain(72, x, y));
                Fibers(maps, seed: 73, count: 140, minLen: 5, maxLen: 22, minW: 0.6f, maxW: 1.1f, curl: 0.06f, lightShare: 0f, lightAmt: 0f, darkAmt: 0.2f);
                Specks(maps, seed: 74, count: 260, minR: 0.4f, maxR: 1.2f, amount: 0.45f);
                break;

            case PaperTexture.Linen:
                Linen(maps);
                break;
        }
        return maps;
    }

    /// <summary>부호 있는 값: 양수는 밝게, 음수는 어둡게.</summary>
    private static void Field(Maps m, Func<int, int, float> f)
    {
        for (var y = 0; y < T; y++)
            for (var x = 0; x < T; x++)
                Add(m, y * T + x, f(x, y));
    }

    private static void Add(Maps m, int i, float v)
    {
        if (v >= 0f) m.Light[i] += v;
        else m.Dark[i] -= v;
    }

    private static float[] Height(int seed, int cells, int octaves)
    {
        var h = new float[T * T];
        for (var y = 0; y < T; y++)
            for (var x = 0; x < T; x++)
                h[y * T + x] = Fbm(seed, cells, octaves, x, y);
        return h;
    }

    /// <summary>높이 지도를 왼쪽 위에서 빛을 비춘 음영으로.</summary>
    private static void Emboss(Maps m, float[] h, float strength)
    {
        var cellPx = 1f;
        for (var y = 0; y < T; y++)
            for (var x = 0; x < T; x++)
            {
                var dx = h[y * T + (x + 1) % T] - h[y * T + (x + T - 1) % T];
                var dy = h[(y + 1) % T * T + x] - h[(y + T - 1) % T * T + x];
                Add(m, y * T + x, -(dx + dy) * strength * 8f / cellPx);
            }
    }

    /// <summary>구불구불한 섬유. 타일 경계를 넘으면 반대편에 이어 그린다.</summary>
    private static void Fibers(Maps m, int seed, int count, float minLen, float maxLen, float minW, float maxW, float curl, float lightShare, float lightAmt, float darkAmt)
    {
        var rng = new Rng(seed);
        using var lightLayer = new Layer();
        using var darkLayer = new Layer();
        for (var i = 0; i < count; i++)
        {
            float x = rng.NextFloat() * T, y = rng.NextFloat() * T;
            var a = rng.NextFloat() * MathF.Tau;
            var len = minLen + (maxLen - minLen) * rng.NextFloat() * rng.NextFloat();
            var w = minW + (maxW - minW) * rng.NextFloat();
            var isLight = rng.NextFloat() < lightShare;
            var amt = (isLight ? lightAmt : darkAmt) * (0.5f + 0.5f * rng.NextFloat());
            if (amt <= 0f) continue;

            using var b = new SKPathBuilder();
            b.MoveTo(x, y);
            var turn = 0f;
            for (var s = 0f; s < len; s += 2f)
            {
                turn = Math.Clamp(turn * 0.9f + rng.NextSigned() * curl, -0.12f, 0.12f);
                a += turn;
                x += MathF.Cos(a) * 2f;
                y += MathF.Sin(a) * 2f;
                b.LineTo(x, y);
            }
            using var path = b.Detach();
            (isLight ? lightLayer : darkLayer).Stroke(path, w, amt);
        }
        lightLayer.AddTo(m.Light);
        darkLayer.AddTo(m.Dark);
    }

    /// <summary>작은 티끌 (점 또는 짧은 조각).</summary>
    private static void Specks(Maps m, int seed, int count, float minR, float maxR, float amount)
    {
        var rng = new Rng(seed);
        using var layer = new Layer();
        for (var i = 0; i < count; i++)
        {
            float x = rng.NextFloat() * T, y = rng.NextFloat() * T;
            var r = minR + (maxR - minR) * rng.NextFloat();
            var amt = amount * (0.4f + 0.6f * rng.NextFloat());
            if (rng.NextFloat() < 0.6f)
            {
                layer.Dot(x, y, r, amt);
            }
            else
            {
                var a = rng.NextFloat() * MathF.Tau;
                var l = r * (2f + 4f * rng.NextFloat());
                using var b = new SKPathBuilder();
                b.MoveTo(x, y);
                b.LineTo(x + MathF.Cos(a) * l, y + MathF.Sin(a) * l);
                using var path = b.Detach();
                layer.Stroke(path, r, amt);
            }
        }
        layer.AddTo(m.Dark);
    }

    /// <summary>리넨: 가로·세로 실이 번갈아 위로 올라오는 평직. 실마다 굵기(밝기)가 조금씩 다르다.</summary>
    private static void Linen(Maps m)
    {
        const int pitch = 4; // 0.4 mm
        const int threads = T / pitch;
        var rng = new Rng(81);
        var rowAmp = new float[threads];
        var colAmp = new float[threads];
        for (var i = 0; i < threads; i++)
        {
            rowAmp[i] = 0.6f + 0.8f * rng.NextFloat();
            colAmp[i] = 0.6f + 0.8f * rng.NextFloat();
        }
        for (var y = 0; y < T; y++)
            for (var x = 0; x < T; x++)
            {
                int ix = x / pitch, iy = y / pitch;
                float fx = (x % pitch + 0.5f) / pitch, fy = (y % pitch + 0.5f) / pitch;
                var weftUp = ((ix + iy) & 1) == 0;
                // 위로 올라온 실은 가운데가 밝고 가장자리(실 사이 틈)는 어둡다
                var across = weftUp ? MathF.Sin(MathF.PI * fy) : MathF.Sin(MathF.PI * fx);
                var amp = weftUp ? rowAmp[iy] : colAmp[ix];
                var v = 0.2f * amp * (across - 0.7f);
                v += 0.01f * Fbm(82, 16, 2, x, y) + 0.006f * Grain(83, x, y);
                Add(m, y * T + x, v);
            }
    }

    // ---------------- 잡음 ----------------

    /// <summary>타일 크기로 반복되는 값 잡음 [-1, 1]. cells는 타일 한 변의 격자 수.</summary>
    private static float ValueNoise(int seed, int cells, float x, float y)
    {
        var u = x * cells / T;
        var v = y * cells / T;
        int i0 = (int)MathF.Floor(u), j0 = (int)MathF.Floor(v);
        float fu = u - i0, fv = v - j0;
        fu = fu * fu * (3f - 2f * fu);
        fv = fv * fv * (3f - 2f * fv);
        float L(int i, int j) => Lattice(seed, Mod(i, cells), Mod(j, cells));
        var a = L(i0, j0) + (L(i0 + 1, j0) - L(i0, j0)) * fu;
        var b = L(i0, j0 + 1) + (L(i0 + 1, j0 + 1) - L(i0, j0 + 1)) * fu;
        return a + (b - a) * fv;
    }

    private static float Fbm(int seed, int cells, int octaves, int x, int y)
    {
        float sum = 0f, amp = 1f, norm = 0f;
        for (var o = 0; o < octaves && cells <= T; o++)
        {
            sum += amp * ValueNoise(seed + o * 101, cells, x, y);
            norm += amp;
            amp *= 0.5f;
            cells *= 2;
        }
        return sum / norm;
    }

    /// <summary>픽셀마다 독립인 미세 입자 [-1, 1].</summary>
    private static float Grain(int seed, int x, int y) => Lattice(seed, x, y);

    private static int Mod(int a, int n) => ((a % n) + n) % n;

    private static float Lattice(int seed, int i, int j)
    {
        var h = (uint)seed * 0x9E3779B1u ^ (uint)i * 0x85EBCA77u ^ (uint)j * 0xC2B2AE3Du;
        h ^= h >> 15;
        h *= 0x2C1B3C6Du;
        h ^= h >> 12;
        h *= 0x297A2D39u;
        h ^= h >> 15;
        return (h >> 8) * (2f / 16777216f) - 1f;
    }

    /// <summary>섬유·티끌을 그리는 회색조 판. 타일 경계 너머로 그린 부분은 반대편에 다시 그린다.</summary>
    private sealed class Layer : IDisposable
    {
        private readonly SKBitmap _bmp = new(new SKImageInfo(T, T, SKColorType.Rgba8888, SKAlphaType.Premul));
        private readonly SKCanvas _canvas;

        public Layer()
        {
            _canvas = new SKCanvas(_bmp);
            _canvas.Clear(SKColors.Black);
        }

        public void Stroke(SKPath path, float width, float amount)
        {
            using var p = new SKPaint { Color = SKColors.White.WithAlpha(ToAlpha(amount)), StrokeWidth = width, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
            Wrapped(c => c.DrawPath(path, p));
        }

        public void Dot(float x, float y, float r, float amount)
        {
            using var p = new SKPaint { Color = SKColors.White.WithAlpha(ToAlpha(amount)), IsAntialias = true, Style = SKPaintStyle.Fill };
            Wrapped(c => c.DrawCircle(x, y, r, p));
        }

        private void Wrapped(Action<SKCanvas> draw)
        {
            for (var oy = -1; oy <= 1; oy++)
                for (var ox = -1; ox <= 1; ox++)
                {
                    _canvas.Save();
                    _canvas.Translate(ox * T, oy * T);
                    draw(_canvas);
                    _canvas.Restore();
                }
        }

        public void AddTo(float[] map)
        {
            _canvas.Flush();
            var span = _bmp.GetPixelSpan();
            for (var i = 0; i < T * T; i++) map[i] += span[i * 4] / 255f;
        }

        private static byte ToAlpha(float amount) => (byte)Math.Clamp((int)(amount * 255f), 1, 255);

        public void Dispose()
        {
            _canvas.Dispose();
            _bmp.Dispose();
        }
    }
}
