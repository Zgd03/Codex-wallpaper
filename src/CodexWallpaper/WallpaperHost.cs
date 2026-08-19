using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using CodexWallpaper.Services;

namespace CodexWallpaper;

internal sealed class WallpaperHost : IDisposable
{
    private readonly System.Windows.Application _application;
    private readonly HostIpcService _ipc;
    private readonly AppLogger _logger;
    private readonly SettingsService _settings;
    private readonly RecoveryStore _recovery;
    private readonly WallpaperManager _manager;
    private HostSnapshot _snapshot = HostSnapshot.Starting;
    private bool _exiting;

    public WallpaperHost(
        System.Windows.Application application,
        HostIpcService ipc,
        AppLogger logger)
    {
        _application = application;
        _ipc = ipc;
        _logger = logger;
        _settings = new SettingsService(logger);
        _recovery = new RecoveryStore(AppPaths.RecoveryFile, logger);
        _recovery.RestoreAllAndClear();
        _manager = new WallpaperManager(application.Dispatcher, _settings.Current, _recovery, logger);
        _manager.StatusChanged += Manager_StatusChanged;
    }

    public void Start()
    {
        SpawnWatchdog();
        _manager.Start();
        _ipc.CommandReceived = HandleCommand;
        _ipc.StartServer();
        _logger.Info("后台壁纸宿主已启动。");
    }

    public void Quit()
    {
        if (_exiting)
        {
            return;
        }

        _exiting = true;
        _logger.Info("后台宿主正在退出并恢复 Codex 窗口。");
        _ipc.CommandReceived = null;
        _manager.StatusChanged -= Manager_StatusChanged;
        _manager.RestoreAndStop();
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

    private string HandleCommand(string command)
    {
        if (!_application.Dispatcher.CheckAccess())
        {
            return _application.Dispatcher.Invoke(() => HandleCommand(command));
        }

        try
        {
            switch (command.Trim().ToLowerInvariant())
            {
                case "reload":
                    _manager.ApplySettings(_settings.Reload());
                    break;
                case "toggle-pause":
                    _manager.SetPaused(!_manager.IsPaused);
                    break;
                case "toggle-restore":
                    if (_manager.IsTemporarilyRestored)
                    {
                        _manager.ResumeAfterRestore();
                    }
                    else
                    {
                        _manager.RestoreTemporarily();
                    }
                    break;
                case "restore":
                    _manager.RestoreTemporarily();
                    break;
                case "shutdown":
                    _application.Dispatcher.BeginInvoke(DispatcherPriority.Background, Quit);
                    break;
            }
        }
        catch (Exception ex)
        {
            _logger.Error($"处理后台命令失败：{command}", ex);
            _snapshot = _snapshot with { Message = ex.Message, IsError = true };
        }

        return HostProtocol.Serialize(CurrentSnapshot());
    }

    private HostSnapshot CurrentSnapshot() => _snapshot with
    {
        IsPaused = _manager.IsPaused,
        IsTemporarilyRestored = _manager.IsTemporarilyRestored
    };

    private void Manager_StatusChanged(object? sender, WallpaperStatus status)
    {
        _snapshot = new HostSnapshot(
            status.BoundWindows,
            status.Message,
            status.IsError,
            _manager.IsPaused,
            _manager.IsTemporarilyRestored);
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
