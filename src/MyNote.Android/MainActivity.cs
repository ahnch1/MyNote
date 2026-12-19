using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Views;
using Android.Widget;
using MyNote.Core.Brushes;
using MyNote.Core.Editing;
using MyNote.Core.Model;
using MyNote.Core.Rendering;
using MyNote.Core.Storage;
using Color = Android.Graphics.Color;
using Path = System.IO.Path;

namespace MyNote.Android;

// 세로가 기본이고 가로로 돌리면 2페이지 펼침을 쓸 수 있다 (기획서 2장, 3.5).
// 화면을 돌려도 액티비티를 다시 만들지 않아 실행 취소 기록과 쓰던 획이 그대로 남는다.
[Activity(Label = "@string/app_name", MainLauncher = true,
    Theme = "@android:style/Theme.Material.Light.NoActionBar",
    ScreenOrientation = ScreenOrientation.FullUser,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout
        | ConfigChanges.SmallestScreenSize | ConfigChanges.KeyboardHidden,
    HardwareAccelerated = true)]
public partial class MainActivity : Activity
{
    private static readonly (LineType Type, string Name)[] LineTypes =
    [
        (LineType.Solid, "실선"),
        (LineType.DotFollow, "• 점선"),
        (LineType.DashFollow, "— 대시"),
        (LineType.DashDotFollow, "—• 대시-점"),
    ];

    private static readonly Color BarColor = Color.ParseColor("#F3F1EC");
    private static readonly Color ButtonColor = Color.ParseColor("#E6E1D8");
    private static readonly Color SelectedColor = Color.ParseColor("#D6E6DF");
    private static readonly Color SelectedStroke = Color.ParseColor("#386156");

    private const int RequestImport = 1;
    private const int RequestExport = 2;
    private const int RequestImage = 3;

    private NotebookLibrary _library = null!;
    private NotebookSession _nb = null!;
    private Workspace _ws = null!;
    private EditorSession _session => _nb.Editor;

    private readonly Handler _handler = new(Looper.MainLooper!);
    private Java.Lang.Runnable _saveRunnable = null!, _hideUndoRunnable = null!;
    private TextView _pageLabel = null!, _dateButton = null!, _prevButton = null!, _deleteButton = null!;
    private View _undoDeleteBar = null!;
    private readonly Dictionary<BrushCategory, View> _categoryButtons = new();
    private View _eraserButton = null!;
    private TextView _imageModeButton = null!, _deleteImageButton = null!;
    private TextView _lineButton = null!, _widthButton = null!, _undoButton = null!, _redoButton = null!, _spreadButton = null!;
    private readonly List<(View View, uint Color)> _paletteSwatches = new();
    private readonly List<TextView> _favoriteButtons = new();
    private LinearLayout _recentBar = null!;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        // 노트와 작업 폴더는 앱 내부 저장소에 둔다. 다른 곳과 주고받을 때는 가져오기·내보내기를 쓴다.
        var files = FilesDir!.AbsolutePath;
        _library = new NotebookLibrary(Path.Combine(files, "notebooks"), Path.Combine(files, "work"));
        var opened = _library.OpenLastOrNew("내 노트");
        _ws = opened.Workspace;
        _nb = new NotebookSession(opened.Notebook, _library.LastPageIndex);

        _session.HandleRadiusPx = 14f * Resources!.DisplayMetrics!.Density;
        ToolSettingsStore.Load(_session.Tools, ToolsPath); // 지난번 도구·색·즐겨찾기·감도
        _saveRunnable = new Java.Lang.Runnable(SaveWork);
        _hideUndoRunnable = new Java.Lang.Runnable(() => _undoDeleteBar.Visibility = ViewStates.Gone);

        var canvas = new PageCanvasView(this, _session);
        canvas.Swiped += dir => { if (dir > 0) NextPage(); else _nb.Prev(); };

        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        root.SetBackgroundColor(BarColor);
        root.AddView(BuildToolbar(), new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        root.AddView(canvas, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f));
        root.AddView(BuildUndoDeleteBar(), new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        root.AddView(BuildPageBar(), new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Dp(52)));
        SetContentView(root);
        FitSystemBars(root);

        _session.StateChanged += () => RunOnUiThread(() => { RefreshUi(); ScheduleSave(); });
        _nb.PagesChanged += () => RunOnUiThread(() =>
        {
            RefreshPageBar();
            RefreshUi();
            ScheduleSave();
            _library.RememberPage(_nb.CurrentIndex);
        });

        ApplyOrientation();
        RefreshUi();
        RefreshPageBar();
        if (opened.Recovered) Toast.MakeText(this, "지난번에 저장하지 못한 내용을 복구했습니다.", ToastLength.Long)!.Show();
    }

    /// <summary>
    /// Android 15부터(대상 SDK 35 이상) 앱이 화면 끝까지 그려져 상태 표시줄·탐색 막대가 내용을 덮는다.
    /// 그 크기만큼 안쪽 여백을 둬 도구 막대와 페이지 막대가 가려지지 않게 하고, 밝은 배경에 맞춰 아이콘을 어둡게 한다.
    /// </summary>
    private void FitSystemBars(View root)
    {
        root.SetOnApplyWindowInsetsListener(new InsetsListener());
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            var dark = (int)(WindowInsetsControllerAppearance.LightStatusBars | WindowInsetsControllerAppearance.LightNavigationBars);
            Window!.InsetsController?.SetSystemBarsAppearance(dark, dark);
        }
        root.RequestApplyInsets();
    }

    internal sealed class InsetsListener : Java.Lang.Object, View.IOnApplyWindowInsetsListener
    {
        public WindowInsets OnApplyWindowInsets(View v, WindowInsets insets)
        {
            if (OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                var i = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout());
                v.SetPadding(i.Left, i.Top, i.Right, i.Bottom);
                return WindowInsets.Consumed!;
            }
            return insets; // Android 10 이하는 시스템이 알아서 내용을 비켜 준다
        }
    }

    /// <summary>백그라운드로 갈 때 .mnt로 묶는다 (기획서 5장).</summary>
    protected override void OnPause()
    {
        _handler.RemoveCallbacks(_saveRunnable);
        PackNow();
        SaveTools();
        base.OnPause();
    }

    protected override void OnDestroy()
    {
        _nb.Dispose();
        base.OnDestroy();
    }

    // ================= 도구 막대 =================

    private View BuildToolbar()
    {
        // WPF와 같은 순서: 1줄 = 필기구 분류·지우개 │ 이미지 │ ↶ ↷ 지우기 ⋯, 2줄 = 선 종류·굵기 │ 팔레트 ＋ 최근 색
        var bar = new LinearLayout(this) { Orientation = Orientation.Vertical };
        bar.SetPadding(0, Dp(4), 0, Dp(4));

        var row = NewToolRow();
        // 도구 막대에는 분류만 둔다. 이미 선택된 분류를 다시 누르면 그 안의 브러시 목록을 연다.
        foreach (var c in BrushCatalog.Categories)
        {
            var cat = c;
            var btn = AddIconButton(row, c.IconKey, c.Brushes.Count > 1, v => OnCategoryClick(cat, v));
            if (!c.IsAvailable)
            {
                btn.Enabled = false;
                btn.Alpha = 0.3f;
            }
            btn.ContentDescription = c.IsAvailable ? c.Name : $"{c.Name} ({c.PlannedStage} 예정)";
            _categoryButtons[c.Category] = btn;
        }
        _eraserButton = AddIconButton(row, BrushCatalog.EraserIconKey, false, _ => _session.Tools.SelectEraser());
        _eraserButton.ContentDescription = "지우개";
        AddSeparator(row);

        // 이미지 (기획서 3.4): 편집 모드에서 이미지를 골라 옮기기·모서리로 크기·위 손잡이로 회전
        _imageModeButton = AddButton(row, "이미지 편집", _ => _session.Tools.SelectImageMode());
        AddButton(row, "사진 넣기", _ => PickImage());
        _deleteImageButton = AddButton(row, "이미지 삭제", _ => _session.DeleteSelectedImage());
        AddSeparator(row);

        _undoButton = AddButton(row, "↶", _ => _session.Undo());
        _redoButton = AddButton(row, "↷", _ => _session.Redo());
        AddButton(row, "지우기", _ => ConfirmClearPage());
        // 2페이지 펼침 (기획서 3.5): 가로 화면에서만 보인다
        _spreadButton = AddButton(row, "▯▯", _ => ToggleSpread());
        _spreadButton.ContentDescription = "2페이지 펼침";
        AddButton(row, "⋯", ShowSettingsPopup);
        bar.AddView(Scrollable(row));

        var row2 = NewToolRow();
        _lineButton = AddButton(row2, "실선", ShowLineTypeMenu);
        _widthButton = AddButton(row2, "0.7mm", ShowWidthPopup);
        AddSeparator(row2);

        // 즐겨찾기 3개 (기획서 3.1): 누르면 그 도구로, 길게 누르면 지금 도구로 바꾸거나 비운다
        for (var i = 0; i < ToolSettings.FavoriteCount; i++)
        {
            var slot = i;
            var fav = AddButton(row2, "", _ => OnFavoriteClick(slot));
            fav.LongClick += (s, _) => ShowFavoriteMenu(slot, (View)s!);
            _favoriteButtons.Add(fav);
        }
        AddSeparator(row2);

        foreach (var c in ToolSettings.Palette)
            _paletteSwatches.Add((AddSwatch(row2, c), c));
        var custom = AddButton(row2, "＋", v => ShowColorPopup(v));
        custom.ContentDescription = "사용자 색상";
        var recentTitle = new TextView(this) { Text = "최근", TextSize = 14f };
        recentTitle.SetTextColor(Color.ParseColor("#776F64"));
        recentTitle.SetPadding(Dp(8), 0, Dp(4), 0);
        row2.AddView(recentTitle);
        _recentBar = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        _recentBar.SetGravity(GravityFlags.CenterVertical);
        row2.AddView(_recentBar);
        bar.AddView(Scrollable(row2));
        return bar;
    }

    private LinearLayout NewToolRow()
    {
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        row.SetPadding(Dp(8), Dp(2), Dp(8), Dp(2));
        return row;
    }

    private HorizontalScrollView Scrollable(View row)
    {
        var scroll = new HorizontalScrollView(this) { HorizontalScrollBarEnabled = false };
        scroll.AddView(row);
        return scroll;
    }

    /// <summary>둥근 색 견본. 누르면 그 색으로 바꾼다.</summary>
    private View AddSwatch(LinearLayout parent, uint color)
    {
        var v = new View(this);
        v.Click += (_, _) => _session.Tools.SetColor(color);
        parent.AddView(v, new LinearLayout.LayoutParams(Dp(30), Dp(30)) { LeftMargin = Dp(3), RightMargin = Dp(3) });
        return v;
    }

    private void ConfirmClearPage()
    {
        new AlertDialog.Builder(this)
            .SetMessage("이 페이지의 모든 획을 지울까요? 실행 취소로 되돌릴 수 있습니다.")!
            .SetPositiveButton("지우기", (_, _) => _session.ClearPage())!
            .SetNegativeButton("취소", (_, _) => { })!
            .Show();
    }

    private TextView AddButton(LinearLayout parent, string text, Action<View> onClick)
    {
        var tv = new TextView(this) { Text = text, TextSize = 15f, Gravity = GravityFlags.Center };
        tv.SetPadding(Dp(12), Dp(6), Dp(12), Dp(6));
        tv.Background = Rounded(ButtonColor, Dp(6));
        tv.Click += (s, _) => onClick((View)s!);
        var lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, Dp(40)) { LeftMargin = Dp(3), RightMargin = Dp(3) };
        parent.AddView(tv, lp);
        return tv;
    }

    private View AddIconButton(LinearLayout parent, string iconKey, bool hasList, Action<View> onClick)
    {
        var frame = new FrameLayout(this) { Clickable = true };
        frame.Background = Rounded(Color.Transparent, Dp(6));
        var img = new ImageView(this);
        img.SetImageResource(IconRes(iconKey));
        img.SetScaleType(ImageView.ScaleType.FitCenter);
        frame.AddView(img, new FrameLayout.LayoutParams(Dp(36), Dp(36), GravityFlags.Center));
        if (hasList)
        {
            var arrow = new TextView(this) { Text = "▾", TextSize = 10f };
            arrow.SetTextColor(Color.ParseColor("#776F64"));
            frame.AddView(arrow, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent,
                GravityFlags.Bottom | GravityFlags.End) { RightMargin = Dp(2) });
        }
        frame.Click += (s, _) => onClick((View)s!);
        parent.AddView(frame, new LinearLayout.LayoutParams(Dp(46), Dp(46)) { LeftMargin = Dp(2), RightMargin = Dp(2) });
        return frame;
    }

    private static int IconRes(string key) => key switch
    {
        "pen" => Resource.Drawable.tool_pen,
        "pencil" => Resource.Drawable.tool_pencil,
        "brush" => Resource.Drawable.tool_brush,
        "calligraphy" => Resource.Drawable.tool_calligraphy,
        "spray" => Resource.Drawable.tool_spray,
        "highlighter" => Resource.Drawable.tool_highlighter,
        "eraser" => Resource.Drawable.tool_eraser,
        _ => throw new ArgumentOutOfRangeException(nameof(key), key, null),
    };

    private void OnCategoryClick(CategoryInfo c, View anchor)
    {
        var t = _session.Tools;
        if (t.ActiveTool == Tool.Brush && t.ActiveCategory == c.Category && c.Brushes.Count > 1)
            ShowBrushList(c, anchor);
        else
            t.SelectBrush(t.BrushFor(c.Category));
    }

    /// <summary>분류 안 브러시를 실제 렌더러로 그린 견본과 함께 보여준다.</summary>
    private void ShowBrushList(CategoryInfo c, View anchor)
    {
        var panel = NewPanel();
        PopupWindow? popup = null;
        foreach (var kind in c.Brushes)
        {
            var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            row.SetGravity(GravityFlags.CenterVertical);
            row.SetPadding(Dp(6), Dp(4), Dp(10), Dp(4));
            row.Background = Rounded(kind == _session.Tools.ActiveBrush ? SelectedColor : Color.Transparent, Dp(6));

            var png = BrushPreview.RenderPng(kind, _session.Tools.Get(kind), Dp(180), Dp(48));
            var img = new ImageView(this);
            img.SetImageBitmap(BitmapFactory.DecodeByteArray(png, 0, png.Length));
            row.AddView(img, new LinearLayout.LayoutParams(Dp(180), Dp(48)));

            var name = new TextView(this) { Text = BrushCatalog.Get(kind).Name, TextSize = 16f };
            name.SetTextColor(Color.ParseColor("#2B2B2B"));
            name.SetPadding(Dp(12), 0, 0, 0);
            row.AddView(name);

            row.Click += (_, _) =>
            {
                _session.Tools.SelectBrush(kind);
                popup?.Dismiss();
            };
            panel.AddView(row);
        }
        popup = ShowPopup(Scroll(panel, Dp(640)), anchor, Dp(320));
    }

    /// <summary>내용이 maxHeight보다 길면 스크롤한다 (스프레이 12종 목록 등).</summary>
    private View Scroll(View content, int maxHeight)
    {
        content.Measure(View.MeasureSpec.MakeMeasureSpec(Dp(340), MeasureSpecMode.AtMost), View.MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified));
        var scroll = new ScrollView(this);
        scroll.AddView(content);
        scroll.LayoutParameters = new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, Math.Min(maxHeight, content.MeasuredHeight));
        var frame = new FrameLayout(this);
        frame.AddView(scroll, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Math.Min(maxHeight, content.MeasuredHeight)));
        return frame;
    }

    private void SetIconSelected(View v, bool selected)
    {
        var d = Rounded(selected ? SelectedColor : Color.Transparent, Dp(6));
        if (selected) d.SetStroke(Dp(1.5f), SelectedStroke);
        v.Background = d;
    }

    private void AddSeparator(LinearLayout parent)
    {
        var v = new View(this);
        v.SetBackgroundColor(Color.ParseColor("#CCC6BC"));
        parent.AddView(v, new LinearLayout.LayoutParams(Dp(1), Dp(32)) { LeftMargin = Dp(8), RightMargin = Dp(8) });
    }

    private void RefreshUi()
    {
        var t = _session.Tools;
        var eraser = t.ActiveTool == Tool.Eraser;
        var imageMode = t.ActiveTool == Tool.Image;
        var brushMode = t.ActiveTool == Tool.Brush;

        foreach (var (cat, btn) in _categoryButtons) SetIconSelected(btn, brushMode && cat == t.ActiveCategory);
        SetIconSelected(_eraserButton, eraser);
        var imageBg = Rounded(imageMode ? SelectedColor : ButtonColor, Dp(6));
        if (imageMode) imageBg.SetStroke(Dp(1.5f), SelectedStroke);
        _imageModeButton.Background = imageBg;
        var hasSelection = _session.SelectedImage is not null;
        _deleteImageButton.Enabled = hasSelection;
        _deleteImageButton.Alpha = hasSelection ? 1f : 0.4f;

        _lineButton.Text = LineTypes.First(x => x.Type == t.Current.Line.Type).Name;
        var linePattern = brushMode && t.CurrentInfo.SupportsLinePattern; // 스프레이는 무늬 없음 (기획서 3.3)
        _lineButton.Enabled = linePattern;
        _lineButton.Alpha = linePattern ? 1f : 0.4f;
        _widthButton.Enabled = !imageMode;
        _widthButton.Alpha = imageMode ? 0.4f : 1f;
        _widthButton.Text = eraser ? $"지우개 {t.EraserRadiusMm:0.0}mm"
            : brushMode && t.CurrentInfo.SupportsWater ? $"{t.Current.WidthMm:0.0}mm · 물 {t.Current.Water:0%}"
            : $"{t.Current.WidthMm:0.0}mm";
        var ring = Color.ParseColor("#2B2B2B");
        foreach (var (v, c) in _paletteSwatches)
            v.Background = Oval(ToAndroid(c), brushMode && c == t.Current.Color ? ring : Color.Transparent);
        _recentBar.RemoveAllViews();
        foreach (var c in t.RecentColors)
            AddSwatch(_recentBar, c).Background = Oval(ToAndroid(c), brushMode && c == t.Current.Color ? ring : Color.ParseColor("#CCC6BC"));

        _undoButton.Enabled = _session.CanUndo;
        _undoButton.Alpha = _session.CanUndo ? 1f : 0.4f;
        _redoButton.Enabled = _session.CanRedo;
        _redoButton.Alpha = _session.CanRedo ? 1f : 0.4f;

        for (var i = 0; i < _favoriteButtons.Count; i++)
        {
            var b = _favoriteButtons[i];
            var f = t.Favorites[i];
            b.Text = f is null ? $"☆{i + 1}" : $"★{i + 1}"; // 도구 막대 폭을 아끼려고 이름은 뺀다 (색으로 구분)
            b.SetTextColor(f is null ? Muted : ToAndroid(f.Color));
            var bg = Rounded(t.IsFavoriteActive(i) ? SelectedColor : ButtonColor, Dp(6));
            if (t.IsFavoriteActive(i)) bg.SetStroke(Dp(1.5f), SelectedStroke);
            b.Background = bg;
            b.ContentDescription = f is null ? $"즐겨찾기 {i + 1} (비어 있음)" : $"즐겨찾기 {i + 1}: {BrushCatalog.Get(f.Brush).Name}";
        }

        var spreadBg = Rounded(_nb.SpreadMode ? SelectedColor : ButtonColor, Dp(6));
        if (_nb.SpreadMode) spreadBg.SetStroke(Dp(1.5f), SelectedStroke);
        _spreadButton.Background = spreadBg;
    }

    // ================= 즐겨찾기 (기획서 3.1) =================

    /// <summary>채워진 칸이면 그 도구로 바꾸고, 빈 칸이면 지금 브러시를 넣는다.</summary>
    private void OnFavoriteClick(int slot)
    {
        var t = _session.Tools;
        if (t.Favorites[slot] is not null)
        {
            t.ApplyFavorite(slot);
        }
        else if (t.SaveFavorite(slot))
        {
            Toast.MakeText(this, $"즐겨찾기 {slot + 1}에 {t.CurrentInfo.Name}을(를) 넣었습니다. 길게 누르면 바꾸거나 비울 수 있습니다.", ToastLength.Short)!.Show();
        }
        else
        {
            Toast.MakeText(this, "브러시를 고른 뒤 눌러 즐겨찾기에 넣으세요.", ToastLength.Short)!.Show();
        }
    }

    private void ShowFavoriteMenu(int slot, View anchor)
    {
        var t = _session.Tools;
        var menu = new PopupMenu(this, anchor);
        var save = menu.Menu!.Add(0, 1, 1, t.ActiveTool == Tool.Brush ? $"지금 도구({t.CurrentInfo.Name})로 바꾸기" : "지금 도구로 바꾸기 (브러시를 고르세요)")!;
        save.SetEnabled(t.ActiveTool == Tool.Brush);
        menu.Menu!.Add(0, 2, 2, "비우기")!.SetEnabled(t.Favorites[slot] is not null);
        menu.MenuItemClick += (_, e) =>
        {
            if (e.Item!.ItemId == 1) t.SaveFavorite(slot);
            else t.ClearFavorite(slot);
        };
        menu.Show();
    }

    // ================= 2페이지 펼침 (기획서 3.5, 8장 10단계) =================

    private bool IsLandscape => Resources!.Configuration!.Orientation == global::Android.Content.Res.Orientation.Landscape;

    public override void OnConfigurationChanged(global::Android.Content.Res.Configuration newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        ApplyOrientation();
    }

    /// <summary>가로면 펼침 버튼을 보이고 기억한 펼침 설정을 쓴다. 세로면 버튼을 숨기고 한 페이지 보기.</summary>
    private void ApplyOrientation()
    {
        _spreadButton.Visibility = IsLandscape ? ViewStates.Visible : ViewStates.Gone;
        if (!_session.IsBusy) _nb.SetSpreadMode(IsLandscape && _library.SpreadView);
        RefreshUi();
    }

    private void ToggleSpread()
    {
        if (!IsLandscape || _session.IsBusy) return;
        _library.SpreadView = !_nb.SpreadMode;
        _nb.SetSpreadMode(_library.SpreadView);
    }

    // ================= 팝업 =================

    private void ShowLineTypeMenu(View anchor)
    {
        var menu = new PopupMenu(this, anchor);
        for (var i = 0; i < LineTypes.Length; i++) menu.Menu!.Add(0, i, i, LineTypes[i].Name);
        menu.MenuItemClick += (_, e) => _session.Tools.SetLineType(LineTypes[e.Item!.ItemId].Type);
        menu.Show();
    }

    private void ShowWidthPopup(View anchor)
    {
        var t = _session.Tools;
        var panel = NewPanel();
        if (t.ActiveTool == Tool.Eraser)
            AddSlider(panel, "지우개 크기(mm)", ToolSettings.MinEraserMm, ToolSettings.MaxEraserMm, t.EraserRadiusMm, t.SetWidth);
        else
            AddSlider(panel, $"{t.CurrentInfo.Name} 굵기(mm)", t.CurrentInfo.MinWidthMm, t.CurrentInfo.MaxWidthMm, t.Current.WidthMm, t.SetWidth);
        if (t.ActiveTool == Tool.Brush && t.CurrentInfo.SupportsWater) AddWaterSlider(panel);
        ShowPopup(panel, anchor, Dp(320));
    }

    private void ShowColorPopup(View anchor)
    {
        var t = _session.Tools;
        var panel = NewPanel();
        PopupWindow? popup = null;

        void AddSwatchRow(IEnumerable<uint> colors)
        {
            var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            foreach (var c in colors)
            {
                var v = new View(this) { Background = Oval(ToAndroid(c), c == t.Current.Color ? Color.ParseColor("#2B2B2B") : Color.Transparent) };
                v.Click += (_, _) => { t.SetColor(c); popup?.Dismiss(); };
                row.AddView(v, new LinearLayout.LayoutParams(Dp(40), Dp(40)) { RightMargin = Dp(6), BottomMargin = Dp(6) });
            }
            panel.AddView(row);
        }

        AddSwatchRow(ToolSettings.Palette.Take(6));
        AddSwatchRow(ToolSettings.Palette.Skip(6));
        if (t.RecentColors.Count > 0)
        {
            panel.AddView(Label("최근 색상"));
            AddSwatchRow(t.RecentColors);
        }

        panel.AddView(Label("사용자 색상"));
        var (h0, s0, v0) = ColorUtil.ToHsv(t.Current.Color);
        float h = h0, s = s0, v = v0;
        var preview = new View(this);
        void UpdatePreview() => preview.Background = Rounded(ToAndroid(ColorUtil.FromHsv(h, s, v)), Dp(4));
        UpdatePreview();
        panel.AddView(preview, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Dp(28)));
        AddSlider(panel, "색상", 0, 360, h, x => { h = x; UpdatePreview(); }, "0");
        AddSlider(panel, "채도", 0, 1, s, x => { s = x; UpdatePreview(); }, "0.00");
        AddSlider(panel, "밝기", 0, 1, v, x => { v = x; UpdatePreview(); }, "0.00");
        var apply = new Button(this) { Text = "적용" };
        apply.Click += (_, _) => { t.SetColor(ColorUtil.FromHsv(h, s, v)); popup?.Dismiss(); };
        panel.AddView(apply);

        popup = ShowPopup(panel, anchor, Dp(320));
    }

    private void ShowSettingsPopup(View anchor)
    {
        var t = _session.Tools;
        var panel = NewPanel();
        AddSlider(panel, "필압 감도", 0.5f, 2f, t.PressureSensitivity, t.SetPressureSensitivity, "0.00");
        AddSlider(panel, "속도 반영 강도", 0f, 1f, t.SpeedStrength, t.SetSpeedStrength, "0.00");

        // 현재 브러시 종류에 맞는 조절값만
        var mode = t.CurrentInfo.Mode;
        if (mode == RenderMode.Nib)
        {
            panel.AddView(Label($"펜촉 ({t.CurrentInfo.Name})"));
            AddSlider(panel, "펜촉 각도(°)", BrushCatalog.MinNibAngle, BrushCatalog.MaxNibAngle, t.Current.NibAngleDeg, t.SetNibAngle, "0");
        }
        if (mode == RenderMode.Spray)
        {
            panel.AddView(Label($"스프레이 ({t.CurrentInfo.Name}, 배수)"));
            AddSlider(panel, "밀도", SprayOptions.MinDensity, SprayOptions.MaxDensity, t.Current.Spray.Density, x => t.SetSpray(t.Current.Spray with { Density = x }), "0.00");
            AddSlider(panel, "입자 크기", SprayOptions.MinParticle, SprayOptions.MaxParticle, t.Current.Spray.ParticleSize, x => t.SetSpray(t.Current.Spray with { ParticleSize = x }), "0.00");
            AddSlider(panel, "흩어짐", SprayOptions.MinScatter, SprayOptions.MaxScatter, t.Current.Spray.Scatter, x => t.SetSpray(t.Current.Spray with { Scatter = x }), "0.00");
            AddSlider(panel, "불투명도", SprayOptions.MinOpacity, SprayOptions.MaxOpacity, t.Current.Spray.Opacity, x => t.SetSpray(t.Current.Spray with { Opacity = x }), "0.00");
        }
        if (t.CurrentInfo.SupportsWater)
        {
            panel.AddView(Label($"번짐 ({t.CurrentInfo.Name})"));
            AddWaterSlider(panel);
        }
        if (t.CurrentInfo.SupportsLinePattern)
        {
            panel.AddView(Label("선 타입 무늬 (현재 브러시, 굵기 배수)"));
            AddSlider(panel, "대시 길이", 1f, 12f, t.Current.Line.DashLength, x => t.SetLineStyle(t.Current.Line with { DashLength = x }));
            AddSlider(panel, "간격", 1f, 10f, t.Current.Line.Gap, x => t.SetLineStyle(t.Current.Line with { Gap = x }));
            AddSlider(panel, "점 크기", 0.5f, 3f, t.Current.Line.DotSize, x => t.SetLineStyle(t.Current.Line with { DotSize = x }));
        }
        ShowPopup(Scroll(panel, Dp(560)), anchor, Dp(340));
    }

    /// <summary>물의 양 (수채화·붓펜): 많을수록 넓게 번지고 옅어진다. 0%면 번지지 않는다.</summary>
    private void AddWaterSlider(LinearLayout panel)
    {
        var t = _session.Tools;
        const int steps = 100;
        var label = new TextView(this) { Text = WaterText(t.Current.Water), TextSize = 14f };
        var bar = new SeekBar(this) { Max = steps, Progress = (int)MathF.Round(t.Current.Water * steps) };
        bar.ProgressChanged += (_, e) =>
        {
            if (!e.FromUser) return;
            var x = (float)e.Progress / steps;
            label.Text = WaterText(x);
            t.SetWater(x);
        };
        panel.AddView(label);
        panel.AddView(bar);

        static string WaterText(float w) => $"물의 양: {w:0%}" + (w < 0.01f ? " (번짐 없음)" : w < 0.4f ? " (조금 번짐)" : w < 0.75f ? " (번짐)" : " (많이 번짐)");
    }

    private LinearLayout NewPanel()
    {
        var panel = new LinearLayout(this) { Orientation = Orientation.Vertical };
        panel.SetPadding(Dp(14), Dp(12), Dp(14), Dp(12));
        return panel;
    }

    private TextView Label(string text)
    {
        var tv = new TextView(this) { Text = text, TextSize = 13f };
        tv.SetTextColor(Color.ParseColor("#776F64"));
        tv.SetPadding(0, Dp(8), 0, Dp(4));
        return tv;
    }

    private void AddSlider(LinearLayout panel, string name, float min, float max, float value, Action<float> onChange, string fmt = "0.0")
    {
        const int steps = 1000;
        var label = new TextView(this) { Text = $"{name}: {value.ToString(fmt)}", TextSize = 14f };
        var bar = new SeekBar(this) { Max = steps, Progress = (int)MathF.Round((value - min) / (max - min) * steps) };
        bar.ProgressChanged += (_, e) =>
        {
            if (!e.FromUser) return;
            var x = min + (max - min) * e.Progress / steps;
            label.Text = $"{name}: {x.ToString(fmt)}";
            onChange(x);
        };
        panel.AddView(label);
        panel.AddView(bar);
    }

    private PopupWindow ShowPopup(View content, View anchor, int width)
    {
        var popup = new PopupWindow(content, width, ViewGroup.LayoutParams.WrapContent, true)
        {
            Elevation = Dp(8),
        };
        popup.SetBackgroundDrawable(Rounded(Color.White, Dp(8)));
        popup.ShowAsDropDown(anchor);
        return popup;
    }

    // ================= 페이지 =================

    private View BuildPageBar()
    {
        var bar = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        bar.SetGravity(GravityFlags.CenterVertical);
        bar.SetPadding(Dp(8), 0, Dp(8), 0);
        bar.SetBackgroundColor(BarColor);

        AddButton(bar, "노트 ▾", ShowNotebookMenu);
        AddButton(bar, "책장", _ => ShowShelf());
        bar.AddView(new View(this), new LinearLayout.LayoutParams(0, 1, 1f));

        _prevButton = AddButton(bar, "‹", _ => _nb.Prev());
        _pageLabel = new TextView(this) { TextSize = 16f, Gravity = GravityFlags.Center };
        _pageLabel.SetTextColor(Color.ParseColor("#2B2B2B"));
        _pageLabel.Click += (_, _) => ShowPageList();
        bar.AddView(_pageLabel, new LinearLayout.LayoutParams(Dp(110), ViewGroup.LayoutParams.WrapContent));
        AddButton(bar, "›", _ => NextPage());
        AddButton(bar, "＋", _ => _nb.AddPageAfterCurrent());
        AddButton(bar, "목록", _ => ShowPageList());

        bar.AddView(new View(this), new LinearLayout.LayoutParams(0, 1, 1f));
        AddButton(bar, "표지", _ => ShowCoverDialog());
        AddButton(bar, "속지", _ => ShowUnderlayDialog());
        _dateButton = AddButton(bar, "", _ => PickDate());
        _deleteButton = AddButton(bar, "페이지 삭제", _ => ConfirmDeletePage());
        return bar;
    }

    private View BuildUndoDeleteBar()
    {
        var bar = new LinearLayout(this) { Orientation = Orientation.Horizontal, Visibility = ViewStates.Gone };
        bar.SetGravity(GravityFlags.Center);
        bar.SetPadding(Dp(12), Dp(6), Dp(12), Dp(6));
        bar.SetBackgroundColor(Color.ParseColor("#3A3A3A"));
        var msg = new TextView(this) { Text = "페이지를 삭제했습니다.", TextSize = 15f };
        msg.SetTextColor(Color.White);
        bar.AddView(msg);
        var undo = AddButton(bar, "되돌리기", _ =>
        {
            _nb.UndoDelete();
            _undoDeleteBar.Visibility = ViewStates.Gone;
        });
        ((LinearLayout.LayoutParams)undo.LayoutParameters!).LeftMargin = Dp(16);
        _undoDeleteBar = bar;
        return bar;
    }

    private void RefreshPageBar()
    {
        var (first, last) = _nb.VisiblePages;
        _pageLabel.Text = first == last ? $"{first + 1} / {_nb.PageCount}" : $"{first + 1}–{last + 1} / {_nb.PageCount}";
        _prevButton.Enabled = !_nb.IsFirstPage;
        _prevButton.Alpha = _nb.IsFirstPage ? 0.4f : 1f;
        _deleteButton.Enabled = _nb.CanDeletePage;
        _deleteButton.Alpha = _nb.CanDeletePage ? 1f : 0.4f;
        _dateButton.Text = _nb.CurrentPage.Date.ToString("yyyy-MM-dd");
        if (!_nb.CanUndoDelete) _undoDeleteBar.Visibility = ViewStates.Gone;
    }

    /// <summary>마지막 페이지에서 한 번 더 넘기면 페이지 추가를 제안한다 (기획서 3.5).</summary>
    private void NextPage()
    {
        if (!_nb.IsLastPage)
        {
            _nb.Next();
            return;
        }
        new AlertDialog.Builder(this)
            .SetMessage("마지막 페이지입니다. 새 페이지를 추가할까요?")!
            .SetPositiveButton("추가", (_, _) => _nb.AddPageAfterCurrent())!
            .SetNegativeButton("취소", (_, _) => { })!
            .Show();
    }

    private void ConfirmDeletePage()
    {
        if (!_nb.CanDeletePage) return;
        new AlertDialog.Builder(this)
            .SetTitle("페이지 삭제")!
            .SetMessage($"{_nb.CurrentIndex + 1}쪽을 삭제할까요? 삭제한 직후에는 되돌릴 수 있습니다.")!
            .SetPositiveButton("삭제", (_, _) =>
            {
                if (_nb.DeleteCurrentPage()) ShowUndoDeleteBar();
            })!
            .SetNegativeButton("취소", (_, _) => { })!
            .Show();
    }

    private void PickDate()
    {
        var d = _nb.CurrentPage.Date;
        new DatePickerDialog(this, (_, e) => _nb.SetPageDate(DateOnly.FromDateTime(e.Date)), d.Year, d.Month - 1, d.Day).Show();
    }

    // ================= 노트 파일 =================

    /// <summary>갤러리·파일에서 PNG·JPG·WEBP를 고른다.</summary>
    private void PickImage()
    {
        var intent = new Intent(Intent.ActionOpenDocument).AddCategory(Intent.CategoryOpenable).SetType("image/*")
            .PutExtra(Intent.ExtraMimeTypes, new[] { "image/png", "image/jpeg", "image/webp" });
        StartActivityForResult(intent, RequestImage);
    }

    private void ShowNotebookMenu(View anchor)
    {
        var menu = new PopupMenu(this, anchor);
        var items = menu.Menu!;
        items.Add(0, 1, 1, "책장");
        items.Add(0, 2, 2, "새 노트");
        items.Add(0, 5, 3, "표지 꾸미기");
        items.Add(0, 6, 4, "속지");
        items.Add(0, 7, 5, "페이지 목록");
        items.Add(0, 3, 6, "가져오기 (.mnt)");
        items.Add(0, 4, 7, "내보내기 (.mnt)");
        items.Add(0, 8, 8, "PDF로 내보내기 (모든 페이지)");
        items.Add(0, 9, 9, "PNG로 내보내기 (이 페이지)");
        items.Add(0, 10, 10, "백업 만들기 (모든 노트)");
        items.Add(0, 11, 11, "백업에서 가져오기");
        items.Add(0, 14, 12, "이 노트 이름 변경");
        items.Add(0, 15, 12, "이 노트 복제");
        items.Add(0, 12, 12, "이 노트 삭제");
        items.Add(0, 13, 13, "MyNote 정보");
        menu.MenuItemClick += (_, e) =>
        {
            switch (e.Item!.ItemId)
            {
                case 1: ShowShelf(); break;
                case 2: AskNewNotebook(); break;
                case 5: ShowCoverDialog(); break;
                case 6: ShowUnderlayDialog(); break;
                case 7: ShowPageList(); break;
                case 8: ExportPdf(); break;
                case 9: ExportPng(); break;
                case 10: CreateBackup(); break;
                case 11: RestoreBackup(); break;
                case 12: ConfirmDeleteCurrentNotebook(); break;
                case 14: AskRenameNotebook(); break;
                case 15: AskDuplicateNotebook(); break;
                case 13: StartActivity(new Intent(this, typeof(AboutActivity))); break;
                case 3:
                    StartActivityForResult(new Intent(Intent.ActionOpenDocument).AddCategory(Intent.CategoryOpenable).SetType("*/*"), RequestImport);
                    break;
                case 4:
                    var export = new Intent(Intent.ActionCreateDocument).AddCategory(Intent.CategoryOpenable).SetType("application/octet-stream")
                        .PutExtra(Intent.ExtraTitle, _nb.Notebook.Title + NotePackage.Extension);
                    StartActivityForResult(export, RequestExport);
                    break;
            }
        };
        menu.Show();
    }

    private void AskNewNotebook()
    {
        var input = new EditText(this) { Hint = "노트 이름" };
        input.SetSingleLine(true);
        var box = new FrameLayout(this);
        box.SetPadding(Dp(20), Dp(8), Dp(20), 0);
        box.AddView(input);
        new AlertDialog.Builder(this)
            .SetTitle("새 노트")!
            .SetView(box)!
            .SetPositiveButton("만들기", (_, _) =>
            {
                var title = string.IsNullOrWhiteSpace(input.Text) ? "새 노트" : input.Text!.Trim();
                SwitchNotebook(() => _library.CreateNew(title));
            })!
            .SetNegativeButton("취소", (_, _) => { })!
            .Show();
    }

    private void AskRenameNotebook() => AskTitle("이름 변경", _nb.Notebook.Title, "바꾸기", title => _nb.Rename(title));

    /// <summary>노트 복제 (기획서 3.5): 지금 노트를 묶은 뒤 새 제목으로 복사하고, 복사본을 열지 묻는다.</summary>
    private void AskDuplicateNotebook()
    {
        if (_session.IsBusy) return;
        AskTitle("노트 복제", NotebookLibrary.CopyTitle(_nb.Notebook.Title), "복제", title =>
        {
            if (!PackNow()) return;
            try
            {
                var copy = _library.Duplicate(_ws.SourcePath, title);
                new AlertDialog.Builder(this)
                    .SetMessage($"'{title}' 노트를 만들었습니다. 지금 열까요?")!
                    .SetPositiveButton("열기", (_, _) => SwitchNotebook(() => _library.Open(copy)))!
                    .SetNegativeButton("나중에", (_, _) => { })!
                    .Show();
            }
            catch (Exception ex)
            {
                ShowError("노트를 복제하지 못했습니다.", ex);
            }
        });
    }

    private void AskTitle(string dialogTitle, string initial, string ok, Action<string> done)
    {
        var input = new EditText(this) { Text = initial };
        input.SetSingleLine(true);
        input.SetSelectAllOnFocus(true);
        var box = new FrameLayout(this);
        box.SetPadding(Dp(20), Dp(8), Dp(20), 0);
        box.AddView(input);
        new AlertDialog.Builder(this)
            .SetTitle(dialogTitle)!
            .SetView(box)!
            .SetPositiveButton(ok, (_, _) =>
            {
                var title = input.Text?.Trim();
                if (!string.IsNullOrEmpty(title)) done(title);
            })!
            .SetNegativeButton("취소", (_, _) => { })!
            .Show();
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (resultCode == Result.Ok && HandleCoverImageResult(requestCode, data)) return;
        if (resultCode != Result.Ok || data?.Data is not { } uri) return;
        if (HandleFinishResult(requestCode, uri)) return;
        try
        {
            if (requestCode == RequestImport)
            {
                using var input = ContentResolver!.OpenInputStream(uri) ?? throw new IOException("파일을 열 수 없습니다.");
                var path = _library.Import(input);
                SwitchNotebook(() => _library.Open(path));
            }
            else if (requestCode == RequestImage)
            {
                using var input = ContentResolver!.OpenInputStream(uri) ?? throw new IOException("파일을 열 수 없습니다.");
                using var ms = new MemoryStream();
                input.CopyTo(ms);
                if (!_session.IsBusy) _session.InsertImage(ms.ToArray());
                return;
            }
            else if (requestCode == RequestExport)
            {
                if (!PackNow()) return;
                using var output = ContentResolver!.OpenOutputStream(uri, "wt") ?? throw new IOException("파일을 쓸 수 없습니다.");
                using var file = File.OpenRead(_ws.SourcePath);
                file.CopyTo(output);
                Toast.MakeText(this, "내보냈습니다.", ToastLength.Short)!.Show();
            }
        }
        catch (Exception ex)
        {
            ShowError(requestCode switch
            {
                RequestImport => "가져올 수 없는 파일입니다.",
                RequestImage => "이미지를 넣을 수 없습니다.",
                _ => "내보내지 못했습니다.",
            }, ex);
        }
    }

    private void SwitchNotebook(Func<OpenResult> open)
    {
        if (_session.IsBusy) return;
        _handler.RemoveCallbacks(_saveRunnable);
        PackNow();
        try
        {
            var r = open();
            _ws = r.Workspace;
            _nb.Open(r.Notebook);
            if (r.Recovered) Toast.MakeText(this, "지난번에 저장하지 못한 내용을 복구했습니다.", ToastLength.Long)!.Show();
        }
        catch (Exception ex)
        {
            ShowError("노트를 열 수 없습니다.", ex);
        }
    }

    /// <summary>바뀐 페이지를 작업 폴더에 저장 (획을 끝내고 잠시 뒤).</summary>
    private void ScheduleSave()
    {
        _handler.RemoveCallbacks(_saveRunnable);
        _handler.PostDelayed(_saveRunnable, 1500);
    }

    private void SaveWork()
    {
        try { _ws.Flush(_nb.Notebook); }
        catch (Exception ex) { ShowError("자동 저장에 실패했습니다.", ex); }
        SaveTools();
    }

    private string ToolsPath => Path.Combine(_library.WorkRoot, ToolSettingsStore.FileName);

    /// <summary>도구 설정 저장 (실패해도 노트에는 영향이 없으므로 알리지 않는다).</summary>
    private void SaveTools()
    {
        try { ToolSettingsStore.Save(_session.Tools, ToolsPath); }
        catch (Exception) { /* 다음 저장 때 다시 */ }
    }

    private bool PackNow()
    {
        try
        {
            _ws.Pack(_nb.Notebook);
            return true;
        }
        catch (Exception ex)
        {
            ShowError("노트 파일을 저장하지 못했습니다. 작업 내용은 다음 실행 때 복구됩니다.", ex);
            return false;
        }
    }

    private void ShowError(string message, Exception ex) =>
        new AlertDialog.Builder(this).SetTitle("MyNote")!.SetMessage($"{message}\n\n{ex.Message}")!.SetPositiveButton("확인", (_, _) => { })!.Show();

    // ================= 도우미 =================

    private int Dp(float dp) => (int)(dp * Resources!.DisplayMetrics!.Density + 0.5f);

    private static Color ToAndroid(uint argb) => new((int)argb);

    private static GradientDrawable Rounded(Color color, int radius)
    {
        var d = new GradientDrawable();
        d.SetColor(color);
        d.SetCornerRadius(radius);
        return d;
    }

    private GradientDrawable Oval(Color fill, Color stroke)
    {
        var d = new GradientDrawable();
        d.SetShape(ShapeType.Oval);
        d.SetColor(fill);
        d.SetStroke(Dp(2.5f), stroke);
        return d;
    }
}
