using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MyNote.Core.Storage;

// .mnt 안의 JSON 형식 (기획서 5장). Android Release 빌드의 트리밍에도 안전하도록 소스 생성기를 쓴다.

internal sealed class ManifestDto
{
    public int FormatVersion { get; set; }
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public string DefaultUnderlay { get; set; } = "lined";
    /// <summary>기본 속지의 조절값 (없으면 그 종류의 기본값).</summary>
    public UnderlayDto? DefaultUnderlayStyle { get; set; }
    public List<string> PageOrder { get; set; } = new();
}

internal sealed class PageDto
{
    public string Id { get; set; } = "";
    public string Date { get; set; } = "";
    public UnderlayDto Underlay { get; set; } = new();
    public List<ImageDto> Images { get; set; } = new();
    public string InkFile { get; set; } = "";
}

internal sealed class UnderlayDto
{
    public string Type { get; set; } = "lined";
    public float LineGapMm { get; set; } = 8f;
    public string? LineColor { get; set; }
    public string? PaperColor { get; set; }
    public float? PictureRatio { get; set; }
    public float? CellMm { get; set; }
    public string? Texture { get; set; }
}

/// <summary>페이지 위 이미지. asset은 assets/ 안의 파일 이름, 좌표는 mm, 회전은 도, z는 쌓이는 순서.</summary>
internal sealed class ImageDto
{
    public string Asset { get; set; } = "";
    public float X { get; set; }
    public float Y { get; set; }
    public float W { get; set; }
    public float H { get; set; }
    public float Rotation { get; set; }
    public int Z { get; set; }
}

/// <summary>커버 (기획서 6.1). image는 cover/ 안의 파일 이름.</summary>
internal sealed class CoverDto
{
    public string Style { get; set; } = "solid";
    public string Color { get; set; } = "#386156";
    public string? PatternColor { get; set; }
    public string? Label { get; set; }
    public string? LabelColor { get; set; }
    public bool? ShowYear { get; set; }
    public int? Year { get; set; }
    public string? Image { get; set; }
}

/// <summary>작업 폴더 상태 (zip에는 넣지 않음).</summary>
internal sealed class WorkSessionDto
{
    public string SourcePath { get; set; } = "";
    public bool Dirty { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>앱 상태: 마지막으로 연 노트와 페이지, 내보내기·펼침 설정.</summary>
internal sealed class AppStateDto
{
    public string? LastOpenedPath { get; set; }
    public int LastPageIndex { get; set; }
    /// <summary>내보내기에 속지 포함 (없으면 포함).</summary>
    public bool? ExportIncludePaper { get; set; }
    /// <summary>가로 화면 2페이지 펼침 (없으면 한 페이지).</summary>
    public bool? SpreadView { get; set; }
}

/// <summary>도구 설정 (tools.json, 작업 폴더). 색은 #AARRGGBB, 브러시·분류·선 타입은 이름.</summary>
internal sealed class ToolsDto
{
    public string? ActiveBrush { get; set; }
    public float EraserRadiusMm { get; set; } = 3f;
    public float PressureSensitivity { get; set; } = 1f;
    public float SpeedStrength { get; set; } = 1f;
    public List<string>? RecentColors { get; set; }
    public Dictionary<string, BrushDto> Brushes { get; set; } = new();
    public Dictionary<string, string> LastInCategory { get; set; } = new();
    public List<FavoriteDto?>? Favorites { get; set; }
}

internal sealed class BrushDto
{
    public float WidthMm { get; set; }
    public string Color { get; set; } = "#FF202020";
    public string Line { get; set; } = "Solid";
    public float DashLength { get; set; } = 5f;
    public float Gap { get; set; } = 3f;
    public float DotSize { get; set; } = 1.2f;
    public float NibAngleDeg { get; set; } = 45f;
    public float SprayDensity { get; set; } = 1f;
    public float SprayParticle { get; set; } = 1f;
    public float SprayScatter { get; set; } = 1f;
    public float SprayOpacity { get; set; } = 1f;
    /// <summary>물의 양 (1.2부터).</summary>
    public float? Water { get; set; }
}

internal sealed class FavoriteDto
{
    public string Brush { get; set; } = "";
    public BrushDto? Settings { get; set; }
}

[JsonSerializable(typeof(ToolsDto))]
[JsonSerializable(typeof(ManifestDto))]
[JsonSerializable(typeof(PageDto))]
[JsonSerializable(typeof(CoverDto))]
[JsonSerializable(typeof(WorkSessionDto))]
[JsonSerializable(typeof(AppStateDto))]
internal partial class NoteJsonContext : JsonSerializerContext
{
    /// <summary>camelCase, 들여쓰기, 한글을 그대로 쓰는 설정.</summary>
    public static NoteJsonContext Pretty { get; } = new(new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });
}
