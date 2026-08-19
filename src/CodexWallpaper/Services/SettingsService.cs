using CodexWallpaper.Models;

namespace CodexWallpaper.Services;

internal sealed class SettingsService
{
    private readonly AppLogger _logger;

    public SettingsService(AppLogger logger)
    {
        _logger = logger;
        Current = Load();
    }

    public AppSettings Current { get; private set; }

    public AppSettings Save(AppSettings value)
    {
        Current = value.Normalize();
        JsonStorage.WriteAtomic(AppPaths.SettingsFile, Current);
        _logger.Info("设置已保存。");
        return Current;
    }

    public AppSettings Reload()
    {
        Current = Load();
        return Current;
    }

    private AppSettings Load()
    {
        try
        {
            return (JsonStorage.Read<AppSettings>(AppPaths.SettingsFile) ?? new AppSettings()).Normalize();
        }
        catch (Exception ex)
        {
            _logger.Error("设置文件损坏，已使用默认配置。", ex);
            return new AppSettings();
        }
    }
}
