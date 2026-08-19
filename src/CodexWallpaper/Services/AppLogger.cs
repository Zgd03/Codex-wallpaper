namespace CodexWallpaper.Services;

internal sealed class AppLogger
{
    private readonly object _gate = new();
    private readonly string _logPath;

    public AppLogger()
    {
        AppPaths.EnsureCreated();
        _logPath = Path.Combine(AppPaths.LogDirectory, $"app-{DateTime.Now:yyyyMMdd}.log");
        CleanupOldLogs();
    }

    public void Info(string message) => Write("INFO", message);
    public void Error(string message, Exception? exception = null) =>
        Write("ERROR", exception is null ? message : $"{message} | {exception}");

    private void Write(string level, string message)
    {
        var safe = message.Replace("\r", " ").Replace("\n", " ");
        lock (_gate)
        {
            File.AppendAllText(_logPath, $"{DateTimeOffset.Now:O} [{level}] {safe}{Environment.NewLine}");
        }
    }

    private static void CleanupOldLogs()
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(AppPaths.LogDirectory, "app-*.log"))
            {
                if (File.GetLastWriteTimeUtc(file) < DateTime.UtcNow.AddDays(-7))
                {
                    File.Delete(file);
                }
            }
        }
        catch
        {
            // Logging must never stop startup.
        }
    }
}

