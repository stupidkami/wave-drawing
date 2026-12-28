using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using SkiaSharp;
using WaveSketch;

internal static class RobustnessTests
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }

    internal static void Run(MainWindow w)
    {
        string? previousDir = AppLog.LogDirectory;
        var notify = CrashGuard.Notify;
        var status = CrashGuard.Status;
        var logDir = Path.Combine("artifacts", "logs");
        if (Directory.Exists(logDir)) Directory.Delete(logDir, true);
        AppLog.LogDirectory = logDir;
        var alerts = new List<(string Message, string? Log)>();
        var hints = new List<string>();
        CrashGuard.Notify = (message, log) => alerts.Add((message, log));
        CrashGuard.Status = message => hints.Add(message);
        try
        {
            Settings();
            ExceptionHandlers(w, alerts, hints);
            RenderGuard(w, alerts);
            ColorFallback();
            CommandBoundaries(w);
            ChangeRollback(w);
        }
        finally
        {
            CrashGuard.Notify = notify;
            CrashGuard.Status = status;
            AppLog.LogDirectory = previousDir;
        }
    }

    static void Settings()
    {
        var dir = Directory.CreateDirectory(Path.Combine("artifacts", "settings-" + Guid.NewGuid().ToString("N")));
        try
        {
            string file = Path.Combine(dir.FullName, "theme");
            Check(MainWindow.ReadSetting(file) == null, "12 missing setting returns null");
            MainWindow.WriteSetting(file, "dark");
            Check(MainWindow.ReadSetting(file) == "dark", "12 setting round trip");
            MainWindow.WriteSetting(file, " light ");
            Check(MainWindow.ReadSetting(file) == "light", "12 setting is trimmed");
            using (var hold = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Check(MainWindow.ReadSetting(file) == null, "12 locked setting does not throw");
            string blocked = Path.Combine(dir.FullName, "file");
            File.WriteAllText(blocked, "x");
            MainWindow.WriteSetting(Path.Combine(blocked, "theme"), "dark");
            Check(File.ReadAllText(blocked) == "x", "12 unwritable setting does not throw");
            string log = AppLog.FileFor(DateTime.Now);
            string text = File.Exists(log) ? File.ReadAllText(log) : "";
            Check(text.Contains("无法读取设置") && text.Contains("无法写入设置"), "12 setting failures are logged");
        }
        finally { try { dir.Delete(true); } catch { } }
    }

    static void ExceptionHandlers(MainWindow w, List<(string Message, string? Log)> alerts, List<string> hints)
    {
        var app = Application.Current!;
        CrashGuard.Install(app);
        Check(CrashGuard.Installed, "12 crash guard installed");
        CrashGuard.Install(app);
        Check(CrashGuard.Installed, "12 crash guard install is idempotent");

        string terminatingId = Guid.NewGuid().ToString("N");
        CrashGuard.OnAppDomainUnhandled(null,
            new UnhandledExceptionEventArgs(new InvalidOperationException("domain-exit-" + terminatingId), true));
        Check(alerts.Count == 0 && File.ReadAllText(AppLog.FileFor(DateTime.Now)).Contains("domain-exit-" + terminatingId),
            "12 terminating background exception is logged without prompting");

        string id = Guid.NewGuid().ToString("N");
        var first = CrashGuard.Report("界面", new InvalidOperationException("dispatcher-" + id));
        Check(first.First && first.Log != null && File.Exists(first.Log), "12 error report writes a dated log");
        Check(alerts.Count == 1 && alerts[0].Message.Contains("dispatcher-" + id) &&
            alerts[0].Log == first.Log, "12 error report prompts the log path");
        string text = File.ReadAllText(first.Log!);
        Check(text.Contains("[界面]") && text.Contains("dispatcher-" + id), "12 error is written to the log");
        Check(Path.GetFileName(first.Log!) == $"{DateTime.Now:yyyy-MM-dd}.log", "12 log file is named by date");
        var repeat = CrashGuard.Report("界面", new InvalidOperationException("dispatcher-" + id));
        Check(!repeat.First && alerts.Count == 1, "12 repeated error does not prompt again");

        var taskArgs = new UnobservedTaskExceptionEventArgs(
            new AggregateException(new InvalidOperationException("task-" + id)));
        CrashGuard.OnUnobservedTask(null, taskArgs);
        Check(taskArgs.Observed, "12 unobserved task exception is marked observed");
        Check(hints.Count == 1 && hints[0].Contains(Path.GetFileName(AppLog.FileFor(DateTime.Now))) &&
            File.ReadAllText(AppLog.FileFor(DateTime.Now)).Contains("task-" + id), "12 unobserved task exception is logged");

        int before = alerts.Count;
        CrashGuard.OnAppDomainUnhandled(null,
            new UnhandledExceptionEventArgs(new InvalidOperationException("domain-" + id), false));
        Check(alerts.Count == before + 1 && alerts[^1].Message.Contains("domain-" + id) &&
            alerts[^1].Log != null, "12 background exception is reported");

        before = alerts.Count;
        app.Dispatcher.BeginInvoke(DispatcherPriority.Normal,
            new Action(() => throw new InvalidOperationException("live-" + id)));
        w.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        Check(alerts.Count == before + 1 && alerts[^1].Message.Contains("live-" + id),
            "12 live dispatcher exception is handled and reported");
        app.Dispatcher.BeginInvoke(DispatcherPriority.Normal,
            new Action(() => throw new InvalidOperationException("live-" + id)));
        w.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        Check(alerts.Count == before + 1, "12 repeated live dispatcher exception does not prompt again");
    }

    static void RenderGuard(MainWindow w, List<(string Message, string? Log)> alerts)
    {
        int before = alerts.Count;
        w.PaintSurface(null!, 100, 100);
        w.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        Check(alerts.Count == before + 1, "12 paint exception is caught and reported");
        Check(alerts[^1].Log != null && File.Exists(alerts[^1].Log) &&
            alerts[^1].Message.Contains("日志已写入"), "12 paint failure points to the log");
        Check(w.Status.Text.Contains(alerts[^1].Log!), "12 paint failure shows the log path in the status bar");

        w.PaintSurface(null!, 100, 100);
        w.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        Check(alerts.Count == before + 1, "12 repeated paint failure does not form a crash loop");

        w.Surface.InvalidateVisual();
        w.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        Check(w.Status.Text.Contains(alerts[^1].Log!), "12 normal repaint still works after a failed frame");
    }

    static void ColorFallback()
    {
        string id = Guid.NewGuid().ToString("N");
        string bad = "not-a-color-" + id;
        var d = new Diagram { Duration = 10 };
        var clk = Edit.Add(d, RowKind.Clock);
        clk.Color = bad;
        clk.NameColor = bad + "-name";
        clk.ClockOverrides.Add(new ClockOverride { Cycle = 1, Color = bad + "-clock" });
        var sig = Edit.Add(d, RowKind.Signal);
        var seg = Edit.Draw(d, sig, 2, Level.High)!;
        seg.Color = bad + "-seg";
        seg.Fill = bad + "-fill";
        seg.Text = "A";
        seg.TextStyle.Color = bad + "-text";
        var bus = Edit.Add(d, RowKind.Bus);
        bus.Initial.Fill = bad + "-busfill";
        bus.Initial.Text = "B";
        d.LightColors.Background = bad + "-bg";
        d.DarkColors.Wave = bad + "-dwave";
        d.Notes.Add(new Note
        {
            Kind = Tool.Text, Text = "N", A = new Anchor { Time = 1 },
            Color = bad + "-note", TextColor = bad + "-notetext"
        });

        var png = Exporter.Png(d, 1);
        Check(png.Length > 100, "12 export with malformed colors still produces an image");
        using (var bmp = new SKBitmap(400, 300))
        using (var canvas = new SKCanvas(bmp))
            Painter.Draw(canvas, d, new Viewport { Scale = 40 }, 400, 300, true, new Pick());
        using (var bmp = new SKBitmap(400, 300))
        using (var canvas = new SKCanvas(bmp))
            Painter.Draw(canvas, d, new Viewport { Scale = 40 }, 400, 300, false, new Pick());

        string log = AppLog.FileFor(DateTime.Now);
        Check(File.Exists(log), "12 malformed colors create the daily log");
        var lines = File.ReadAllLines(log);
        int warnings = lines.Count(l => l.Contains("[WARN]") && l.Contains(bad));
        Check(warnings > 0, "12 malformed color is logged");
        Check(lines.Any(l => l.Contains("[WARN]") && l.Contains("segment.fill") && l.Contains(bad + "-fill")),
            "12 malformed segment fill is logged");
        for (int i = 0; i < 5; i++)
        {
            using var bmp = new SKBitmap(400, 300);
            using var canvas = new SKCanvas(bmp);
            Painter.Draw(canvas, d, new Viewport { Scale = 40 }, 400, 300, true, new Pick());
        }
        Check(File.ReadAllLines(log).Count(l => l.Contains("[WARN]") && l.Contains(bad)) == warnings,
            "12 repeated frames warn only once per field");

        var fallback = new Diagram { Duration = 10 };
        var fallbackRow = Edit.Add(fallback, RowKind.Signal);
        fallbackRow.Color = bad + "-same";
        Edit.Draw(fallback, fallbackRow, 3, Level.High);
        var defaults = new Diagram { Duration = 10 };
        var defaultRow = Edit.Add(defaults, RowKind.Signal);
        Edit.Draw(defaults, defaultRow, 3, Level.High);
        Check(Exporter.Png(fallback, 1).SequenceEqual(Exporter.Png(defaults, 1)),
            "12 malformed row color falls back to the default color");
        Check(File.ReadAllLines(log).Any(l => l.Contains(bad + "-same") && l.Contains("#FF222F41")),
            "12 fallback color is logged as #AARRGGBB");
    }

    static void CommandBoundaries(MainWindow w)
    {
        w.Replace(Projects.Example(), null);
        var original = w.Doc.Rows.Select(r => r.Id).ToArray();
        w.pick = new Pick(Part.Row, w.Doc.Rows[0].Id);
        w.Run("up");
        Check(w.Doc.Rows.Select(r => r.Id).SequenceEqual(original) && !w.history.Dirty && !w.history.CanUndo,
            "13 first row up is a no-op");

        w.pick = new Pick(Part.Row, w.Doc.Rows[^1].Id);
        w.Run("down");
        Check(w.Doc.Rows.Select(r => r.Id).SequenceEqual(original) && !w.history.Dirty && !w.history.CanUndo,
            "13 last row down is a no-op");

        w.pick = new Pick(Part.Row, w.Doc.Rows[1].Id);
        w.Run("up");
        Check(w.Doc.Rows[0].Id == original[1] && w.Doc.Rows[1].Id == original[0],
            "13 up swaps adjacent rows");
        w.Run("undo");
        Check(w.Doc.Rows.Select(r => r.Id).SequenceEqual(original) && !w.history.Dirty,
            "13 undo restores row order after swap");

        w.Replace(new Diagram(), null);
        w.pick = new Pick();
        w.Run("up");
        w.Run("down");
        Check(w.Doc.Rows.Count == 0 && !w.history.Dirty && !w.history.CanUndo,
            "13 up and down are no-ops on an empty diagram");

        w.Replace(new Diagram(), null);
        var only = Edit.Add(w.Doc, RowKind.Signal);
        w.pick = new Pick(Part.Row, only.Id);
        w.Run("up");
        w.Run("down");
        Check(w.Doc.Rows.Count == 1 && w.Doc.Rows[0].Id == only.Id && w.pick.RowId == only.Id &&
            !w.history.Dirty && !w.history.CanUndo,
            "13 single row up and down are no-ops");

        w.Replace(Projects.Example(), null);
        var moved = w.Doc.Rows[1].Id;
        w.pick = new Pick(Part.Row, moved);
        w.Run("up");
        Check(w.Doc.Rows[0].Id == moved && w.pick.Part == Part.Row && w.pick.RowId == moved,
            "13 selection follows the swapped row by Id");
    }

    static void ChangeRollback(MainWindow w)
    {
        w.Replace(Projects.Example(), null);
        var original = w.Doc.Rows.Select(r => r.Id).ToArray();
        bool threw = false;
        try
        {
            w.Change(() =>
            {
                w.Doc.Rows.RemoveAt(0);
                w.Doc.Duration = 99;
                throw new InvalidOperationException("change-failure");
            });
        }
        catch (InvalidOperationException) { threw = true; }
        Check(threw, "13 Change rethrows edit failure");
        Check(w.Doc.Rows.Select(r => r.Id).SequenceEqual(original) && w.Doc.Duration == 20 &&
            !w.history.Dirty && !w.history.CanUndo && !w.history.CanRedo,
            "13 failed Change restores document and undo stack");

        var dir = Directory.CreateDirectory(Path.Combine("artifacts", "change-" + Guid.NewGuid().ToString("N")));
        try
        {
            string file = Path.Combine(dir.FullName, "after-failure.wsketch");
            Projects.Save(w.Doc, file);
            var saved = Projects.Load(file);
            Check(saved.Rows.Select(r => r.Id).SequenceEqual(original) && saved.Duration == 20,
                "13 saving after failed Change has no partial edits");
        }
        finally { try { dir.Delete(true); } catch { } }

        w.Replace(Projects.Example(), null);
        w.Change(() => w.Doc.Duration = 30);
        Check(w.history.CanUndo && w.history.Dirty, "13 valid Change is recorded");
        var afterValid = w.Doc.Rows.Select(r => r.Id).ToArray();
        threw = false;
        try
        {
            w.Change(() =>
            {
                w.Doc.Rows.Clear();
                throw new InvalidOperationException("change-failure-2");
            });
        }
        catch (InvalidOperationException) { threw = true; }
        Check(threw && w.Doc.Duration == 30 && w.Doc.Rows.Select(r => r.Id).SequenceEqual(afterValid) &&
            w.history.CanUndo && w.history.Dirty && !w.history.CanRedo,
            "13 failed Change preserves earlier history");
        w.Run("undo");
        Check(w.Doc.Duration == 20 && !w.history.Dirty && !w.history.CanUndo,
            "13 undo still works after failed Change");
    }
}
