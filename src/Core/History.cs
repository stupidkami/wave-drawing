using System.Text.Json;
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("CoreTests")]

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
    internal int UndoSteps => undo.Count;
    internal long UndoBytes => undoBytes;
    internal int RedoSteps => redo.Count;
    internal int CurrentBytes => current.Length;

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

    const int MaxSteps = 128;
    const int MinSteps = 20;
    const long SoftBudgetBytes = 48L * 1024 * 1024;
    const long HardBudgetBytes = 256L * 1024 * 1024;

    void PushUndo(byte[] state)
    {
        undo.AddLast(state);
        undoBytes += state.Length;
        // Keep at least MinSteps snapshots even above the 48 MB soft budget by evicting the
        // oldest entries; only the 256 MB hard ceiling may reduce the stack below MinSteps
        // (for documents whose single snapshot is larger than HardBudgetBytes / MinSteps).
        while (undo.Count > MaxSteps ||
               (undo.Count > MinSteps && undoBytes > SoftBudgetBytes) ||
               (undo.Count > 1 && undoBytes > HardBudgetBytes))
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
