using MyNote.Core.Brushes;
using MyNote.Core.Model;

namespace MyNote.Core.Editing;

public enum Tool
{
    Brush,
    Eraser,
    /// <summary>이미지 편집 모드: 필기하지 않고 이미지를 고르고 옮긴다 (기획서 3.4).</summary>
    Image,
}

/// <summary>브러시별로 기억하는 설정.</summary>
public sealed class BrushSettings
{
    public float WidthMm { get; set; }
    public uint Color { get; set; }
    public LineStyle Line { get; set; } = LineStyle.Solid;

    /// <summary>캘리그라피 펜촉 각도(도).</summary>
    public float NibAngleDeg { get; set; } = BrushCatalog.DefaultNibAngle;

    /// <summary>스프레이 밀도·입자 크기·흩어짐·불투명도.</summary>
    public SprayOptions Spray { get; set; } = SprayOptions.Default;

    /// <summary>물의 양 0~1 (수채화·붓펜의 번짐).</summary>
    public float Water { get; set; }
}

/// <summary>즐겨찾기 한 칸: 브러시와 그 설정을 통째로 기억한다 (기획서 3.1 즐겨찾기 3개).</summary>
public sealed record FavoriteTool(BrushKind Brush, float WidthMm, uint Color, LineStyle Line, float NibAngleDeg, SprayOptions Spray, float Water = 0f);

/// <summary>
/// 현재 도구와 도구별 설정 (기획서 3.1: 도구별 설정 기억, 기본 팔레트 12색, 최근 색상 5개, 즐겨찾기 3개).
/// 앱을 다시 켜도 이어지도록 <see cref="Storage.ToolSettingsStore"/>로 저장한다.
/// 바뀔 때마다 Changed를 알려 도구 막대를 갱신한다.
/// </summary>
public sealed class ToolSettings
{
    public static readonly IReadOnlyList<uint> Palette =
    [
        0xFF202020, // 검정
        0xFF6B6B6B, // 회색
        0xFF1A2A6C, // 남색
        0xFF1E6FD9, // 파랑
        0xFF2BA6DE, // 하늘
        0xFF1F8A4C, // 초록
        0xFF8DBF3F, // 연두
        0xFFF2C200, // 노랑
        0xFFF08A24, // 주황
        0xFFD93025, // 빨강
        0xFFE85A9B, // 분홍
        0xFF7B3FB5, // 보라
    ];

    public const int MaxRecentColors = 5;
    public const float MinEraserMm = 1f;
    public const float MaxEraserMm = 10f;
    public const int FavoriteCount = 3;

    private readonly Dictionary<BrushKind, BrushSettings> _brushes = new();
    private readonly List<uint> _recent = new();
    private readonly Dictionary<BrushCategory, BrushKind> _lastInCategory = new();
    private readonly FavoriteTool?[] _favorites = new FavoriteTool?[FavoriteCount];

    public ToolSettings()
    {
        foreach (var b in BrushCatalog.All)
            _brushes[b.Kind] = new BrushSettings { WidthMm = b.DefaultWidthMm, Color = b.DefaultColor, Water = b.DefaultWater };
    }

    public event Action? Changed;

    public Tool ActiveTool { get; private set; } = Tool.Brush;
    public BrushKind ActiveBrush { get; private set; } = BrushKind.FountainPen;
    public BrushSettings Current => _brushes[ActiveBrush];
    public BrushInfo CurrentInfo => BrushCatalog.Get(ActiveBrush);
    public BrushCategory ActiveCategory => CurrentInfo.Category;

    /// <summary>분류에서 마지막으로 쓴 브러시 (없으면 첫 번째).</summary>
    public BrushKind BrushFor(BrushCategory category) =>
        _lastInCategory.TryGetValue(category, out var k) ? k : BrushCatalog.GetCategory(category).Brushes[0];
    public IReadOnlyList<uint> RecentColors => _recent;
    public float EraserRadiusMm { get; private set; } = 3f;

    /// <summary>필압 감도 0.5~2 (1 = 기본).</summary>
    public float PressureSensitivity { get; private set; } = 1f;

    /// <summary>속도 반영 강도 0~1.</summary>
    public float SpeedStrength { get; private set; } = 1f;

    public BrushSettings Get(BrushKind kind) => _brushes[kind];

    // ---------------- 즐겨찾기 ----------------

    /// <summary>즐겨찾기 3칸. 빈 칸은 null.</summary>
    public IReadOnlyList<FavoriteTool?> Favorites => _favorites;

    /// <summary>지금 브러시와 설정을 즐겨찾기 칸에 넣는다. 브러시를 고른 상태가 아니면 하지 않는다.</summary>
    public bool SaveFavorite(int slot)
    {
        if (slot < 0 || slot >= FavoriteCount || ActiveTool != Tool.Brush) return false;
        var c = Current;
        _favorites[slot] = new FavoriteTool(ActiveBrush, c.WidthMm, c.Color, c.Line, c.NibAngleDeg, c.Spray, c.Water);
        Changed?.Invoke();
        return true;
    }

    /// <summary>즐겨찾기의 브러시를 고르고 그 설정으로 되돌린다.</summary>
    public bool ApplyFavorite(int slot)
    {
        if (slot < 0 || slot >= FavoriteCount || _favorites[slot] is not { } f) return false;
        var info = BrushCatalog.Get(f.Brush);
        var b = _brushes[f.Brush];
        b.WidthMm = Math.Clamp(f.WidthMm, info.MinWidthMm, info.MaxWidthMm);
        b.Color = f.Color | 0xFF000000u;
        b.Line = f.Line;
        b.NibAngleDeg = Math.Clamp(f.NibAngleDeg, BrushCatalog.MinNibAngle, BrushCatalog.MaxNibAngle);
        b.Spray = f.Spray.Clamped();
        b.Water = ClampWater(f.Water, info.DefaultWater);
        SelectBrush(f.Brush); // Changed 발생
        return true;
    }

    public void ClearFavorite(int slot)
    {
        if (slot < 0 || slot >= FavoriteCount || _favorites[slot] is null) return;
        _favorites[slot] = null;
        Changed?.Invoke();
    }

    /// <summary>지금 설정이 그 즐겨찾기와 같은지 (도구 막대에 선택 표시).</summary>
    public bool IsFavoriteActive(int slot)
    {
        if (slot < 0 || slot >= FavoriteCount || _favorites[slot] is not { } f || ActiveTool != Tool.Brush || ActiveBrush != f.Brush) return false;
        var c = Current;
        return c.WidthMm == f.WidthMm && c.Color == f.Color && c.Line == f.Line && c.NibAngleDeg == f.NibAngleDeg && c.Spray == f.Spray && c.Water == f.Water;
    }

    // ---------------- 저장한 설정 되살리기 (ToolSettingsStore) ----------------

    internal IReadOnlyDictionary<BrushCategory, BrushKind> LastInCategory => _lastInCategory;

    /// <summary>저장해 둔 값을 넣는다. 범위를 벗어난 값은 고친다. Changed는 한 번만 알린다.</summary>
    internal void Restore(BrushKind active, float eraserMm, float sensitivity, float speed, IEnumerable<uint> recent,
        IEnumerable<(BrushKind Kind, BrushSettings Settings)> brushes, IEnumerable<(BrushCategory Category, BrushKind Kind)> lastInCategory,
        IReadOnlyList<FavoriteTool?> favorites)
    {
        foreach (var (kind, s) in brushes)
        {
            if (!_brushes.ContainsKey(kind)) continue;
            var info = BrushCatalog.Get(kind);
            _brushes[kind] = new BrushSettings
            {
                WidthMm = float.IsFinite(s.WidthMm) ? Math.Clamp(s.WidthMm, info.MinWidthMm, info.MaxWidthMm) : info.DefaultWidthMm,
                Color = s.Color | 0xFF000000u,
                Line = s.Line,
                NibAngleDeg = float.IsFinite(s.NibAngleDeg) ? Math.Clamp(s.NibAngleDeg, BrushCatalog.MinNibAngle, BrushCatalog.MaxNibAngle) : BrushCatalog.DefaultNibAngle,
                Spray = s.Spray.Clamped(),
                Water = ClampWater(s.Water, info.DefaultWater),
            };
        }
        foreach (var (cat, kind) in lastInCategory)
            if (_brushes.ContainsKey(kind) && BrushCatalog.Get(kind).Category == cat) _lastInCategory[cat] = kind;
        _recent.Clear();
        foreach (var c in recent.Select(c => c | 0xFF000000u).Distinct().Take(MaxRecentColors)) _recent.Add(c);
        for (var i = 0; i < FavoriteCount; i++) _favorites[i] = i < favorites.Count && favorites[i] is { } f && _brushes.ContainsKey(f.Brush) ? f : null;

        EraserRadiusMm = float.IsFinite(eraserMm) ? Math.Clamp(eraserMm, MinEraserMm, MaxEraserMm) : 3f;
        PressureSensitivity = float.IsFinite(sensitivity) ? Math.Clamp(sensitivity, 0.5f, 2f) : 1f;
        SpeedStrength = float.IsFinite(speed) ? Math.Clamp(speed, 0f, 1f) : 1f;
        ActiveTool = Tool.Brush;
        if (_brushes.ContainsKey(active)) ActiveBrush = active;
        Changed?.Invoke();
    }

    public void SelectBrush(BrushKind kind)
    {
        ActiveTool = Tool.Brush;
        ActiveBrush = kind;
        _lastInCategory[BrushCatalog.Get(kind).Category] = kind;
        Changed?.Invoke();
    }

    public void SelectEraser()
    {
        ActiveTool = Tool.Eraser;
        Changed?.Invoke();
    }

    public void SelectImageMode()
    {
        ActiveTool = Tool.Image;
        Changed?.Invoke();
    }

    /// <summary>지우개가 선택되어 있으면 지우개 반지름, 아니면 현재 브러시 굵기.</summary>
    public void SetWidth(float mm)
    {
        if (ActiveTool == Tool.Eraser)
            EraserRadiusMm = Math.Clamp(mm, MinEraserMm, MaxEraserMm);
        else
            Current.WidthMm = Math.Clamp(mm, CurrentInfo.MinWidthMm, CurrentInfo.MaxWidthMm);
        Changed?.Invoke();
    }

    public void SetColor(uint argb)
    {
        argb |= 0xFF000000u;
        Current.Color = argb;
        _recent.Remove(argb);
        _recent.Insert(0, argb);
        if (_recent.Count > MaxRecentColors) _recent.RemoveAt(_recent.Count - 1);
        Changed?.Invoke();
    }

    public void SetLineType(LineType type) => SetLineStyle(Current.Line with { Type = type });

    public void SetLineStyle(LineStyle style)
    {
        Current.Line = style with
        {
            DashLength = Math.Clamp(style.DashLength, 1f, 12f),
            Gap = Math.Clamp(style.Gap, 1f, 10f),
            DotSize = Math.Clamp(style.DotSize, 0.5f, 3f),
        };
        Changed?.Invoke();
    }

    public void SetNibAngle(float degrees)
    {
        Current.NibAngleDeg = Math.Clamp(degrees, BrushCatalog.MinNibAngle, BrushCatalog.MaxNibAngle);
        Changed?.Invoke();
    }

    public void SetSpray(SprayOptions options)
    {
        Current.Spray = options.Clamped();
        Changed?.Invoke();
    }

    /// <summary>물의 양 (수채화·붓펜). 다른 브러시에서는 하지 않는다.</summary>
    public void SetWater(float water)
    {
        if (!CurrentInfo.SupportsWater) return;
        Current.Water = ClampWater(water, CurrentInfo.DefaultWater);
        Changed?.Invoke();
    }

    private static float ClampWater(float v, float fallback) =>
        float.IsFinite(v) ? Math.Clamp(v, BrushCatalog.MinWater, BrushCatalog.MaxWater) : fallback;

    public void SetPressureSensitivity(float v)
    {
        PressureSensitivity = Math.Clamp(v, 0.5f, 2f);
        Changed?.Invoke();
    }

    public void SetSpeedStrength(float v)
    {
        SpeedStrength = Math.Clamp(v, 0f, 1f);
        Changed?.Invoke();
    }
}
