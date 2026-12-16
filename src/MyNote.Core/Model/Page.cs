namespace MyNote.Core.Model;

public sealed class Page
{
    public const float WidthMm = 210f;
    public const float HeightMm = 297f;

    private DateOnly _date = DateOnly.FromDateTime(DateTime.Now);
    private Underlay _underlay = new();

    public string Id { get; init; } = NewId();

    /// <summary>페이지 날짜. 생성일이 자동으로 들어가고 바꿀 수 있다.</summary>
    public DateOnly Date
    {
        get => _date;
        set { if (_date != value) { _date = value; MarkChanged(); } }
    }

    public Underlay Underlay
    {
        get => _underlay;
        set { if (_underlay != value) { _underlay = value; MarkChanged(); } }
    }

    public List<Stroke> Strokes { get; } = new();

    /// <summary>삽입한 이미지. 목록 순서가 쌓이는 순서(z)이며 언더레이 위, 필기 아래에 그린다.</summary>
    public List<PageImage> Images { get; } = new();

    /// <summary>내용이 바뀔 때마다 증가. 렌더 캐시 무효화와 자동 저장 판단에 쓴다.</summary>
    public int Version { get; private set; }

    public void MarkChanged() => Version++;

    public static string NewId() => "p_" + Guid.NewGuid().ToString("N")[..8];
}
