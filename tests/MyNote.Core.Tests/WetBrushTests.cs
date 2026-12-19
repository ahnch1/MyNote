using MyNote.Core.Brushes;
using MyNote.Core.Editing;
using MyNote.Core.Model;
using MyNote.Core.Rendering;
using MyNote.Core.Storage;
using SkiaSharp;

namespace MyNote.Core.Tests;

/// <summary>1.2: 수채화 붓과 붓펜의 물의 양(번짐).</summary>
public sealed class WetBrushTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mynote_test_" + Guid.NewGuid().ToString("N")[..8]);

    public WetBrushTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    /// <summary>가운데에서 천천히 쓰는 세로 획.</summary>
    private static Stroke WetStroke(BrushKind kind, float water, float width = 5f)
    {
        var s = new Stroke { Brush = kind, BaseWidthMm = width, Color = 0xFF202020, Seed = 42, Water = water };
        long t = 0;
        for (var i = 0; i <= 60; i++)
        {
            var u = i / 60f;
            s.Points.Add(new InkPoint(40f, 20f + u * 60f, t, 0.3f + 0.7f * MathF.Sin(u * MathF.PI)));
            t += 8 + (long)(30 * MathF.Exp(-MathF.Pow((u - 0.5f) / 0.15f, 2)));
        }
        return s;
    }

    /// <summary>80×100mm를 5px/mm로 그려 잉크가 묻은 픽셀 수와 가장 진한 값을 센다.</summary>
    private static (int Inked, int MaxAlpha, byte[] Png) Render(Stroke s)
    {
        using var surface = SKSurface.Create(new SKImageInfo(400, 500, SKColorType.Rgba8888, SKAlphaType.Premul));
        surface.Canvas.Clear(SKColors.Transparent);
        surface.Canvas.Scale(5f);
        StrokePainter.Draw(surface.Canvas, s);
        using var image = surface.Snapshot();
        using var bmp = SKBitmap.FromImage(image);
        int inked = 0, max = 0;
        for (var y = 0; y < bmp.Height; y++)
        for (var x = 0; x < bmp.Width; x++)
        {
            var a = bmp.GetPixel(x, y).Alpha;
            if (a > 8) inked++;
            max = Math.Max(max, a);
        }
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return (inked, max, data.ToArray());
    }

    [Theory]
    [InlineData(BrushKind.Watercolor)]
    [InlineData(BrushKind.BrushPenThick)]
    [InlineData(BrushKind.BrushPenFine)]
    public void More_water_bleeds_wider_and_lighter(BrushKind kind)
    {
        var dry = Render(WetStroke(kind, 0f));
        var some = Render(WetStroke(kind, 0.5f));
        var wet = Render(WetStroke(kind, 1f));

        Assert.True(some.Inked > dry.Inked * 1.1, $"{some.Inked} vs {dry.Inked}");
        Assert.True(wet.Inked > some.Inked * 1.1, $"{wet.Inked} vs {some.Inked}");
        Assert.True(wet.MaxAlpha < dry.MaxAlpha, $"{wet.MaxAlpha} vs {dry.MaxAlpha}"); // 물이 많으면 옅다
    }

    [Fact]
    public void Wet_strokes_look_the_same_every_time()
    {
        Assert.Equal(Render(WetStroke(BrushKind.Watercolor, 0.8f)).Png, Render(WetStroke(BrushKind.Watercolor, 0.8f)).Png);
        Assert.Equal(Render(WetStroke(BrushKind.BrushPenThick, 0.8f)).Png, Render(WetStroke(BrushKind.BrushPenThick, 0.8f)).Png);
    }

    [Fact]
    public void Brush_pen_without_water_is_a_crisp_line()
    {
        var dry = Render(WetStroke(BrushKind.BrushPenThick, 0f));
        Assert.Equal(255, dry.MaxAlpha);
        Assert.Equal(0f, BrushCatalog.Get(BrushKind.BrushPenThick).DefaultWater); // 이전 획과 같은 모양
        Assert.Equal(0.5f, BrushCatalog.Get(BrushKind.Watercolor).DefaultWater);
    }

    [Fact]
    public void Only_watercolor_and_brush_pens_take_water()
    {
        var wetKinds = BrushCatalog.All.Where(b => b.SupportsWater).Select(b => b.Kind).Order().ToArray();
        Assert.Equal(new[] { BrushKind.BrushPenFine, BrushKind.BrushPenThick, BrushKind.Watercolor }.Order().ToArray(), wetKinds);

        var t = new ToolSettings();
        t.SelectBrush(BrushKind.BallPen);
        t.SetWater(1f);
        Assert.Equal(0f, t.Current.Water);
        t.SelectBrush(BrushKind.Watercolor);
        t.SetWater(5f);
        Assert.Equal(1f, t.Current.Water);
    }

    [Fact]
    public void Water_is_saved_with_the_stroke()
    {
        var s = WetStroke(BrushKind.Watercolor, 0.7f);
        var back = Assert.Single(InkCodec.Decode(InkCodec.Encode([s])));
        Assert.Equal(BrushKind.Watercolor, back.Brush);
        Assert.Equal(0.7f, back.Water);
    }

    [Fact]
    public void Strokes_from_before_water_read_as_dry()
    {
        // 1.1 형식: 머리가 스프레이 불투명도에서 끝난다 (물의 양 4바이트 없음)
        var s = WetStroke(BrushKind.BrushPenThick, 0.9f);
        var data = InkCodec.Encode([s]);
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            var headerLenPos = 4 + 2 + 1 + 4;
            var headerLen = BitConverter.ToUInt16(data, headerLenPos);
            w.Write(data, 0, headerLenPos);
            w.Write((ushort)(headerLen - 4));
            w.Write(data, headerLenPos + 2, headerLen - 4);
            w.Write(data, headerLenPos + 2 + headerLen, data.Length - (headerLenPos + 2 + headerLen));
        }
        var back = Assert.Single(InkCodec.Decode(ms.ToArray()));
        Assert.Equal(0f, back.Water);
        Assert.Equal(s.Points.Count, back.Points.Count);
    }

    [Fact]
    public void Editor_puts_the_water_amount_on_new_strokes()
    {
        using var session = new EditorSession();
        using (var surface = SKSurface.Create(new SKImageInfo(800, 1100))) session.Render(surface.Canvas, 800, 1100, 0);
        session.Tools.SelectBrush(BrushKind.Watercolor);
        session.Tools.SetWater(0.85f);
        session.PointerDown(PointerKind.Pen, 100, 100, 0, 0.5f);
        session.PointerMove(300, 200, 50, 0.5f);
        session.PointerUp();
        Assert.Equal(0.85f, Assert.Single(session.Page.Strokes).Water);

        session.Tools.SelectBrush(BrushKind.BallPen);
        session.PointerDown(PointerKind.Pen, 100, 300, 100, 0.5f);
        session.PointerMove(300, 400, 150, 0.5f);
        session.PointerUp();
        Assert.Equal(0f, session.Page.Strokes[1].Water);
    }

    [Fact]
    public void Water_is_remembered_in_tool_settings_and_favorites()
    {
        var path = Path.Combine(_root, ToolSettingsStore.FileName);
        var t = new ToolSettings();
        t.SelectBrush(BrushKind.BrushPenFine);
        t.SetWater(0.6f);
        t.SaveFavorite(0);
        t.SetWater(0.1f);
        ToolSettingsStore.Save(t, path);

        var back = new ToolSettings();
        ToolSettingsStore.Load(back, path);
        Assert.Equal(0.1f, back.Get(BrushKind.BrushPenFine).Water);
        back.ApplyFavorite(0);
        Assert.Equal(0.6f, back.Current.Water);

        // 1.1의 tools.json에는 물의 양이 없다 → 브러시 기본값
        File.WriteAllText(path, """{ "brushes": { "Watercolor": { "widthMm": 8, "color": "#FF2F6DB5" } } }""");
        var old = new ToolSettings();
        ToolSettingsStore.Load(old, path);
        Assert.Equal(0.5f, old.Get(BrushKind.Watercolor).Water);
        Assert.Equal(8f, old.Get(BrushKind.Watercolor).WidthMm);
    }
}
