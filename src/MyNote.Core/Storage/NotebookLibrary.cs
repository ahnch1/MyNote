using System.Text.Json;
using MyNote.Core.Model;

namespace MyNote.Core.Storage;

public sealed record NotebookEntry(string Path, string Title, int PageCount, DateTime Modified, Cover Cover, int CoverYear);

/// <summary>
/// 노트 보관 폴더와 작업 폴더, 마지막으로 연 노트 기억. WPF와 Android가 경로만 달리해 같이 쓴다.
/// </summary>
public sealed class NotebookLibrary
{
    private const string StateFileName = "app.json";
    private AppStateDto _state;

    public NotebookLibrary(string notebooksDir, string workRoot)
    {
        NotebooksDir = notebooksDir;
        WorkRoot = workRoot;
        Directory.CreateDirectory(notebooksDir);
        Directory.CreateDirectory(workRoot);
        _state = LoadState();
    }

    public string NotebooksDir { get; }
    public string WorkRoot { get; }
    public string? LastOpenedPath => _state.LastOpenedPath;
    public int LastPageIndex => _state.LastPageIndex;

    public IReadOnlyList<NotebookEntry> List()
    {
        var list = new List<NotebookEntry>();
        foreach (var path in Directory.EnumerateFiles(NotebooksDir, "*" + DnotePackage.Extension))
        {
            try
            {
                var info = DnotePackage.ReadInfo(path);
                list.Add(new NotebookEntry(path, info.Title, info.PageCount, File.GetLastWriteTime(path), info.Cover, info.CoverYear));
            }
            catch (Exception)
            {
                // 읽을 수 없는 파일은 목록에서 뺀다
            }
        }
        return list.OrderByDescending(e => e.Modified).ToList();
    }

    public OpenResult Open(string path)
    {
        var r = Workspace.OpenOrRecover(path, WorkRoot);
        Remember(r.Workspace.SourcePath, 0);
        return r;
    }

    public OpenResult CreateNew(string title)
    {
        var r = Workspace.OpenOrRecover(UniquePath(title), WorkRoot, title);
        Remember(r.Workspace.SourcePath, 0);
        return r;
    }

    /// <summary>마지막 노트 → 가장 최근 노트 → 새 노트 순으로 연다.</summary>
    public OpenResult OpenLastOrNew(string defaultTitle)
    {
        var page = _state.LastPageIndex;
        foreach (var path in new[] { _state.LastOpenedPath }.Concat(List().Select(e => e.Path)))
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) continue;
            try
            {
                var r = Open(path);
                if (path == r.Workspace.SourcePath) Remember(path, page);
                return r;
            }
            catch (Exception)
            {
                // 다음 후보로
            }
        }
        return CreateNew(defaultTitle);
    }

    /// <summary>현재 페이지를 기억해 다음 실행 때 같은 페이지로 연다.</summary>
    public void RememberPage(int index)
    {
        if (_state.LastPageIndex == index) return;
        Remember(_state.LastOpenedPath, index);
    }

    /// <summary>외부 .dnote를 검증한 뒤 보관 폴더로 복사한다.</summary>
    /// <returns>복사된 파일 경로</returns>
    public string Import(Stream source)
    {
        var tmp = Path.Combine(WorkRoot, "import" + DnotePackage.Extension + ".tmp");
        try
        {
            using (var fs = File.Create(tmp)) source.CopyTo(fs);
            var nb = DnotePackage.Read(tmp); // 검증
            var dest = UniquePath(nb.Title);
            File.Move(tmp, dest);
            return dest;
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    /// <summary>제목으로 겹치지 않는 파일 경로를 만든다.</summary>
    public string UniquePath(string title)
    {
        var name = new string(title.Trim().Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray());
        if (string.IsNullOrWhiteSpace(name)) name = "노트";
        var path = Path.Combine(NotebooksDir, name + DnotePackage.Extension);
        for (var i = 2; File.Exists(path); i++) path = Path.Combine(NotebooksDir, $"{name} ({i}){DnotePackage.Extension}");
        return path;
    }

    private void Remember(string? path, int page)
    {
        _state = new AppStateDto { LastOpenedPath = path, LastPageIndex = page };
        try
        {
            AtomicFile.WriteAllBytes(Path.Combine(WorkRoot, StateFileName),
                JsonSerializer.SerializeToUtf8Bytes(_state, DnoteJsonContext.Pretty.AppStateDto));
        }
        catch (IOException)
        {
            // 상태 기억 실패는 치명적이지 않다
        }
    }

    private AppStateDto LoadState()
    {
        try
        {
            var p = Path.Combine(WorkRoot, StateFileName);
            if (File.Exists(p)) return JsonSerializer.Deserialize(File.ReadAllBytes(p), DnoteJsonContext.Pretty.AppStateDto) ?? new();
        }
        catch (Exception)
        {
            // 무시하고 기본값
        }
        return new AppStateDto();
    }
}
