using System.IO.Compression;

namespace MyNote.Core.Storage;

/// <summary>.dnote 항목 읽기. 같은 코드로 zip 파일과 압축을 푼 작업 폴더를 모두 읽는다.</summary>
public interface IEntrySource
{
    /// <returns>없으면 null</returns>
    byte[]? Read(string name);
}

public sealed class DirectoryEntrySource(string root) : IEntrySource
{
    public byte[]? Read(string name)
    {
        var path = Path.Combine(root, name.Replace('/', Path.DirectorySeparatorChar));
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }
}

public sealed class ZipEntrySource(ZipArchive zip) : IEntrySource
{
    public byte[]? Read(string name)
    {
        var entry = zip.GetEntry(name);
        if (entry is null) return null;
        using var s = entry.Open();
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }
}

public static class DnoteEntries
{
    public const string Manifest = "manifest.json";
    public const string Cover = "cover/cover.json";
    public const string CoverDir = "cover";
    public static string CoverImage(string name) => $"cover/{name}";
    public static string PageJson(string pageId) => $"pages/{pageId}.json";
    public static string Ink(string pageId) => $"pages/{pageId}.ink";
    public static string Thumb(string pageId) => $"thumbs/{pageId}.webp";
    public const string AssetsDir = "assets";
    public static string Asset(string name) => $"assets/{name}";

    /// <summary>자산 이름에 경로 문자가 섞여 작업 폴더 밖을 가리키지 않게 한다.</summary>
    public static bool IsSafeAssetName(string name) =>
        name.Length is > 0 and <= 80 && name[0] != '.' && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.');
}
