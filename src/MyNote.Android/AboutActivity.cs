using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Views;
using Android.Widget;
using MyNote.Core.Storage;
using Color = Android.Graphics.Color;

namespace MyNote.Android;

/// <summary>
/// MyNote 정보 화면: 앱 이름·버전, 주요 기능, 파일 형식, 대상 기기, 사용한 오픈 소스.
/// 노트 ▾ → MyNote 정보에서 연다. 뒤로 가기나 위쪽 ← 로 편집 화면에 돌아간다.
/// </summary>
[Activity(Label = "MyNote 정보",
    Theme = "@android:style/Theme.Material.Light.NoActionBar",
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize)]
public sealed class AboutActivity : Activity
{
    private static readonly Color Background = Color.ParseColor("#F3F1EC");
    private static readonly Color Card = Color.White;
    private static readonly Color Ink = Color.ParseColor("#2B2B2B");
    private static readonly Color Muted = Color.ParseColor("#776F64");
    private static readonly Color Accent = Color.ParseColor("#386156");

    private static readonly (string Title, string Body)[] Features =
    [
        ("펜 필기", "브러시 32종 (펜·연필·붓·수채화·캘리그라피 펜촉·스프레이·형광펜), 수채화·붓글씨 물의 양(번짐) 조절, 필압·속도·기울기 반영, 선 타입 4가지, 즐겨찾기 3개, 실행 취소. 도구 설정은 다시 켜도 그대로"),
        ("노트와 페이지", "A4 고정 페이지, 손가락으로 넘기기, 페이지 목록·순서 바꾸기·삭제 되돌리기, 가로 화면 2페이지 펼침, 노트 복제·이름 변경"),
        ("이미지", "사진 넣기, 옮기기·크기·회전. 이미지는 노트 파일 안에 함께 담긴다"),
        ("꾸미기", "표지 6가지와 사용자 사진, 속지 18종, 종이 재질 8종과 종이색"),
        ("내보내기와 백업", "PDF·PNG (속지 포함 여부 선택), 노트 파일 주고받기, 모든 노트 백업"),
    ];

    private static readonly (string Name, string License)[] OpenSource =
    [
        (".NET for Android", "MIT License · © .NET Foundation and Contributors"),
        ("SkiaSharp", "MIT License · © Microsoft Corporation"),
        ("Skia", "BSD 3-Clause License · © Google LLC"),
    ];

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        root.SetBackgroundColor(Background);
        root.AddView(BuildTopBar(), new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Dp(56)));

        var scroll = new ScrollView(this) { FillViewport = true };
        var content = new LinearLayout(this) { Orientation = Orientation.Vertical };
        content.SetGravity(GravityFlags.CenterHorizontal);
        content.SetPadding(Dp(24), Dp(8), Dp(24), Dp(32));
        scroll.AddView(content);
        root.AddView(scroll, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f));

        // 넓은 화면에서도 읽기 좋은 폭으로
        var column = new LinearLayout(this) { Orientation = Orientation.Vertical };
        content.AddView(column, new LinearLayout.LayoutParams(Math.Min(Dp(640), Resources!.DisplayMetrics!.WidthPixels - Dp(48)), ViewGroup.LayoutParams.WrapContent));

        BuildHeader(column);
        Section(column, "주요 기능", card =>
        {
            foreach (var (title, body) in Features) Item(card, title, body);
        });
        Section(column, "노트 파일", card =>
        {
            Item(card, $"형식: {NotePackage.Extension}", "노트북 하나가 파일 하나다. 필기·이미지·표지·속지를 ZIP 하나에 담는다. 이전 버전의 .dnote 파일도 그대로 열린다.");
            Item(card, "저장", "쓰는 동안 바뀐 페이지만 자동 저장하고, 앱을 나갈 때 노트 파일로 묶는다. 저장하지 못하고 꺼지면 다음 실행 때 복구한다.");
            Item(card, "오프라인", "모든 기능이 인터넷 없이 동작한다. 노트는 이 기기 안에만 저장된다.");
        });
        Section(column, "기기", card =>
        {
            Item(card, "태블릿", "Lenovo Yoga Tab 11.1 (TB710FU) 기준으로 만들었다. Android 8.0 이상에서 동작한다.");
            Item(card, "펜", "Lenovo Tab Pen Plus (AP501U) 필압·기울기 지원. 펜으로만 쓰고, 손가락은 넘김에 쓴다.");
        });
        Section(column, "오픈 소스", card =>
        {
            foreach (var (name, license) in OpenSource) Item(card, name, license);
        });

        var footer = Text($"© {DateTime.Now.Year} MyNote", 13f, Muted);
        footer.Gravity = GravityFlags.Center;
        footer.SetPadding(0, Dp(20), 0, 0);
        column.AddView(footer, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        SetContentView(root);
        FitSystemBars(root);
    }

    private View BuildTopBar()
    {
        var bar = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        bar.SetGravity(GravityFlags.CenterVertical);
        bar.SetPadding(Dp(8), 0, Dp(16), 0);

        var back = Text("←", 22f, Ink);
        back.Gravity = GravityFlags.Center;
        back.ContentDescription = "뒤로";
        back.Clickable = true;
        back.Click += (_, _) => Finish();
        bar.AddView(back, new LinearLayout.LayoutParams(Dp(48), Dp(48)));

        var title = Text("MyNote 정보", 18f, Ink);
        title.SetTypeface(Typeface.DefaultBold, TypefaceStyle.Bold);
        bar.AddView(title);
        return bar;
    }

    private void BuildHeader(LinearLayout column)
    {
        var header = new LinearLayout(this) { Orientation = Orientation.Vertical };
        header.SetGravity(GravityFlags.CenterHorizontal);
        header.SetPadding(0, Dp(16), 0, Dp(8));

        var icon = new ImageView(this);
        icon.SetImageResource(Resource.Mipmap.appicon);
        header.AddView(icon, new LinearLayout.LayoutParams(Dp(96), Dp(96)));

        var name = Text("MyNote", 28f, Ink);
        name.SetTypeface(Typeface.DefaultBold, TypefaceStyle.Bold);
        name.SetPadding(0, Dp(12), 0, 0);
        header.AddView(name);

        var (versionName, versionCode) = AppVersion();
        var version = Text($"버전 {versionName} (빌드 {versionCode})", 15f, Accent);
        version.SetPadding(0, Dp(4), 0, 0);
        header.AddView(version);

        var tagline = Text("펜으로 쓰는 태블릿 다이어리", 15f, Muted);
        tagline.SetPadding(0, Dp(8), 0, 0);
        header.AddView(tagline);

        column.AddView(header, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
    }

    private (string Name, long Code) AppVersion()
    {
        try
        {
            var info = OperatingSystem.IsAndroidVersionAtLeast(33)
                ? PackageManager!.GetPackageInfo(PackageName!, PackageManager.PackageInfoFlags.Of(0L))
#pragma warning disable CA1422 // Android 12 이하에서만 부른다
                : PackageManager!.GetPackageInfo(PackageName!, 0);
#pragma warning restore CA1422
            var code = OperatingSystem.IsAndroidVersionAtLeast(28) ? info!.LongVersionCode :
#pragma warning disable CA1422, CS0618
                info!.VersionCode;
#pragma warning restore CA1422, CS0618
            return (info.VersionName ?? "?", code);
        }
        catch (Exception)
        {
            return ("?", 0);
        }
    }

    private void Section(LinearLayout column, string title, Action<LinearLayout> fill)
    {
        var heading = Text(title, 14f, Muted);
        heading.SetTypeface(Typeface.DefaultBold, TypefaceStyle.Bold);
        heading.SetPadding(Dp(4), Dp(20), 0, Dp(8));
        column.AddView(heading);

        var card = new LinearLayout(this) { Orientation = Orientation.Vertical };
        card.SetPadding(Dp(16), Dp(6), Dp(16), Dp(6));
        var bg = new GradientDrawable();
        bg.SetColor(Card);
        bg.SetCornerRadius(Dp(10));
        bg.SetStroke(Dp(1), Color.ParseColor("#E2DCD2"));
        card.Background = bg;
        fill(card);
        column.AddView(card, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
    }

    private void Item(LinearLayout card, string title, string body)
    {
        var box = new LinearLayout(this) { Orientation = Orientation.Vertical };
        box.SetPadding(0, Dp(10), 0, Dp(10));
        box.AddView(Text(title, 16f, Ink));
        var b = Text(body, 14f, Muted);
        b.SetPadding(0, Dp(3), 0, 0);
        b.SetLineSpacing(Dp(2), 1f);
        box.AddView(b);
        card.AddView(box);
    }

    private TextView Text(string text, float size, Color color)
    {
        var tv = new TextView(this) { Text = text, TextSize = size };
        tv.SetTextColor(color);
        return tv;
    }

    /// <summary>편집 화면과 같이 상태 표시줄·탐색 막대만큼 안쪽 여백을 둔다 (Android 15 화면 끝까지 그리기).</summary>
    private void FitSystemBars(View root)
    {
        root.SetOnApplyWindowInsetsListener(new MainActivity.InsetsListener());
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            var dark = (int)(WindowInsetsControllerAppearance.LightStatusBars | WindowInsetsControllerAppearance.LightNavigationBars);
            Window!.InsetsController?.SetSystemBarsAppearance(dark, dark);
        }
        root.RequestApplyInsets();
    }

    private int Dp(float dp) => (int)(dp * Resources!.DisplayMetrics!.Density + 0.5f);
}
