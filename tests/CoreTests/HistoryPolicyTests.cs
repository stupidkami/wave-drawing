using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using WaveSketch;

static class HistoryPolicyTests
{
    public static int Run()
    {
        Benchmark();
        int count = 0;
        void Check(bool ok, [CallerArgumentExpression(nameof(ok))] string? name = null)
        {
            if (!ok) throw new Exception(name);
            ++count;
        }

        RetainsMinimumStepsBeyondThreshold(Check);
        UndoToCleanResetsDirty(Check);
        RedoAcrossThresholdBoundary(Check);
        CancelPreservesStacksAcrossThreshold(Check);
        ExistingSemanticsAndStepCaps(Check);
        return count;
    }

    static Diagram BuildLarge(int rows, int edgesPerRow)
    {
        var d = new Diagram { Duration = Math.Max(120, edgesPerRow * 2 + 4) };
        for (int i = 0; i < rows; i++)
        {
            var row = Edit.Add(d, RowKind.Signal);
            row.Name = "R" + i;
            for (int j = 1; j <= edgesPerRow; j++)
                Edit.Draw(d, row, j * 2, j % 2 == 0 ? Level.Low : Level.High);
        }
        return d;
    }

    static void Benchmark()
    {
        var d = BuildLarge(100, 160);
        int snapshot = JsonSerializer.SerializeToUtf8Bytes(d).Length;
        var h = new History();
        h.Reset(d);
        const int edits = 30;
        var sw = Stopwatch.StartNew();
        for (int i = 1; i <= edits; i++)
        {
            h.Begin();
            h.Doc.Rows[0].Name = "E" + i;
            h.Commit();
        }
        double commitMs = sw.Elapsed.TotalMilliseconds;
        int steps = h.UndoSteps;
        long bytes = h.UndoBytes;
        sw.Restart();
        int undos = 0;
        while (h.CanUndo && undos < 200)
        {
            h.Undo();
            undos++;
        }
        double undoMs = sw.Elapsed.TotalMilliseconds;
        Console.WriteLine($"History benchmark: 100x160 snapshot {snapshot / 1024.0 / 1024.0:F2} MB, " +
            $"{edits} edits commit {commitMs:F1} ms, retained steps {steps}, " +
            $"retained bytes {bytes / 1024.0 / 1024.0:F1} MB, max consecutive undo {undos}, undo all {undoMs:F1} ms");
    }

    static void RetainsMinimumStepsBeyondThreshold(Action<bool, string?> check)
    {
        var d = BuildLarge(90, 100);
        long snapshot = JsonSerializer.SerializeToUtf8Bytes(d).Length;
        check(snapshot * 20 > 48L * 1024 * 1024, "test document exceeds old threshold within 20 steps");
        var h = new History();
        h.Reset(d);
        for (int i = 1; i <= 30; i++)
        {
            h.Begin();
            h.Doc.Rows[0].Name = "E" + i;
            h.Commit();
        }
        check(h.UndoSteps >= 20, "at least 20 undo steps retained beyond 48 MB threshold");
        check(h.UndoBytes > 48L * 1024 * 1024, "retained history exceeds old 48 MB threshold");
        check(h.UndoBytes <= 256L * 1024 * 1024, "retained history stays under 256 MB hard ceiling");
        for (int k = 1; k <= 20; k++)
        {
            check(h.CanUndo, "can still undo step " + k);
            h.Undo();
            check(h.Doc.Rows[0].Name == "E" + (30 - k), "undo step " + k + " restores state");
            check(h.Dirty, "state after undo " + k + " is dirty");
        }
        check(h.UndoSteps == 0 && !h.CanUndo, "only the retained 20 steps remain");
        check(h.Doc.Rows[0].Name == "E10", "oldest retained state is the first 20-step boundary");
    }

    static void UndoToCleanResetsDirty(Action<bool, string?> check)
    {
        var d = BuildLarge(90, 100);
        long snapshot = JsonSerializer.SerializeToUtf8Bytes(d).Length;
        check(snapshot * 20 > 48L * 1024 * 1024, "20 snapshots cross the old threshold");
        var h = new History();
        h.Reset(d);
        check(!h.Dirty, "reset document is clean");
        for (int i = 1; i <= 20; i++)
        {
            h.Begin();
            h.Doc.Rows[0].Name = "E" + i;
            h.Commit();
        }
        check(h.UndoSteps == 20 && h.UndoBytes > 48L * 1024 * 1024, "20 edits retained above threshold");
        check(h.Dirty, "edited document is dirty");
        for (int k = 1; k <= 20; k++)
        {
            h.Undo();
            if (k < 20) check(h.Dirty, "intermediate state " + k + " remains dirty");
        }
        check(!h.CanUndo && h.CanRedo, "undo stack empty and redo available");
        check(h.Doc.Rows.Count == 90 && h.Doc.Rows[0].Name == "R0", "doc restored to clean content");
        check(!h.Dirty, "undo back to clean state clears Dirty");
    }

    static void RedoAcrossThresholdBoundary(Action<bool, string?> check)
    {
        var d = BuildLarge(90, 100);
        var h = new History();
        h.Reset(d);
        for (int i = 1; i <= 25; i++)
        {
            h.Begin();
            h.Doc.Rows[0].Name = "E" + i;
            h.Commit();
        }
        check(h.UndoSteps == 20, "oldest 5 snapshots evicted past threshold");
        check(h.UndoBytes <= 256L * 1024 * 1024, "stack under hard ceiling");
        int undos = 0;
        while (h.CanUndo)
        {
            h.Undo();
            undos++;
        }
        check(undos == 20 && h.Doc.Rows[0].Name == "E5", "20 undo steps reach oldest retained state");
        check(h.RedoSteps == 20 && h.Dirty, "redo stack holds the 20 undone states");
        int redos = 0;
        while (h.CanRedo)
        {
            h.Redo();
            redos++;
            check(h.Doc.Rows[0].Name == "E" + (5 + redos), "redo step " + redos + " restores state");
        }
        check(redos == 20 && h.Doc.Rows[0].Name == "E25", "redo across threshold returns to latest state");
        check(h.UndoSteps == 20 && h.UndoBytes <= 256L * 1024 * 1024, "redo rebuilds bounded undo stack");
        check(!h.CanRedo && h.Dirty, "redo exhausted and document dirty");

        h.Undo();
        h.Undo();
        check(h.CanRedo && h.Doc.Rows[0].Name == "E23", "undo after redo works");
        h.Begin();
        h.Doc.Rows[0].Name = "NEW";
        h.Commit();
        check(!h.CanRedo && h.Doc.Rows[0].Name == "NEW", "new commit clears redo");
        check(h.UndoSteps <= 20 && h.UndoBytes <= 256L * 1024 * 1024, "new commit keeps history bounded");
        h.Undo();
        check(h.Doc.Rows[0].Name == "E23" && h.CanRedo, "undo after new commit restores prior state");
        h.Redo();
        check(h.Doc.Rows[0].Name == "NEW" && !h.CanRedo, "redo after new commit returns new state");
    }

    static void CancelPreservesStacksAcrossThreshold(Action<bool, string?> check)
    {
        var d = BuildLarge(90, 100);
        var h = new History();
        h.Reset(d);
        for (int i = 1; i <= 25; i++)
        {
            h.Begin();
            h.Doc.Rows[0].Name = "E" + i;
            h.Commit();
        }
        h.Undo();
        h.Undo();
        h.Undo();
        check(h.Doc.Rows[0].Name == "E22", "document at undo point");
        int undoSteps = h.UndoSteps;
        long undoBytes = h.UndoBytes;
        int redoSteps = h.RedoSteps;

        h.Begin();
        h.Doc.Rows[0].Name = "BROKEN";
        Edit.Add(h.Doc, RowKind.Separator);
        try
        {
            throw new InvalidOperationException("simulated edit failure");
        }
        catch (InvalidOperationException)
        {
            h.Cancel();
        }
        check(h.Doc.Rows[0].Name == "E22" && h.Doc.Rows.Count == 90, "cancel restores doc after failed change");
        check(h.UndoSteps == undoSteps && h.UndoBytes == undoBytes && h.RedoSteps == redoSteps,
            "cancel leaves undo/redo stacks and bytes untouched");
        check(h.Dirty, "cancel keeps dirty flag consistent");
        h.Redo();
        check(h.Doc.Rows[0].Name == "E23" && h.CanRedo, "redo still available after cancel");

        h.Begin();
        h.Doc.Rows[0].Name = "OK";
        h.Commit();
        check(h.Doc.Rows[0].Name == "OK" && !h.CanRedo, "commit after cancel clears redo");
        check(h.UndoSteps <= 20 && h.UndoBytes <= 256L * 1024 * 1024, "commit after cancel stays bounded");
    }

    static void ExistingSemanticsAndStepCaps(Action<bool, string?> check)
    {
        var h = new History();
        h.Reset(new Diagram());
        for (int i = 1; i <= 200; i++)
        {
            h.Begin();
            h.Doc.Duration = 10 + i;
            h.Commit();
        }
        check(h.UndoSteps == 128, "small document keeps the original 128-step cap");
        check(h.UndoBytes <= 48L * 1024 * 1024, "small document stays in soft budget");
        check(h.Dirty && h.CanUndo && !h.CanRedo, "dirty/can-undo/can-redo flags");

        h.Begin();
        h.Commit();
        check(h.UndoSteps == 128, "no-op commit adds no history");

        for (int i = 0; i < 128; i++) h.Undo();
        check(h.Doc.Duration == 82 && !h.CanUndo && h.CanRedo, "undo 128 steps reaches oldest retained state");
        check(h.Dirty, "oldest retained state differs from original");
        h.SavePoint();
        check(!h.Dirty, "SavePoint marks current state clean");
        for (int i = 0; i < 128; i++) h.Redo();
        check(h.Doc.Duration == 210 && !h.CanRedo && h.CanUndo, "redo 128 steps reaches latest state");
        check(h.Dirty, "latest state differs from save point");

        h.SavePoint();
        check(!h.Dirty, "latest state saved clean");
        h.Reset(new Diagram());
        check(!h.CanUndo && !h.CanRedo && !h.Dirty && h.UndoSteps == 0 && h.UndoBytes == 0,
            "reset clears stacks, bytes and dirty");
    }
}
