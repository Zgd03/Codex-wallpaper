using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CodexWallpaper.Interop;
using CodexWallpaper.Models;

namespace CodexWallpaper.Views;

internal partial class WallpaperWindow : Window
{
    private AppSettings? _settings;
    private bool _mediaReady;
    private bool _closed;
    private bool _isPlaced;
    private NativeMethods.Rect _lastBounds;

    public WallpaperWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => ConfigureNativeWindow();
        WallpaperVideo.MediaOpened += (_, _) =>
        {
            _mediaReady = true;
            MediaReady?.Invoke(this, EventArgs.Empty);
        };
        WallpaperVideo.MediaEnded += (_, _) =>
        {
            if (_settings?.Video.Loop == true)
            {
                WallpaperVideo.Position = TimeSpan.Zero;
                WallpaperVideo.Play();
            }
            else
            {
                WallpaperVideo.Pause();
            }
        };
        WallpaperVideo.MediaFailed += (_, args) =>
            MediaFailed?.Invoke(this, args.ErrorException?.Message ?? "Windows 无法解码此 MP4 文件。");
    }

    public event EventHandler? MediaReady;
    public event Action<WallpaperWindow, string>? MediaFailed;

    public IntPtr Handle => new WindowInteropHelper(this).EnsureHandle();

    public void BeginLoad(AppSettings settings)
    {
        _settings = settings;
        ApplyFit(settings.Fit);
        Show();

        if (settings.MediaType == MediaKind.Png)
        {
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.UriSource = new Uri(settings.MediaPath!, UriKind.Absolute);
                image.EndInit();
                image.Freeze();
                WallpaperImage.Source = image;
                WallpaperImage.Visibility = Visibility.Visible;
                WallpaperVideo.Visibility = Visibility.Collapsed;
                _mediaReady = true;
                Dispatcher.BeginInvoke(() => MediaReady?.Invoke(this, EventArgs.Empty));
            }
            catch (Exception ex)
            {
                Dispatcher.BeginInvoke(() => MediaFailed?.Invoke(this, $"PNG 加载失败：{ex.Message}"));
            }

            return;
        }

        WallpaperImage.Visibility = Visibility.Collapsed;
        WallpaperVideo.Visibility = Visibility.Visible;
        WallpaperVideo.IsMuted = settings.Video.Muted;
        WallpaperVideo.Source = new Uri(settings.MediaPath!, UriKind.Absolute);
        WallpaperVideo.Play();
    }

    public void ShowBehind(IntPtr target, NativeMethods.Rect bounds)
        => PositionBehind(target, bounds, true);

    public void PositionBehind(IntPtr target, NativeMethods.Rect bounds, bool ensureZOrder)
    {
        if (_closed || !_mediaReady)
        {
            return;
        }

        if (!IsVisible)
        {
            Show();
            _isPlaced = false;
        }

        var boundsChanged = !_isPlaced ||
                            _lastBounds.Left != bounds.Left ||
                            _lastBounds.Top != bounds.Top ||
                            _lastBounds.Right != bounds.Right ||
                            _lastBounds.Bottom != bounds.Bottom;
        if (!boundsChanged && !ensureZOrder)
        {
            return;
        }

        var flags = NativeMethods.SwpNoActivate | NativeMethods.SwpShowWindow;
        var insertAfter = target;
        if (_isPlaced && !ensureZOrder)
        {
            flags |= NativeMethods.SwpNoZOrder;
            insertAfter = IntPtr.Zero;
        }

        NativeMethods.SetWindowPos(
            Handle,
            insertAfter,
            bounds.Left,
            bounds.Top,
            bounds.Width,
            bounds.Height,
            flags);
        _lastBounds = bounds;
        _isPlaced = true;
    }

    public void SetPlayback(bool play)
    {
        if (_settings?.MediaType != MediaKind.Mp4 || !_mediaReady)
        {
            return;
        }

        if (play)
        {
            WallpaperVideo.Play();
        }
        else
        {
            WallpaperVideo.Pause();
        }
    }

    public void HideWallpaper()
    {
        SetPlayback(false);
        Hide();
        _isPlaced = false;
    }

    public void CloseWallpaper()
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        WallpaperVideo.Stop();
        WallpaperVideo.Source = null;
        WallpaperImage.Source = null;
        Close();
    }

    private void ApplyFit(WallpaperFit fit)
    {
        var stretch = fit switch
        {
            WallpaperFit.Contain => Stretch.Uniform,
            WallpaperFit.Fill => Stretch.Fill,
            _ => Stretch.UniformToFill
        };
        WallpaperImage.Stretch = stretch;
        WallpaperVideo.Stretch = stretch;
    }

    private void ConfigureNativeWindow()
    {
        var hwnd = Handle;
        var style = NativeMethods.GetExtendedStyle(hwnd);
        NativeMethods.SetExtendedStyle(
            hwnd,
            style | NativeMethods.WsExNoActivate | NativeMethods.WsExToolWindow | NativeMethods.WsExTransparent);

        if (HwndSource.FromHwnd(hwnd) is { } source)
        {
            source.AddHook((IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled) =>
            {
                if (message == NativeMethods.WmNcHitTest)
                {
                    handled = true;
                    return new IntPtr(NativeMethods.HtTransparent);
                }

                return IntPtr.Zero;
            });
        }
    }
}
