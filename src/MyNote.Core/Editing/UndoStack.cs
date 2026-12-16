using MyNote.Core.Model;

namespace MyNote.Core.Editing;

public interface IEdit
{
    void Undo(Page page);
    void Redo(Page page);
}

/// <summary>획 추가 (항상 맨 뒤에 추가).</summary>
public sealed class AddStrokeEdit(Stroke stroke) : IEdit
{
    public Stroke Stroke { get; } = stroke;
    public void Undo(Page page) => page.Strokes.Remove(Stroke);
    public void Redo(Page page) => page.Strokes.Add(Stroke);
}

/// <summary>
/// 획 여러 개 삭제 (지우개 한 번 긋기, 페이지 지우기).
/// 삭제할 때의 위치를 순서대로 기록하고, 되돌릴 때는 역순으로 다시 끼워 넣어 원래 순서를 복원한다.
/// </summary>
public sealed class RemoveStrokesEdit : IEdit
{
    private readonly List<(int Index, Stroke Stroke)> _removed = new();

    public int Count => _removed.Count;

    /// <summary>페이지에서 바로 삭제하고 기록한다.</summary>
    public void RemoveNow(Page page, Stroke stroke)
    {
        var index = page.Strokes.IndexOf(stroke);
        if (index < 0) return;
        page.Strokes.RemoveAt(index);
        _removed.Add((index, stroke));
    }

    public static RemoveStrokesEdit All(Page page)
    {
        var edit = new RemoveStrokesEdit();
        for (var i = page.Strokes.Count - 1; i >= 0; i--) edit.RemoveNow(page, page.Strokes[i]);
        return edit;
    }

    public void Undo(Page page)
    {
        for (var i = _removed.Count - 1; i >= 0; i--)
            page.Strokes.Insert(Math.Min(_removed[i].Index, page.Strokes.Count), _removed[i].Stroke);
    }

    public void Redo(Page page)
    {
        foreach (var (_, s) in _removed) page.Strokes.Remove(s);
    }
}

public sealed class UndoStack
{
    public const int MaxDepth = 500;

    private readonly LinkedList<IEdit> _undo = new();
    private readonly Stack<IEdit> _redo = new();

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    /// <summary>이미 페이지에 적용된 편집을 기록한다.</summary>
    public void Push(IEdit edit)
    {
        _undo.AddLast(edit);
        if (_undo.Count > MaxDepth) _undo.RemoveFirst();
        _redo.Clear();
    }

    public bool Undo(Page page)
    {
        if (_undo.Last is not { } node) return false;
        _undo.RemoveLast();
        node.Value.Undo(page);
        _redo.Push(node.Value);
        page.MarkChanged();
        return true;
    }

    public bool Redo(Page page)
    {
        if (!_redo.TryPop(out var edit)) return false;
        edit.Redo(page);
        _undo.AddLast(edit);
        page.MarkChanged();
        return true;
    }

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
    }
}

/// <summary>이미지 삽입.</summary>
public sealed class AddImageEdit(PageImage image, int index) : IEdit
{
    public void Undo(Page page) => page.Images.Remove(image);
    public void Redo(Page page) => page.Images.Insert(Math.Min(index, page.Images.Count), image);
}

/// <summary>이미지 삭제.</summary>
public sealed class RemoveImageEdit(PageImage image, int index) : IEdit
{
    public void Undo(Page page) => page.Images.Insert(Math.Min(index, page.Images.Count), image);
    public void Redo(Page page) => page.Images.Remove(image);
}

/// <summary>이미지 이동·크기·회전.</summary>
public sealed class PlaceImageEdit(PageImage image, ImagePlacement before, ImagePlacement after) : IEdit
{
    public void Undo(Page page) => image.Placement = before;
    public void Redo(Page page) => image.Placement = after;
}

/// <summary>속지 바꾸기.</summary>
public sealed class UnderlayEdit(Underlay before, Underlay after) : IEdit
{
    public void Undo(Page page) => page.Underlay = before;
    public void Redo(Page page) => page.Underlay = after;
}
