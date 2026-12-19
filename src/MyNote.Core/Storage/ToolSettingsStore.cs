using System.Globalization;
using System.Text.Json;
using MyNote.Core.Brushes;
using MyNote.Core.Editing;
using MyNote.Core.Model;

namespace MyNote.Core.Storage;

/// <summary>
/// 도구 설정(브러시별 굵기·색·선 타입·펜촉·스프레이, 최근 색, 즐겨찾기, 필압 감도·속도 반영, 지우개 크기)을
/// 작업 폴더의 tools.json에 저장해 앱을 다시 켜도 이어 쓴다 (기획서 3.1 도구별 설정 기억).
/// 브러시·분류는 이름으로 적어 순서가 바뀌어도 읽을 수 있고, 모르는 값은 건너뛴다.
/// </summary>
public static class ToolSettingsStore
{
    public const string FileName = "tools.json";

    public static void Save(ToolSettings t, string path)
    {
        var dto = new ToolsDto
        {
            ActiveBrush = t.ActiveBrush.ToString(),
            EraserRadiusMm = t.EraserRadiusMm,
            PressureSensitivity = t.PressureSensitivity,
            SpeedStrength = t.SpeedStrength,
            RecentColors = t.RecentColors.Select(Hex).ToList(),
            Favorites = t.Favorites.Select(f => f is null ? null : new FavoriteDto { Brush = f.Brush.ToString(), Settings = ToDto(f.WidthMm, f.Color, f.Line, f.NibAngleDeg, f.Spray, f.Water) }).ToList(),
        };
        foreach (var b in BrushCatalog.All)
        {
            var s = t.Get(b.Kind);
            dto.Brushes[b.Kind.ToString()] = ToDto(s.WidthMm, s.Color, s.Line, s.NibAngleDeg, s.Spray, s.Water);
        }
        foreach (var (cat, kind) in t.LastInCategory) dto.LastInCategory[cat.ToString()] = kind.ToString();
        AtomicFile.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(dto, NoteJsonContext.Pretty.ToolsDto));
    }

    /// <summary>저장한 설정이 있으면 읽어 넣는다. 없거나 읽을 수 없으면 기본값 그대로 두고 false.</summary>
    public static bool Load(ToolSettings t, string path)
    {
        ToolsDto? dto;
        try
        {
            if (!File.Exists(path)) return false;
            dto = JsonSerializer.Deserialize(File.ReadAllBytes(path), NoteJsonContext.Pretty.ToolsDto);
        }
        catch (Exception)
        {
            return false;
        }
        if (dto is null) return false;

        var brushes = new List<(BrushKind, BrushSettings)>();
        foreach (var (name, b) in dto.Brushes)
            if (TryKind(name, out var kind) && FromDto(b) is { } s) brushes.Add((kind, s));

        var last = new List<(BrushCategory, BrushKind)>();
        foreach (var (c, k) in dto.LastInCategory)
            if (Enum.TryParse<BrushCategory>(c, out var cat) && Enum.IsDefined(cat) && TryKind(k, out var kind)) last.Add((cat, kind));

        var favorites = (dto.Favorites ?? []).Take(ToolSettings.FavoriteCount).Select(f =>
            f is not null && TryKind(f.Brush, out var kind) && FromDto(f.Settings) is { } s
                ? new FavoriteTool(kind, s.WidthMm, s.Color, s.Line, s.NibAngleDeg, s.Spray, float.IsFinite(s.Water) ? s.Water : BrushCatalog.Get(kind).DefaultWater)
                : null).ToList();

        t.Restore(TryKind(dto.ActiveBrush, out var active) ? active : t.ActiveBrush,
            dto.EraserRadiusMm, dto.PressureSensitivity, dto.SpeedStrength,
            (dto.RecentColors ?? []).Select(ParseHex).Where(c => c is not null).Select(c => c!.Value),
            brushes, last, favorites);
        return true;
    }

    private static bool TryKind(string? name, out BrushKind kind)
    {
        if (!Enum.TryParse(name, out kind) || !Enum.IsDefined(kind)) return false;
        var k = kind;
        return BrushCatalog.All.Any(b => b.Kind == k);
    }

    private static BrushDto ToDto(float width, uint color, LineStyle line, float nib, SprayOptions spray, float water) => new()
    {
        WidthMm = width,
        Color = Hex(color),
        Line = line.Type.ToString(),
        DashLength = line.DashLength,
        Gap = line.Gap,
        DotSize = line.DotSize,
        NibAngleDeg = nib,
        SprayDensity = spray.Density,
        SprayParticle = spray.ParticleSize,
        SprayScatter = spray.Scatter,
        SprayOpacity = spray.Opacity,
        Water = water,
    };

    private static BrushSettings? FromDto(BrushDto? d)
    {
        if (d is null || ParseHex(d.Color) is not { } color) return null;
        var type = Enum.TryParse<LineType>(d.Line, out var lt) && Enum.IsDefined(lt) ? lt : LineType.Solid;
        return new BrushSettings
        {
            WidthMm = d.WidthMm,
            Color = color,
            Line = new LineStyle(type, Fix(d.DashLength, 1f, 12f, 5f), Fix(d.Gap, 1f, 10f, 3f), Fix(d.DotSize, 0.5f, 3f, 1.2f)),
            NibAngleDeg = d.NibAngleDeg,
            Spray = new SprayOptions(d.SprayDensity, d.SprayParticle, d.SprayScatter, d.SprayOpacity),
            Water = d.Water ?? float.NaN, // 1.1 파일에는 없음 → 브러시 기본값 (ToolSettings.Restore)
        };
    }

    private static float Fix(float v, float min, float max, float fallback) => float.IsFinite(v) ? Math.Clamp(v, min, max) : fallback;

    private static string Hex(uint argb) => "#" + argb.ToString("X8", CultureInfo.InvariantCulture);

    private static uint? ParseHex(string? s) =>
        s is { Length: 9 } && s[0] == '#' && uint.TryParse(s.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) ? v : null;
}
