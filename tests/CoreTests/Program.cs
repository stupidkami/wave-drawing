using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using WaveSketch;

int checks = 0;
void Check(bool ok, [CallerArgumentExpression(nameof(ok))] string? name = null)
{
    if (!ok) throw new Exception(name);
    checks++;
}

void Rows()
{
    var d = new Diagram();
    var s = Edit.Add(d, RowKind.Signal);
    var b = Edit.Add(d, RowKind.Bus);
    Edit.Draw(d, s, 3, Level.High);
    Edit.Draw(d, s, 2, Level.Z);
    var copy = Edit.Paste(d, s, 1);
    Check(copy.Name == s.Name && copy.Id != s.Id);
    Check(copy.Initial.Id != s.Initial.Id && copy.Edges[0].Id != s.Edges[0].Id);
    Check(copy.Edges.Select(e => e.Time).SequenceEqual([2m, 3m]));
    copy.Edges[0].Color = "#442233";
    Check(s.Edges[0].Color == "");
    Check(s.At(1).Value == Level.Low && s.At(2).Value == Level.Z && s.At(3).Value == Level.High);

    b.Initial.Text = "地址";
    Edit.Draw(d, b, 8, Level.HL)!.Text = "0x5A";
    Edit.Draw(d, b, 12, Level.Z);
    Check(b.At(7).Text == "地址" && b.At(8).Text == "0x5A" && b.At(13).Value == Level.Z);
    Edit.Flip(s);
    Check(s.Initial.Value == Level.High && s.At(2).Value == Level.Z && s.At(3).Value == Level.Low);
}

void Pulses()
{
    var d = new Diagram();
    var s = Edit.Add(d, RowKind.Signal);
    var left = Edit.Draw(d, s, 7, Level.High)!;
    var right = Edit.Draw(d, s, 12, Level.Low)!;
    Edit.Move(s, left, 8, d.Duration);
    Check(right.Time - left.Time == 4 && right.Time == 12);
    Edit.Move(s, left, 19, d.Duration);
    Check(left.Time < right.Time);
    Edit.Move(s, left, -1, d.Duration);
    Check(left.Time > 0);
    Edit.RemoveEdge(d, s, left);
    Check(s.Edges.Count == 0);

    Check(Edit.Draw(d, s, 2, Level.Low)!.Glitch);
    Edit.Draw(d, s, 2, Level.Low);
    Check(s.Edges.Count == 0);
    Edit.Draw(d, s, 0, Level.High);
    Check(Edit.Draw(d, s, 2, Level.High)!.Glitch);
    Edit.RemoveEdge(d, s, s.Edges.Single());
    d.Glitches = false;
    Check(Edit.Draw(d, s, 2, Level.High) == null);
    Check(Edit.Draw(d, s, d.Duration, Level.Low) == null);
    Check(Edit.Draw(d, s, 3, Level.HL)!.Value == Level.HL);
    Check(Edit.Draw(d, s, 4, Level.WeakLow)!.Value == Level.WeakLow);
}

void Coordinates()
{
    var d = Projects.Example();
    var v = new Viewport { ScrollX = 171, ScrollY = 9 };
    foreach (var scale in new[] { 15f, 45f, 60f, 75f, 90f, 120f, 240f })
    {
        v.Scale = scale;
        Check(Math.Abs(v.Time(d, v.X(d, 7.125m)) - 7.125m) < 0.00001m);
        Check(Edit.Locate(d, v, v.X(d, 8)+3, v.Y(d,1)).EdgeId == d.Rows[1].Edges[0].Id);
    }
    Check(Edit.Snap(d, 8.5m) == 9);
    Check(Edit.Snap(d, -2) == 0);
    d.Rows[1].Edges[0].Time = 7.27m;
    Check(Edit.Locate(d, v, v.X(d, 7.27m)-2, v.Y(d,1)).When(d) == 7.27m);
    d.Magnet = false;
    var free = Edit.Locate(d, v, v.X(d, 7.27m), v.Y(d,1));
    Check(free.When(d) == 7 && free.RowId == null && free.Top(d) == d.Pitch * 1.5f);
    d.Snap = 0;
    Check(Edit.Snap(d, 7.27m) == 7.27m);
}

void Anchors()
{
    var d = Projects.Example();
    var v = new Viewport();
    var clock = d.Rows[0];
    var data = d.Rows[1];
    var setup = d.Notes.Single();
    var hold = new Note
    {
        Kind = Tool.Hold,
        A = Edit.Locate(d, v, v.X(d, 10), v.Y(d,0)),
        B = Edit.Locate(d, v, v.X(d, 12), v.Y(d,1))
    };
    d.Notes.Add(hold);
    Check(setup.Label(d) == "2 ns" && hold.Label(d) == "2 ns");
    Edit.Move(data, data.Edges[0], 7, d.Duration);
    Check(setup.Label(d) == "3 ns" && hold.Label(d) == "2 ns");
    d.Rows.Reverse();
    Check(setup.B.Top(d) == 2.5f*d.Pitch);
    Check(setup.Label(d) == "3 ns");
    clock.Phase = 90;
    clock.Duty = 30;
    Check(setup.B.When(d) == 12.5m && clock.ClockTime(1,true) == 15.5m);
    var fall = Edit.Locate(d, v, v.X(d, 15.5m), v.Y(d,2));
    Check(fall.Cycle == 1 && fall.Falling && fall.When(d) == 15.5m);
    clock.Phase = 450;
    Check(fall.When(d) == 25.5m && setup.B.When(d) == 22.5m);
    clock.Phase = -270;
    Check(setup.B.When(d) == 2.5m);
    clock.Phase = 0;
    clock.Period = 12;
    Check(setup.Label(d) == "5 ns");
    Edit.RemoveEdge(d, data, data.Edges[0]);
    Check(setup.A.RowId == null && setup.A.When(d) == 7 && hold.B.RowId == null);
    Edit.RemoveRow(d, clock);
    Check(setup.B.RowId == null && setup.B.When(d) == 12 && setup.B.Top(d) == 2.5f*d.Pitch);
    Check(setup.Label(d) == "5 ns");
    setup.Auto = false;
    setup.Text = "Tsu";
    Check(setup.Label(d) == "Tsu");
}

void UndoRedo()
{
    var h = new History();
    h.Begin();
    Edit.Add(h.Doc, RowKind.Clock);
    h.Commit();
    Check(h.Dirty && h.CanUndo);
    h.Undo();
    Check(!h.Dirty && h.Doc.Rows.Count == 0 && h.CanRedo);
    h.Reset(Projects.Example());
    h.Begin();
    h.Commit();
    Check(!h.CanUndo);
    h.Begin();
    var row = h.Doc.Rows[1];
    for (int i = 1; i <= 100; ++i) Edit.Move(row, row.Edges[0], 8 - i / 100m, 20);
    h.Commit();
    Check(h.Doc.Notes[0].Label(h.Doc) == "3 ns" && h.Dirty);
    h.Undo();
    Check(!h.Dirty && !h.CanUndo && h.Doc.Notes[0].Label(h.Doc) == "2 ns");
    h.Redo();
    h.SavePoint();
    h.Begin();
    Edit.RemoveRow(h.Doc, h.Doc.Rows[1]);
    h.Commit();
    Check(h.Doc.Notes[0].A.RowId == null && h.Dirty);
    h.Undo();
    Check(h.Doc.Notes[0].A.RowId == h.Doc.Rows[1].Id && !h.Dirty);
    h.Begin();
    h.Doc.Rows[1].Edges[0].Time = 9;
    h.Cancel();
    Check(h.Doc.Rows[1].Edges[0].Time == 7 && !h.Dirty);
    h.Begin();
    Edit.Add(h.Doc, RowKind.Separator);
    h.Commit();
    Check(!h.CanRedo && h.Dirty);
}

void Files()
{
    var d = Projects.Example();
    var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "时序 示例 " + Guid.NewGuid()));
    var file = Path.Combine(dir.FullName, "中文 测试.wsketch");
    var bad = Path.Combine(dir.FullName, "副本.wsketch");
    try
    {
        d.Rows[2].Initial.Fill = "#E4F1FA";
        d.Labels.Add(3, "采样");
        Projects.Save(d, file);
        Projects.Save(d, file);
        var json = File.ReadAllText(file);
        Check(json.Contains("地址") && json.Contains("schemaVersion"));
        var copy = Projects.Load(file);
        Check(copy.Labels[3] == "采样" && copy.Rows[2].Initial.Fill == "#E4F1FA");
        Check(copy.Rows[2].Edges[0].Text == "0x5A" && copy.Notes[0].Label(copy) == "2 ns");
        copy.Rows[1].Edges[0].Time = 7;
        copy.Rows[0].Period = 12;
        Check(copy.Notes[0].Label(copy) == "5 ns");
        Check(File.ReadAllText(file) == json);

        void Invalid(string input)
        {
            File.WriteAllText(bad, input);
            try { Projects.Load(bad); throw new Exception("Invalid file accepted"); }
            catch (InvalidDataException) { checks++; }
        }
        Invalid("{");
        Invalid("{}");
        Invalid(json.Replace("0x5A", "\n"));
        Invalid(json.Replace(d.Rows[1].Id.ToString(), d.Rows[0].Id.ToString()));
        var tree = JsonNode.Parse(json)!;
        tree["schemaVersion"] = 10;
        Invalid(tree.ToString());
        tree["schemaVersion"] = 1;
        tree["notes"]![0]!["a"]!["edgeId"] = Guid.NewGuid();
        Invalid(tree.ToString());
        tree["rows"]![0]!["period"] = 0;
        Invalid(tree.ToString());

        copy.Rows[1].Edges[1].Time = 7;
        try { Projects.Save(copy, file); throw new Exception("Invalid save accepted"); }
        catch (InvalidDataException) { Check(File.ReadAllText(file) == json); }
    }
    finally
    {
        File.Delete(file);
        File.Delete(bad);
        dir.Delete();
    }
}

void Diagnostics()
{
    var dir = Path.Combine(Path.GetTempPath(), "WaveSketch 日志 " + Guid.NewGuid().ToString("N"));
    string? previous = AppLog.LogDirectory;
    try
    {
        AppLog.LogDirectory = null;
        string defaultLog = AppLog.FileFor(new DateTime(2026, 1, 2));
        Check(Path.GetFileName(defaultLog) == "2026-01-02.log" &&
            defaultLog.Contains(Path.Combine("WaveSketch", "logs")), "default log folder is WaveSketch/logs");
        AppLog.LogDirectory = dir;
        Exception caught;
        try { throw new InvalidOperationException("boom-诊断"); }
        catch (Exception ex) { caught = ex; }
        string? log = AppLog.Write("测试", caught);
        Check(log != null && File.Exists(log));
        Check(Path.GetFileName(log!) == $"{DateTime.Now:yyyy-MM-dd}.log");
        var text = File.ReadAllText(log!);
        Check(text.Contains("[测试]") && text.Contains("InvalidOperationException") && text.Contains("boom-诊断"));
        Check(text.Contains("Program"));

        string? warn = AppLog.WarnOnce("颜色", "key-1", "invalid color #XYZ");
        Check(warn == log && File.ReadAllText(log!).Contains("invalid color #XYZ"));
        int lines = File.ReadAllLines(log!).Length;
        Check(AppLog.WarnOnce("颜色", "key-1", "invalid color #XYZ") == null);
        Check(File.ReadAllLines(log!).Length == lines);

        string blocker = Path.Combine(dir, "blocker");
        File.WriteAllText(blocker, "x");
        AppLog.LogDirectory = Path.Combine(blocker, "logs");
        Check(AppLog.Write("测试", new Exception("cannot write")) == null);
        Check(AppLog.Warn("测试", "cannot write") == null);
    }
    finally
    {
        AppLog.LogDirectory = previous;
        try { Directory.Delete(dir, true); } catch { }
    }
}

void ColorValidation()
{
    string? FindExample(string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, "examples", name);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    var temp = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "WaveSketch 颜色 " + Guid.NewGuid().ToString("N")));
    string file = Path.Combine(temp.FullName, "valid.wsketch");
    string bad = Path.Combine(temp.FullName, "bad.wsketch");
    try
    {
        var d = Projects.Example();
        d.LightColors.Background = "#aabbcc";
        d.DarkColors.Wave = "#80AABBCC";
        d.Rows[0].Color = "#10786A";
        d.Rows[0].NameColor = "#123456";
        d.Rows[0].Initial.Fill = "#FFEEDDCC";
        d.Rows[0].Initial.TextStyle.Color = "#0F0F0F";
        d.Rows[1].Edges[0].Color = "#ABCDEF";
        d.Notes[0].Color = "#112233";
        d.Notes[0].TextColor = "#445566";
        d.Rows[0].ClockOverrides.Add(new ClockOverride { Cycle = 1, Color = "#778899" });
        Projects.Save(d, file);
        var copy = Projects.Load(file);
        Check(copy.LightColors.Background == "#aabbcc" && copy.DarkColors.Wave == "#80AABBCC");
        Check(copy.Rows[0].Initial.Fill == "#FFEEDDCC" && copy.Rows[0].Initial.TextStyle.Color == "#0F0F0F");
        Check(copy.Notes[0].TextColor == "#445566" && copy.Rows[0].ClockOverrides[0].Color == "#778899");

        var cases = new (string Name, Action<Diagram> Break)[]
        {
            ("light background", x => x.LightColors.Background = "red"),
            ("dark grid", x => x.DarkColors.Grid = "#12345"),
            ("row color", x => x.Rows[0].Color = "#GGGGGG"),
            ("row name color", x => x.Rows[0].NameColor = "2659B8"),
            ("initial color", x => x.Rows[0].Initial.Color = "#1234567"),
            ("edge fill", x => x.Rows[1].Edges[0].Fill = " #123456"),
            ("caption color", x => x.Rows[1].Edges[0].TextStyle.Color = "#12 3456"),
            ("clock override color", x => x.Rows[0].ClockOverrides.Add(new ClockOverride { Cycle = 1, Color = "#1234" })),
            ("note color", x => x.Notes[0].Color = "blue"),
            ("note text color", x => x.Notes[0].TextColor = "#FFFFFFFFF"),
        };
        foreach (var (name, breakIt) in cases)
        {
            var broken = Projects.Example();
            breakIt(broken);
            try { Projects.Save(broken, bad); throw new Exception("Invalid color saved: " + name); }
            catch (InvalidDataException ex) { Check(ex.Message.Contains("颜色格式无效")); }
            Check(!File.Exists(bad));
        }

        var json = File.ReadAllText(file);
        var tree = JsonNode.Parse(json)!;
        tree["rows"]![0]!["nameColor"] = "not-a-color";
        File.WriteAllText(bad, tree.ToString());
        try { Projects.Load(bad); throw new Exception("Invalid color loaded"); }
        catch (InvalidDataException ex) { Check(ex.Message.Contains("颜色格式无效")); }

        // Existing schemaVersion=1 files must still load and round-trip.
        foreach (var name in new[] { "建立时间 2ns.wsketch", "混合信号.wsketch" })
        {
            string? source = FindExample(name);
            if (source == null) continue;
            var example = Projects.Load(source);
            Projects.Save(example, bad);
            var reloaded = Projects.Load(bad);
            Check(reloaded.SchemaVersion == 1 && reloaded.Rows.Count == example.Rows.Count &&
                reloaded.Notes.Count == example.Notes.Count);
        }
    }
    finally
    {
        try { temp.Delete(true); } catch { }
    }
}

void Stress()
{
    var d = new Diagram { Duration = 120 };
    for (int i = 0; i < 100; ++i)
    {
        var row = Edit.Add(d, RowKind.Signal);
        for (int j = 1; j <= 100; ++j)
            Edit.Draw(d, row, j, j % 2 == 0 ? Level.Low : Level.High);
    }
    var history = new History();
    history.Reset(d);
    var timer = Stopwatch.StartNew();
    var signal = d.Rows[49];
    history.Begin();
    for (int i = 1; i <= 1000; i++)
        Edit.Move(signal, signal.Edges[49], 50 + i / 2000m, d.Duration);
    history.Commit();
    var edit = timer.Elapsed.TotalMilliseconds;
    Check(signal.Edges[49].Time == 50.5m);
    history.Undo();
    Check(history.Doc.Rows[49].Edges[49].Time == 50);
    Console.WriteLine($"100 rows / 10,000 edges. 1000 model drag steps + commit {edit:F1} ms, undo {timer.Elapsed.TotalMilliseconds-edit:F1} ms");
}

foreach (Action test in new Action[] { Rows, Pulses, Coordinates, Anchors, UndoRedo, Files, Diagnostics, ColorValidation, Stress })
{
    test();
    Console.WriteLine($"PASS {test.Method.Name}");
}
checks += MixedSignalTests.Run();
checks += HistoryPolicyTests.Run();
Console.WriteLine($"PASS {checks} checks");
