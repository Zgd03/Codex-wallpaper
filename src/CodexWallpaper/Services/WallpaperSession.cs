using System.ComponentModel;
using System.Runtime.InteropServices;
using CodexWallpaper.Interop;
using CodexWallpaper.Models;
using CodexWallpaper.Views;

namespace CodexWallpaper.Services;

internal sealed class WallpaperSession : IDisposable
{
    private readonly TargetWindow _target;
    private readonly AppSettings _settings;
    private readonly RecoveryStore _recovery;
    private readonly AppLogger _logger;
    private readonly Action<WallpaperSession, string> _failure;
    private readonly WallpaperWindow _window;
    private RecoveryEntry? _entry;
    private bool _active;
    private bool _disposed;

    public WallpaperSession(
        TargetWindow target,
        AppSettings settings,
        RecoveryStore recovery,
        AppLogger logger,
        Action<WallpaperSession, string> failure)
    {
        _target = target;
        _settings = settings;
        _recovery = recovery;
        _logger = logger;
        _failure = failure;
        _window = new WallpaperWindow();
        _window.MediaReady += OnMediaReady;
        _window.MediaFailed += OnMediaFailed;
    }

    public IntPtr TargetHandle => _target.Hwnd;
    public bool IsActive => _active;

    public void Start() => _window.BeginLoad(_settings);

    public bool Sync(bool globallyPaused)
    {
        if (_disposed || !CodexWindowFinder.TryMatch(_target.Hwnd, _target.ProcessId, out _))
        {
            return false;
        }

        if (!_active)
        {
            return true;
        }

        if (!SyncPosition(true))
        {
            return false;
        }

        var focused = NativeMethods.GetForegroundWindow() == _target.Hwnd;
        var shouldPlay = !globallyPaused && (!_settings.Video.PauseWhenUnfocused || focused);
        _window.SetPlayback(shouldPlay);
        return true;
    }

    public bool SyncPosition(bool ensureZOrder = false)
    {
        if (_disposed ||
            !NativeMethods.IsWindow(_target.Hwnd) ||
            NativeMethods.GetProcessId(_target.Hwnd) != _target.ProcessId)
        {
            return false;
        }

        if (!_active)
        {
            return true;
        }

        var targetHidden = !NativeMethods.IsWindowVisible(_target.Hwnd) || NativeMethods.IsIconic(_target.Hwnd);
        if (targetHidden || !NativeMethods.TryGetVisibleBounds(_target.Hwnd, out var bounds))
        {
            _window.HideWallpaper();
            return true;
        }

        _window.PositionBehind(_target.Hwnd, bounds, ensureZOrder);
        return true;
    }

    public void UpdateOpacity(double opacity)
    {
        if (!_active || _disposed)
        {
            return;
        }

        var alpha = ToAlpha(opacity);
        var colorKey = _entry?.OriginalColorKey ?? 0;
        var flags = (_entry?.OriginalFlags ?? 0) | NativeMethods.LwaAlpha;
        if (!NativeMethods.SetLayeredWindowAttributes(_target.Hwnd, colorKey, alpha, flags))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "无法更新 Codex 透明度。");
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        RestoreTarget();
        _window.MediaReady -= OnMediaReady;
        _window.MediaFailed -= OnMediaFailed;
        _window.CloseWallpaper();
    }

    internal static byte ToAlpha(double opacity) =>
        (byte)Math.Clamp((int)Math.Round(Math.Clamp(opacity, 0.65, 0.95) * 255), 0, 255);

    private void OnMediaReady(object? sender, EventArgs args)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            if (!CodexWindowFinder.TryMatch(_target.Hwnd, _target.ProcessId, out _) ||
                !NativeMethods.TryGetVisibleBounds(_target.Hwnd, out var bounds))
            {
                throw new InvalidOperationException("目标 Codex 窗口已不可用。");
            }

            _window.ShowBehind(_target.Hwnd, bounds);
            ApplyTransparency();
            _active = true;
            Sync(false);
            _logger.Info($"已绑定 Codex 窗口 {_target.Hwnd.ToInt64()}。");
        }
        catch (Exception ex)
        {
            OnFailure($"应用壁纸失败：{ex.Message}");
        }
    }

    private void OnMediaFailed(object? sender, string message) => OnFailure(message);

    private void ApplyTransparency()
    {
        var originalStyle = NativeMethods.GetExtendedStyle(_target.Hwnd);
        var hadLayered = (originalStyle & NativeMethods.WsExLayered) != 0;
        uint colorKey = 0;
        byte alpha = 255;
        uint flags = 0;

        if (hadLayered && !NativeMethods.GetLayeredWindowAttributes(_target.Hwnd, out colorKey, out alpha, out flags))
        {
            throw new Win32Exception(
                Marshal.GetLastPInvokeError(),
                "Codex 已使用无法安全读取的透明窗口模式，已拒绝覆盖。请关闭其他透明化工具后重试。");
        }

        _entry = new RecoveryEntry
        {
            Hwnd = _target.Hwnd.ToInt64(),
            ProcessId = _target.ProcessId,
            OriginalExStyle = originalStyle,
            HadLayeredStyle = hadLayered,
            OriginalColorKey = colorKey,
            OriginalAlpha = alpha,
            OriginalFlags = flags
        };

        _recovery.Add(_entry);
        try
        {
            NativeMethods.SetExtendedStyle(_target.Hwnd, originalStyle | NativeMethods.WsExLayered);
            var newFlags = flags | NativeMethods.LwaAlpha;
            if (!NativeMethods.SetLayeredWindowAttributes(
                    _target.Hwnd,
                    colorKey,
                    ToAlpha(_settings.Opacity),
                    newFlags))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "无法设置 Codex 透明度。");
            }

            NativeMethods.RefreshFrame(_target.Hwnd);
        }
        catch
        {
            WindowRecovery.TryRestore(_entry, _logger);
            _recovery.Remove(_target.Hwnd);
            _entry = null;
            throw;
        }
    }

    private void RestoreTarget()
    {
        if (_entry is null)
        {
            return;
        }

        WindowRecovery.TryRestore(_entry, _logger);
        _recovery.Remove(_target.Hwnd);
        _entry = null;
        _active = false;
    }

    private void OnFailure(string message)
    {
        if (_disposed)
        {
            return;
        }

        RestoreTarget();
        _failure(this, message);
    }
}
