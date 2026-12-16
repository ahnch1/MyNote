using System.Globalization;
using System.Text.Json;
using MyNote.Core.Model;

namespace MyNote.Core.Storage;

public sealed record NotebookInfo(string Id, string Title, int PageCount, DateTimeOffset CreatedAt);

/// <summary>노트북 ↔ .dnote 항목(manifest.json, pages/*.json, pages/*.ink, assets/*).</summary>
public static class NotebookSerializer
{
    public const int FormatVersion = 1;

    private static readonly (UnderlayType Type, string Id)[] UnderlayIds =
    [
        (UnderlayType.Blank, "blank"),
        (UnderlayType.Lined, "lined"),
        (UnderlayType.College, "college"),
        (UnderlayType.Manuscript, "manuscript"),
        (UnderlayType.PictureDiary, "pictureDiary"),
    ];

    // ---------------- 쓰기 ----------------

    public static byte[] Manifest(Notebook nb) => JsonSerializer.SerializeToUtf8Bytes(new ManifestDto
    {
        FormatVersion = FormatVersion,
        Id = nb.Id,
        Title = nb.Title,
        CreatedAt = nb.CreatedAt,
        DefaultUnderlay = UnderlayId(nb.DefaultUnderlay),
        PageOrder = nb.Pages.Select(p => p.Id).ToList(),
    }, DnoteJsonContext.Pretty.ManifestDto);

    public static byte[] Cover() => JsonSerializer.SerializeToUtf8Bytes(new CoverDto(), DnoteJsonContext.Pretty.CoverDto);

    public static byte[] PageJson(Page page) => JsonSerializer.SerializeToUtf8Bytes(new PageDto
    {
        Id = page.Id,
        Date = page.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        Underlay = new UnderlayDto
        {
            Type = UnderlayId(page.Underlay.Type),
            LineGapMm = page.Underlay.LineGapMm,
            LineColor = ColorHex(page.Underlay.LineColor),
            PaperColor = ColorHex(page.Underlay.PaperColor),
        },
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
        return new NotebookInfo(m.Id, m.Title, m.PageOrder.Count, m.CreatedAt);
    }

    public static Notebook Read(IEntrySource src)
    {
        var m = ReadManifest(src);
        var nb = new Notebook
        {
            Id = m.Id,
            Title = m.Title,
            CreatedAt = m.CreatedAt,
            DefaultUnderlay = ParseUnderlay(m.DefaultUnderlay),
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
                Underlay = new Underlay(
                    ParseUnderlay(dto.Underlay.Type),
                    dto.Underlay.LineGapMm,
                    ParseColor(dto.Underlay.LineColor) ?? new Underlay().LineColor,
                    ParseColor(dto.Underlay.PaperColor) ?? new Underlay().PaperColor),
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
