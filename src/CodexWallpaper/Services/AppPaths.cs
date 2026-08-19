namespace CodexWallpaper.Services;

internal static class AppPaths
{
    public static string DataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CodexWallpaper");

    public static string SettingsFile { get; } = Path.Combine(DataDirectory, "settings.json");
    public static string RecoveryFile { get; } = Path.Combine(DataDirectory, "recovery.json");
    public static string LogDirectory { get; } = Path.Combine(DataDirectory, "logs");

    public static void EnsureCreated()
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(LogDirectory);
    }
}

