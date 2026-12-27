using System.Runtime.CompilerServices;
using WaveSketch;

static class MixedSignalTests
{
    public static int Run()
    {
        int count = 0;
        void Check(bool ok, [CallerArgumentExpression(nameof(ok))] string? name = null)
        {
            if (!ok) throw new Exception(name);
            ++count;
        }

        var d = new Diagram { Duration = 10 };
        var v = new Viewport { Scale = 40, ScrollX = 17, ScrollY = 9 };
        var clk = Edit.Add(d, RowKind.Clock);
        clk.Frequency = .25m;
        clk.Duty = 25;
        clk.Effect = new EdgeStyle { Kind = EdgeEffect.SCurve, Width = .5m };
        Check(clk.Period == 4 && clk.Frequency == .25m);
        Check(EffectHandle.ClockLimit(clk) == .9m);
        var clockPick = new Pick(Part.ClockEdge, clk.Id, Cycle: 1, Falling: true);
        var marker = EffectHandle.At(d, v, clockPick);
        Check(marker?.X == v.X(d, 5.25m) && marker?.Y == v.Y(d, 0) - d.Height / 2 - 4);
        EffectHandle.Drag(d, v, clockPick, v.X(d, 7));
        Check(clk.ClockAt(1, true)?.Effect?.Width == .9m);
        Check(clk.Effect.Width == .5m && clk.ClockAt(1, false) == null);
        EffectHandle.Drag(d, v, clockPick, v.X(d, 5.125m));
        Check(clk.ClockOverrides.Single().Effect?.Width == .25m);

        var sig = Edit.Add(d, RowKind.Signal);
        sig.Effect = new EdgeStyle { Kind = EdgeEffect.Ringing, Width = 2 };
        var edge = Edit.Draw(d, sig, 3, Level.High)!;
        Edit.Draw(d, sig, 4, Level.Low);
        var edgePick = new Pick(Part.Edge, sig.Id, edge.Id);
        Check(EffectHandle.HalfWidth(sig, 0, d.Duration, v.Scale) == 18);
        EffectHandle.Drag(d, v, edgePick, v.X(d, 6));
        Check(edge.Effect?.Width == .9m && sig.Effect.Width == 2);
        Check(sig.Edges[1].Effect == null && edge.Time == 3);
        EffectHandle.Drag(d, v, edgePick, v.X(d, 2));
        Check(edge.Effect?.Width == .000001m);
        edge.Effect!.Kind = EdgeEffect.Plain;
        Check(EffectHandle.At(d, v, edgePick) == null);

        d.Start = 10;
        d.Increment = 2;
        d.Skips[3] = 24;
        Check(d.NumberAt(2) == 14 && d.NumberAt(3) == 24);
        Check(d.PositionOf(16) == null && d.PositionOf(23) == null && d.PositionOf(25) == 3.5m);
        Check(d.AddMarkers(28, 10, 2, false, 2, "#1155CC", sig.Id, true) == 6);
        Check(d.Notes.Select(n => n.A.Time).SequenceEqual([5m, 4m, 3m, 2m, 1m, 0m]));
        Check(d.Notes.All(n => n.Scope == sig.Id && n.Dashed == false &&
            n.HideBehindBus && n.Stroke == 2 && n.Color == "#1155CC"));
        Check(d.AddMarkers(10, 28, 2) == 0);
        Check(d.AddMarkers(11, 15, 2) == 3 && d.Notes[^1].A.Time == 2.5m);
        Check(d.Notes[0].Conflicts(d, 4) && !d.Notes[0].Conflicts(d, 5));
        foreach (decimal step in new[] { 0m, 1m })
        {
            try { d.AddMarkers(0, 5000, step); throw new Exception("Invalid marker sequence accepted"); }
            catch (ArgumentException) { Check(d.Notes.Count == 9); }
        }
        d.ResetNumbering();
        Check(d.Skips.Count == 0 && d.NumberAt(3) == 3 && d.Notes[^1].A.Time == 2.5m);
        d.Start = 8;
        d.Increment = -2;
        d.Skips[2] = 8;
        Check(d.PositionOf(6) == 1 && d.PositionOf(4) == 4);

        var oldCurve = new Note { Kind = Tool.Curve, Cx = 12, Cy = -45 };
        Check(oldCurve.Handles() == (8f, -30f, 8f, -30f));
        oldCurve.SetHandles(4, 7, -8, 12);
        var mixed = MixedExample.Create();
        mixed.Notes.Add(oldCurve);
        mixed.Skips[8] = 100;
        mixed.LightColors.Grid = "#ABCDEF";
        mixed.DarkColors.Grid = "#445566";
        var file = Path.Combine(Path.GetTempPath(), $"混合信号 {Guid.NewGuid()}.wsketch");
        try
        {
            Projects.Save(mixed, file);
            var copy = Projects.Load(file);
            var input = copy.Rows[0];
            Check(input.Wave == ClockWave.Sine && input.Period == 24 && input.Phase == -15);
            Check(input.Differential && input.DifferentialDashed && input.TopRail == "3.3 V");
            Check(input.Markers.Single() is { Level: 50, Label: "1.65 V", Style: VoltageStyle.Dot });
            Check(copy.Rows[2].ClockAt(1, false)?.Effect is { Kind: EdgeEffect.SCurveRing, Cycles: 2 });
            Check(copy.Rows[5].At(9) is { Text: "0xEE", FillOpacity: 9, TextStyle.Bold: true });
            Check(copy.Notes.Last().Handles() == (4f, 7f, -8f, 12f));
            Check(copy.Colors(false).Grid == "#ABCDEF" && copy.Colors(true).Grid == "#445566");
            Check(copy.Skips[8] == 100 && copy.NumberAt(9) == 101);
            Check(copy.Notes.Where(n => n.Kind == Tool.Marker).Select(n => n.A.Time).SequenceEqual([1m, 7m, 13m, 19m]));
            var setup = copy.Notes.Single(n => n.Kind == Tool.Setup);
            Check(setup.Label(copy) == "2 ns" && copy.Notes.Single(n => n.Kind == Tool.Hold).Label(copy) == "4 ns");
            Edit.Move(copy.Rows[5], copy.Rows[5].Edges[1], 8, copy.Duration);
            Check(setup.Label(copy) == "3 ns");
            var dupe = Edit.Paste(copy, input, copy.Rows.Count);
            dupe.Markers[0].Level = 25;
            Check(input.Markers[0].Level == 50);
        }
        finally { File.Delete(file); }
        Console.WriteLine($"PASS analog controls, marker sequences and mixed signal round trip ({count} checks)");
        return count;
    }
}
