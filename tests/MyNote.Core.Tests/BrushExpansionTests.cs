using System.Text;
using MyNote.Core.Brushes;
using MyNote.Core.Editing;
using MyNote.Core.Model;
using MyNote.Core.Rendering;
using MyNote.Core.Storage;
using SkiaSharp;

namespace MyNote.Core.Tests;

/// <summary>5단계: 캘리그라피 펜촉, 깃펜, 스프레이 (+ 젤펜, 마른 볼펜). 완료 기준: 다시 열어도 같은 모양.</summary>
public class BrushExpansionTests
{
    private const int Px = 8; // 1mm = 8px

    /// <summary>획을 흰 바탕 비트맵에 그린다 (가로 120mm × 세로 60mm).</summary>
    private static SKBitmap Render(params Stroke[] strokes)
    {
        var bmp = new SKBitmap(120 * Px, 60 * Px, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.White);
        canvas.Scale(Px);
        foreach (var s in strokes) StrokePainter.Draw(canvas, s);
        return bmp;
    }

    private static int Inked(SKBitmap bmp)
    {
        var n = 0;
        foreach (var c in bmp.Pixels) if (c.Red < 250 || c.Green < 250 || c.Blue < 250) n++;
        return n;
    }

    private static Stroke Wave(BrushKind kind, int seed = 5, float msPerPoint = 10f, SprayOptions? spray = null, float angle = 45f)
    {
        var info = BrushCatalog.Get(kind);
        var s = new Stroke
        {
            Brush = kind,
            Color = 0xFF202020,
            BaseWidthMm = info.Mode == RenderMode.Spray ? 10f : info.DefaultWidthMm,
            Seed = seed,
            NibAngleDeg = angle,
            Spray = spray ?? SprayOptions.Default,
        };
        for (var i = 0; i <= 90; i++)
        {
            var u = i / 90f;
            s.Points.Add(new InkPoint(10 + u * 100, 30 - MathF.Sin(u * MathF.Tau) * 12, (long)(i * msPerPoint), 0.3f + 0.6f * MathF.Sin(u * MathF.PI)));
        }
        return s;
    }

    public static TheoryData<BrushKind> NewBrushes()
    {
        var data = new TheoryData<BrushKind>();
        foreach (var b in BrushCatalog.All)
            if (b.Kind >= BrushKind.GelPen) data.Add(b.Kind);
        return data;
    }

    [Fact]
    public void Calligraphy_and_spray_categories_are_filled()
    {
        Assert.Equal(9, BrushCatalog.GetCategory(BrushCategory.Calligraphy).Brushes.Count);
        Assert.Equal(12, BrushCatalog.GetCategory(BrushCategory.Spray).Brushes.Count);
        Assert.All(BrushCatalog.Categories, c => Assert.Null(c.PlannedStage));
        Assert.Contains(BrushKind.QuillOld, BrushCatalog.GetCategory(BrushCategory.Brush).Brushes);
        Assert.Contains(BrushKind.GelPen, BrushCatalog.GetCategory(BrushCategory.Pen).Brushes);
    }

    [Fact]
    public void Every_brush_can_be_saved_by_name()
    {
        foreach (var kind in Enum.GetValues<BrushKind>())
        {
            Assert.True(InkCodec.HasId(kind), kind.ToString());
            Assert.Equal(kind, BrushCatalog.Get(kind).Kind);
        }
    }

    [Theory]
    [MemberData(nameof(NewBrushes))]
    public void New_brush_draws_and_reopens_identically(BrushKind kind)
    {
        var stroke = Wave(kind, spray: new SprayOptions(1.4f, 0.8f, 1.2f, 0.9f), angle: 30f);
        using var before = Render(stroke);
        Assert.True(Inked(before) > 300, $"{kind}: {Inked(before)}");

        // 저장 → 열기 → 다시 그리기 (완료 기준: 다시 열어도 같은 모양)
        var reopened = InkCodec.Decode(InkCodec.Encode([stroke])).Single();
        Assert.Equal(kind, reopened.Brush);
        Assert.Equal(30f, reopened.NibAngleDeg);
        Assert.Equal(stroke.Spray, reopened.Spray);
        using var after = Render(reopened);
        Assert.Equal(before.Bytes, after.Bytes);

        // 같은 획을 두 번 그려도 같다 (System.Random에 의존하지 않음)
        using var again = Render(Wave(kind, spray: new SprayOptions(1.4f, 0.8f, 1.2f, 0.9f), angle: 30f));
        Assert.Equal(before.Bytes, again.Bytes);
    }

    [Fact]
    public void Textured_and_spray_brushes_depend_on_seed()
    {
        foreach (var kind in new[] { BrushKind.QuillRough, BrushKind.NibConcaveGrit, BrushKind.SpraySplatter })
        {
            using var a = Render(Wave(kind, seed: 1));
            using var b = Render(Wave(kind, seed: 2));
            Assert.NotEqual(a.Bytes, b.Bytes);
        }
    }

    [Fact]
    public void Every_brush_looks_different()
    {
        var images = BrushCatalog.All.Where(b => b.Kind >= BrushKind.GelPen).Select(b => b.Kind).Select(k =>
        {
            using var bmp = Render(Wave(k));
            return Convert.ToBase64String(bmp.Bytes);
        }).ToList();
        Assert.Equal(images.Count, images.Distinct().Count());
    }

    /// <summary>펜촉 날과 같은 방향으로 그으면 가늘고, 수직으로 그으면 굵다.</summary>
    [Fact]
    public void Nib_angle_controls_stroke_thickness()
    {
        int Horizontal(float angle)
        {
            var s = TestStrokes.Line(10, 110, 30, BrushKind.NibMedium, width: 5f);
            var withAngle = new Stroke { Brush = s.Brush, BaseWidthMm = s.BaseWidthMm, NibAngleDeg = angle, Seed = 1 };
            withAngle.Points.AddRange(s.Points);
            using var bmp = Render(withAngle);
            return Inked(bmp);
        }

        var along = Horizontal(0f);    // 날이 가로: 가로획이 가늘다
        var diagonal = Horizontal(45f);
        var across = Horizontal(90f);  // 날이 세로: 가로획이 굵다
        Assert.True(along * 4 < across, $"{along} vs {across}");
        Assert.InRange(diagonal, along, across);
    }

    [Fact]
    public void Comb_nib_draws_separate_parallel_lines()
    {
        var s = TestStrokes.Line(10, 110, 30, BrushKind.NibComb, width: 8f);
        var stroke = new Stroke { Brush = BrushKind.NibComb, BaseWidthMm = 8f, NibAngleDeg = 90f, Seed = 1 };
        stroke.Points.AddRange(s.Points);
        using var bmp = Render(stroke);

        // 가운데 세로줄을 따라 잉크가 끊겼다 이어지는 횟수 = 빗살 수
        var x = 60 * Px;
        int runs = 0;
        var inside = false;
        for (var y = 0; y < bmp.Height; y++)
        {
            var ink = bmp.GetPixel(x, y).Red < 128;
            if (ink && !inside) runs++;
            inside = ink;
        }
        Assert.Equal(5, runs);
    }

    /// <summary>스프레이: 빠를수록 성기고, 밀도 조절값을 올리면 진해진다.</summary>
    [Fact]
    public void Spray_gets_sparser_when_fast_and_denser_with_density()
    {
        using var slow = Render(Wave(BrushKind.SprayScatter, msPerPoint: 40f));
        using var fast = Render(Wave(BrushKind.SprayScatter, msPerPoint: 2f));
        Assert.True(Inked(fast) < Inked(slow) * 0.8f, $"{Inked(fast)} vs {Inked(slow)}");

        using var dense = Render(Wave(BrushKind.SprayScatter, spray: SprayOptions.Default with { Density = 3f }));
        using var normal = Render(Wave(BrushKind.SprayScatter));
        Assert.True(Inked(dense) > Inked(normal) * 1.8f, $"{Inked(dense)} vs {Inked(normal)}");
    }

    [Fact]
    public void Spray_scatter_controls_spread()
    {
        int Width(float scatter)
        {
            var s = TestStrokes.Line(10, 110, 30, BrushKind.SprayDust, width: 10f, pressure: 0.8f);
            var stroke = new Stroke { Brush = BrushKind.SprayDust, BaseWidthMm = 10f, Seed = 3, Spray = SprayOptions.Default with { Scatter = scatter } };
            stroke.Points.AddRange(s.Points);
            using var bmp = Render(stroke);
            int top = bmp.Height, bottom = 0;
            for (var y = 0; y < bmp.Height; y++)
                for (var x = 30 * Px; x < 90 * Px; x++)
                    if (bmp.GetPixel(x, y).Red < 200) { top = Math.Min(top, y); bottom = Math.Max(bottom, y); }
            return bottom - top;
        }
        Assert.True(Width(0.4f) * 2 < Width(2f));
    }

    [Fact]
    public void Light_pressure_dries_out_textured_strokes()
    {
        int Ink(float pressure)
        {
            using var bmp = Render(TestStrokes.Line(10, 110, 30, BrushKind.DryBallPen, width: 1.5f, pressure: pressure));
            var dark = 0;
            foreach (var c in bmp.Pixels) if (c.Red < 100) dark++;
            return dark;
        }
        // 굵기 차이를 빼도(필압 0.2 → 0.76배, 1.0 → 1배) 약하게 누르면 갈라짐이 더 많다
        Assert.True(Ink(0.2f) < Ink(1f) * 0.6f);
    }

    /// <summary>4단계 이전 앱이 쓴 획 머리(펜촉·스프레이 값 없음)도 읽고 기본값을 쓴다.</summary>
    [Fact]
    public void Files_without_brush_options_open_with_defaults()
    {
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
        {
            w.Write("DINK"u8.ToArray());
            w.Write((ushort)1);
            w.Write((byte)24);
            w.Write(1);
            using var header = new MemoryStream();
            using (var h = new BinaryWriter(header, Encoding.UTF8, leaveOpen: true))
            {
                h.Write("ballpen");
                h.Write("solid");
                h.Write(0xFF202020u);
                h.Write(0.5f);
                h.Write(7);
                h.Write(1f);
                h.Write(1f);
                h.Write(4f);
                h.Write(3f);
                h.Write(1f);
            }
            w.Write((ushort)header.Length);
            w.Write(header.ToArray());
            w.Write(1);
            w.Write(10f); w.Write(10f); w.Write(0u); w.Write(0.5f); w.Write(0f); w.Write(0f);
        }

        var s = InkCodec.Decode(ms.ToArray()).Single();
        Assert.Equal(BrushKind.BallPen, s.Brush);
        Assert.Equal(45f, s.NibAngleDeg);
        Assert.Equal(SprayOptions.Default, s.Spray);
    }

    [Fact]
    public void Tool_settings_remember_nib_angle_and_spray_options_per_brush()
    {
        var session = new EditorSession();
        using (var surface = SKSurface.Create(new SKImageInfo(800, 1100))) session.Render(surface.Canvas, 800, 1100, 0);
        var t = session.Tools;
        t.SelectBrush(BrushKind.NibOval);
        t.SetNibAngle(300f);
        Assert.Equal(BrushCatalog.MaxNibAngle, t.Current.NibAngleDeg);
        t.SetNibAngle(30f);

        t.SelectBrush(BrushKind.SprayCloud);
        t.SetSpray(new SprayOptions(10f, 0f, float.NaN, 0.5f));
        Assert.Equal(new SprayOptions(SprayOptions.MaxDensity, SprayOptions.MinParticle, 1f, 0.5f), t.Current.Spray);

        t.SelectBrush(BrushKind.NibOval);
        Assert.Equal(30f, t.Current.NibAngleDeg);
        Assert.Equal(SprayOptions.Default, t.Current.Spray);

        // 획에도 그대로 담긴다
        session.PointerDown(PointerKind.Pen, 200, 300, 0, 0.5f);
        session.PointerMove(400, 350, 30, 0.5f);
        session.PointerUp();
        Assert.Equal(30f, session.Page.Strokes.Single().NibAngleDeg);
        session.Dispose();
    }

    [Fact]
    public void Previews_fit_wide_sprays()
    {
        var t = new ToolSettings();
        t.SelectBrush(BrushKind.SpraySmoke);
        t.SetWidth(40f);
        using var bmp = SKBitmap.Decode(BrushPreview.RenderPng(BrushKind.SpraySmoke, t.Current, 200, 60));
        Assert.Contains(bmp.Pixels, c => c.Alpha > 0);
    }
}
