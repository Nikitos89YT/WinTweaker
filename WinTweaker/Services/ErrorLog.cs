using System.IO;
using System.Windows;

namespace WinTweaker.Services;

// Never persist messages, paths, request bodies, arguments or exception stacks.
internal static class ErrorLog
{
    internal const int Limit = 256 * 1024;
    private static readonly object Gate = new();
    private static string Current => Path.Combine(SettingsService.SettingsDirectory, "errors.log");
    private static string Previous => Current + ".1";

    internal static void Attach(Application app)
    {
        app.DispatcherUnhandledException += (_, e) => Write("UI", nameof(App), e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => {
            if (e.ExceptionObject is Exception ex) Write("Runtime", nameof(App), ex);
        };
        TaskScheduler.UnobservedTaskException += (_, e) => Write("Task", nameof(App), e.Exception);
    }

    internal static void Write(string category, string source, Exception? ex)
    {
        try
        {
            var reason = ex switch
            {
                UnauthorizedAccessException => "Access denied",
                System.Net.Http.HttpRequestException => "Network request failed",
                OperationCanceledException or TimeoutException => "Timeout or cancellation",
                InvalidDataException or System.Text.Json.JsonException => "Invalid data",
                IOException => "File or device unavailable",
                _ => "Operation failed"
            };
            // Only code constants are accepted for category/source.
            var detail = ex == null ? "Error dialog" : $"{ex.GetType().Name} 0x{ex.HResult:X8}";
            var line = $"{DateTimeOffset.Now:O} | {MainWindow.Product} | {category} | {source} | {reason} | {detail}\r\n";
            lock (Gate)
            {
                Directory.CreateDirectory(SettingsService.SettingsDirectory);
                if (File.Exists(Current) && new FileInfo(Current).Length + System.Text.Encoding.UTF8.GetByteCount(line) > Limit)
                    File.Move(Current, Previous, true);
                File.AppendAllText(Current, line);
            }
        }
        catch { /* Logging cannot be allowed to mask the original failure. */ }
    }

    internal static string Read()
    {
        lock (Gate)
        {
            return string.Concat(new[]{ Previous, Current }.Where(File.Exists).Select(path =>
            {
                using var file = File.OpenRead(path);
                if (file.Length > Limit) throw new InvalidDataException();
                using var reader = new StreamReader(file);
                return reader.ReadToEnd();
            }));
        }
    }

    internal static void Clear()
    {
        lock (Gate)
        {
            if (!Directory.Exists(SettingsService.SettingsDirectory)) return;
            File.Delete(Previous);
            File.Delete(Current);
        }
    }
}
