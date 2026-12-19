using MyNote.Core.Brushes;
using MyNote.Core.Editing;
using MyNote.Core.Model;
using MyNote.Core.Storage;

namespace MyNote.Core.Tests;

/// <summary>1.1: 도구 설정 저장, 즐겨찾기 3개, 노트 복제 (기획서 3.1, 3.5).</summary>
public sealed class Release11Tests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mynote_test_" + Guid.NewGuid().ToString("N")[..8]);

    public Release11Tests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private string ToolsPath => Path.Combine(_root, ToolSettingsStore.FileName);

    // ---------- 즐겨찾기 ----------

    [Fact]
    public void Favorite_restores_brush_and_its_settings()
    {
        var t = new ToolSettings();
        t.SelectBrush(BrushKind.BrushPenThick);
        t.SetWidth(6f);
        t.SetColor(0xFFD93025);
        t.SetLineType(LineType.DashFollow);
        Assert.True(t.SaveFavorite(1));
        Assert.True(t.IsFavoriteActive(1));

        t.SetWidth(2f);
        t.SetColor(0xFF1E6FD9);
        t.SelectBrush(BrushKind.Pencil);
        Assert.False(t.IsFavoriteActive(1));

        Assert.True(t.ApplyFavorite(1));
        Assert.Equal(Tool.Brush, t.ActiveTool);
        Assert.Equal(BrushKind.BrushPenThick, t.ActiveBrush);
        Assert.Equal(6f, t.Current.WidthMm);
        Assert.Equal(0xFFD93025, t.Current.Color);
        Assert.Equal(LineType.DashFollow, t.Current.Line.Type);
        Assert.True(t.IsFavoriteActive(1));
    }

    [Fact]
    public void Favorite_needs_a_brush_and_empty_slots_do_nothing()
    {
        var t = new ToolSettings();
        t.SelectEraser();
        Assert.False(t.SaveFavorite(0));
        Assert.False(t.ApplyFavorite(0));
        Assert.False(t.SaveFavorite(ToolSettings.FavoriteCount));
        Assert.All(t.Favorites, Assert.Null);

        t.SelectBrush(BrushKind.BallPen);
        t.SaveFavorite(2);
        t.ClearFavorite(2);
        Assert.Null(t.Favorites[2]);
    }

    // ---------- 도구 설정 저장 ----------

    [Fact]
    public void Tool_settings_survive_save_and_load()
    {
        var t = new ToolSettings();
        t.SelectBrush(BrushKind.NibConcave);
        t.SetWidth(7f);
        t.SetNibAngle(30f);
        t.SetColor(0xFF7B3FB5);
        t.SaveFavorite(0);
        t.SelectBrush(BrushKind.SpraySplatter);
        t.SetSpray(new SprayOptions(2f, 1.5f, 0.5f, 0.7f));
        t.SetPressureSensitivity(1.6f);
        t.SetSpeedStrength(0.3f);
        t.SelectEraser();
        t.SetWidth(6f);
        t.SelectBrush(BrushKind.Highlighter);
        ToolSettingsStore.Save(t, ToolsPath);

        var back = new ToolSettings();
        var changed = 0;
        back.Changed += () => changed++;
        Assert.True(ToolSettingsStore.Load(back, ToolsPath));
        Assert.Equal(1, changed);

        Assert.Equal(BrushKind.Highlighter, back.ActiveBrush);
        Assert.Equal(7f, back.Get(BrushKind.NibConcave).WidthMm);
        Assert.Equal(30f, back.Get(BrushKind.NibConcave).NibAngleDeg);
        Assert.Equal(0xFF7B3FB5, back.Get(BrushKind.NibConcave).Color);
        Assert.Equal(new SprayOptions(2f, 1.5f, 0.5f, 0.7f), back.Get(BrushKind.SpraySplatter).Spray);
        Assert.Equal(1.6f, back.PressureSensitivity);
        Assert.Equal(0.3f, back.SpeedStrength);
        Assert.Equal(6f, back.EraserRadiusMm);
        Assert.Equal(t.RecentColors, back.RecentColors);
        Assert.Equal(BrushKind.SpraySplatter, back.BrushFor(BrushCategory.Spray));
        Assert.Equal(t.Favorites[0], back.Favorites[0]);
        Assert.Null(back.Favorites[1]);
    }

    [Fact]
    public void Broken_or_odd_tool_files_keep_defaults()
    {
        var t = new ToolSettings();
        Assert.False(ToolSettingsStore.Load(t, ToolsPath)); // 없음

        File.WriteAllText(ToolsPath, "{ not json");
        Assert.False(ToolSettingsStore.Load(t, ToolsPath));

        File.WriteAllText(ToolsPath, """
            { "activeBrush": "NoSuchBrush", "pressureSensitivity": 99,
              "recentColors": ["#FF112233", "bad"],
              "brushes": { "BallPen": { "widthMm": 999, "color": "#FF010203", "line": "Wavy" }, "Nope": { "widthMm": 1, "color": "#FF000000" } },
              "favorites": [ { "brush": "Nope" }, null ] }
            """);
        Assert.True(ToolSettingsStore.Load(t, ToolsPath));
        Assert.Equal(BrushKind.FountainPen, t.ActiveBrush);
        Assert.Equal(2f, t.PressureSensitivity);
        Assert.Equal(new uint[] { 0xFF112233 }, t.RecentColors);
        Assert.Equal(BrushCatalog.Get(BrushKind.BallPen).MaxWidthMm, t.Get(BrushKind.BallPen).WidthMm);
        Assert.Equal(LineType.Solid, t.Get(BrushKind.BallPen).Line.Type);
        Assert.All(t.Favorites, Assert.Null);
    }

    // ---------- 노트 복제 ----------

    [Fact]
    public void Duplicate_copies_pages_under_a_new_title()
    {
        var lib = new NotebookLibrary(Path.Combine(_root, "notebooks"), Path.Combine(_root, "work"));
        var r = lib.CreateNew("일기");
        r.Notebook.Pages[0].Strokes.Add(TestStrokes.Line(10, 80));
        r.Notebook.Pages[0].MarkChanged();
        r.Notebook.Pages.Add(r.Notebook.NewPage());
        r.Workspace.Pack(r.Notebook);

        var copy = lib.Duplicate(r.Workspace.SourcePath, NotebookLibrary.CopyTitle("일기"));
        Assert.EndsWith("일기 사본.mnt", copy);
        var nb = NotePackage.Read(copy);
        Assert.Equal("일기 사본", nb.Title);
        Assert.Equal(2, nb.Pages.Count);
        Assert.Single(nb.Pages[0].Strokes);
        Assert.Equal("일기", NotePackage.Read(r.Workspace.SourcePath).Title);

        // 한 번 더 복제하면 번호가 붙는다
        Assert.EndsWith("일기 사본 (2).mnt", lib.Duplicate(r.Workspace.SourcePath, "일기 사본"));
        Assert.Equal(3, lib.List().Count);
    }
}
