using System.Windows;
using System.Windows.Threading;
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
    private readonly SettingsWindow _settingsWindow;
    private readonly DispatcherTimer _statusTimer;
    private TrayService? _tray;
    private HostSnapshot _snapshot = HostSnapshot.Starting;
    private bool _refreshingStatus;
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

        _settingsWindow = new SettingsWindow(_settings.Current, ApplySettingsFromWindow, RestoreTemporarily);
        _statusTimer = new DispatcherTimer(
            TimeSpan.FromSeconds(1),
            DispatcherPriority.Background,
            async (_, _) => await RefreshStatusAsync(),
            application.Dispatcher);
    }

    public void Start()
    {
        _tray = new TrayService(
            ShowSettings,
            ToggleEnabled,
            TogglePause,
            ToggleRestore,
            ToggleStartup,
            ExitController,
            FullyStopAndExit);
        _singleInstance.CommandReceived += OnExternalCommand;
        _singleInstance.StartServer();
        UpdateInterface();
        _statusTimer.Start();
        ShowSettings();
        _ = RefreshStatusAsync();
        _logger.Info("控制界面已启动。");
    }

    public void ShowSettings() => _settingsWindow.ShowAndActivate();

    public void ExitController()
    {
        if (_exiting)
        {
            return;
        }

        _exiting = true;
        _logger.Info("控制界面已退出；后台壁纸继续运行。");
        _statusTimer.Stop();
        _singleInstance.CommandReceived -= OnExternalCommand;
        _settingsWindow.CloseForExit();
        _tray?.Dispose();
        _tray = null;
        _application.Shutdown();
    }

    public void FullyStopAndExit()
    {
        if (_exiting)
        {
            return;
        }

        HostIpcService.SendAsync("shutdown").GetAwaiter().GetResult();
        ExitController();
    }

    public void Dispose()
    {
        if (!_exiting)
        {
            ExitController();
        }
    }

    private string? ApplySettingsFromWindow(AppSettings proposed)
    {
        try
        {
            var normalized = proposed.Normalize();
            _startup.SetEnabled(normalized.LaunchAtLogin);
            normalized = _settings.Save(normalized);
            _settingsWindow.LoadSettings(normalized);

            if (!SendHostCommand("reload", true))
            {
                return "设置已保存，但无法启动后台壁纸宿主。";
            }

            UpdateInterface();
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
        _settingsWindow.LoadSettings(updated);
        SendHostCommand("reload", true);
        UpdateInterface();
    }

    private void TogglePause()
    {
        SendHostCommand("toggle-pause", true);
        UpdateInterface();
    }

    private void ToggleRestore()
    {
        SendHostCommand("toggle-restore", true);
        UpdateInterface();
    }

    private void RestoreTemporarily()
    {
        SendHostCommand("restore", true);
        UpdateInterface();
    }

    private void ToggleStartup()
    {
        try
        {
            var enabled = !_settings.Current.LaunchAtLogin;
            _startup.SetEnabled(enabled);
            var updated = _settings.Save(_settings.Current with { LaunchAtLogin = enabled });
            _settingsWindow.LoadSettings(updated);
            UpdateInterface();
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

    private bool SendHostCommand(string command, bool restartIfMissing)
    {
        var response = HostIpcService.SendAsync(command).GetAwaiter().GetResult();
        if (response is null && restartIfMissing)
        {
            if (!HostIpcService.EnsureHostRunningAsync().GetAwaiter().GetResult())
            {
                return false;
            }

            response = HostIpcService.SendAsync(command).GetAwaiter().GetResult();
        }

        var snapshot = HostProtocol.Deserialize(response);
        if (snapshot is null)
        {
            return false;
        }

        _snapshot = snapshot;
        return true;
    }

    private async Task RefreshStatusAsync()
    {
        if (_refreshingStatus || _exiting)
        {
            return;
        }

        _refreshingStatus = true;
        try
        {
            var response = await HostIpcService.SendAsync("status");
            var snapshot = HostProtocol.Deserialize(response);
            _snapshot = snapshot ?? new HostSnapshot(
                0,
                "后台壁纸宿主未运行。应用设置时会自动重新启动。",
                true,
                false,
                false);
            UpdateInterface();
        }
        finally
        {
            _refreshingStatus = false;
        }
    }

    private void UpdateInterface()
    {
        var status = new WallpaperStatus(_snapshot.BoundWindows, _snapshot.Message, _snapshot.IsError);
        _settingsWindow.SetStatus(status);
        _tray?.Update(
            _settings.Current,
            _snapshot.IsPaused,
            _snapshot.IsTemporarilyRestored,
            status);
    }

    private void OnExternalCommand(string command)
    {
        _application.Dispatcher.BeginInvoke(() =>
        {
            switch (command.Trim().ToLowerInvariant())
            {
                case "quit":
                    ExitController();
                    break;
                case "shutdown":
                    FullyStopAndExit();
                    break;
                default:
                    ShowSettings();
                    break;
            }
        });
    }
}
