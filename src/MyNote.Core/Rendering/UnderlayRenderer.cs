using System.Globalization;
using MyNote.Core.Model;
using SkiaSharp;

namespace MyNote.Core.Rendering;

/// <summary>
/// 속지 (기획서 6.2). doc/notebook_underlay_samples의 모양을 벡터로 다시 그린다.
/// 좌표는 mm, A4 210×297. 샘플(1240×1754px)의 위치를 mm로 옮긴 값이다.
/// 연한 선은 <see cref="Underlay.LineColor"/>, 테두리는 그보다 진하게, 제목 글자는 고정색.
/// </summary>
public static class UnderlayRenderer
{
    private const float W = Page.WidthMm, H = Page.HeightMm;

    private static readonly SKColor Ink = new(0xFF3A4150);     // 제목
    private static readonly SKColor Label = new(0xFF5B6271);   // 작은 머리글
    private static readonly SKColor Rule = new(0xFF6E7482);    // 머리 밑줄
    private static readonly SKColor Sunday = new(0xFFC65A52);
    private static readonly SKColor Saturday = new(0xFF4E7DB5);
    private static readonly SKColor EnvelopeLine = new(0xFF4A4F5A);

    public static void DrawPaper(SKCanvas canvas, Underlay u)
    {
        PaperRenderer.Draw(canvas, u.Texture, u.PaperColor, new SKRect(0, 0, W, H));
    }

    public static void Draw(SKCanvas canvas, Underlay u, DateOnly date)
    {
        u = u.Clamped();
        var d = new Pen(canvas, Printed(u.LineColor, u.PaperColor));
        switch (u.Type)
        {
            case UnderlayType.BlankDate: BlankDate(d); break;
            case UnderlayType.Lined: Lined(d, u.LineGapMm); break;
            case UnderlayType.KeywordLeft: Keyword(d, u.LineGapMm, keywordLeft: true); break;
            case UnderlayType.KeywordRight: Keyword(d, u.LineGapMm, keywordLeft: false); break;
            case UnderlayType.College: College(d, u.LineGapMm); break;
            case UnderlayType.Monthly: Monthly(d); break;
            case UnderlayType.Daily: Daily(d); break;
            case UnderlayType.Weekly: Weekly(d); break;
            case UnderlayType.Checklist: Checklist(d, u.LineGapMm); break;
            case UnderlayType.Grid: Grid(d, u.LineGapMm); break;
            case UnderlayType.Grid10: Grid10(d); break;
            case UnderlayType.PictureDiary: PictureDiary(d, u); break;
            case UnderlayType.Dictation: Dictation(d); break;
            case UnderlayType.Manuscript: Manuscript(d); break;
            case UnderlayType.Envelope: Envelope(d); break;
            case UnderlayType.DotGrid: DotGrid(d, u.LineGapMm); break;
            case UnderlayType.Meeting: Meeting(d); break;
        }
    }

    // ---------------- 01~05 ----------------

    private static void BlankDate(Pen d)
    {
        d.Text("DATE", 138.5f, 18.6f, 3f, bold: true, Label);
        d.Line(152f, 20.7f, 194f, 20.7f, Rule, 0.2f);
        d.Text("/", 161.5f, 20.2f, 2.8f, bold: false, Label);
        d.Text("/", 172.9f, 20.2f, 2.8f, bold: false, Label);
    }

    private static void Lined(Pen d, float gap)
    {
        const float left = 16.8f, right = 193.2f;
        d.Line(left, 22.4f, right, 22.4f, Rule, 0.3f);
        for (var y = 42.4f; y <= 281f; y += gap) d.Line(left, y, right, y, d.Light, 0.2f);
    }

    private static void Keyword(Pen d, float gap, bool keywordLeft)
    {
        const float left = 15.2f, right = 194.7f, rule = 28f;
        var divider = keywordLeft ? 64.4f : W - 64.3f;
        if (keywordLeft)
        {
            d.Text("KEYWORD", 17f, 22.3f, 3.8f, bold: true, Label);
            d.Text("NOTES", divider + 3.4f, 22.3f, 3.8f, bold: true, Label);
        }
        else
        {
            d.Text("NOTES", 17f, 22.3f, 3.8f, bold: true, Label);
            d.Text("KEYWORD", divider + 3.4f, 22.3f, 3.8f, bold: true, Label);
        }
        d.Line(left, rule, right, rule, Rule, 0.3f);
        var last = rule;
        for (var y = rule + gap; y <= 282f; y += gap) d.Line(left, last = y, right, y, d.Light, 0.2f);
        d.Line(divider, 17f, divider, last, Rule, 0.25f);
    }

    /// <summary>대학노트 (샘플에 없음): 위쪽 No.·Date 칸, 굵은 머리선, 좁은 가로줄, 왼쪽 세로 여백선.</summary>
    private static void College(Pen d, float gap)
    {
        const float side = 14f, head = 26f, margin = 34f, bottom = H - 12f;
        d.Text("No.", side + 2f, 20f, 3f, bold: true, Label);
        d.Line(side + 10f, 21f, side + 45f, 21f, Rule, 0.2f);
        d.Text("Date", 128f, 20f, 3f, bold: true, Label);
        d.Line(139f, 21f, W - side, 21f, Rule, 0.2f);
        d.Text(".", 160f, 20.5f, 3f, bold: false, Label);
        d.Text(".", 175f, 20.5f, 3f, bold: false, Label);

        d.Line(side, head, W - side, head, Rule, 0.4f);
        for (var y = head + gap; y <= bottom; y += gap) d.Line(side, y, W - side, y, d.Light, 0.2f);
        d.Line(margin, head, margin, bottom, new SKColor(0xFFE2A9A9), 0.3f);
    }

    // ---------------- 06~08 플래너 ----------------

    private static void Heading(Pen d, string title, string right)
    {
        d.Text(title, 13.6f, 23.4f, 7f, bold: true, Ink);
        d.Text(right, 196.4f, 22f, 3.3f, bold: false, Label, SKTextAlign.Right);
        d.Line(13.6f, 27f, 196.4f, 27f, Rule, 0.35f);
    }

    private static void Monthly(Pen d)
    {
        const float left = 13.7f, right = 196.6f, top = 34f, bottom = 230f;
        d.Text("MONTHLY", left, 23.1f, 7f, bold: true, Ink);
        d.Text("20", 155.8f, 22.8f, 4f, bold: false, Label);
        d.Line(160.4f, 23.4f, 169.5f, 23.4f, Label, 0.2f);
        d.Text(".", 171.6f, 22.8f, 4f, bold: false, Label);
        d.Line(174f, 23.4f, 187.8f, 23.4f, Label, 0.2f);

        string[] days = ["SUN", "MON", "TUE", "WED", "THU", "FRI", "SAT"];
        var colW = (right - left) / 7f;
        for (var i = 0; i < 7; i++)
            d.Text(days[i], left + colW * (i + 0.5f), 31.1f, 3.6f, bold: true, i == 0 ? Sunday : i == 6 ? Saturday : Label, SKTextAlign.Center);

        var rowH = (bottom - top) / 5f;
        d.Rect(left, top, right, bottom, d.Frame, 0.25f);
        for (var i = 1; i < 7; i++) d.Line(left + colW * i, top, left + colW * i, bottom, d.Frame, 0.2f);
        for (var r = 1; r < 5; r++) d.Line(left, top + rowH * r, right, top + rowH * r, d.Frame, 0.2f);

        d.Text("MEMO", left, 239.7f, 3.6f, bold: true, Label);
        for (var i = 0; i < 5; i++) d.Line(left, 244.5f + i * 8.86f, right, 244.5f + i * 8.86f, d.Light, 0.2f);
    }

    /// <summary>일간: 왼쪽 오전(06~12시)·오른쪽 오후(13~24시) 시간표, 아래에 할 일과 메모.</summary>
    private static void Daily(Pen d)
    {
        Heading(d, "DAILY PLANNER", "DATE :  ____ / ____ / ____");

        const float lx = 13.7f, lEnd = 100.5f, rx = 109.5f, rEnd = 196.3f, first = 39.6f, close = 199.4f;
        TimeColumn(d, "TIME TABLE (AM)", lx, 26.2f, lEnd, 6, 7, first, close);
        TimeColumn(d, "TIME TABLE (PM)", rx, 122.2f, rEnd, 13, 12, first, close);

        const float pitch = 9.75f;
        d.Text("TO-DO LIST", lx, 213.2f, 3.6f, bold: true, Label);
        for (var i = 0; i < 7; i++)
        {
            var top = 218.6f + i * pitch;
            d.Rect(lx, top, lx + 3.9f, top + 3.9f, d.Frame, 0.25f);
            d.Line(20.1f, top + 4.2f, lEnd, top + 4.2f, d.Light, 0.2f);
        }

        d.Text("NOTES", rx, 213.2f, 3.6f, bold: true, Label);
        for (var i = 0; i < 7; i++) d.Line(rx, 223.7f + i * pitch, rEnd, 223.7f + i * pitch, d.Light, 0.2f);
    }

    /// <summary>시간표 한 단: 정시마다 실선과 시각, 30분 점선, 맨 아래 닫는 선.</summary>
    private static void TimeColumn(Pen d, string label, float x, float lineX, float right, int firstHour, int hours, float first, float close)
    {
        d.Text(label, x, 36f, 3.6f, bold: true, Label);
        var pitch = (close - first) / hours;
        for (var i = 0; i < hours; i++)
        {
            var y = first + i * pitch;
            d.Text($"{firstHour + i:00}:00", x, y + 2.2f, 3.2f, bold: false, Label);
            d.Line(lineX, y, right, y, d.Frame, 0.2f);
            d.Dashed(lineX, y + pitch / 2f, right, y + pitch / 2f, d.Light, 0.15f);
        }
        d.Line(x, close, right, close, d.Frame, 0.25f);
    }

    private static void Weekly(Pen d)
    {
        Heading(d, "WEEKLY PLANNER", "WEEK :  ____ / ____  ~  ____ / ____");
        (string Name, SKColor Color)[] boxes =
        [
            ("MON", Ink), ("TUE", Ink), ("WED", Ink), ("THU", Ink),
            ("FRI", Ink), ("SAT", Saturday), ("SUN", Sunday), ("WEEKLY MEMO", Ink),
        ];
        float[] xs = [13.6f, 107.6f];
        const float boxW = 88.8f, boxH = 58.8f, pitch = 63.4f, head = 8.6f, rowGap = 10f;
        for (var i = 0; i < boxes.Length; i++)
        {
            var x = xs[i % 2];
            var top = 32.4f + (i / 2) * pitch;
            d.Rect(x, top, x + boxW, top + boxH, d.Frame, 0.25f);
            d.Line(x, top + head, x + boxW, top + head, d.Frame, 0.2f);
            d.Text(boxes[i].Name, x + 2.6f, top + 6.4f, 3.8f, bold: true, boxes[i].Color);
            for (var y = top + head + rowGap; y < top + boxH - 5f; y += rowGap)
                d.Line(x + 2.6f, y, x + boxW - 2.6f, y, d.Light, 0.15f);
        }
    }

    // ---------------- 09~11 ----------------

    private static void Checklist(Pen d, float gap)
    {
        const float left = 16.8f, right = 193.2f, rule = 27.9f;
        d.Text("CHECKLIST", left, 24.4f, 6.5f, bold: true, Ink);
        d.Line(left, rule, right, rule, Rule, 0.35f);
        var box = MathF.Min(5.2f, gap * 0.42f);
        var under = MathF.Min(4.2f, gap * 0.17f); // 상자 아래에서 밑줄까지
        for (var top = rule + 15.7f; top + box + under <= 281f; top += gap)
        {
            d.RoundRect(left, top, left + box, top + box, 0.7f, d.Frame, 0.25f);
            d.Line(left + box + 3.3f, top + box + under, right, top + box + under, d.Light, 0.2f);
        }
    }

    private static void Grid(Pen d, float gap)
    {
        var cols = (int)(177f / gap);
        var rows = (int)(265f / gap);
        var w = cols * gap;
        var h = rows * gap;
        var left = (W - w) / 2f;
        const float top = 15.2f;
        for (var i = 1; i < cols; i++) d.Line(left + i * gap, top, left + i * gap, top + h, d.Light, 0.12f);
        for (var r = 1; r < rows; r++) d.Line(left, top + r * gap, left + w, top + r * gap, d.Light, 0.12f);
        d.Rect(left, top, left + w, top + h, d.Frame, 0.25f);
    }

    /// <summary>10×10 모눈: 큰 칸(4×6)마다 작은 칸 10×10, 가운데(5칸째) 선은 조금 진하게.</summary>
    private static void Grid10(Pen d)
    {
        const float minor = 4.4f, big = minor * 10f, left = (W - big * 4f) / 2f, top = 15.2f;
        const float w = big * 4f, h = big * 6f;
        var mid = Mix(d.Light, d.Frame, 0.45f);
        for (var i = 1; i < 40; i++)
        {
            if (i % 10 == 0) continue;
            d.Line(left + i * minor, top, left + i * minor, top + h, i % 5 == 0 ? mid : d.Light, 0.12f);
        }
        for (var r = 1; r < 60; r++)
        {
            if (r % 10 == 0) continue;
            d.Line(left, top + r * minor, left + w, top + r * minor, r % 5 == 0 ? mid : d.Light, 0.12f);
        }
        for (var i = 1; i < 4; i++) d.Line(left + i * big, top, left + i * big, top + h, d.Frame, 0.3f);
        for (var r = 1; r < 6; r++) d.Line(left, top + r * big, left + w, top + r * big, d.Frame, 0.3f);
        d.Rect(left, top, left + w, top + h, d.Frame, 0.3f);
    }

    // ---------------- 12~14 ----------------

    /// <summary>그림일기: 날짜(연도는 손으로)·날씨칸, 그림 영역, 제목칸, 글 칸(가운데 점선 안내).</summary>
    private static void PictureDiary(Pen d, Underlay u)
    {
        const float left = 15.3f, right = 194.6f, headTop = 16.1f, headBottom = 30.3f, bottom = 280f, gap = 4.6f, titleH = 12.3f;
        d.Rect(left, headTop, right, headBottom, d.Frame, 0.3f);
        d.Line(147.3f, headTop, 147.3f, headBottom, d.Frame, 0.3f);
        d.Text("20____년   ____월   ____일   ____요일", left + 4f, 25.6f, 4.4f, bold: false, Ink);
        d.Text("날씨 :", 151.5f, 25.6f, 4.4f, bold: false, Ink);

        var picTop = headBottom + gap;
        var avail = bottom - picTop - (gap + titleH + gap);
        var picH = avail * u.PictureRatio;
        d.Rect(left, picTop, right, picTop + picH, d.Frame, 0.3f);

        var titleTop = picTop + picH + gap;
        d.Rect(left, titleTop, right, titleTop + titleH, d.Frame, 0.3f);
        d.Text("제목 :", left + 3.4f, titleTop + 8f, 4.2f, bold: true, Ink);

        var gridTop = titleTop + titleH + gap;
        var gridW = right - left;
        var gridH = bottom - gridTop;
        var cols = Math.Max(4, (int)MathF.Round(gridW / u.CellMm));
        var rows = Math.Max(1, (int)MathF.Round(gridH / u.CellMm));
        CellGrid(d, left, gridTop, gridW / cols, gridH / rows, cols, rows, dashedCross: true);
    }

    /// <summary>받아쓰기: 번호칸과 10칸씩 10줄.</summary>
    private static void Dictation(Pen d)
    {
        const float left = 14.6f, right = 194.8f, numW = 9.5f, rowH = 19f, pitch = 23.7f;
        d.Text("받아쓰기", left, 19.2f, 5.6f, bold: true, Ink);
        d.Text("날짜 :  ____ . ____ . ____      점수 :  ____", 191.4f, 19.4f, 2.6f, bold: false, Label, SKTextAlign.Right);
        var cellW = (right - left - numW) / 10f;
        for (var i = 0; i < 10; i++)
        {
            var top = 29.8f + i * pitch;
            d.Text((i + 1).ToString(), left + 1.8f, top + rowH / 2f + 1.2f, 3.2f, bold: true, Ink);
            d.Line(left + numW, top, left + numW, top + rowH, d.Frame, 0.25f);
            CellGrid(d, left + numW, top, cellW, rowH, 10, 1, dashedCross: true);
            d.Rect(left, top, right, top + rowH, d.Frame, 0.3f);
        }
    }

    /// <summary>
    /// 원고지 (샘플 14): 세로쓰기. 20칸짜리 세로줄 10개를 좁은 사이 칸으로 나누고, 왼쪽 위에 세로로 "No.".
    /// </summary>
    private static void Manuscript(Pen d)
    {
        const float left = 28.7f, top = 19.8f, colW = 11.67f, gutter = 3.59f, cellH = 12.86f;
        const int cols = 10, rows = 20;
        const float right = left + cols * colW + (cols + 1) * gutter, bottom = top + rows * cellH;
        var line = d.LightRaw;

        d.Rect(left, top, right, bottom, line, 0.3f);
        for (var k = 0; k < cols; k++)
        {
            var x0 = left + gutter + k * (colW + gutter);
            var x1 = x0 + colW;
            d.Line(x0, top, x0, bottom, line, 0.25f);
            d.Line(x1, top, x1, bottom, line, 0.25f);
            for (var r = 1; r < rows; r++) d.Line(x0, top + r * cellH, x1, top + r * cellH, line, 0.15f);
        }

        // 왼쪽 위 "No.___" (아래에서 위로 읽는 세로 글씨)
        d.Canvas.Save();
        d.Canvas.Translate(24.9f, 50.6f);
        d.Canvas.RotateDegrees(-90f);
        d.Text("No.", 0f, 0f, 3.6f, bold: false, line);
        d.Canvas.Restore();
        d.Line(25.3f, 21.7f, 25.3f, 43f, line, 0.2f);
    }

    // ---------------- 15~17 ----------------

    /// <summary>편지봉투 (샘플 15): 세로 봉투의 앞면(덮개)과 뒷면(덮개 띠·접는 선).</summary>
    private static void Envelope(Pen d)
    {
        const float bodyTop = 57.9f, bodyBottom = 255f, flapTop = 42f, inset = 8.4f;
        var line = EnvelopeLine;

        // 앞면
        const float l1 = 7.9f, r1 = 102f;
        d.Rect(l1, bodyTop, r1, bodyBottom, line, 0.25f);
        d.Line(l1, bodyTop, r1, bodyTop, line, 0.4f);
        d.Polyline(line, 0.25f, (l1, bodyTop), (l1 + inset, flapTop), (r1 - inset, flapTop), (r1, bodyTop));

        // 뒷면
        const float l2 = 108f, r2 = 202.3f, mid = (l2 + r2) / 2f;
        d.Rect(l2, bodyTop, r2, bodyBottom, line, 0.25f);
        d.Polyline(line, 0.25f, (l2, bodyTop), (l2 + inset, flapTop), (r2 - inset, flapTop), (r2, bodyTop));
        d.Polyline(Mix(line, SKColors.White, 0.35f), 0.18f, (l2, bodyTop), (mid, bodyTop + 4.2f), (r2, bodyTop));
        d.Rect(l2 + 11f, 45.3f, r2 - 11f, 51.1f, d.Frame, 0.25f);
    }

    private static void DotGrid(Pen d, float gap)
    {
        var cols = (int)(180f / gap);
        var rows = (int)(266f / gap);
        var left = (W - cols * gap) / 2f;
        var top = (H - rows * gap) / 2f;
        using var dot = new SKPaint { Color = Mix(d.Light, d.Frame, 0.35f), IsAntialias = true, Style = SKPaintStyle.Fill };
        for (var r = 0; r <= rows; r++)
            for (var i = 0; i <= cols; i++)
                d.Canvas.DrawCircle(left + i * gap, top + r * gap, 0.28f, dot);
    }

    private static void Meeting(Pen d)
    {
        const float left = 16.3f, right = 194f, col2 = 108.4f, col1End = 101.6f;
        d.Text("MEETING NOTES", left, 20f, 6f, bold: true, Ink);
        d.Line(left, 25f, right, 25f, Rule, 0.4f);

        d.Text("일시 / DATE", left, 31.6f, 2.5f, bold: true, Label);
        d.Text("장소 / LOCATION", col2, 31.6f, 2.5f, bold: true, Label);
        d.Line(left, 37.9f, col1End, 37.9f, d.Frame, 0.2f);
        d.Line(col2, 37.9f, right, 37.9f, d.Frame, 0.2f);
        d.Text("주제 / TOPIC", left, 45.4f, 2.5f, bold: true, Label);
        d.Text("참석자 / ATTENDEES", col2, 45.4f, 2.5f, bold: true, Label);
        d.Line(left, 51.8f, col1End, 51.8f, d.Frame, 0.2f);
        d.Line(col2, 51.8f, right, 51.8f, d.Frame, 0.2f);

        d.Text("AGENDA & DISCUSSION", left, 61.6f, 2.9f, bold: true, Ink);
        d.Line(left, 64.4f, right, 64.4f, Rule, 0.3f);
        for (var y = 73.8f; y <= 207f; y += 9.5f) d.Line(left, y, right, y, d.Light, 0.2f);

        d.Text("ACTION ITEMS (담당자 / 기한)", left, 223.5f, 2.9f, bold: true, Ink);
        d.Line(left, 226.6f, right, 226.6f, Rule, 0.3f);
        for (var i = 0; i < 6; i++)
        {
            var top = 231.3f + i * 9.5f;
            d.RoundRect(left, top, left + 4f, top + 4f, 0.5f, d.Frame, 0.25f);
            d.Line(23f, top + 4.4f, 153.4f, top + 4.4f, d.Light, 0.2f);
            d.Line(157.2f, top + 4.4f, right, top + 4.4f, d.Frame, 0.2f);
        }
    }

    // ---------------- 도우미 ----------------

    /// <summary>칸 격자. dashedCross면 칸마다 가운데 세로·가로 점선(글자 위치 안내).</summary>
    private static void CellGrid(Pen d, float left, float top, float cellW, float cellH, int cols, int rows, bool dashedCross)
    {
        var w = cellW * cols;
        var h = cellH * rows;
        if (dashedCross)
        {
            for (var i = 0; i < cols; i++) d.Dashed(left + (i + 0.5f) * cellW, top, left + (i + 0.5f) * cellW, top + h, d.Light, 0.12f);
            for (var r = 0; r < rows; r++) d.Dashed(left, top + (r + 0.5f) * cellH, left + w, top + (r + 0.5f) * cellH, d.Light, 0.12f);
        }
        for (var i = 1; i < cols; i++) d.Line(left + i * cellW, top, left + i * cellW, top + h, d.Frame, 0.2f);
        for (var r = 1; r < rows; r++) d.Line(left, top + r * cellH, left + w, top + r * cellH, d.Frame, 0.2f);
        d.Rect(left, top, left + w, top + h, d.Frame, 0.25f);
    }

    /// <summary>종이에 인쇄한 선처럼 선 색에 종이색을 곱한다. 흰 종이에선 그대로, 크라프트처럼 어두운 종이에선 선도 어두워져 보인다.</summary>
    private static SKColor Printed(uint line, uint paper)
    {
        SKColor l = new(line), p = new(paper);
        return new((byte)(l.Red * p.Red / 255), (byte)(l.Green * p.Green / 255), (byte)(l.Blue * p.Blue / 255), 255);
    }

    private static SKColor Mix(SKColor a, SKColor b, float t) => new(
        (byte)(a.Red + (b.Red - a.Red) * t), (byte)(a.Green + (b.Green - a.Green) * t), (byte)(a.Blue + (b.Blue - a.Blue) * t), 255);

    /// <summary>선·글자 그리기 묶음. Light = 사용자 선 색, Frame = 그보다 진한 테두리 색.</summary>
    private readonly struct Pen(SKCanvas canvas, SKColor lineColor)
    {
        public SKCanvas Canvas { get; } = canvas;
        public SKColor LightRaw { get; } = lineColor;
        public SKColor Light { get; } = lineColor;
        public SKColor Frame { get; } = Mix(lineColor, new SKColor(0xFF4A5060), 0.45f);

        public void Line(float x0, float y0, float x1, float y1, SKColor color, float width)
        {
            using var p = new SKPaint { Color = color, StrokeWidth = width, IsAntialias = true, Style = SKPaintStyle.Stroke };
            Canvas.DrawLine(x0, y0, x1, y1, p);
        }

        public void Dashed(float x0, float y0, float x1, float y1, SKColor color, float width)
        {
            using var dash = SKPathEffect.CreateDash([0.9f, 0.9f], 0);
            using var p = new SKPaint { Color = color, StrokeWidth = width, IsAntialias = true, Style = SKPaintStyle.Stroke, PathEffect = dash };
            Canvas.DrawLine(x0, y0, x1, y1, p);
        }

        public void Rect(float l, float t, float r, float b, SKColor color, float width)
        {
            using var p = new SKPaint { Color = color, StrokeWidth = width, IsAntialias = true, Style = SKPaintStyle.Stroke };
            Canvas.DrawRect(l, t, r - l, b - t, p);
        }

        public void RoundRect(float l, float t, float r, float b, float radius, SKColor color, float width)
        {
            using var p = new SKPaint { Color = color, StrokeWidth = width, IsAntialias = true, Style = SKPaintStyle.Stroke };
            Canvas.DrawRoundRect(l, t, r - l, b - t, radius, radius, p);
        }

        public void Polyline(SKColor color, float width, params (float X, float Y)[] pts)
        {
            using var b = new SKPathBuilder();
            b.MoveTo(pts[0].X, pts[0].Y);
            for (var i = 1; i < pts.Length; i++) b.LineTo(pts[i].X, pts[i].Y);
            using var path = b.Detach();
            using var p = new SKPaint { Color = color, StrokeWidth = width, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeJoin = SKStrokeJoin.Round };
            Canvas.DrawPath(path, p);
        }

        public void Text(string s, float x, float y, float size, bool bold, SKColor color, SKTextAlign align = SKTextAlign.Left)
        {
            using var font = new SKFont(bold ? Fonts.Bold : Fonts.Regular, size) { Subpixel = true };
            using var p = new SKPaint { Color = color, IsAntialias = true };
            Canvas.DrawText(s, x, y, align, font, p);
        }
    }

    /// <summary>속지 고르기 화면의 미리보기 PNG.</summary>
    public static byte[] RenderPng(Underlay u, DateOnly date, int widthPx)
    {
        var scale = widthPx / W;
        var heightPx = (int)MathF.Ceiling(H * scale);
        using var surface = SKSurface.Create(new SKImageInfo(widthPx, heightPx, SKColorType.Rgba8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.White);
        canvas.Scale(scale);
        DrawPaper(canvas, u);
        Draw(canvas, u, date);
        using var border = new SKPaint { Color = new SKColor(0xFFCCC6BC), Style = SKPaintStyle.Stroke, StrokeWidth = 1f / scale };
        canvas.DrawRect(0, 0, W, H, border);
        using var img = surface.Snapshot();
        using var data = img.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
