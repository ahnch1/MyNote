using System.Globalization;
using System.Text.Json;
using MyNote.Core.Model;

namespace MyNote.Core.Storage;

public sealed record NotebookInfo(string Id, string Title, int PageCount, DateTimeOffset CreatedAt, Cover Cover)
{
    public int CoverYear => Cover.Year ?? CreatedAt.Year;
}

/// <summary>노트북 ↔ .dnote 항목(manifest.json, pages/*.json, pages/*.ink, assets/*).</summary>
public static class NotebookSerializer
{
    public const int FormatVersion = 1;

    private static readonly (CoverStyle Style, string Id)[] CoverStyleIds =
    [
        (CoverStyle.Solid, "solid"),
        (CoverStyle.Stripe, "stripe"),
        (CoverStyle.Dot, "dot"),
        (CoverStyle.Check, "check"),
        (CoverStyle.Leather, "leather"),
        (CoverStyle.Cloth, "cloth"),
        (CoverStyle.Image, "image"),
    ];

    private static readonly (LabelPosition Pos, string Id)[] LabelIds =
    [
        (LabelPosition.Top, "top"),
        (LabelPosition.Center, "center"),
        (LabelPosition.Bottom, "bottom"),
    ];

    private static readonly (UnderlayType Type, string Id)[] UnderlayIds =
    [
        (UnderlayType.Blank, "blank"),
        (UnderlayType.Lined, "lined"),
        (UnderlayType.College, "college"),
        (UnderlayType.Manuscript, "manuscript"),
        (UnderlayType.PictureDiary, "pictureDiary"),
        (UnderlayType.BlankDate, "blankDate"),
        (UnderlayType.KeywordLeft, "keywordLeft"),
        (UnderlayType.KeywordRight, "keywordRight"),
        (UnderlayType.Monthly, "monthly"),
        (UnderlayType.Daily, "daily"),
        (UnderlayType.Weekly, "weekly"),
        (UnderlayType.Checklist, "checklist"),
        (UnderlayType.Grid, "grid"),
        (UnderlayType.Grid10, "grid10"),
        (UnderlayType.DotGrid, "dotGrid"),
        (UnderlayType.Dictation, "dictation"),
        (UnderlayType.Envelope, "envelope"),
        (UnderlayType.Meeting, "meeting"),
    ];

    // ---------------- 쓰기 ----------------

    public static byte[] Manifest(Notebook nb) => JsonSerializer.SerializeToUtf8Bytes(new ManifestDto
    {
        FormatVersion = FormatVersion,
        Id = nb.Id,
        Title = nb.Title,
        CreatedAt = nb.CreatedAt,
        DefaultUnderlay = UnderlayId(nb.DefaultUnderlay.Type),
        DefaultUnderlayStyle = ToDto(nb.DefaultUnderlay),
        PageOrder = nb.Pages.Select(p => p.Id).ToList(),
    }, DnoteJsonContext.Pretty.ManifestDto);

    public static byte[] Cover(Cover c) => JsonSerializer.SerializeToUtf8Bytes(new CoverDto
    {
        Style = CoverStyleIds.First(x => x.Style == c.Style).Id,
        Color = ColorHex(c.Color),
        PatternColor = ColorHex(c.PatternColor),
        Label = LabelIds.First(x => x.Pos == c.Label).Id,
        LabelColor = ColorHex(c.LabelColor),
        ShowYear = c.ShowYear,
        Year = c.Year,
        Image = c.Image?.Name,
    }, DnoteJsonContext.Pretty.CoverDto);

    public static byte[] PageJson(Page page) => JsonSerializer.SerializeToUtf8Bytes(new PageDto
    {
        Id = page.Id,
        Date = page.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        Underlay = ToDto(page.Underlay),
        Images = page.Images.Select((img, z) => new ImageDto
        {
            Asset = img.Asset.Name,
            X = img.Placement.X,
            Y = img.Placement.Y,
            W = img.Placement.W,
            H = img.Placement.H,
            Rotation = img.Placement.Rotation,
            Z = z,
        }).ToList(),
        InkFile = Path.GetFileName(DnoteEntries.Ink(page.Id)),
    }, DnoteJsonContext.Pretty.PageDto);

    public static byte[] Ink(Page page) => InkCodec.Encode(page.Strokes);

    // ---------------- 읽기 ----------------

    public static NotebookInfo ReadInfo(IEntrySource src)
    {
        var m = ReadManifest(src);
        return new NotebookInfo(m.Id, m.Title, m.PageOrder.Count, m.CreatedAt, ReadCover(src));
    }

    public static Notebook Read(IEntrySource src)
    {
        var m = ReadManifest(src);
        var nb = new Notebook
        {
            Id = m.Id,
            Title = m.Title,
            CreatedAt = m.CreatedAt,
            DefaultUnderlay = m.DefaultUnderlayStyle is { } du ? FromDto(du) : Underlay.Defaults(ParseUnderlay(m.DefaultUnderlay)),
            Cover = ReadCover(src),
        };

        var assets = new Dictionary<string, ImageAsset?>(); // 여러 페이지가 같은 이미지를 쓰면 한 번만 읽는다
        foreach (var id in m.PageOrder)
        {
            var json = src.Read(DnoteEntries.PageJson(id)) ?? throw new InvalidDataException($"페이지 정보가 없습니다: {id}");
            var dto = JsonSerializer.Deserialize(json, DnoteJsonContext.Pretty.PageDto) ?? throw new InvalidDataException($"페이지 정보를 읽을 수 없습니다: {id}");
            var page = new Page
            {
                Id = id,
                Date = DateOnly.ParseExact(dto.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture),
                Underlay = FromDto(dto.Underlay),
            };

            var ink = src.Read("pages/" + (string.IsNullOrEmpty(dto.InkFile) ? Path.GetFileName(DnoteEntries.Ink(id)) : dto.InkFile));
            if (ink is not null) page.Strokes.AddRange(InkCodec.Decode(ink));

            foreach (var im in dto.Images.OrderBy(i => i.Z))
            {
                if (!assets.TryGetValue(im.Asset, out var asset))
                {
                    asset = DnoteEntries.IsSafeAssetName(im.Asset) && src.Read(DnoteEntries.Asset(im.Asset)) is { } data
                        ? TryLoadAsset(im.Asset, data)
                        : null;
                    assets[im.Asset] = asset;
                }
                // 이미지 파일이 없거나 망가졌으면 그 이미지만 빼고 연다
                if (asset is null || im.W <= 0 || im.H <= 0) continue;
                page.Images.Add(new PageImage(asset, new ImagePlacement(im.X, im.Y, im.W, im.H, im.Rotation)));
            }
            nb.Pages.Add(page);
        }

        if (nb.Pages.Count == 0) nb.Pages.Add(nb.NewPage());
        return nb;
    }

    /// <summary>cover.json이 없거나 망가졌으면 기본 커버.</summary>
    public static Cover ReadCover(IEntrySource src)
    {
        try
        {
            var bytes = src.Read(DnoteEntries.Cover);
            if (bytes is null) return new Cover();
            var d = JsonSerializer.Deserialize(bytes, DnoteJsonContext.Pretty.CoverDto);
            if (d is null) return new Cover();
            var def = new Cover();
            ImageAsset? image = null;
            if (d.Image is { } name && DnoteEntries.IsSafeAssetName(name) && src.Read(DnoteEntries.CoverImage(name)) is { } data)
                image = TryLoadAsset(name, data);
            var style = Array.Find(CoverStyleIds, x => x.Id == d.Style) is { Id: not null } s ? s.Style : CoverStyle.Solid;
            if (style == CoverStyle.Image && image is null) style = CoverStyle.Solid;
            return new Cover(
                style,
                ParseColor(d.Color) ?? def.Color,
                ParseColor(d.PatternColor) ?? def.PatternColor,
                Array.Find(LabelIds, x => x.Id == d.Label) is { Id: not null } l ? l.Pos : def.Label,
                ParseColor(d.LabelColor) ?? def.LabelColor,
                d.ShowYear ?? true,
                d.Year is > 0 and < 10000 ? d.Year : null,
                image);
        }
        catch (JsonException)
        {
            return new Cover();
        }
    }

    private static UnderlayDto ToDto(Underlay u) => new()
    {
        Type = UnderlayId(u.Type),
        LineGapMm = u.LineGapMm,
        LineColor = ColorHex(u.LineColor),
        PaperColor = ColorHex(u.PaperColor),
        PictureRatio = u.Type == UnderlayType.PictureDiary ? u.PictureRatio : null,
        CellMm = u.Type == UnderlayType.PictureDiary ? u.CellMm : null,
        Texture = u.Texture == PaperTexture.None ? null : TextureId(u.Texture),
    };

    private static Underlay FromDto(UnderlayDto d)
    {
        var def = Underlay.Defaults(ParseUnderlay(d.Type));
        return new Underlay(
            def.Type,
            d.LineGapMm,
            ParseColor(d.LineColor) ?? def.LineColor,
            ParseColor(d.PaperColor) ?? def.PaperColor,
            d.PictureRatio ?? def.PictureRatio,
            d.CellMm ?? def.CellMm,
            ParseTexture(d.Texture)).Clamped();
    }

    private static readonly (PaperTexture Texture, string Id)[] TextureIds =
    [
        (PaperTexture.Hanji, "hanji"),
        (PaperTexture.Dak, "dak"),
        (PaperTexture.Drawing, "drawing"),
        (PaperTexture.Cream, "cream"),
        (PaperTexture.Kraft, "kraft"),
        (PaperTexture.Watercolor, "watercolor"),
        (PaperTexture.Recycled, "recycled"),
        (PaperTexture.Linen, "linen"),
    ];

    private static string TextureId(PaperTexture t) => TextureIds.First(x => x.Texture == t).Id;

    /// <summary>없거나 모르는 이름이면 단색 (이전 파일·다음 버전 파일도 열린다).</summary>
    private static PaperTexture ParseTexture(string? id) =>
        Array.Find(TextureIds, x => x.Id == id) is { Id: not null } t ? t.Texture : PaperTexture.None;

    private static ImageAsset? TryLoadAsset(string name, byte[] data)
    {
        try { return ImageAsset.FromFile(name, data); }
        catch (InvalidDataException) { return null; }
    }

    private static ManifestDto ReadManifest(IEntrySource src)
    {
        var bytes = src.Read(DnoteEntries.Manifest) ?? throw new InvalidDataException("manifest.json이 없습니다. .dnote 파일이 아닙니다.");
        var m = JsonSerializer.Deserialize(bytes, DnoteJsonContext.Pretty.ManifestDto) ?? throw new InvalidDataException("manifest.json을 읽을 수 없습니다.");
        if (m.FormatVersion > FormatVersion) throw new InvalidDataException($"더 새로운 앱에서 만든 노트입니다 (형식 버전 {m.FormatVersion}).");
        return m;
    }

    private static string UnderlayId(UnderlayType t) => UnderlayIds.First(x => x.Type == t).Id;

    private static UnderlayType ParseUnderlay(string id) =>
        Array.Find(UnderlayIds, x => x.Id == id) is { Id: not null } u ? u.Type : UnderlayType.Lined;

    private static string ColorHex(uint argb) =>
        (argb >> 24) == 0xFF ? $"#{argb & 0xFFFFFF:X6}" : $"#{argb:X8}";

    private static uint? ParseColor(string? hex)
    {
        if (string.IsNullOrEmpty(hex) || hex[0] != '#') return null;
        if (!uint.TryParse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)) return null;
        return hex.Length == 7 ? 0xFF000000u | v : v;
    }
}
