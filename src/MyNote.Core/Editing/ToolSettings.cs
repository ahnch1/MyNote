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
}

/// <summary>
/// 현재 도구와 도구별 설정 (기획서 3.1: 도구별 설정 기억, 기본 팔레트 12색, 최근 색상 5개).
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

    private readonly Dictionary<BrushKind, BrushSettings> _brushes = new();
    private readonly List<uint> _recent = new();
    private readonly Dictionary<BrushCategory, BrushKind> _lastInCategory = new();

    public ToolSettings()
    {
        foreach (var b in BrushCatalog.All)
            _brushes[b.Kind] = new BrushSettings { WidthMm = b.DefaultWidthMm, Color = b.DefaultColor };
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
