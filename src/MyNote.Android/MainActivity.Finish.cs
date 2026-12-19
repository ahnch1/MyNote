using Android.Content;
using Android.Views;
using Android.Widget;
using MyNote.Core.Rendering;
using MyNote.Core.Storage;
using Color = Android.Graphics.Color;

namespace MyNote.Android;

/// <summary>6단계 마감: 페이지 목록, 노트 삭제, PDF/PNG 내보내기(9단계 속지 포함 여부), 백업 (WPF의 FinishWindows와 같은 구성).</summary>
public partial class MainActivity
{
    private const int RequestPdf = 5;
    private const int RequestPng = 6;
    private const int RequestBackup = 7;
    private const int RequestRestore = 8;

    private readonly ThumbnailCache _thumbs = new();
    private DeletedNotebook? _deletedNote;

    // ================= 페이지 목록 =================

    /// <summary>페이지 목록 (기획서 3.5, 4장 화면 3): 미리보기 격자. 누르면 그 쪽으로, 아래 버튼으로 순서 바꾸기·삭제.</summary>
    private void ShowPageList()
    {
        if (_session.IsBusy) return;
        AlertDialog? dialog = null;
        var deleted = false;
        var thumbW = Dp(140);
        var grid = new GridLayout(this) { ColumnCount = Math.Max(2, (int)(Resources!.DisplayMetrics!.WidthPixels / Resources.DisplayMetrics.Density / 175f) - 1) };
        grid.SetPadding(Dp(8), Dp(8), Dp(8), Dp(8));

        void Rebuild()
        {
            _thumbs.Trim(_nb.Notebook.Pages);
            dialog?.SetTitle($"페이지 목록 · {_nb.PageCount}쪽");
            grid.RemoveAllViews();
            for (var i = 0; i < _nb.PageCount; i++)
            {
                var index = i;
                var page = _nb.Notebook.Pages[i];
                var card = new LinearLayout(this) { Orientation = Orientation.Vertical };
                card.SetPadding(Dp(6), Dp(6), Dp(6), Dp(6));
                card.SetGravity(GravityFlags.CenterHorizontal);
                if (i == _nb.CurrentIndex) card.Background = Stroked(Color.Transparent, SelectedStroke);

                var img = Picture(_thumbs.GetPng(page, thumbW));
                img.Background = Stroked(Color.White, Color.ParseColor("#DDD6CA"));
                img.SetPadding(1, 1, 1, 1);
                img.Click += (_, _) => { dialog?.Dismiss(); _nb.GoTo(index, animate: false); };
                card.AddView(img, new LinearLayout.LayoutParams(thumbW, ViewGroup.LayoutParams.WrapContent));

                var label = new TextView(this) { Text = $"{i + 1}쪽 · {page.Date:yyyy-MM-dd}", TextSize = 13f, Gravity = GravityFlags.Center };
                label.SetTextColor(Color.ParseColor("#2B2B2B"));
                card.AddView(label);

                var tools = new LinearLayout(this) { Orientation = Orientation.Horizontal };
                tools.SetGravity(GravityFlags.Center);
                SmallButton(tools, "◀", i > 0, () => _nb.MovePage(index, index - 1));
                SmallButton(tools, "▶", i < _nb.PageCount - 1, () => _nb.MovePage(index, index + 1));
                SmallButton(tools, "삭제", _nb.CanDeletePage, () =>
                {
                    new AlertDialog.Builder(this)
                        .SetTitle("페이지 삭제")!
                        .SetMessage($"{index + 1}쪽을 삭제할까요? 삭제한 직후에는 되돌릴 수 있습니다.")!
                        .SetPositiveButton("삭제", (_, _) =>
                        {
                            if (!_nb.DeletePage(index)) return;
                            deleted = true;
                            Rebuild();
                        })!
                        .SetNegativeButton("취소", (_, _) => { })!
                        .Show();
                    return false;
                });
                card.AddView(tools);
                grid.AddView(card);
            }

            void SmallButton(LinearLayout parent, string text, bool enabled, Func<bool> action)
            {
                var b = AddButton(parent, text, _ => { if (action()) Rebuild(); });
                b.TextSize = 13f;
                b.SetPadding(Dp(10), 0, Dp(10), 0);
                b.LayoutParameters!.Height = Dp(32);
                b.Enabled = enabled;
                b.Alpha = enabled ? 1f : 0.35f;
            }
        }

        var scroll = new ScrollView(this);
        scroll.AddView(grid);
        dialog = new AlertDialog.Builder(this)
            .SetTitle($"페이지 목록 · {_nb.PageCount}쪽")!
            .SetView(scroll)!
            .SetNegativeButton("닫기", (_, _) => { })!
            .Create()!;
        dialog.DismissEvent += (_, _) => { if (deleted && _nb.CanUndoDelete) ShowUndoDeleteBar(); };
        Rebuild();
        dialog.Show();
    }

    private void ShowUndoDeleteBar()
    {
        _undoDeleteBar.Visibility = ViewStates.Visible;
        _handler.RemoveCallbacks(_hideUndoRunnable);
        _handler.PostDelayed(_hideUndoRunnable, 6000);
    }

    // ================= 노트 삭제 =================

    /// <summary>
    /// 노트 삭제 (기획서 3.5 노트북 관리). 확인 후 휴지통으로 옮긴다(30일 보관, 책장에서 바로 되돌리기).
    /// 지금 연 노트면 다른 노트(없으면 새 노트)를 먼저 연다. afterDelete는 지운 뒤에 부른다.
    /// </summary>
    private void ConfirmDeleteNotebook(NotebookEntry entry, Action? afterDelete = null)
    {
        new AlertDialog.Builder(this)
            .SetTitle("노트 삭제")!
            .SetMessage($"'{entry.Title}' 노트({entry.PageCount}쪽)를 삭제할까요?\n휴지통에 30일 동안 보관되며, 책장에서 바로 되돌릴 수 있습니다.")!
            .SetPositiveButton("삭제", (_, _) =>
            {
                var full = System.IO.Path.GetFullPath(entry.Path);
                if (IsCurrent(full))
                {
                    if (_session.IsBusy) return;
                    var next = _library.List().FirstOrDefault(x => !string.Equals(System.IO.Path.GetFullPath(x.Path), full, StringComparison.OrdinalIgnoreCase));
                    SwitchNotebook(() => next is null ? _library.CreateNew("내 노트") : _library.Open(next.Path));
                    if (IsCurrent(full)) return; // 다른 노트를 열지 못함
                }
                try
                {
                    _deletedNote = _library.Delete(full);
                    Toast.MakeText(this, $"'{_deletedNote.Title}' 노트를 삭제했습니다.", ToastLength.Short)!.Show();
                    afterDelete?.Invoke();
                }
                catch (Exception ex)
                {
                    ShowError("노트를 삭제하지 못했습니다.", ex);
                }
            })!
            .SetNegativeButton("취소", (_, _) => { })!
            .Show();
    }

    private void ConfirmDeleteCurrentNotebook()
    {
        if (!PackNow()) return;
        var current = _library.List().FirstOrDefault(e => IsCurrent(System.IO.Path.GetFullPath(e.Path)));
        if (current is not null) ConfirmDeleteNotebook(current);
    }

    private bool UndoDeleteNotebook()
    {
        if (_deletedNote is not { } d) return false;
        try
        {
            _library.Restore(d);
            _deletedNote = null;
            return true;
        }
        catch (Exception ex)
        {
            ShowError("노트를 되돌리지 못했습니다.", ex);
            return false;
        }
    }

    private bool IsCurrent(string fullPath) => string.Equals(fullPath, _ws.SourcePath, StringComparison.OrdinalIgnoreCase);

    // ================= 내보내기·백업 =================

    private void StartCreateDocument(string mime, string fileName, int requestCode)
    {
        var intent = new Intent(Intent.ActionCreateDocument).AddCategory(Intent.CategoryOpenable).SetType(mime)
            .PutExtra(Intent.ExtraTitle, fileName);
        StartActivityForResult(intent, requestCode);
    }

    private void ExportPdf() => AskIncludePaper("PDF로 내보내기", "PDF는 흰 배경", () =>
        StartCreateDocument("application/pdf", PageExporter.SafeFileName(_nb.Notebook.Title) + ".pdf", RequestPdf));

    private void ExportPng() => AskIncludePaper("PNG로 내보내기", "PNG는 투명 배경", () =>
        StartCreateDocument("image/png", PageExporter.PngFileName(_nb.Notebook.Title, _nb.CurrentIndex + 1, _nb.PageCount), RequestPng));

    /// <summary>속지(언더레이 + 재질) 포함 여부를 묻는다. 기본 선택은 지난번 값.</summary>
    private void AskIncludePaper(string title, string blankNote, Action next)
    {
        var choice = _library.ExportIncludePaper ? 0 : 1;
        new AlertDialog.Builder(this)
            .SetTitle(title)!
            .SetSingleChoiceItems(new[] { "속지 포함 (속지 + 재질 + 이미지 + 필기)", $"속지 빼기 (이미지 + 필기만, {blankNote})" }, choice,
                (_, e) => choice = e.Which)!
            .SetPositiveButton("다음", (_, _) =>
            {
                _library.ExportIncludePaper = choice == 0; // 파일을 고른 뒤 이 값으로 쓴다
                next();
            })!
            .SetNegativeButton("취소", (_, _) => { })!
            .Show();
    }

    private void CreateBackup()
    {
        if (!PackNow()) return;
        StartCreateDocument("application/zip", _library.BackupFileName(DateTime.Now), RequestBackup);
    }

    private void RestoreBackup() => StartActivityForResult(
        new Intent(Intent.ActionOpenDocument).AddCategory(Intent.CategoryOpenable).SetType("application/zip")
            .PutExtra(Intent.ExtraMimeTypes, new[] { "application/zip", "application/x-zip-compressed", "application/octet-stream" }),
        RequestRestore);

    /// <summary>OnActivityResult에서 부른다. 6단계 요청이면 처리하고 true.</summary>
    private bool HandleFinishResult(int requestCode, global::Android.Net.Uri uri)
    {
        if (requestCode is not (RequestPdf or RequestPng or RequestBackup or RequestRestore)) return false;
        try
        {
            switch (requestCode)
            {
                case RequestPdf:
                    WriteUri(uri, s => PageExporter.WritePdf(_nb.Notebook.Pages, s, _nb.Notebook.Title, _library.ExportIncludePaper));
                    Toast.MakeText(this, $"PDF로 내보냈습니다 ({_nb.PageCount}쪽).", ToastLength.Short)!.Show();
                    break;
                case RequestPng:
                    WriteUri(uri, s => s.Write(PageExporter.RenderPng(_nb.CurrentPage, includePaper: _library.ExportIncludePaper)));
                    Toast.MakeText(this, "PNG로 내보냈습니다.", ToastLength.Short)!.Show();
                    break;
                case RequestBackup:
                    var count = 0;
                    WriteUri(uri, s => count = _library.CreateBackup(s));
                    Toast.MakeText(this, $"노트 {count}권을 백업했습니다.", ToastLength.Short)!.Show();
                    break;
                case RequestRestore:
                    using (var input = ContentResolver!.OpenInputStream(uri) ?? throw new IOException("파일을 열 수 없습니다."))
                    using (var ms = new MemoryStream())
                    {
                        input.CopyTo(ms); // zip은 앞뒤로 찾아 읽으므로 메모리에 받는다
                        ms.Position = 0;
                        var (restored, skipped) = _library.RestoreBackup(ms);
                        new AlertDialog.Builder(this)
                            .SetTitle("백업에서 가져오기")!
                            .SetMessage($"노트 {restored}권을 가져왔습니다." + (skipped > 0 ? $"\n읽을 수 없는 노트 {skipped}개는 건너뛰었습니다." : "")
                                + "\n이미 있던 노트는 그대로 두고, 같은 이름은 번호를 붙였습니다.")!
                            .SetPositiveButton("책장 보기", (_, _) => ShowShelf())!
                            .SetNegativeButton("닫기", (_, _) => { })!
                            .Show();
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            ShowError(requestCode == RequestRestore ? "백업 파일을 읽을 수 없습니다." : "내보내지 못했습니다.", ex);
        }
        return true;
    }

    /// <summary>메모리에 다 만든 뒤 한 번에 쓴다 (도중에 실패하면 고른 파일을 건드리지 않게).</summary>
    private void WriteUri(global::Android.Net.Uri uri, Action<Stream> write)
    {
        using var ms = new MemoryStream();
        write(ms);
        using var output = ContentResolver!.OpenOutputStream(uri, "wt") ?? throw new IOException("파일을 쓸 수 없습니다.");
        ms.Position = 0;
        ms.CopyTo(output);
    }
}
