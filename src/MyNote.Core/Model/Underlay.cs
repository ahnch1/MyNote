namespace MyNote.Core.Model;

public enum UnderlayType
{
    Blank,
    Lined,
    College,
    Manuscript,
    PictureDiary,
}

/// <summary>속지 설정. 이미지가 아니라 설정값으로 벡터를 그린다.</summary>
public sealed record Underlay(
    UnderlayType Type = UnderlayType.Lined,
    float LineGapMm = 8f,
    uint LineColor = 0xFFB8C8E0,
    uint PaperColor = 0xFFFFFDF7);
