using System.Text.Json;

namespace WaveSketch;

// Only documents enter history. Mouse movement edits the live model between Begin and Commit.
public sealed class History
{
    readonly LinkedList<byte[]> undo = [];
    readonly Stack<byte[]> redo = [];
    byte[] current = JsonSerializer.SerializeToUtf8Bytes(new Diagram());
    byte[] saved;
    byte[] before = [];
    long undoBytes;

    public History() => saved = current;
    public Diagram Doc { get; private set; } = new();
    public bool Dirty => !current.AsSpan().SequenceEqual(saved);
    public bool CanUndo => undo.Count != 0;
    public bool CanRedo => redo.Count != 0;

    public void Reset(Diagram doc)
    {
        Doc = doc;
        undo.Clear();
        redo.Clear();
        undoBytes = 0;
        saved = current = JsonSerializer.SerializeToUtf8Bytes(doc);
    }

    public void SavePoint() => saved = current;
    public void Begin() => before = current;
    public void Cancel() => Doc = JsonSerializer.Deserialize<Diagram>(before)!;

    public void Commit()
    {
        var after = JsonSerializer.SerializeToUtf8Bytes(Doc);
        if (after.AsSpan().SequenceEqual(before)) return;
        PushUndo(before);
        current = after;
        redo.Clear();
    }

    void PushUndo(byte[] state)
    {
        undo.AddLast(state);
        undoBytes += state.Length;
        while (undo.Count > 128 || (undoBytes > 48 * 1024 * 1024 && undo.Count > 1))
        {
            undoBytes -= undo.First!.Value.Length;
            undo.RemoveFirst();
        }
    }

    public void Undo()
    {
        if (!CanUndo) return;
        redo.Push(current);
        current = undo.Last!.Value;
        undo.RemoveLast();
        undoBytes -= current.Length;
        Doc = JsonSerializer.Deserialize<Diagram>(current)!;
    }

    public void Redo()
    {
        if (!CanRedo) return;
        PushUndo(current);
        current = redo.Pop();
        Doc = JsonSerializer.Deserialize<Diagram>(current)!;
    }
}
