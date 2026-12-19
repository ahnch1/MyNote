using SkiaSharp;

// doc/ 의 디자인 원본으로 앱 리소스를 만든다.
//  - doc/Logo2.png              → Android 런처 아이콘(적응형 전경·배경, 기존 방식), WPF 창 아이콘
//    (1.2까지는 doc/Logo.png. 로고를 바꾸면 아래 둥근 사각형 위치·모서리·그라데이션 표본 위치도 맞춘다)
//  - doc/drawing_icon_set/png/* → assets/tools/tool_*.png (WPF·Android 도구 막대 공용)
var root = FindRepoRoot();
var android = Path.Combine(root, "src", "MyNote.Android", "Resources");
var assets = Path.Combine(root, "assets");

using var logo = SKBitmap.Decode(Path.Combine(root, "doc", "Logo2.png"));

// 로고 안의 하늘색 둥근 사각형 (383~1664px, 모서리 반지름 약 280px).
// 바깥의 회색 바탕·흰 테두리 빛·오른쪽 아래 표식이 들어오지 않게 몇 px 안쪽으로 자른다.
var square = new SKRect(391, 391, 1656, 1656);
const float cornerRadius = 272f;
// 적응형 아이콘 배경: 사각형의 밝은 왼쪽 위 → 어두운 오른쪽 아래 (공책 바깥 여백에서 뽑음)
var gradTop = logo.GetPixel(470, 470);
var gradBottom = logo.GetPixel(1560, 1560);
Console.WriteLine($"square={square} gradient {gradTop} → {gradBottom}");

(string Dir, float Scale)[] densities = [("mdpi", 1f), ("hdpi", 1.5f), ("xhdpi", 2f), ("xxhdpi", 3f), ("xxxhdpi", 4f)];
foreach (var (dir, scale) in densities)
{
    var folder = Path.Combine(android, "mipmap-" + dir);
    Directory.CreateDirectory(folder);

    // 기존 방식 아이콘 48dp: 둥근 사각형 그대로, 약간 여백
    var legacy = (int)(48 * scale);
    Save(Render(legacy, c => DrawSquare(c, legacy, 0.92f)), Path.Combine(folder, "appicon.png"));

    // 적응형 아이콘 108dp: 실제로 보이는 곳은 가운데 72dp, 안전 영역 66dp.
    // 사각형을 72%로 두면 원형 마스크에서도 공책과 연필이 보이고, 사각형 바깥은 같은 색 그라데이션 배경이 채운다.
    var layer = (int)(108 * scale);
    Save(Render(layer, c => DrawSquare(c, layer, 0.72f)), Path.Combine(folder, "appicon_foreground.png"));
    Save(Render(layer, c => DrawGradient(c, layer)), Path.Combine(folder, "appicon_background.png"));
}

// 마스크 바깥으로 비칠 수 있는 배경색 (적응형 아이콘 배경 기본값)
var mid = new SKColor((byte)((gradTop.Red + gradBottom.Red) / 2), (byte)((gradTop.Green + gradBottom.Green) / 2), (byte)((gradTop.Blue + gradBottom.Blue) / 2));
File.WriteAllText(Path.Combine(android, "values", "ic_launcher_background.xml"),
    $"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<resources>\n    <color name=\"ic_launcher_background\">#{mid.Red:X2}{mid.Green:X2}{mid.Blue:X2}</color>\n</resources>\n");

// WPF 창 아이콘
Directory.CreateDirectory(assets);
Save(Render(256, c => DrawSquare(c, 256, 0.96f)), Path.Combine(assets, "app_icon.png"));

// 필기구 아이콘: 이름만 바꿔 복사 (Android 리소스 이름은 숫자로 시작할 수 없음)
var toolsOut = Path.Combine(assets, "tools");
Directory.CreateDirectory(toolsOut);
foreach (var f in Directory.GetFiles(Path.Combine(root, "doc", "drawing_icon_set", "png"), "*.png"))
{
    var name = Path.GetFileNameWithoutExtension(f);           // 01_pen
    var key = name[(name.IndexOf('_') + 1)..].ToLowerInvariant(); // pen
    File.Copy(f, Path.Combine(toolsOut, $"tool_{key}.png"), overwrite: true);
    Console.WriteLine($"tool_{key}.png");
}

Console.WriteLine("완료");

void DrawSquare(SKCanvas c, int size, float fraction)
{
    var side = size * fraction;
    var dst = SKRect.Create((size - side) / 2f, (size - side) / 2f, side, side);
    var k = side / square.Width;
    c.Save();
    c.ClipRoundRect(new SKRoundRect(dst, cornerRadius * k), antialias: true);
    using var img = SKImage.FromBitmap(logo);
    c.DrawImage(img, square, dst, new SKSamplingOptions(SKCubicResampler.Mitchell));
    c.Restore();
}

void DrawGradient(SKCanvas c, int size)
{
    using var paint = new SKPaint
    {
        Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(size, size), [gradTop, gradBottom], SKShaderTileMode.Clamp),
    };
    c.DrawRect(0, 0, size, size, paint);
}

static SKImage Render(int size, Action<SKCanvas> draw)
{
    using var surface = SKSurface.Create(new SKImageInfo(size, size, SKColorType.Rgba8888, SKAlphaType.Premul));
    surface.Canvas.Clear(SKColors.Transparent);
    draw(surface.Canvas);
    return surface.Snapshot();
}

static void Save(SKImage image, string path)
{
    using (image)
    using (var data = image.Encode(SKEncodedImageFormat.Png, 100))
    using (var fs = File.Create(path))
        data.SaveTo(fs);
}

static string FindRepoRoot()
{
    var d = new DirectoryInfo(AppContext.BaseDirectory);
    while (d is not null && !File.Exists(Path.Combine(d.FullName, "MyNote.slnx"))) d = d.Parent;
    return d?.FullName ?? throw new InvalidOperationException("MyNote.slnx를 찾을 수 없음");
}
