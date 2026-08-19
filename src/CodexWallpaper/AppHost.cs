using System.Diagnostics;
using System.Windows;
using CodexWallpaper.Models;
using CodexWallpaper.Services;
using CodexWallpaper.Views;

namespace CodexWallpaper;

internal sealed class AppHost : IDisposable
{
    private readonly System.Windows.Application _application;
    private readonly SingleInstanceService _singleInstance;
    private readonly AppLogger _logger;
    private readonly SettingsService _settings;
    private readonly StartupManager _startup = new();
    private readonly RecoveryStore _recovery;
    private readonly WallpaperManager _manager;
    private readonly SettingsWindow _settingsWindow;
    private TrayService? _tray;
    private bool _exiting;

    public AppHost(
        System.Windows.Application application,
        SingleInstanceService singleInstance,
        AppLogger logger)
    {
        _application = application;
        _singleInstance = singleInstance;
        _logger = logger;
        _settings = new SettingsService(logger);

        var launchAtLogin = _startup.IsEnabled();
        if (_settings.Current.LaunchAtLogin != launchAtLogin)
        {
            _settings.Save(_settings.Current with { LaunchAtLogin = launchAtLogin });
        }

        _recovery = new RecoveryStore(AppPaths.RecoveryFile, logger);
        _recovery.RestoreAllAndClear();
        _manager = new WallpaperManager(application.Dispatcher, _settings.Current, _recovery, logger);
        _settingsWindow = new SettingsWindow(_settings.Current, ApplySettingsFromWindow, RestoreTemporarily);
        _manager.StatusChanged += Manager_StatusChanged;
    }

    public void Start(bool background)
    {
        SpawnWatchdog();
        _tray = new TrayService(
            ShowSettings,
            ToggleEnabled,
            TogglePause,
            ToggleRestore,
            ToggleStartup,
            Quit);
        _singleInstance.CommandReceived += OnExternalCommand;
        _singleInstance.StartServer();
        _manager.Start();
        _tray.Update(_settings.Current, _manager);
        if (!background)
        {
            ShowSettings();
        }

        _logger.Info("Codex Wallpaper 已启动。");
    }

    public void ShowSettings() => _settingsWindow.ShowAndActivate();

    public void Quit()
    {
        if (_exiting)
        {
            return;
        }

        _exiting = true;
        _logger.Info("正在退出并恢复 Codex 窗口。");
        _singleInstance.CommandReceived -= OnExternalCommand;
        _manager.StatusChanged -= Manager_StatusChanged;
        _manager.RestoreAndStop();
        _settingsWindow.CloseForExit();
        _tray?.Dispose();
        _tray = null;
        _application.Shutdown();
    }

    public void Dispose()
    {
        if (!_exiting)
        {
            Quit();
        }

        _manager.Dispose();
    }

    private string? ApplySettingsFromWindow(AppSettings proposed)
    {
        try
        {
            var normalized = proposed.Normalize();
            _startup.SetEnabled(normalized.LaunchAtLogin);
            normalized = _settings.Save(normalized);
            _manager.ApplySettings(normalized);
            _settingsWindow.LoadSettings(normalized);
            _tray?.Update(normalized, _manager);
            return null;
        }
        catch (Exception ex)
        {
            _logger.Error("应用设置失败。", ex);
            return $"应用设置失败：{ex.Message}";
        }
    }

    private void ToggleEnabled()
    {
        var updated = _settings.Save(_settings.Current with { Enabled = !_settings.Current.Enabled });
        _manager.ApplySettings(updated);
        _settingsWindow.LoadSettings(updated);
        _tray?.Update(updated, _manager);
    }

    private void TogglePause()
    {
        _manager.SetPaused(!_manager.IsPaused);
        _tray?.Update(_settings.Current, _manager);
    }

    private void ToggleRestore()
    {
        if (_manager.IsTemporarilyRestored)
        {
            _manager.ResumeAfterRestore();
        }
        else
        {
            RestoreTemporarily();
        }

        _tray?.Update(_settings.Current, _manager);
    }

    private void RestoreTemporarily()
    {
        _manager.RestoreTemporarily();
        _tray?.Update(_settings.Current, _manager);
    }

    private void ToggleStartup()
    {
        try
        {
            var enabled = !_settings.Current.LaunchAtLogin;
            _startup.SetEnabled(enabled);
            var updated = _settings.Save(_settings.Current with { LaunchAtLogin = enabled });
            _settingsWindow.LoadSettings(updated);
            _tray?.Update(updated, _manager);
        }
        catch (Exception ex)
        {
            _logger.Error("修改开机启动失败。", ex);
            System.Windows.MessageBox.Show(
                _settingsWindow,
                $"修改开机启动失败：{ex.Message}",
                "Codex Wallpaper",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void OnExternalCommand(string command)
    {
        _application.Dispatcher.BeginInvoke(() =>
        {
            if (string.Equals(command, "shutdown", StringComparison.OrdinalIgnoreCase))
            {
                Quit();
            }
            else
            {
                ShowSettings();
            }
        });
    }

    private void Manager_StatusChanged(object? sender, WallpaperStatus status)
    {
        _settingsWindow.SetStatus(status);
        _tray?.Update(_settings.Current, _manager, status);
    }

    private void SpawnWatchdog()
    {
        try
        {
            var executable = Environment.ProcessPath
                ?? throw new InvalidOperationException("无法确定程序路径。");
            var startInfo = new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = AppContext.BaseDirectory
            };
            startInfo.ArgumentList.Add("--watchdog");
            startInfo.ArgumentList.Add(Environment.ProcessId.ToString());
            startInfo.ArgumentList.Add(AppPaths.RecoveryFile);
            Process.Start(startInfo);
        }
        catch (Exception ex)
        {
            _logger.Error("watchdog 启动失败；正常退出时仍会恢复窗口。", ex);
        }
    }
}

