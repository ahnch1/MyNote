namespace MyNote.Core.Model;

/// <summary>노트북 하나 = .dnote 파일 하나 (기획서 1장 원칙 4).</summary>
public sealed class Notebook
{
    public string Id { get; init; } = "nb_" + Guid.NewGuid().ToString("N")[..8];
    public string Title { get; set; } = "새 노트";
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.Now;

    /// <summary>새 페이지에 쓰는 기본 속지.</summary>
    public UnderlayType DefaultUnderlay { get; set; } = UnderlayType.Lined;

    public List<Page> Pages { get; } = new();

    public Page NewPage() => new() { Underlay = new Underlay(DefaultUnderlay) };

    public static Notebook CreateNew(string title)
    {
        var nb = new Notebook { Title = title };
        nb.Pages.Add(nb.NewPage());
        return nb;
    }
}
