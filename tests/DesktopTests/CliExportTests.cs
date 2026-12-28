using System.Diagnostics;
using System.IO;
using System.Text;
using WaveSketch;

internal static class CliExportTests
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }

    sealed record CliResult(int ExitCode, string StdOut, string StdErr);

    static string Host
    {
        get
        {
            string? root = Environment.GetEnvironmentVariable("DOTNET_ROOT");
            if (!string.IsNullOrEmpty(root))
            {
                string exe = Path.Combine(root, "dotnet.exe");
                if (File.Exists(exe)) return exe;
            }
            return "dotnet";
        }
    }

    static CliResult Cli(params string[] args)
    {
        string dll = Path.Combine(AppContext.BaseDirectory, "WaveSketch.dll");
        var start = new ProcessStartInfo(Host)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        start.ArgumentList.Add(dll);
        foreach (string arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        process.StandardInput.Close();
        string stdout = process.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        if (!process.WaitForExit(30000))
        {
            process.Kill(true);
            throw new TimeoutException("CLI did not exit: " + string.Join(' ', args));
        }
        return new CliResult(process.ExitCode, stdout, stderr);
    }

    static int TempFiles(string dir) => Directory.GetFiles(dir, "*.tmp").Length;

    internal static void Run()
    {
        var dir = Directory.CreateDirectory(Path.Combine("artifacts", "cli-" + Guid.NewGuid().ToString("N")));
        try
        {
            string source = Path.Combine(dir.FullName, "示例 工程.wsketch");
            Projects.Save(Projects.Example(), source);
            string png = Path.Combine(dir.FullName, "out.png");
            string svg = Path.Combine(dir.FullName, "out.svg");
            string pdf = Path.Combine(dir.FullName, "out.pdf");

            foreach (string[] bad in new[] { new[] { "--export" }, new[] { "--export", source } })
            {
                var result = Cli(bad);
                Check(result.ExitCode == 2 && result.StdErr.Contains("--export") &&
                    result.StdErr.Contains("区分大小写") && result.StdOut.Length == 0,
                    "14 missing export arguments print usage and exit 2");
            }

            var extra = Cli("--export", source, png, "多余参数");
            Check(extra.ExitCode == 2 && extra.StdErr.Contains("--export") && !File.Exists(png),
                "14 extra export arguments print usage and exit 2");

            string missingDest = Path.Combine(dir.FullName, "missing.png");
            var missing = Cli("--export", Path.Combine(dir.FullName, "不存在.wsketch"), missingDest);
            string missingLine = missing.StdErr.Trim();
            Check(missing.ExitCode == 3 && missing.StdOut.Length == 0 &&
                missingLine.StartsWith("导出失败：") && missingLine.Contains("FileNotFoundException") &&
                !missingLine.Contains('\n') && !missingLine.Contains('\r') && !missingLine.Contains("   at "),
                "14 missing source prints one-line Chinese error and exits 3");
            Check(!File.Exists(missingDest) && TempFiles(dir.FullName) == 0,
                "14 missing source creates no output or temp file");

            string badSource = Path.Combine(dir.FullName, "坏颜色.wsketch");
            File.WriteAllText(badSource, File.ReadAllText(source).Replace("#10786A", "not-a-color"));
            string original = Path.Combine(dir.FullName, "original.png");
            File.WriteAllText(original, "ORIGINAL");
            var invalid = Cli("--export", badSource, original);
            string invalidLine = invalid.StdErr.Trim();
            Check(invalid.ExitCode == 3 && invalidLine.Contains("InvalidDataException") &&
                invalidLine.Contains("颜色格式无效") && !invalidLine.Contains('\n'),
                "14 invalid color prints one-line Chinese error and exits 3");
            Check(File.ReadAllText(original) == "ORIGINAL" && TempFiles(dir.FullName) == 0,
                "14 invalid color keeps the original target untouched");

            string blocked = Path.Combine(dir.FullName, "blocked");
            File.WriteAllText(blocked, "KEEP");
            string blockedTarget = Path.Combine(blocked, "out.png");
            var unwritable = Cli("--export", source, blockedTarget);
            Check(unwritable.ExitCode == 3 && unwritable.StdErr.Contains("DirectoryNotFoundException") &&
                !unwritable.StdErr.Contains("   at "),
                "14 unwritable target directory fails with exit 3");
            Check(File.ReadAllText(blocked) == "KEEP" && !File.Exists(blockedTarget) && TempFiles(dir.FullName) == 0,
                "14 unwritable target directory leaves no output or temp file");

            string asDirectory = Path.Combine(dir.FullName, "folder.png");
            Directory.CreateDirectory(asDirectory);
            var moveFailed = Cli("--export", source, asDirectory);
            Check(moveFailed.ExitCode == 3 && Directory.Exists(asDirectory) && TempFiles(dir.FullName) == 0,
                "14 failed move onto a directory keeps the directory and removes the temp file");

            foreach (string ext in new[] { "png", "svg", "pdf" })
            {
                string dest = Path.Combine(dir.FullName, "locked." + ext);
                File.WriteAllText(dest, "ORIGINAL-" + ext);
                CliResult locked;
                using (var hold = new FileStream(dest, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    locked = Cli("--export", source, dest);
                Check(locked.ExitCode == 3 &&
                    (locked.StdErr.Contains("IOException") || locked.StdErr.Contains("UnauthorizedAccessException")),
                    "14 locked " + ext + " target fails with exit 3");
                Check(File.ReadAllText(dest) == "ORIGINAL-" + ext && TempFiles(dir.FullName) == 0,
                    "14 locked " + ext + " target keeps its original content");
            }

            foreach (string ext in new[] { "png", "svg", "pdf" })
            {
                string dest = ext switch { "png" => png, "svg" => svg, _ => pdf };
                File.WriteAllText(dest, "OLD");
                var result = Cli("--export", source, dest);
                Check(result.ExitCode == 0 && result.StdOut.Length == 0 && result.StdErr.Length == 0 &&
                    File.Exists(dest) && new FileInfo(dest).Length > 500 && TempFiles(dir.FullName) == 0,
                    "14 export " + ext + " succeeds and replaces the old target");
            }
            byte[] pngBytes = File.ReadAllBytes(png);
            Check(pngBytes[0] == 0x89 && pngBytes[1] == (byte)'P' && pngBytes[2] == (byte)'N' && pngBytes[3] == (byte)'G',
                "14 CLI PNG signature");
            string svgText = File.ReadAllText(svg);
            Check(svgText.Contains("<svg") && svgText.Contains("<path"), "14 CLI SVG keeps vector paths");
            byte[] pdfBytes = File.ReadAllBytes(pdf);
            Check(pdfBytes[0] == (byte)'%' && pdfBytes[1] == (byte)'P' && pdfBytes[2] == (byte)'D' && pdfBytes[3] == (byte)'F',
                "14 CLI PDF header");

            string unsupported = Path.Combine(dir.FullName, "out.bmp");
            File.WriteAllText(unsupported, "KEEP");
            var badFormat = Cli("--export", source, unsupported);
            Check(badFormat.ExitCode == 3 && badFormat.StdErr.Contains("ArgumentException") &&
                File.ReadAllText(unsupported) == "KEEP" && TempFiles(dir.FullName) == 0,
                "14 unsupported format keeps the target untouched");
        }
        finally
        {
            try { dir.Delete(true); } catch { }
        }
    }
}
