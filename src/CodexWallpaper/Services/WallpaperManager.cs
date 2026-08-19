using System.Windows.Threading;
using System.Windows.Media;
using System.Collections.Concurrent;
using CodexWallpaper.Interop;
using CodexWallpaper.Models;

namespace CodexWallpaper.Services;

internal sealed class WallpaperStatus : EventArgs
{
    public WallpaperStatus(int boundWindows, string message, bool isError = false)
    {
        BoundWindows = boundWindows;
        Message = message;
        IsError = isError;
    }

    public int BoundWindows { get; }
    public string Message { get; }
    public bool IsError { get; }
}

internal sealed class WallpaperManager : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly CodexWindowFinder _finder;
    private readonly RecoveryStore _recovery;
    private readonly AppLogger _logger;
    private readonly DispatcherTimer _timer;
    private readonly Dictionary<long, WallpaperSession> _sessions = [];
    private readonly ConcurrentDictionary<long, byte> _trackedHandles = new();
    private readonly ConcurrentDictionary<long, byte> _pendingPositionSync = new();
    private AppSettings _settings;
    private string? _mediaFailure;
    private bool _globallyPaused;
    private bool _temporarilyRestored;
    private bool _reconcileQueued;
    private int _positionSyncQueued;
    private long _movingHandle;
    private bool _motionTracking;

    public WallpaperManager(
        Dispatcher dispatcher,
        AppSettings settings,
        RecoveryStore recovery,
        AppLogger logger)
    {
        _dispatcher = dispatcher;
        _settings = settings;
        _recovery = recovery;
        _logger = logger;
        _finder = new CodexWindowFinder();
        _finder.WindowChanged += OnWindowChanged;
        _timer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Reconcile(), dispatcher);
    }

    public event EventHandler<WallpaperStatus>? StatusChanged;

    public bool IsPaused => _globallyPaused;
    public bool IsTemporarilyRestored => _temporarilyRestored;

    public void Start()
    {
        _finder.Start();
        _timer.Start();
        Reconcile();
    }

    public void ApplySettings(AppSettings settings)
    {
        var onlyOpacityChanged = _settings with { Opacity = settings.Opacity } == settings &&
                                 _settings.Opacity != settings.Opacity;
        _settings = settings;
        _mediaFailure = null;
        _temporarilyRestored = false;

        if (onlyOpacityChanged)
        {
            foreach (var session in _sessions.Values)
            {
                session.UpdateOpacity(settings.Opacity);
            }

            PublishStatus();
            return;
        }

        StopAll();
        Reconcile();
    }

    public void SetPaused(bool paused)
    {
        _globallyPaused = paused;
        Reconcile();
    }

    public void RestoreTemporarily()
    {
        _temporarilyRestored = true;
        StopAll();
        PublishStatus("已临时恢复 Codex 原貌。", false);
    }

    public void ResumeAfterRestore()
    {
        _temporarilyRestored = false;
        _mediaFailure = null;
        Reconcile();
    }

    public void RestoreAndStop()
    {
        _timer.Stop();
        StopMotionTrackingCore();
        StopAll();
        _recovery.RestoreAllAndClear();
    }

    public void Dispose()
    {
        RestoreAndStop();
        _finder.Dispose();
    }

    private void QueueReconcile()
    {
        if (_reconcileQueued)
        {
            return;
        }

        _reconcileQueued = true;
        _dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _reconcileQueued = false;
            Reconcile();
        });
    }

    private void OnWindowChanged(object? sender, CodexWindowChangedEventArgs args)
    {
        switch (args.Kind)
        {
            case WindowChangeKind.Location:
                QueuePositionSync(args.Hwnd);
                break;
            case WindowChangeKind.MoveSizeStart:
                if (_trackedHandles.ContainsKey(args.Hwnd.ToInt64()))
                {
                    _dispatcher.BeginInvoke(DispatcherPriority.Send, () => StartMotionTracking(args.Hwnd));
                }
                break;
            case WindowChangeKind.MoveSizeEnd:
                QueuePositionSync(args.Hwnd);
                if (_trackedHandles.ContainsKey(args.Hwnd.ToInt64()))
                {
                    _dispatcher.BeginInvoke(DispatcherPriority.Background, () => StopMotionTracking(args.Hwnd));
                }
                break;
            default:
                QueueReconcile();
                break;
        }
    }

    private void QueuePositionSync(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !_trackedHandles.ContainsKey(hwnd.ToInt64()))
        {
            return;
        }

        _pendingPositionSync[hwnd.ToInt64()] = 0;
        if (Interlocked.Exchange(ref _positionSyncQueued, 1) != 0)
        {
            return;
        }

        _dispatcher.BeginInvoke(DispatcherPriority.Render, FlushPositionSync);
    }

    private void FlushPositionSync()
    {
        Interlocked.Exchange(ref _positionSyncQueued, 0);
        foreach (var key in _pendingPositionSync.Keys.ToArray())
        {
            _pendingPositionSync.TryRemove(key, out _);
            if (_sessions.TryGetValue(key, out var session) && !session.SyncPosition())
            {
                QueueReconcile();
            }
        }
    }

    private void StartMotionTracking(IntPtr hwnd)
    {
        var key = hwnd.ToInt64();
        if (!_sessions.TryGetValue(key, out var session))
        {
            return;
        }

        _movingHandle = key;
        session.SyncPosition(true);
        if (!_motionTracking)
        {
            CompositionTarget.Rendering += OnRendering;
            _motionTracking = true;
        }
    }

    private void OnRendering(object? sender, EventArgs args) => SyncMovingWindow();

    private void SyncMovingWindow()
    {
        if (_movingHandle == 0 ||
            !_sessions.TryGetValue(_movingHandle, out var session) ||
            !session.SyncPosition())
        {
            StopMotionTrackingCore();
            QueueReconcile();
        }
    }

    private void StopMotionTracking(IntPtr hwnd)
    {
        if (_movingHandle != hwnd.ToInt64())
        {
            return;
        }

        StopMotionTrackingCore();
        QueueReconcile();
    }

    private void StopMotionTrackingCore()
    {
        if (_motionTracking)
        {
            CompositionTarget.Rendering -= OnRendering;
            _motionTracking = false;
        }

        _movingHandle = 0;
    }

    private void Reconcile()
    {
        if (_temporarilyRestored)
        {
            PublishStatus("已临时恢复 Codex 原貌。", false);
            return;
        }

        if (!_settings.Enabled)
        {
            StopAll();
            PublishStatus("壁纸已关闭。", false);
            return;
        }

        if (_mediaFailure is not null)
        {
            StopAll();
            PublishStatus(_mediaFailure, true);
            return;
        }

        if (!MediaHelper.IsReadable(_settings, out var reason))
        {
            StopAll();
            PublishStatus(reason, false);
            return;
        }

        var targets = _finder.FindAll();
        var liveHandles = targets.Select(item => item.Hwnd.ToInt64()).ToHashSet();
        foreach (var stale in _sessions.Keys.Where(key => !liveHandles.Contains(key)).ToArray())
        {
            RemoveSession(stale);
        }

        foreach (var target in targets)
        {
            var key = target.Hwnd.ToInt64();
            if (!_sessions.ContainsKey(key))
            {
                var session = new WallpaperSession(target, _settings, _recovery, _logger, SessionFailed);
                _sessions.Add(key, session);
                _trackedHandles[key] = 0;
                session.Start();
            }
        }

        foreach (var session in _sessions.Values.ToArray())
        {
            if (!session.Sync(_globallyPaused))
            {
                RemoveSession(session.TargetHandle.ToInt64());
            }
        }

        PublishStatus();
    }

    private void SessionFailed(WallpaperSession session, string message)
    {
        _dispatcher.BeginInvoke(() =>
        {
            _mediaFailure = message;
            StopAll();
            PublishStatus(message, true);
        });
    }

    private void StopAll()
    {
        StopMotionTrackingCore();
        _trackedHandles.Clear();
        _pendingPositionSync.Clear();
        foreach (var session in _sessions.Values.ToArray())
        {
            session.Dispose();
        }

        _sessions.Clear();
    }

    private void RemoveSession(long key)
    {
        if (_sessions.Remove(key, out var session))
        {
            _trackedHandles.TryRemove(key, out _);
            session.Dispose();
        }
    }

    private void PublishStatus(string? explicitMessage = null, bool isError = false)
    {
        var active = _sessions.Values.Count(item => item.IsActive);
        var message = explicitMessage ?? (active > 0
            ? $"已绑定 {active} 个 Codex 窗口。"
            : "正在等待 Codex 窗口…");
        StatusChanged?.Invoke(this, new WallpaperStatus(active, message, isError));
    }
}
