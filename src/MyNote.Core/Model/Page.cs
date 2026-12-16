namespace MyNote.Core.Model;

public sealed class Page
{
    public const float WidthMm = 210f;
    public const float HeightMm = 297f;

    public string Id { get; init; } = "p_" + Guid.NewGuid().ToString("N")[..8];
    public DateOnly Date { get; set; } = DateOnly.FromDateTime(DateTime.Now);
    public Underlay Underlay { get; set; } = new();
    public List<Stroke> Strokes { get; } = new();

    /// <summary>내용이 바뀔 때마다 증가. 렌더 캐시 무효화에 쓴다.</summary>
    public int Version { get; private set; }

    public void MarkChanged() => Version++;
}
