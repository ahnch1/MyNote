namespace MyNote.Core.Model;

/// <summary>속지 재질 (기획서 6.3, doc/노트 배경 샘플). 저장 파일에는 이름(id)으로 들어간다.</summary>
public enum PaperTexture
{
    None,
    Hanji,
    Dak,
    Drawing,
    Cream,
    Kraft,
    Watercolor,
    Recycled,
    Linen,
}

public static class PaperTextures
{
    /// <summary>고르기 화면 순서. 재질을 고르면 기본 색이 함께 적용되고, 색은 따로 바꿀 수 있다.</summary>
    public static readonly IReadOnlyList<(PaperTexture Texture, string Name, uint DefaultColor)> All =
    [
        (PaperTexture.None, "단색", Underlay.DefaultPaperColor),
        (PaperTexture.Hanji, "한지", 0xFFF6F2E9),
        (PaperTexture.Dak, "닥종이", 0xFFDCD6D5),
        (PaperTexture.Drawing, "도화지", 0xFFF8F7F4),
        (PaperTexture.Cream, "미색 모조지", 0xFFFAF6ED),
        (PaperTexture.Kraft, "크라프트지", 0xFFD8C3A5),
        (PaperTexture.Watercolor, "수채화지", 0xFFFBFBF8),
        (PaperTexture.Recycled, "재생지", 0xFFEAE6DF),
        (PaperTexture.Linen, "리넨지", 0xFFF4F1EA),
    ];

    public static string NameOf(PaperTexture t) => All.First(x => x.Texture == t).Name;

    public static uint DefaultColor(PaperTexture t) => All.First(x => x.Texture == t).DefaultColor;
}
