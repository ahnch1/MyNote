using System.Text;
using MyNote.Core.Model;

namespace MyNote.Core.Storage;

/// <summary>
/// 페이지 필기 획 이진 형식 (pages/p_{id}.ink). 완성된 그림이 아니라 원본 입력값을 저장한다.
///
/// <code>
/// "DINK"  u16 버전  u8 점 크기(바이트)  i32 획 수
/// 획마다:  u16 머리 길이 + 머리(브러시 id, 선 타입 id, 색, 굵기, 시드, 감도, 속도 강도, 무늬 3개,
///          [5단계부터] 펜촉 각도, 스프레이 밀도·입자 크기·흩어짐·불투명도, [1.2부터] 물의 양)
///          i32 점 수 + 점(x, y f32 mm, t u32 ms, 필압·기울기·방향 f32) × 점 수
/// </code>
/// 머리와 점은 길이를 함께 적어, 다음 버전에서 값을 덧붙여도 이전 앱이 아는 값만 읽고 나머지는 건너뛸 수 있다.
/// 브러시·선 타입은 숫자가 아닌 이름으로 저장해 열거형 순서가 바뀌어도 안전하다.
/// </summary>
public static class InkCodec
{
    public const ushort Version = 1;
    private const byte PointSize = 24;
    private const int MaxStrokes = 1_000_000;
    private const int MaxPoints = 10_000_000;
    private static readonly byte[] Magic = "DINK"u8.ToArray();

    private static readonly (BrushKind Kind, string Id)[] BrushIds =
    [
        (BrushKind.BallPen, "ballpen"),
        (BrushKind.FountainPen, "fountainpen"),
        (BrushKind.Pencil, "pencil"),
        (BrushKind.Highlighter, "highlighter"),
        (BrushKind.BrushPenFine, "brushpen_fine"),
        (BrushKind.BrushPenThick, "brushpen_thick"),
        (BrushKind.GelPen, "gelpen"),
        (BrushKind.DryBallPen, "ballpen_dry"),
        (BrushKind.QuillOld, "quill_old"),
        (BrushKind.QuillRough, "quill_rough"),
        (BrushKind.NibConcave, "nib_concave45"),
        (BrushKind.NibConcaveGrit, "nib_concave_grit45"),
        (BrushKind.NibBow, "nib_bow45"),
        (BrushKind.NibExtraFine, "nib_extra_fine45"),
        (BrushKind.NibMedium, "nib_medium45"),
        (BrushKind.NibWave, "nib_wave45"),
        (BrushKind.NibComb, "nib_comb45"),
        (BrushKind.NibOval, "nib_oval45"),
        (BrushKind.NibDip, "nib_dip"),
        (BrushKind.SpraySplatter, "spray_splatter"),
        (BrushKind.SprayBurst, "spray_burst"),
        (BrushKind.SprayCloud, "spray_cloud"),
        (BrushKind.SpraySmoke, "spray_smoke"),
        (BrushKind.SprayWildSmoke, "spray_wild_smoke"),
        (BrushKind.SprayScatter, "spray_scatter"),
        (BrushKind.SprayPoof, "spray_poof"),
        (BrushKind.SprayClumps, "spray_clumps"),
        (BrushKind.SprayOpenScatter, "spray_open_scatter"),
        (BrushKind.SprayPow, "spray_pow"),
        (BrushKind.SprayDust, "spray_dust"),
        (BrushKind.SprayDustSpray, "spray_dust_spray"),
        (BrushKind.Watercolor, "watercolor"),
    ];

    /// <summary>모든 브러시에 이름이 있어야 저장할 수 있다 (테스트에서 확인).</summary>
    public static bool HasId(BrushKind kind) => Array.Exists(BrushIds, x => x.Kind == kind);

    private static readonly (LineType Type, string Id)[] LineTypeIds =
    [
        (LineType.Solid, "solid"),
        (LineType.DotFollow, "dot"),
        (LineType.DashFollow, "dash"),
        (LineType.DashDotFollow, "dashdot"),
    ];

    public static byte[] Encode(IReadOnlyList<Stroke> strokes)
    {
        using var ms = new MemoryStream();
        Write(ms, strokes);
        return ms.ToArray();
    }

    public static void Write(Stream stream, IReadOnlyList<Stroke> strokes)
    {
        using var w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        w.Write(Magic);
        w.Write(Version);
        w.Write(PointSize);
        w.Write(strokes.Count);

        using var header = new MemoryStream();
        foreach (var s in strokes)
        {
            header.SetLength(0);
            using (var h = new BinaryWriter(header, Encoding.UTF8, leaveOpen: true))
            {
                h.Write(BrushIds.First(x => x.Kind == s.Brush).Id);
                h.Write(LineTypeIds.First(x => x.Type == s.Line.Type).Id);
                h.Write(s.Color);
                h.Write(s.BaseWidthMm);
                h.Write(s.Seed);
                h.Write(s.PressureSensitivity);
                h.Write(s.SpeedStrength);
                h.Write(s.Line.DashLength);
                h.Write(s.Line.Gap);
                h.Write(s.Line.DotSize);
                h.Write(s.NibAngleDeg);
                h.Write(s.Spray.Density);
                h.Write(s.Spray.ParticleSize);
                h.Write(s.Spray.Scatter);
                h.Write(s.Spray.Opacity);
                h.Write(s.Water);
            }
            w.Write(checked((ushort)header.Length));
            w.Write(header.GetBuffer(), 0, (int)header.Length);

            w.Write(s.Points.Count);
            foreach (var p in s.Points)
            {
                w.Write(p.X);
                w.Write(p.Y);
                w.Write((uint)Math.Clamp(p.TimeMs, 0, uint.MaxValue));
                w.Write(p.Pressure);
                w.Write(p.TiltRad);
                w.Write(p.OrientationRad);
            }
        }
    }

    public static List<Stroke> Decode(byte[] data)
    {
        using var ms = new MemoryStream(data, writable: false);
        return Read(ms);
    }

    public static List<Stroke> Read(Stream stream)
    {
        using var r = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        if (!r.ReadBytes(4).AsSpan().SequenceEqual(Magic)) throw new InvalidDataException("필기 데이터 형식이 아닙니다.");
        var version = r.ReadUInt16();
        if (version > Version) throw new InvalidDataException($"더 새로운 앱에서 만든 필기 데이터입니다 (버전 {version}).");
        var pointSize = r.ReadByte();
        if (pointSize < PointSize) throw new InvalidDataException("필기 데이터의 점 크기가 올바르지 않습니다.");

        var count = r.ReadInt32();
        if (count is < 0 or > MaxStrokes) throw new InvalidDataException("획 수가 올바르지 않습니다.");

        var strokes = new List<Stroke>(count);
        for (var i = 0; i < count; i++)
        {
            var headerLen = r.ReadUInt16();
            var header = r.ReadBytes(headerLen);
            if (header.Length != headerLen) throw new EndOfStreamException();

            Stroke stroke;
            using (var h = new BinaryReader(new MemoryStream(header), Encoding.UTF8))
            {
                var brushId = h.ReadString();
                var lineId = h.ReadString();
                var color = h.ReadUInt32();
                var width = h.ReadSingle();
                var seed = h.ReadInt32();
                var sensitivity = h.ReadSingle();
                var speed = h.ReadSingle();
                var dash = h.ReadSingle();
                var gap = h.ReadSingle();
                var dot = h.ReadSingle();
                // 5단계에서 덧붙인 값 (이전 파일에는 없음)
                float nibAngle = 45f;
                var spray = SprayOptions.Default;
                if (h.BaseStream.Length - h.BaseStream.Position >= 5 * sizeof(float))
                {
                    nibAngle = h.ReadSingle();
                    spray = new SprayOptions(h.ReadSingle(), h.ReadSingle(), h.ReadSingle(), h.ReadSingle()).Clamped();
                    if (!float.IsFinite(nibAngle)) nibAngle = 45f;
                }
                // 1.2에서 덧붙인 물의 양 (없으면 번짐 없음)
                var water = 0f;
                if (h.BaseStream.Length - h.BaseStream.Position >= sizeof(float))
                {
                    water = h.ReadSingle();
                    water = float.IsFinite(water) ? Math.Clamp(water, 0f, 1f) : 0f;
                }
                // 이후 버전이 덧붙인 값은 무시

                stroke = new Stroke
                {
                    Brush = Array.Find(BrushIds, x => x.Id == brushId) is { Id: not null } b ? b.Kind : BrushKind.BallPen,
                    Line = new LineStyle(Array.Find(LineTypeIds, x => x.Id == lineId) is { Id: not null } l ? l.Type : LineType.Solid, dash, gap, dot),
                    Color = color,
                    BaseWidthMm = width,
                    Seed = seed,
                    PressureSensitivity = sensitivity,
                    SpeedStrength = speed,
                    NibAngleDeg = nibAngle,
                    Spray = spray,
                    Water = water,
                };
            }

            var n = r.ReadInt32();
            if (n is < 0 or > MaxPoints) throw new InvalidDataException("점 수가 올바르지 않습니다.");
            stroke.Points.Capacity = n;
            for (var j = 0; j < n; j++)
            {
                var x = r.ReadSingle();
                var y = r.ReadSingle();
                var t = r.ReadUInt32();
                var pressure = r.ReadSingle();
                var tilt = r.ReadSingle();
                var orientation = r.ReadSingle();
                if (pointSize > PointSize) r.ReadBytes(pointSize - PointSize);
                stroke.Points.Add(new InkPoint(x, y, t, pressure, tilt, orientation));
            }
            strokes.Add(stroke);
        }
        return strokes;
    }
}
