using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace WaveSketch;

internal readonly record struct CrashReport(bool First, string? Log);

// Catches exceptions that escape the UI, background threads and tasks, writes
// them to the daily log and tells the user where the log is.
internal static class CrashGuard
{
    const int MaxNotifications = 3;
    static readonly object Sync = new();
    static readonly HashSet<string> Seen = [];
    static int notifications;

    internal static Action<string, string?> Notify = DefaultNotify;
    internal static Action<string> Status = DefaultStatus;

    internal static bool Installed { get; private set; }

    internal static void Install(Application app)
    {
        if (Installed) return;
        Installed = true;
        app.DispatcherUnhandledException += OnDispatcherUnhandled;
        AppDomain.CurrentDomain.UnhandledException += OnAppDomainUnhandled;
        TaskScheduler.UnobservedTaskException += OnUnobservedTask;
    }

    internal static void OnDispatcherUnhandled(object? sender, DispatcherUnhandledExceptionEventArgs e)
    {
        // Keep the window alive; the user is told where the log is instead.
        e.Handled = true;
        Report("界面", e.Exception);
    }

    internal static void OnAppDomainUnhandled(object? sender, UnhandledExceptionEventArgs e)
    {
        // The process is already going down when IsTerminating is set; writing
        // the log is all that can be done, so skip the dialog.
        var exception = e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString() ?? "");
        Report("后台", exception, notify: !e.IsTerminating);
    }

    internal static void OnUnobservedTask(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        e.SetObserved();
        var report = Report("任务", e.Exception, notify: false);
        if (!report.First) return;
        Status(report.Log == null ? Describe(e.Exception, null) : Lang.T("发生错误，日志：{0}", report.Log));
    }

    // Reports the first occurrence of an error signature. Repeats return
    // First=false so a broken paint loop cannot flood the log or dialogs.
    internal static CrashReport Report(string source, Exception exception, bool notify = true)
    {
        string signature = $"{source}|{exception.GetType().FullName}|{exception.Message}";
        lock (Sync)
            if (!Seen.Add(signature)) return new CrashReport(false, null);
        string? log = AppLog.Write(source, exception);
        if (notify)
        {
            bool allowed;
            lock (Sync) allowed = ++notifications <= MaxNotifications;
            if (allowed) Alert(Describe(exception, log), log);
        }
        return new CrashReport(true, log);
    }

    internal static string Describe(Exception exception, string? log) =>
        log == null
            ? Lang.T("发生错误：{0}", exception.Message)
            : Lang.T("发生错误：{0}\n日志已写入：{1}", exception.Message, log);

    static void Alert(string message, string? log)
    {
        try { Notify(message, log); } catch { }
    }

    static void DefaultNotify(string message, string? log)
    {
        try
        {
            var app = Application.Current;
            if (app?.Dispatcher is not { } dispatcher) return;
            void Show()
            {
                var window = app.Windows.OfType<MainWindow>().FirstOrDefault();
                if (window != null)
                {
                    window.Info(log == null ? message : Lang.T("发生错误，日志：{0}", log));
                    MessageBox.Show(window, message, Lang.T("发生错误"), MessageBoxButton.OK, MessageBoxImage.Error);
                }
                else
                    MessageBox.Show(message, Lang.T("发生错误"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
            dispatcher.BeginInvoke(new Action(Show));
        }
        catch { }
    }

    static void DefaultStatus(string message)
    {
        try
        {
            var app = Application.Current;
            if (app?.Dispatcher is not { } dispatcher) return;
            void Show()
            {
                var window = app.Windows.OfType<MainWindow>().FirstOrDefault();
                window?.Info(message);
            }
            if (dispatcher.CheckAccess()) Show();
            else dispatcher.BeginInvoke(new Action(Show));
        }
        catch { }
    }
}
