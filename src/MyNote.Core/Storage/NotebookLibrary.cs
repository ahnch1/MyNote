using System.IO.Compression;
using System.Text.Json;
using MyNote.Core.Model;

namespace MyNote.Core.Storage;

public sealed record NotebookEntry(string Path, string Title, int PageCount, DateTime Modified, Cover Cover, int CoverYear);

/// <summary>휴지통으로 옮긴 노트. <see cref="NotebookLibrary.Restore"/>로 되살린다.</summary>
public sealed record DeletedNotebook(string OriginalPath, string TrashPath, string Title);

/// <summary>
/// 노트 보관 폴더와 작업 폴더, 마지막으로 연 노트 기억. WPF와 Android가 경로만 달리해 같이 쓴다.
/// </summary>
public sealed class NotebookLibrary
{
    private const string StateFileName = "app.json";
    private const string TrashDirName = "trash";

    /// <summary>지운 노트를 휴지통에 두는 기간. 지나면 라이브러리를 열 때 비운다.</summary>
    public static readonly TimeSpan TrashKeep = TimeSpan.FromDays(30);
    private AppStateDto _state;

    public NotebookLibrary(string notebooksDir, string workRoot)
    {
        NotebooksDir = notebooksDir;
        WorkRoot = workRoot;
        Directory.CreateDirectory(notebooksDir);
        Directory.CreateDirectory(workRoot);
        _state = LoadState();
        MigrateLegacyFiles();
        PurgeTrash(DateTime.Now - TrashKeep);
    }

    /// <summary>지운 노트를 잠시 두는 곳 (작업 폴더 안이라 책장에는 보이지 않는다).</summary>
    public string TrashDir => Path.Combine(WorkRoot, TrashDirName);

    public string NotebooksDir { get; }
    public string WorkRoot { get; }
    public string? LastOpenedPath => _state.LastOpenedPath;
    public int LastPageIndex => _state.LastPageIndex;

    /// <summary>PDF·PNG 내보내기에 속지(언더레이 + 재질)를 넣을지. 마지막 선택을 기억한다 (기획서 3.7).</summary>
    public bool ExportIncludePaper
    {
        get => _state.ExportIncludePaper ?? true;
        set
        {
            if (ExportIncludePaper == value) return;
            _state.ExportIncludePaper = value;
            SaveState();
        }
    }

    /// <summary>가로 화면에서 2페이지 펼침으로 볼지. 다음에 가로로 열 때 그대로 쓴다 (기획서 3.5).</summary>
    public bool SpreadView
    {
        get => _state.SpreadView ?? false;
        set
        {
            if (SpreadView == value) return;
            _state.SpreadView = value;
            SaveState();
        }
    }

    public IReadOnlyList<NotebookEntry> List()
    {
        var list = new List<NotebookEntry>();
        foreach (var path in NoteFiles())
        {
            try
            {
                var info = NotePackage.ReadInfo(path);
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

    /// <summary>외부 .mnt를 검증한 뒤 보관 폴더로 복사한다.</summary>
    /// <returns>복사된 파일 경로</returns>
    public string Import(Stream source)
    {
        var tmp = Path.Combine(WorkRoot, "import" + NotePackage.Extension + ".tmp");
        try
        {
            using (var fs = File.Create(tmp)) source.CopyTo(fs);
            var nb = NotePackage.Read(tmp); // 검증
            var dest = UniquePath(nb.Title);
            File.Move(tmp, dest);
            return dest;
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    // ================= 복제 (기획서 3.5 노트북 관리) =================

    /// <summary>"제목 사본" 처럼 복제본에 쓸 제목.</summary>
    public static string CopyTitle(string title) => title.Trim() + " 사본";

    /// <summary>
    /// 노트를 통째로(페이지·이미지·표지) 복제해 보관 폴더에 새 제목으로 둔다. 원본은 그대로다.
    /// 지금 열린 노트라면 먼저 Pack해 최신 내용을 담는다.
    /// </summary>
    /// <returns>복제한 파일 경로</returns>
    public string Duplicate(string path, string newTitle)
    {
        newTitle = string.IsNullOrWhiteSpace(newTitle) ? CopyTitle(NotePackage.ReadInfo(path).Title) : newTitle.Trim();
        var dest = UniquePath(newTitle);
        File.Copy(path, dest);
        try
        {
            var r = Workspace.OpenOrRecover(dest, WorkRoot);
            r.Notebook.Title = newTitle; // 제목이 바뀌어 manifest를 다시 쓰고 묶는다
            r.Workspace.Pack(r.Notebook);
            Directory.Delete(r.Workspace.WorkDir, recursive: true);
            return dest;
        }
        catch
        {
            try { File.Delete(dest); } catch (IOException) { }
            throw;
        }
    }

    // ================= 삭제 (기획서 3.5 노트북 관리) =================

    /// <summary>
    /// 노트를 휴지통으로 옮기고 그 노트의 작업 폴더를 지운다. 지금 열린 노트라면 먼저 다른 노트를 열어야 한다.
    /// 휴지통의 노트는 <see cref="TrashKeep"/> 동안 남아 <see cref="Restore"/>로 되살릴 수 있다.
    /// </summary>
    public DeletedNotebook Delete(string path)
    {
        var full = Path.GetFullPath(path);
        if (!File.Exists(full)) throw new FileNotFoundException("노트 파일이 없습니다.", full);
        var title = Path.GetFileNameWithoutExtension(full);
        try { title = NotePackage.ReadInfo(full).Title; } catch (Exception) { /* 망가진 파일도 지울 수 있게 */ }

        Directory.CreateDirectory(TrashDir);
        var trash = Path.Combine(TrashDir, $"{DateTime.Now:yyyyMMdd_HHmmss}_{Path.GetFileName(full)}");
        for (var i = 2; File.Exists(trash); i++)
            trash = Path.Combine(TrashDir, $"{DateTime.Now:yyyyMMdd_HHmmss}_{i}_{Path.GetFileName(full)}");
        File.Move(full, trash);
        File.SetLastWriteTime(trash, DateTime.Now); // 휴지통 보관 기간은 지운 때부터

        var work = Workspace.WorkDirFor(full, WorkRoot);
        try { if (Directory.Exists(work)) Directory.Delete(work, recursive: true); }
        catch (IOException) { /* 남아도 다음에 열 때 정리된다 */ }

        if (string.Equals(_state.LastOpenedPath, full, StringComparison.OrdinalIgnoreCase)) Remember(null, 0);
        return new DeletedNotebook(full, trash, title);
    }

    /// <summary>휴지통의 노트를 원래 자리로 되돌린다. 같은 이름의 노트가 생겼으면 다른 이름으로.</summary>
    /// <returns>되살린 파일 경로</returns>
    public string Restore(DeletedNotebook deleted)
    {
        if (!File.Exists(deleted.TrashPath)) throw new FileNotFoundException("휴지통에 노트가 없습니다.", deleted.TrashPath);
        var dest = File.Exists(deleted.OriginalPath) ? UniquePath(deleted.Title) : deleted.OriginalPath;
        File.Move(deleted.TrashPath, dest);
        return dest;
    }

    /// <summary>휴지통에서 오래된 노트를 지운다.</summary>
    public void PurgeTrash(DateTime olderThan)
    {
        if (!Directory.Exists(TrashDir)) return;
        foreach (var file in Directory.GetFiles(TrashDir))
        {
            try { if (File.GetLastWriteTime(file) < olderThan) File.Delete(file); }
            catch (IOException) { /* 다음 기회에 */ }
        }
    }

    // ================= 백업 (기획서 8장 6단계) =================

    public const string BackupExtension = ".zip";

    public string BackupFileName(DateTime now) => $"MyNote_백업_{now:yyyyMMdd_HHmm}{BackupExtension}";

    /// <summary>보관 폴더의 모든 노트(.mnt)를 zip 하나로 묶는다. 지금 열린 노트는 먼저 Pack해 둔다.</summary>
    /// <returns>담은 노트 수</returns>
    public int CreateBackup(Stream output)
    {
        var count = 0;
        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        foreach (var path in NoteFiles().Order(StringComparer.Ordinal))
        {
            zip.CreateEntryFromFile(path, Path.GetFileName(path), CompressionLevel.NoCompression); // .mnt는 이미 압축됨
            count++;
        }
        return count;
    }

    /// <summary>
    /// 백업 zip의 노트를 하나씩 검증해 보관 폴더로 가져온다. 이미 있는 노트는 덮어쓰지 않고 다른 이름으로 둔다.
    /// 읽을 수 없는 항목은 건너뛴다.
    /// </summary>
    /// <returns>가져온 노트 수, 건너뛴 항목 수</returns>
    public (int Restored, int Skipped) RestoreBackup(Stream input)
    {
        int restored = 0, skipped = 0;
        using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        foreach (var entry in zip.Entries)
        {
            if (!NotePackage.IsNoteFile(entry.Name)) continue; // 이전 백업의 .dnote도 받는다
            try
            {
                using var es = entry.Open();
                Import(es);
                restored++;
            }
            catch (Exception)
            {
                skipped++;
            }
        }
        return (restored, skipped);
    }

    /// <summary>제목으로 겹치지 않는 파일 경로를 만든다.</summary>
    public string UniquePath(string title)
    {
        var name = new string(title.Trim().Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray());
        if (string.IsNullOrWhiteSpace(name)) name = "노트";
        var path = Path.Combine(NotebooksDir, name + NotePackage.Extension);
        for (var i = 2; File.Exists(path); i++) path = Path.Combine(NotebooksDir, $"{name} ({i}){NotePackage.Extension}");
        return path;
    }

    /// <summary>보관 폴더의 노트 파일 (.mnt, 바꾸지 못한 이전 .dnote 포함).</summary>
    private IEnumerable<string> NoteFiles() =>
        Directory.EnumerateFiles(NotebooksDir).Where(f => NotePackage.IsNoteFile(Path.GetFileName(f)));

    /// <summary>
    /// 7단계 이전에 만든 .dnote 노트를 .mnt로 바꾼다 (형식은 같다). 묶지 못한 작업분이 있으면 먼저 그 파일에 복구해 묶는다.
    /// 바꾸지 못한 파일은 그대로 두며, 목록에 보이고 열 수도 있다.
    /// </summary>
    private void MigrateLegacyFiles()
    {
        foreach (var old in Directory.GetFiles(NotebooksDir))
        {
            if (!old.EndsWith(NotePackage.LegacyExtension, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                var full = Path.GetFullPath(old);
                var dest = NotePackage.ToCurrentExtension(full);
                if (File.Exists(dest)) dest = UniquePath(Path.GetFileNameWithoutExtension(full));

                var work = Workspace.WorkDirFor(full, WorkRoot);
                if (Directory.Exists(work))
                {
                    Workspace.OpenOrRecover(full, WorkRoot); // 묶지 못한 내용이 있으면 복구해 .dnote에 묶는다
                    Directory.Delete(work, recursive: true);
                }
                File.Move(full, dest);

                if (string.Equals(_state.LastOpenedPath, full, StringComparison.OrdinalIgnoreCase))
                {
                    _state.LastOpenedPath = dest;
                    SaveState();
                }
            }
            catch (Exception)
            {
                // 다음 실행 때 다시 시도한다
            }
        }
    }

    private void Remember(string? path, int page)
    {
        _state.LastOpenedPath = path;
        _state.LastPageIndex = page;
        SaveState();
    }

    private void SaveState()
    {
        try
        {
            AtomicFile.WriteAllBytes(Path.Combine(WorkRoot, StateFileName),
                JsonSerializer.SerializeToUtf8Bytes(_state, NoteJsonContext.Pretty.AppStateDto));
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
            if (File.Exists(p)) return JsonSerializer.Deserialize(File.ReadAllBytes(p), NoteJsonContext.Pretty.AppStateDto) ?? new();
        }
        catch (Exception)
        {
            // 무시하고 기본값
        }
        return new AppStateDto();
    }
}
