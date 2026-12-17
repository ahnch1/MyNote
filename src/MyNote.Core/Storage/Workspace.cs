using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MyNote.Core.Model;
using MyNote.Core.Rendering;

namespace MyNote.Core.Storage;

public sealed record OpenResult(Workspace Workspace, Notebook Notebook, bool Recovered);

/// <summary>
/// 기획서 5장 저장 방식.
/// - 편집 중에는 작업 폴더(압축을 푼 상태)에 바뀐 페이지만 자동 저장한다 (<see cref="Flush"/>).
/// - 노트를 닫거나 앱이 백그라운드로 갈 때 .dnote로 묶는다 (<see cref="Pack"/>).
/// - 묶지 못하고 꺼졌으면, 다음에 열 때 작업 폴더에서 복구한다 (<see cref="OpenOrRecover"/>).
/// </summary>
public sealed class Workspace
{
    public const string SessionFileName = "session.json";

    private readonly Dictionary<string, int> _savedVersions = new();
    private readonly HashSet<string> _staleThumbs = new();
    private readonly HashSet<string> _savedAssets = new(StringComparer.OrdinalIgnoreCase);
    private string? _savedManifestKey;
    private int _savedCoverVersion = -1;
    private bool _dirty;

    private Workspace(string sourcePath, string workDir)
    {
        SourcePath = sourcePath;
        WorkDir = workDir;
    }

    /// <summary>.dnote 파일 경로</summary>
    public string SourcePath { get; }

    /// <summary>압축을 푼 작업 폴더</summary>
    public string WorkDir { get; }

    /// <summary>작업 폴더에는 저장됐지만 아직 .dnote로 묶지 않은 내용이 있음</summary>
    public bool IsDirty => _dirty;

    public static OpenResult OpenOrRecover(string dnotePath, string workRoot, string? newTitle = null)
    {
        var full = Path.GetFullPath(dnotePath);
        var dir = WorkDirFor(full, workRoot);
        var ws = new Workspace(full, dir);

        // 1) 지난번에 묶지 못한 작업분이 있으면 복구
        var session = ws.ReadSession();
        if (session is { Dirty: true } && string.Equals(session.SourcePath, full, StringComparison.OrdinalIgnoreCase)
            && File.Exists(Path.Combine(dir, DnoteEntries.Manifest)))
        {
            try
            {
                var recovered = NotebookSerializer.Read(new DirectoryEntrySource(dir));
                ws.MarkAllSaved(recovered);
                foreach (var p in recovered.Pages) ws._staleThumbs.Add(p.Id);
                ws._dirty = true;
                ws.Pack(recovered);
                return new OpenResult(ws, recovered, Recovered: true);
            }
            catch (Exception)
            {
                // 작업 폴더가 망가졌으면 .dnote 파일에서 다시 연다
            }
        }

        // 2) .dnote 파일을 작업 폴더에 풀어서 열기 (없으면 새로 만들기)
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        Directory.CreateDirectory(dir);

        Notebook nb;
        if (File.Exists(full))
        {
            DnotePackage.ExtractTo(full, dir);
            nb = NotebookSerializer.Read(new DirectoryEntrySource(dir));
            ws.MarkAllSaved(nb);
            ws.WriteSession();
        }
        else
        {
            nb = Notebook.CreateNew(newTitle ?? Path.GetFileNameWithoutExtension(full));
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            ws.Pack(nb);
        }

        return new OpenResult(ws, nb, Recovered: false);
    }

    /// <summary>바뀐 페이지와 페이지 순서만 작업 폴더에 저장한다.</summary>
    public void Flush(Notebook nb)
    {
        var changed = false;

        foreach (var page in nb.Pages)
        {
            if (_savedVersions.TryGetValue(page.Id, out var v) && v == page.Version) continue;
            // 이미지 파일을 페이지 정보보다 먼저 쓴다 (도중에 꺼져도 페이지가 없는 이미지를 가리키지 않게)
            foreach (var img in page.Images)
                if (_savedAssets.Add(img.Asset.Name))
                    AtomicFile.WriteAllBytes(EntryPath(DnoteEntries.Asset(img.Asset.Name)), img.Asset.Data);
            AtomicFile.WriteAllBytes(EntryPath(DnoteEntries.Ink(page.Id)), NotebookSerializer.Ink(page));
            AtomicFile.WriteAllBytes(EntryPath(DnoteEntries.PageJson(page.Id)), NotebookSerializer.PageJson(page));
            _savedVersions[page.Id] = page.Version;
            _staleThumbs.Add(page.Id);
            changed = true;
        }

        if (nb.CoverVersion != _savedCoverVersion)
        {
            SaveCover(nb.Cover);
            _savedCoverVersion = nb.CoverVersion;
            changed = true;
        }

        var key = ManifestKey(nb);
        if (key != _savedManifestKey)
        {
            AtomicFile.WriteAllBytes(EntryPath(DnoteEntries.Manifest), NotebookSerializer.Manifest(nb));
            _savedManifestKey = key;

            // manifest를 먼저 바꾼 뒤 지운 페이지 파일을 정리한다 (도중에 꺼져도 manifest와 파일이 어긋나지 않게)
            var live = nb.Pages.Select(p => p.Id).ToHashSet();
            foreach (var id in _savedVersions.Keys.Where(id => !live.Contains(id)).ToList())
            {
                DeleteEntry(DnoteEntries.Ink(id));
                DeleteEntry(DnoteEntries.PageJson(id));
                DeleteEntry(DnoteEntries.Thumb(id));
                _savedVersions.Remove(id);
                _staleThumbs.Remove(id);
            }
            changed = true;
        }

        if (changed && !_dirty)
        {
            _dirty = true;
            WriteSession();
        }
    }

    /// <summary>작업 폴더를 .dnote로 묶는다. 바뀐 페이지의 미리보기도 이때 만든다.</summary>
    public void Pack(Notebook nb)
    {
        Flush(nb);
        if (!_dirty && File.Exists(SourcePath)) return;

        RemoveUnusedAssets(nb);
        foreach (var page in nb.Pages)
            if (_staleThumbs.Remove(page.Id))
                AtomicFile.WriteAllBytes(EntryPath(DnoteEntries.Thumb(page.Id)), ThumbnailRenderer.RenderWebp(page));

        DnotePackage.PackDirectory(WorkDir, SourcePath, name => name != SessionFileName);
        _dirty = false;
        WriteSession();
    }

    /// <summary>
    /// 어느 페이지에서도 쓰지 않는 이미지 파일을 지운다. 묶을 때만 정리하므로,
    /// 지운 뒤 실행 취소로 이미지를 되살리면 다음 저장 때 다시 쓴다 (내용은 메모리에 있다).
    /// </summary>
    private void RemoveUnusedAssets(Notebook nb)
    {
        var used = nb.Pages.SelectMany(p => p.Images).Select(i => i.Asset.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var dir = Path.Combine(WorkDir, DnoteEntries.AssetsDir);
        if (!Directory.Exists(dir)) return;
        foreach (var file in Directory.GetFiles(dir))
        {
            var name = Path.GetFileName(file);
            if (used.Contains(name)) continue;
            File.Delete(file);
            _savedAssets.Remove(name);
            _dirty = true;
        }
    }

    /// <summary>커버 이미지를 먼저 쓰고 cover.json을 바꾼 뒤, 쓰지 않는 예전 커버 이미지를 지운다.</summary>
    private void SaveCover(Cover cover)
    {
        if (cover.Image is { } img && !File.Exists(EntryPath(DnoteEntries.CoverImage(img.Name))))
            AtomicFile.WriteAllBytes(EntryPath(DnoteEntries.CoverImage(img.Name)), img.Data);
        AtomicFile.WriteAllBytes(EntryPath(DnoteEntries.Cover), NotebookSerializer.Cover(cover));

        var dir = Path.Combine(WorkDir, DnoteEntries.CoverDir);
        foreach (var file in Directory.GetFiles(dir))
        {
            var name = Path.GetFileName(file);
            if (name == Path.GetFileName(DnoteEntries.Cover) || name == cover.Image?.Name) continue;
            File.Delete(file);
        }
    }

    private void MarkAllSaved(Notebook nb)
    {
        _savedCoverVersion = nb.CoverVersion;
        _savedAssets.Clear();
        foreach (var img in nb.Pages.SelectMany(p => p.Images)) _savedAssets.Add(img.Asset.Name);
        _savedVersions.Clear();
        foreach (var p in nb.Pages) _savedVersions[p.Id] = p.Version;
        _savedManifestKey = ManifestKey(nb);
    }

    private static string ManifestKey(Notebook nb) =>
        nb.Version + "\n" + string.Join(",", nb.Pages.Select(p => p.Id));

    private string EntryPath(string entry) => Path.Combine(WorkDir, entry.Replace('/', Path.DirectorySeparatorChar));

    private void DeleteEntry(string entry)
    {
        var p = EntryPath(entry);
        if (File.Exists(p)) File.Delete(p);
    }

    private WorkSessionDto? ReadSession()
    {
        try
        {
            var p = Path.Combine(WorkDir, SessionFileName);
            return File.Exists(p) ? JsonSerializer.Deserialize(File.ReadAllBytes(p), DnoteJsonContext.Pretty.WorkSessionDto) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void WriteSession() => AtomicFile.WriteAllBytes(Path.Combine(WorkDir, SessionFileName),
        JsonSerializer.SerializeToUtf8Bytes(new WorkSessionDto { SourcePath = SourcePath, Dirty = _dirty, UpdatedAt = DateTimeOffset.Now },
            DnoteJsonContext.Pretty.WorkSessionDto));

    /// <summary>.dnote 파일 하나의 작업 폴더 (경로로 정해진다).</summary>
    public static string WorkDirFor(string dnotePath, string workRoot) =>
        Path.Combine(workRoot, "nb_" + Hash(Path.GetFullPath(dnotePath)));

    private static string Hash(string path) =>
        Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(path.ToLowerInvariant())))[..12].ToLowerInvariant();
}
