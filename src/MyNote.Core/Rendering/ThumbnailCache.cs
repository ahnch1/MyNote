using MyNote.Core.Model;

namespace MyNote.Core.Rendering;

/// <summary>
/// 페이지 목록 화면의 미리보기 (기획서 4장 화면 3). 페이지가 바뀌지 않았으면 전에 만든 그림을 다시 쓴다.
/// </summary>
public sealed class ThumbnailCache
{
    private readonly Dictionary<string, (int Version, int Width, byte[] Png)> _items = new();

    public byte[] GetPng(Page page, int widthPx)
    {
        if (_items.TryGetValue(page.Id, out var t) && t.Version == page.Version && t.Width == widthPx) return t.Png;
        var png = ThumbnailRenderer.Render(page, widthPx, SkiaSharp.SKEncodedImageFormat.Png, 100);
        _items[page.Id] = (page.Version, widthPx, png);
        return png;
    }

    /// <summary>지금 노트에 없는 페이지의 그림을 버린다.</summary>
    public void Trim(IEnumerable<Page> pages)
    {
        var live = pages.Select(p => p.Id).ToHashSet();
        foreach (var id in _items.Keys.Where(id => !live.Contains(id)).ToList()) _items.Remove(id);
    }

    public void Clear() => _items.Clear();
}
