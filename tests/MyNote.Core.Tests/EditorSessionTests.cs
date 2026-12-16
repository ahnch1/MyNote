using MyNote.Core.Editing;
using MyNote.Core.Model;
using SkiaSharp;

namespace MyNote.Core.Tests;

public class EditorSessionTests
{
    private const int W = 1000, H = 1414;

    private static EditorSession NewSession()
    {
        var s = new EditorSession();
        using var surface = SKSurface.Create(new SKImageInfo(W, H));
        s.Render(surface.Canvas, W, H, 0); // 레이아웃 확정
        return s;
    }

    private static void Draw(EditorSession s, float x0, float x1, float y, PointerKind kind = PointerKind.Pen)
    {
        s.PointerDown(kind, x0, y, 0, 0.5f);
        for (var x = x0 + 10; x <= x1; x += 10) s.PointerMove(x, y, (long)(x - x0), 0.5f);
        s.PointerUp();
    }

    [Fact]
    public void Touch_does_not_draw()
    {
        var s = NewSession();
        Assert.False(s.PointerDown(PointerKind.Touch, 100, 100, 0, 1f));
        s.PointerUp();
        Assert.Empty(s.Page.Strokes);
    }

    [Fact]
    public void Draw_undo_redo()
    {
        var s = NewSession();
        Draw(s, 100, 400, 300);
        Draw(s, 100, 400, 500);
        Assert.Equal(2, s.Page.Strokes.Count);

        s.Undo();
        Assert.Single(s.Page.Strokes);
        s.Redo();
        Assert.Equal(2, s.Page.Strokes.Count);
        Assert.False(s.CanRedo);
    }

    [Fact]
    public void Eraser_removes_whole_stroke_and_undo_restores_order()
    {
        var s = NewSession();
        Draw(s, 100, 400, 300);
        Draw(s, 100, 400, 500);
        Draw(s, 100, 400, 700);
        var middle = s.Page.Strokes[1];

        // 펜 뒤쪽 지우개로 가운데 획만 가로지르기
        s.PointerDown(PointerKind.PenEraser, 250, 450, 0, 1f);
        s.PointerMove(250, 550, 10, 1f);
        s.PointerUp();

        Assert.Equal(2, s.Page.Strokes.Count);
        Assert.DoesNotContain(middle, s.Page.Strokes);

        s.Undo();
        Assert.Same(middle, s.Page.Strokes[1]);
    }

    [Fact]
    public void Clear_is_undoable()
    {
        var s = NewSession();
        Draw(s, 100, 400, 300);
        Draw(s, 100, 400, 500);
        s.ClearPage();
        Assert.Empty(s.Page.Strokes);
        s.Undo();
        Assert.Equal(2, s.Page.Strokes.Count);
    }

    [Fact]
    public void New_stroke_uses_current_tool_settings()
    {
        var s = NewSession();
        s.Tools.SelectBrush(BrushKind.Highlighter);
        s.Tools.SetColor(0xFFD93025);
        s.Tools.SetLineType(LineType.DashFollow);
        Draw(s, 100, 400, 300);

        var st = s.Page.Strokes[0];
        Assert.Equal(BrushKind.Highlighter, st.Brush);
        Assert.Equal(0xFFD93025, st.Color);
        Assert.Equal(LineType.DashFollow, st.Line.Type);
        Assert.Equal(6f, st.BaseWidthMm);
    }

    [Fact]
    public void Rendering_is_deterministic_for_pencil()
    {
        byte[] RenderOnce()
        {
            var s = NewSession();
            s.Tools.SelectBrush(BrushKind.Pencil);
            s.Page.Strokes.Add(TestStrokes.Line(20, 120, 60, BrushKind.Pencil, 2f, 0.8f, seed: 42));
            s.Page.MarkChanged();
            using var surface = SKSurface.Create(new SKImageInfo(W, H));
            s.Render(surface.Canvas, W, H, 0);
            using var img = surface.Snapshot();
            using var data = img.Encode(SKEncodedImageFormat.Png, 100);
            return data.ToArray();
        }

        Assert.Equal(RenderOnce(), RenderOnce());
    }
}
