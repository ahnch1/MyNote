using System.IO.Compression;
using MyNote.Core.Model;

namespace MyNote.Core.Storage;

/// <summary>.mnt (ZIP) 파일 읽기·묶기. 이전 이름의 .dnote도 형식이 같아 그대로 읽는다 (기획서 8장 7단계).</summary>
public static class NotePackage
{
    /// <summary>MyNote 노트 확장자.</summary>
    public const string Extension = ".mnt";

    /// <summary>7단계 이전의 확장자. 읽기만 하고, 보관 폴더에 있으면 .mnt로 바꾼다.</summary>
    public const string LegacyExtension = ".dnote";

    /// <summary>노트 파일(.mnt 또는 이전 .dnote) 이름인지.</summary>
    public static bool IsNoteFile(string name) =>
        name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) || name.EndsWith(LegacyExtension, StringComparison.OrdinalIgnoreCase);

    /// <summary>.dnote 경로를 같은 이름의 .mnt 경로로 바꾼다. 다른 경로는 그대로.</summary>
    public static string ToCurrentExtension(string path) =>
        path.EndsWith(LegacyExtension, StringComparison.OrdinalIgnoreCase) ? path[..^LegacyExtension.Length] + Extension : path;

    public static Notebook Read(string path)
    {
        using var fs = File.OpenRead(path);
        return Read(fs);
    }

    public static Notebook Read(Stream stream)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        return NotebookSerializer.Read(new ZipEntrySource(zip));
    }

    public static NotebookInfo ReadInfo(string path)
    {
        using var fs = File.OpenRead(path);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Read);
        return NotebookSerializer.ReadInfo(new ZipEntrySource(zip));
    }

    /// <summary>zip 경로 조작(../) 항목은 .NET이 거부한다.</summary>
    public static void ExtractTo(string path, string dir) => ZipFile.ExtractToDirectory(path, dir, overwriteFiles: true);

    /// <summary>
    /// 작업 폴더를 .mnt로 묶는다 (기획서 5장 저장 방식).
    /// 임시 파일을 완성하고 다시 읽어 검증한 뒤에만 기존 파일을 교체하므로, 실패하거나 도중에 꺼져도 이전 파일이 남는다.
    /// </summary>
    public static void PackDirectory(string dir, string destPath, Func<string, bool>? include = null)
    {
        var tmp = destPath + ".tmp";
        try
        {
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                using (var zip = new ZipArchive(fs, ZipArchiveMode.Create, leaveOpen: true))
                {
                    foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
                    {
                        var name = Path.GetRelativePath(dir, file).Replace(Path.DirectorySeparatorChar, '/');
                        if (name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                        if (include is not null && !include(name)) continue;

                        // 이미 압축된 이미지는 다시 압축하지 않는다
                        var level = name.EndsWith(".webp", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
                            ? CompressionLevel.NoCompression
                            : CompressionLevel.Optimal;
                        zip.CreateEntryFromFile(file, name, level);
                    }
                }
                fs.Flush(flushToDisk: true);
            }

            Read(tmp); // 검증: 모든 페이지와 필기 데이터를 끝까지 읽을 수 있어야 한다
            File.Move(tmp, destPath, overwrite: true);
        }
        catch
        {
            try { File.Delete(tmp); } catch { /* 무시 */ }
            throw;
        }
    }
}
