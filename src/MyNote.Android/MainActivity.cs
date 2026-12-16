using Android.Content.PM;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;
using MyNote.Core.Brushes;
using MyNote.Core.Editing;
using MyNote.Core.Model;
using MyNote.Core.Rendering;
using Color = Android.Graphics.Color;

namespace MyNote.Android;

[Activity(Label = "@string/app_name", MainLauncher = true,
    ScreenOrientation = ScreenOrientation.Portrait,
    HardwareAccelerated = true)]
public class MainActivity : Activity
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

    private readonly EditorSession _session = new();
    private readonly Dictionary<BrushCategory, View> _categoryButtons = new();
    private View _eraserButton = null!;
    private TextView _lineButton = null!, _widthButton = null!, _undoButton = null!, _redoButton = null!;
    private View _colorSwatch = null!;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        root.SetBackgroundColor(BarColor);
        root.AddView(BuildToolbar(), new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Dp(56)));
        root.AddView(new PageCanvasView(this, _session), new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f));
        SetContentView(root);

        _session.StateChanged += () => RunOnUiThread(RefreshUi);
        RefreshUi();
    }

    protected override void OnDestroy()
    {
        _session.Dispose();
        base.OnDestroy();
    }

    // ================= 도구 막대 =================

    private View BuildToolbar()
    {
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        row.SetPadding(Dp(8), 0, Dp(8), 0);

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

        _lineButton = AddButton(row, "실선", ShowLineTypeMenu);
        _widthButton = AddButton(row, "0.7mm", ShowWidthPopup);

        _colorSwatch = new View(this);
        var swatchLp = new LinearLayout.LayoutParams(Dp(36), Dp(36)) { LeftMargin = Dp(4), RightMargin = Dp(4) };
        _colorSwatch.Click += (_, _) => ShowColorPopup(_colorSwatch);
        row.AddView(_colorSwatch, swatchLp);
        AddSeparator(row);

        _undoButton = AddButton(row, "↶", _ => _session.Undo());
        _redoButton = AddButton(row, "↷", _ => _session.Redo());
        AddButton(row, "지우기", _ => _session.ClearPage());
        AddButton(row, "⋯", ShowSettingsPopup);

        var scroll = new HorizontalScrollView(this) { HorizontalScrollBarEnabled = false };
        scroll.AddView(row);
        return scroll;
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
        popup = ShowPopup(panel, anchor, Dp(320));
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

        foreach (var (cat, btn) in _categoryButtons) SetIconSelected(btn, !eraser && cat == t.ActiveCategory);
        SetIconSelected(_eraserButton, eraser);

        _lineButton.Text = LineTypes.First(x => x.Type == t.Current.Line.Type).Name;
        _lineButton.Enabled = !eraser;
        _lineButton.Alpha = eraser ? 0.4f : 1f;
        _widthButton.Text = eraser ? $"지우개 {t.EraserRadiusMm:0.0}mm" : $"{t.Current.WidthMm:0.0}mm";
        _colorSwatch.Background = Oval(ToAndroid(t.Current.Color), Color.ParseColor("#776F64"));

        _undoButton.Enabled = _session.CanUndo;
        _undoButton.Alpha = _session.CanUndo ? 1f : 0.4f;
        _redoButton.Enabled = _session.CanRedo;
        _redoButton.Alpha = _session.CanRedo ? 1f : 0.4f;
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
        panel.AddView(Label("선 타입 무늬 (현재 브러시, 굵기 배수)"));
        AddSlider(panel, "대시 길이", 1f, 12f, t.Current.Line.DashLength, x => t.SetLineStyle(t.Current.Line with { DashLength = x }));
        AddSlider(panel, "간격", 1f, 10f, t.Current.Line.Gap, x => t.SetLineStyle(t.Current.Line with { Gap = x }));
        AddSlider(panel, "점 크기", 0.5f, 3f, t.Current.Line.DotSize, x => t.SetLineStyle(t.Current.Line with { DotSize = x }));
        ShowPopup(panel, anchor, Dp(340));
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
