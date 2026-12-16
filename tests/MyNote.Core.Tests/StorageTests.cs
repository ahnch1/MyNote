using System.IO.Compression;
using System.Text;
using MyNote.Core.Model;
using MyNote.Core.Storage;

namespace MyNote.Core.Tests;

public sealed class StorageTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mynote_test_" + Guid.NewGuid().ToString("N")[..8]);
    private string Notes => Path.Combine(_root, "notes");
    private string Work => Path.Combine(_root, "work");

    public StorageTests() => Directory.CreateDirectory(Notes);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* 무시 */ }
    }

    private static Stroke SampleStroke(int seed = 3) => new()
    {
        Brush = BrushKind.BrushPenThick,
        Line = new LineStyle(LineType.DashDotFollow, 6, 2.5f, 1.5f),
        Color = 0x80D93025,
        BaseWidthMm = 3.5f,
        Seed = seed,
        PressureSensitivity = 1.4f,
        SpeedStrength = 0.3f,
        Points =
        {
            new InkPoint(10.5f, 20.25f, 0, 0.1f, 0.2f, 1.1f),
            new InkPoint(11.5f, 22f, 16, 0.9f, 0.4f, 1.2f),
        },
    };

    private static void AssertSame(Stroke a, Stroke b)
    {
        Assert.Equal(a.Brush, b.Brush);
        Assert.Equal(a.Line, b.Line);
        Assert.Equal(a.Color, b.Color);
        Assert.Equal(a.BaseWidthMm, b.BaseWidthMm);
        Assert.Equal(a.Seed, b.Seed);
        Assert.Equal(a.PressureSensitivity, b.PressureSensitivity);
        Assert.Equal(a.SpeedStrength, b.SpeedStrength);
        Assert.Equal(a.Points, b.Points);
    }

    [Fact]
    public void Ink_roundtrip_keeps_every_value()
    {
        var s = SampleStroke();
        var back = InkCodec.Decode(InkCodec.Encode([s, SampleStroke(9)]));
        Assert.Equal(2, back.Count);
        AssertSame(s, back[0]);
    }

    [Fact]
    public void Ink_reader_skips_fields_added_by_newer_version()
    {
        // 머리에 4바이트, 점마다 4바이트를 덧붙인 "미래 버전 1" 데이터를 손으로 만든다
        var s = SampleStroke();
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms, Encoding.UTF8);
        w.Write("DINK"u8.ToArray()); w.Write((ushort)1); w.Write((byte)28); w.Write(1);
        var hs = new MemoryStream();
        var h = new BinaryWriter(hs, Encoding.UTF8);
        h.Write("brushpen_thick"); h.Write("dashdot"); h.Write(s.Color); h.Write(s.BaseWidthMm); h.Write(s.Seed);
        h.Write(s.PressureSensitivity); h.Write(s.SpeedStrength); h.Write(6f); h.Write(2.5f); h.Write(1.5f);
        h.Write(12345); // 새 값
        w.Write((ushort)hs.Length); w.Write(hs.ToArray());
        w.Write(s.Points.Count);
        foreach (var p in s.Points)
        {
            w.Write(p.X); w.Write(p.Y); w.Write((uint)p.TimeMs); w.Write(p.Pressure); w.Write(p.TiltRad); w.Write(p.OrientationRad);
            w.Write(7f); // 새 값
        }

        AssertSame(s, InkCodec.Decode(ms.ToArray())[0]);
    }

    [Fact]
    public void Ink_rejects_garbage()
    {
        Assert.Throws<InvalidDataException>(() => InkCodec.Decode("NOPE...."u8.ToArray()));
    }

    [Fact]
    public void New_notebook_file_matches_planned_layout()
    {
        var path = Path.Combine(Notes, "일기.dnote");
        var r = Workspace.OpenOrRecover(path, Work);
        Assert.True(File.Exists(path));
        Assert.Equal("일기", r.Notebook.Title);

        using var zip = ZipFile.OpenRead(path);
        var names = zip.Entries.Select(e => e.FullName).ToHashSet();
        var pid = r.Notebook.Pages[0].Id;
        Assert.Contains("manifest.json", names);
        Assert.Contains("cover/cover.json", names);
        Assert.Contains($"pages/{pid}.json", names);
        Assert.Contains($"pages/{pid}.ink", names);
        Assert.Contains($"thumbs/{pid}.webp", names);
        Assert.DoesNotContain(Workspace.SessionFileName, names);

        using var reader = new StreamReader(zip.GetEntry("manifest.json")!.Open());
        var manifest = reader.ReadToEnd();
        Assert.Contains("\"formatVersion\": 1", manifest);
        Assert.Contains("\"title\": \"일기\"", manifest);
    }

    [Fact]
    public void Save_and_reopen_restores_pages_strokes_and_dates()
    {
        var path = Path.Combine(Notes, "a.dnote");
        var r = Workspace.OpenOrRecover(path, Work);
        var nb = r.Notebook;
        nb.Pages[0].Strokes.Add(SampleStroke());
        nb.Pages[0].MarkChanged();
        var p2 = nb.NewPage();
        p2.Date = new DateOnly(2027, 1, 1);
        nb.Pages.Add(p2);
        r.Workspace.Pack(nb);

        // 작업 폴더를 지워 .dnote에서만 읽게 한다
        Directory.Delete(Work, true);
        var back = Workspace.OpenOrRecover(path, Work).Notebook;

        Assert.False(Workspace.OpenOrRecover(path, Work).Recovered);
        Assert.Equal(nb.Id, back.Id);
        Assert.Equal(nb.Pages.Select(p => p.Id), back.Pages.Select(p => p.Id));
        AssertSame(nb.Pages[0].Strokes[0], back.Pages[0].Strokes[0]);
        Assert.Equal(new DateOnly(2027, 1, 1), back.Pages[1].Date);
    }

    [Fact]
    public void Unpacked_changes_are_recovered_after_crash()
    {
        var path = Path.Combine(Notes, "crash.dnote");
        var r = Workspace.OpenOrRecover(path, Work);
        r.Notebook.Pages[0].Strokes.Add(SampleStroke());
        r.Notebook.Pages[0].MarkChanged();
        r.Workspace.Flush(r.Notebook); // 자동 저장만 하고 묶기 전에 "꺼짐"
        Assert.True(r.Workspace.IsDirty);
        Assert.Empty(DnotePackage.Read(path).Pages[0].Strokes);

        var again = Workspace.OpenOrRecover(path, Work);
        Assert.True(again.Recovered);
        Assert.Single(again.Notebook.Pages[0].Strokes);
        Assert.Single(DnotePackage.Read(path).Pages[0].Strokes); // 복구하면서 .dnote도 갱신
    }

    [Fact]
    public void Deleted_page_files_are_removed_and_undo_rewrites_them()
    {
        var path = Path.Combine(Notes, "del.dnote");
        var r = Workspace.OpenOrRecover(path, Work);
        var nb = r.Notebook;
        var extra = nb.NewPage();
        nb.Pages.Add(extra);
        r.Workspace.Flush(nb);
        var inkFile = Path.Combine(r.Workspace.WorkDir, "pages", extra.Id + ".ink");
        Assert.True(File.Exists(inkFile));

        nb.Pages.Remove(extra);
        r.Workspace.Flush(nb);
        Assert.False(File.Exists(inkFile));

        nb.Pages.Add(extra);
        r.Workspace.Pack(nb);
        Assert.Equal(2, DnotePackage.Read(path).Pages.Count);
    }

    [Fact]
    public void Failed_pack_keeps_previous_file()
    {
        var path = Path.Combine(Notes, "keep.dnote");
        var r = Workspace.OpenOrRecover(path, Work);
        var before = File.ReadAllBytes(path);

        // 작업 폴더의 필기 데이터를 망가뜨리면 검증에 실패해야 한다
        r.Notebook.Pages[0].MarkChanged();
        r.Workspace.Flush(r.Notebook);
        File.WriteAllText(Path.Combine(r.Workspace.WorkDir, "pages", r.Notebook.Pages[0].Id + ".ink"), "broken");
        Assert.ThrowsAny<Exception>(() => DnotePackage.PackDirectory(r.Workspace.WorkDir, path, n => n != Workspace.SessionFileName));

        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void Library_remembers_last_notebook_and_page()
    {
        var lib = new NotebookLibrary(Notes, Work);
        var a = lib.CreateNew("가");
        lib.CreateNew("나");
        lib.Open(a.Workspace.SourcePath);
        lib.RememberPage(3);

        var lib2 = new NotebookLibrary(Notes, Work);
        Assert.Equal(a.Workspace.SourcePath, lib2.LastOpenedPath);
        Assert.Equal(3, lib2.LastPageIndex);
        Assert.Equal("가", lib2.OpenLastOrNew("기본").Notebook.Title);
        Assert.Equal(2, lib2.List().Count);
    }

    [Fact]
    public void Library_import_validates_and_avoids_name_clash()
    {
        var lib = new NotebookLibrary(Notes, Work);
        var src = lib.CreateNew("공유");

        using (var fs = File.OpenRead(src.Workspace.SourcePath))
        {
            var imported = lib.Import(fs);
            Assert.EndsWith("공유 (2).dnote", imported);
        }

        using var junk = new MemoryStream("not a zip"u8.ToArray());
        Assert.ThrowsAny<Exception>(() => lib.Import(junk));
        Assert.Equal(2, lib.List().Count);
    }
}
