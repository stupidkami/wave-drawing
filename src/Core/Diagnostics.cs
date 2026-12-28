using System.Text;

namespace WaveSketch;

// Writes diagnostics to %LOCALAPPDATA%\WaveSketch\logs\<date>.log.
// Logging is best effort: it never throws, so a failure while reporting an
// error cannot mask the original problem or take the application down.
public static class AppLog
{
    static readonly object Sync = new();
    static readonly HashSet<string> Warned = [];

    // Tests can point logs at a temporary folder; null restores the default.
    public static string? LogDirectory { get; set; }

    public static string Folder
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(LogDirectory)) return LogDirectory;
            string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(root)) root = Path.GetTempPath();
            return Path.Combine(root, "WaveSketch", "logs");
        }
    }

    public static string FileFor(DateTime time) => Path.Combine(Folder, $"{time:yyyy-MM-dd}.log");

    public static string? Write(string source, Exception exception) =>
        Append($"[{source}] {exception}");

    public static string? Warn(string source, string message) =>
        Append($"[WARN] [{source}] {message}");

    // Render loops can hit the same bad value every frame; record it only once.
    public static string? WarnOnce(string source, string key, string message)
    {
        lock (Sync)
            if (!Warned.Add(source + "\n" + key)) return null;
        return Warn(source, message);
    }

    static string? Append(string body)
    {
        try
        {
            string path = FileFor(DateTime.Now);
            string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {body}{Environment.NewLine}";
            lock (Sync)
            {
                System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.AppendAllText(path, line, Encoding.UTF8);
            }
            return path;
        }
        catch
        {
            return null;
        }
    }
}
