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
    }
}
