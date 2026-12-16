namespace MyNote.Core.Model;

/// <summary>노트북 하나 = .dnote 파일 하나 (기획서 1장 원칙 4).</summary>
public sealed class Notebook
{
    public string Id { get; init; } = "nb_" + Guid.NewGuid().ToString("N")[..8];
    private string _title = "새 노트";
    private Cover _cover = new();
    private Underlay _defaultUnderlay = new();

    public string Title
    {
        get => _title;
        set { _title = value; Version++; }
    }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.Now;

    /// <summary>새 페이지에 쓰는 기본 속지 (기획서 6.2: 노트북 기본값, 페이지별로 바꿀 수 있음).</summary>
    public Underlay DefaultUnderlay
    {
        get => _defaultUnderlay;
        set { _defaultUnderlay = value; Version++; }
    }

    public Cover Cover
    {
        get => _cover;
        set { _cover = value; Version++; CoverVersion++; }
    }

    /// <summary>제목·커버·기본 속지가 바뀔 때마다 늘어난다.</summary>
    public int Version { get; private set; }

    /// <summary>커버가 바뀔 때마다 늘어난다 (저장할 때 비교).</summary>
    public int CoverVersion { get; private set; }

    /// <summary>커버에 쓸 연도 (지정하지 않았으면 만든 해).</summary>
    public int CoverYear => Cover.Year ?? CreatedAt.Year;

    public List<Page> Pages { get; } = new();

    public Page NewPage() => new() { Underlay = DefaultUnderlay };

    public static Notebook CreateNew(string title)
    {
        var nb = new Notebook { Title = title };
        nb.Pages.Add(nb.NewPage());
        return nb;
    }
}
