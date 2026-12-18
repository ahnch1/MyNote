using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using MyNote.Core.Model;
using MyNote.Core.Rendering;
using MyNote.Core.Storage;
using Color = Android.Graphics.Color;

namespace MyNote.Android;

/// <summary>4단계 꾸미기 화면: 책장, 표지 꾸미기, 속지 (WPF의 DecorWindows와 같은 구성).</summary>
public partial class MainActivity
{
    private const int RequestCoverImage = 4;
    private Action<byte[]>? _coverImagePicked;

    private static readonly Color Muted = Color.ParseColor("#776F64");

    // ================= 책장 =================

    /// <summary>책장 (기획서 4장 화면 1): 노트북 커버를 격자로 나열. 누르면 열고, 카드의 삭제로 휴지통에 옮긴다.</summary>
    private void ShowShelf()
    {
        PackNow(); // 쪽수·커버가 최신이 되도록
        var entries = _library.List();
        AlertDialog? dialog = null;

        var grid = new GridLayout(this) { ColumnCount = Math.Max(2, (int)(Resources!.DisplayMetrics!.WidthPixels / Resources.DisplayMetrics.Density / 190f) - 1) };
        grid.SetPadding(Dp(12), Dp(8), Dp(12), Dp(8));
        foreach (var e in entries)
        {
            var entry = e;
            var current = string.Equals(System.IO.Path.GetFullPath(e.Path), _ws.SourcePath, StringComparison.OrdinalIgnoreCase);
            var card = new LinearLayout(this) { Orientation = Orientation.Vertical };
            card.SetPadding(Dp(8), Dp(8), Dp(8), Dp(8));
            if (current) card.Background = Stroked(Color.Transparent, SelectedStroke);
            card.AddView(Picture(CoverRenderer.RenderPng(e.Cover, e.Title, e.CoverYear, Dp(150))), new LinearLayout.LayoutParams(Dp(150), ViewGroup.LayoutParams.WrapContent));
            var title = new TextView(this) { Text = e.Title, TextSize = 15f, Ellipsize = global::Android.Text.TextUtils.TruncateAt.End };
            title.SetSingleLine(true);
            title.SetTextColor(Color.ParseColor("#2B2B2B"));
            card.AddView(title, new LinearLayout.LayoutParams(Dp(150), ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(6) });
            var info = new TextView(this) { Text = $"{e.PageCount}쪽 · {e.Modified:yyyy-MM-dd}", TextSize = 12f };
            info.SetTextColor(Muted);
            card.AddView(info);
            card.Click += (_, _) =>
            {
                dialog?.Dismiss();
                if (!current) SwitchNotebook(() => _library.Open(entry.Path));
            };
            var delete = new TextView(this) { Text = "삭제", TextSize = 13f, Gravity = GravityFlags.Center };
            delete.SetTextColor(Muted);
            delete.SetPadding(Dp(10), Dp(4), Dp(10), Dp(4));
            delete.Background = Rounded(ButtonColor, Dp(6));
            delete.Click += (_, _) => ConfirmDeleteNotebook(entry, () => { dialog?.Dismiss(); ShowShelf(); });
            card.AddView(delete, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
                { Gravity = GravityFlags.End, TopMargin = Dp(4) });
            grid.AddView(card);
        }

        var scroll = new ScrollView(this);
        scroll.AddView(grid);
        var builder = new AlertDialog.Builder(this)
            .SetTitle($"책장 · 노트 {entries.Count}권")!
            .SetView(scroll)!
            .SetPositiveButton("＋ 새 노트", (_, _) => AskNewNotebook())!
            .SetNegativeButton("닫기", (_, _) => { })!;
        if (_deletedNote is { } d)
            builder.SetNeutralButton($"'{d.Title}' 삭제 되돌리기", (_, _) => { if (UndoDeleteNotebook()) ShowShelf(); });
        dialog = builder.Show();
    }

    // ================= 속지 =================

    /// <summary>속지 고르기 (기획서 6.2): 종류, 종류별 조절값, 종이색, 적용 범위.</summary>
    private void ShowUnderlayDialog()
    {
        if (_session.IsBusy) return;
        var date = _nb.CurrentPage.Date;
        var u = _nb.CurrentPage.Underlay;
        bool allPages = false, asDefault = false;

        var preview = new ImageView(this);
        var options = NewPanel();
        var root = SplitLayout(preview, options);

        void Set(Underlay next)
        {
            u = next.Clamped();
            Rebuild();
        }

        void Rebuild() => KeepScroll(options, RebuildCore);

        void RebuildCore()
        {
            preview.SetImageBitmap(Bitmap(UnderlayRenderer.RenderPng(u, date, Dp(300))));
            options.RemoveAllViews();

            options.AddView(Label("종류"));
            var types = new GridLayout(this) { ColumnCount = 6 };
            foreach (var (type, name) in Underlay.Types)
            {
                var t = type;
                var sample = u.Type == t ? u : u.WithType(t);
                types.AddView(Tile(UnderlayRenderer.RenderPng(sample, date, Dp(56)), name, u.Type == t, Dp(56), () => Set(sample)));
            }
            options.AddView(types);

            if (Underlay.GapRange(u.Type) is { } gap)
                AddStepSlider(options, gap.Name, gap.Min, gap.Max, u.LineGapMm, v => $"{v:0.0} mm", v => Set(u with { LineGapMm = v }));
            if (u.Type == UnderlayType.PictureDiary)
            {
                AddStepSlider(options, "그림 영역", Underlay.MinPictureRatio, Underlay.MaxPictureRatio, u.PictureRatio, v => $"{v:P0}", v => Set(u with { PictureRatio = v }));
                AddStepSlider(options, "글 칸 크기", Underlay.MinCellMm, Underlay.MaxCellMm, u.CellMm, v => $"{v:0.0} mm", v => Set(u with { CellMm = v }));
            }
            if (Underlay.HasLineColor(u.Type))
            {
                options.AddView(Label("선 색"));
                var colors = u.Type == UnderlayType.Manuscript ? Underlay.ManuscriptColors : Underlay.LineColors;
                options.AddView(SwatchRow(colors.Select(x => x.Color), u.LineColor, c => Set(u with { LineColor = c })));
            }
            options.AddView(Label("재질"));
            var textures = new GridLayout(this) { ColumnCount = 6 };
            foreach (var (texture, name, color) in PaperTextures.All)
            {
                var t = texture;
                var png = PaperRenderer.RenderSwatchPng(t, u.Texture == t ? u.PaperColor : color, 24f, Dp(56));
                textures.AddView(Tile(png, name, u.Texture == t, Dp(56), () => Set(u.Texture == t ? u : u.WithTexture(t))));
            }
            options.AddView(textures);

            options.AddView(Label("종이색"));
            options.AddView(SwatchRow(Underlay.PaperColors.Select(x => x.Color), u.PaperColor, c => Set(u with { PaperColor = c })));

            options.AddView(Label("적용"));
            var scope = new RadioGroup(this) { Orientation = Orientation.Horizontal };
            var page = new RadioButton(this) { Text = "이 페이지", Id = View.GenerateViewId(), Checked = !allPages };
            var all = new RadioButton(this) { Text = "모든 페이지", Id = View.GenerateViewId(), Checked = allPages };
            scope.AddView(page);
            scope.AddView(all);
            scope.CheckedChange += (_, e) => allPages = e.CheckedId == all.Id;
            options.AddView(scope);
            var def = new CheckBox(this) { Text = "새로 추가하는 페이지에도 사용", Checked = asDefault };
            def.CheckedChange += (_, e) => asDefault = e.IsChecked;
            options.AddView(def);
            var note = new TextView(this) { Text = "속지를 바꿔도 필기와 이미지는 그대로 남습니다. 실행 취소할 수 있습니다.", TextSize = 12f };
            note.SetTextColor(Muted);
            options.AddView(note);
        }

        Rebuild();
        new AlertDialog.Builder(this)
            .SetTitle("속지")!
            .SetView(root)!
            .SetPositiveButton("적용", (_, _) => _nb.ApplyUnderlay(u, allPages, asDefault))!
            .SetNegativeButton("취소", (_, _) => { })!
            .Show();
    }

    // ================= 표지 =================

    /// <summary>표지 꾸미기 (기획서 6.1): 제목, 스타일·색, 사진, 라벨 위치·색, 연도.</summary>
    private void ShowCoverDialog()
    {
        var nb = _nb.Notebook;
        var c = nb.Cover;
        var createdYear = nb.CreatedAt.Year;
        int Year() => c.Year ?? createdYear;

        var preview = new ImageView(this);
        var options = NewPanel();
        var root = SplitLayout(preview, options);
        var title = new EditText(this) { Text = nb.Title, TextSize = 17f };
        title.SetSingleLine(true);
        title.TextChanged += (_, _) => RefreshPreview();

        void RefreshPreview() => preview.SetImageBitmap(Bitmap(CoverRenderer.RenderPng(c, title.Text ?? "", Year(), Dp(260))));

        void Set(Cover next)
        {
            c = next;
            Rebuild();
        }

        void Rebuild() => KeepScroll(options, RebuildCore);

        void RebuildCore()
        {
            RefreshPreview();
            options.RemoveAllViews();
            options.AddView(Label("제목"));
            (title.Parent as ViewGroup)?.RemoveView(title);
            options.AddView(title);

            options.AddView(Label("스타일"));
            var styles = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            foreach (var (style, name) in Cover.Styles)
            {
                var s = style;
                if (s == CoverStyle.Image && c.Image is null)
                {
                    styles.AddView(TextTile("사진\n고르기…", () => PickCoverImage(img => Set(c with { Style = CoverStyle.Image, Image = img, LabelColor = 0xFFFFFFFF }))));
                    continue;
                }
                styles.AddView(Tile(CoverRenderer.RenderPng(c with { Style = s }, title.Text ?? "", Year(), Dp(48)), name, c.Style == s, Dp(48), () => Set(c with { Style = s })));
            }
            var styleScroll = new HorizontalScrollView(this);
            styleScroll.AddView(styles);
            options.AddView(styleScroll);

            if (c.Style == CoverStyle.Image)
            {
                var change = new Button(this) { Text = "다른 사진 고르기…" };
                change.Click += (_, _) => PickCoverImage(img => Set(c with { Image = img }));
                options.AddView(change, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent));
            }
            else
            {
                options.AddView(Label("바탕색"));
                options.AddView(SwatchRow(Cover.Colors, c.Color, x => Set(c with { Color = x })));
                if (c.Style is CoverStyle.Stripe or CoverStyle.Dot or CoverStyle.Check)
                {
                    options.AddView(Label("무늬색"));
                    options.AddView(SwatchRow(Cover.Colors, c.PatternColor, x => Set(c with { PatternColor = x })));
                }
            }

            options.AddView(Label("라벨 위치"));
            var pos = new RadioGroup(this) { Orientation = Orientation.Horizontal };
            foreach (var (p, name) in new[] { (LabelPosition.Top, "위"), (LabelPosition.Center, "가운데"), (LabelPosition.Bottom, "아래") })
            {
                var lp = p;
                var rb = new RadioButton(this) { Text = name, Id = View.GenerateViewId(), Checked = c.Label == lp };
                rb.Click += (_, _) => Set(c with { Label = lp });
                pos.AddView(rb);
            }
            options.AddView(pos);

            options.AddView(Label("글자색"));
            options.AddView(SwatchRow(Cover.LabelColors, c.LabelColor, x => Set(c with { LabelColor = x })));

            options.AddView(Label("연도"));
            var yearRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            yearRow.SetGravity(GravityFlags.CenterVertical);
            var show = new CheckBox(this) { Text = "표시", Checked = c.ShowYear };
            show.Click += (_, _) => Set(c with { ShowYear = show.Checked });
            yearRow.AddView(show);
            var year = new EditText(this) { Text = Year().ToString(), InputType = global::Android.Text.InputTypes.ClassNumber, Enabled = c.ShowYear };
            year.FocusChange += (_, e) =>
            {
                if (!e.HasFocus && int.TryParse(year.Text, out var y) && y is > 0 and < 10000 && y != Year())
                    Set(c with { Year = y == createdYear ? null : y });
            };
            yearRow.AddView(year, new LinearLayout.LayoutParams(Dp(90), ViewGroup.LayoutParams.WrapContent) { LeftMargin = Dp(12) });
            options.AddView(yearRow);
        }

        Rebuild();
        new AlertDialog.Builder(this)
            .SetTitle("표지 꾸미기")!
            .SetView(root)!
            .SetPositiveButton("적용", (_, _) =>
            {
                _nb.SetCover(c);
                _nb.Rename(title.Text ?? "");
            })!
            .SetNegativeButton("취소", (_, _) => { })!
            .Show();
    }

    private void PickCoverImage(Action<ImageAsset> onPicked)
    {
        _coverImagePicked = data =>
        {
            try { onPicked(CoverRenderer.ImportImage(data)); }
            catch (Exception ex) { ShowError("이미지를 쓸 수 없습니다.", ex); }
        };
        var intent = new Intent(Intent.ActionOpenDocument).AddCategory(Intent.CategoryOpenable).SetType("image/*")
            .PutExtra(Intent.ExtraMimeTypes, new[] { "image/png", "image/jpeg", "image/webp" });
        StartActivityForResult(intent, RequestCoverImage);
    }

    /// <summary>OnActivityResult에서 부른다. 커버 사진 고르기 결과면 true.</summary>
    private bool HandleCoverImageResult(int requestCode, Intent? data)
    {
        if (requestCode != RequestCoverImage) return false;
        var callback = _coverImagePicked;
        _coverImagePicked = null;
        if (data?.Data is not { } uri || callback is null) return true;
        try
        {
            using var input = ContentResolver!.OpenInputStream(uri) ?? throw new IOException("파일을 열 수 없습니다.");
            using var ms = new MemoryStream();
            input.CopyTo(ms);
            callback(ms.ToArray());
        }
        catch (Exception ex)
        {
            ShowError("이미지를 읽을 수 없습니다.", ex);
        }
        return true;
    }

    // ================= 도우미 =================

    /// <summary>
    /// 고르기 항목을 다시 만들 때 스크롤 위치를 지킨다. 그대로 두면 포커스가 옮겨 가며 목록이 튀어
    /// 다음 탭이 엉뚱한 항목에 닿는다.
    /// </summary>
    private static void KeepScroll(LinearLayout options, Action rebuild)
    {
        var scroll = options.Parent as ScrollView;
        var y = scroll?.ScrollY ?? 0;
        options.FindFocus()?.ClearFocus();
        rebuild();
        scroll?.Post(() => scroll.ScrollTo(0, y));
    }

    /// <summary>왼쪽 미리보기, 오른쪽 스크롤되는 고르기 항목.</summary>
    private View SplitLayout(ImageView preview, LinearLayout options)
    {
        var root = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        root.SetPadding(Dp(16), Dp(8), Dp(8), 0);
        preview.SetAdjustViewBounds(true);
        root.AddView(preview, new LinearLayout.LayoutParams(Dp(260), ViewGroup.LayoutParams.WrapContent) { RightMargin = Dp(12) });
        var scroll = new ScrollView(this);
        options.FocusableInTouchMode = true; // 다시 만들 때 포커스가 입력 칸으로 튀지 않게
        options.DescendantFocusability = DescendantFocusability.BeforeDescendants;
        scroll.AddView(options);
        root.AddView(scroll, new LinearLayout.LayoutParams(0, Dp(460), 1f));
        return root;
    }

    /// <summary>그림과 이름이 있는 고르기 칸.</summary>
    private View Tile(byte[] png, string name, bool selected, int imageWidth, Action onClick)
    {
        var tile = new LinearLayout(this) { Orientation = Orientation.Vertical };
        tile.SetGravity(GravityFlags.CenterHorizontal);
        tile.SetPadding(Dp(4), Dp(4), Dp(4), Dp(4));
        tile.Background = selected ? Stroked(SelectedColor, SelectedStroke) : Rounded(Color.Transparent, Dp(6));
        var img = Picture(png);
        tile.AddView(img, new LinearLayout.LayoutParams(imageWidth, ViewGroup.LayoutParams.WrapContent));
        var tv = new TextView(this) { Text = name, TextSize = 11f, Gravity = GravityFlags.Center };
        tv.SetTextColor(Color.ParseColor("#2B2B2B"));
        tile.AddView(tv);
        tile.Click += (_, _) => onClick();
        var lp = new GridLayout.LayoutParams { Width = imageWidth + Dp(28) };
        lp.SetMargins(Dp(2), Dp(2), Dp(2), Dp(2));
        tile.LayoutParameters = lp;
        return tile;
    }

    private View TextTile(string text, Action onClick)
    {
        var tv = new TextView(this) { Text = text, TextSize = 12f, Gravity = GravityFlags.Center };
        tv.SetPadding(Dp(8), Dp(8), Dp(8), Dp(8));
        tv.Background = Rounded(ButtonColor, Dp(6));
        tv.Click += (_, _) => onClick();
        tv.LayoutParameters = new LinearLayout.LayoutParams(Dp(72), Dp(96)) { LeftMargin = Dp(2), RightMargin = Dp(2) };
        return tv;
    }

    /// <summary>둥근 색 견본 줄 (현재 색은 굵은 테두리).</summary>
    private View SwatchRow(IEnumerable<uint> colors, uint selected, Action<uint> onPick)
    {
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        foreach (var color in colors)
        {
            var c = color;
            var v = new View(this) { Background = Oval(ToAndroid(c), c == selected ? SelectedStroke : Color.ParseColor("#CCC6BC")) };
            v.Click += (_, _) => onPick(c);
            row.AddView(v, new LinearLayout.LayoutParams(Dp(32), Dp(32)) { RightMargin = Dp(6) });
        }
        var scroll = new HorizontalScrollView(this) { HorizontalScrollBarEnabled = false };
        scroll.AddView(row);
        return scroll;
    }

    /// <summary>손을 뗄 때 값을 정하는 슬라이더 (끄는 도중에 화면을 다시 만들면 슬라이더를 놓친다).</summary>
    private void AddStepSlider(LinearLayout panel, string name, float min, float max, float value, Func<float, string> format, Action<float> onDone)
    {
        const int steps = 100;
        var label = Label($"{name}: {format(value)}");
        var bar = new SeekBar(this) { Max = steps, Progress = (int)MathF.Round((value - min) / (max - min) * steps) };
        float Value() => min + (max - min) * bar.Progress / steps;
        bar.ProgressChanged += (_, e) => { if (e.FromUser) label.Text = $"{name}: {format(Value())}"; };
        bar.StopTrackingTouch += (_, _) => onDone(Value());
        panel.AddView(label);
        panel.AddView(bar);
    }

    private ImageView Picture(byte[] png)
    {
        var img = new ImageView(this);
        img.SetAdjustViewBounds(true);
        img.SetImageBitmap(Bitmap(png));
        return img;
    }

    private static Bitmap Bitmap(byte[] png) => BitmapFactory.DecodeByteArray(png, 0, png.Length)!;

    private global::Android.Graphics.Drawables.GradientDrawable Stroked(Color fill, Color stroke)
    {
        var d = Rounded(fill, Dp(6));
        d.SetStroke(Dp(2), stroke);
        return d;
    }
}
