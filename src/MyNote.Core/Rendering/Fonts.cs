using SkiaSharp;

namespace MyNote.Core.Rendering;

/// <summary>
/// 한글을 그릴 글꼴. SkiaSharp은 글자가 없을 때 다른 글꼴로 바꿔 주지 않으므로 '가'가 있는 글꼴을 찾아 쓴다
/// (Windows: 맑은 고딕, Android: Noto Sans CJK).
/// </summary>
public static class Fonts
{
    private static readonly Lazy<SKTypeface> s_regular = new(() => Find(SKFontStyle.Normal));
    private static readonly Lazy<SKTypeface> s_bold = new(() => Find(SKFontStyle.Bold));

    public static SKTypeface Regular => s_regular.Value;
    public static SKTypeface Bold => s_bold.Value;

    private static SKTypeface Find(SKFontStyle style) =>
        SKFontManager.Default.MatchCharacter(null, style, null, '가')
        ?? SKFontManager.Default.MatchCharacter('가')
        ?? SKTypeface.Default;
}
