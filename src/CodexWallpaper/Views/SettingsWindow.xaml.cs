using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CodexWallpaper.Models;
using CodexWallpaper.Services;
using Microsoft.Win32;

namespace CodexWallpaper.Views;

internal partial class SettingsWindow : Window
{
    private readonly Func<AppSettings, string?> _applySettings;
    private readonly Action _restore;
    private bool _allowClose;

    public SettingsWindow(
        AppSettings settings,
        Func<AppSettings, string?> applySettings,
        Action restore)
    {
        InitializeComponent();
        _applySettings = applySettings;
        _restore = restore;
        PreviewVideo.MediaEnded += (_, _) =>
        {
            PreviewVideo.Position = TimeSpan.Zero;
            PreviewVideo.Play();
        };
        PreviewVideo.MediaFailed += (_, args) =>
            SetStatus(args.ErrorException?.Message ?? "MP4 预览失败。", true);
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                LoadPreview(MediaPathBox.Text);
            }
            else
            {
                StopPreview();
            }
        };
        LoadSettings(settings);
    }

    public void LoadSettings(AppSettings settings)
    {
        EnabledCheckBox.IsChecked = settings.Enabled;
        MediaPathBox.Text = settings.MediaPath ?? string.Empty;
        OpacitySlider.Value = settings.Opacity * 100;
        FitComboBox.SelectedIndex = settings.Fit switch
        {
            WallpaperFit.Contain => 1,
            WallpaperFit.Fill => 2,
            _ => 0
        };
        MutedCheckBox.IsChecked = settings.Video.Muted;
        LoopCheckBox.IsChecked = settings.Video.Loop;
        PauseUnfocusedCheckBox.IsChecked = settings.Video.PauseWhenUnfocused;
        LaunchAtLoginCheckBox.IsChecked = settings.LaunchAtLogin;
        if (IsVisible)
        {
            LoadPreview(settings.MediaPath);
        }
    }

    public void SetStatus(WallpaperStatus status) => SetStatus(status.Message, status.IsError);

    public void ShowAndActivate()
    {
        if (!IsVisible)
        {
            Show();
        }

        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
    }

    public void CloseForExit()
    {
        _allowClose = true;
        StopPreview();
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnClosing(e);
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择 Codex 壁纸",
            Filter = "支持的壁纸 (*.png;*.mp4)|*.png;*.mp4|PNG 图片 (*.png)|*.png|MP4 视频 (*.mp4)|*.mp4",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog(this) == true)
        {
            MediaPathBox.Text = dialog.FileName;
            LoadPreview(dialog.FileName);
        }
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        MediaPathBox.Text = string.Empty;
        StopPreview();
        PreviewPlaceholder.Visibility = Visibility.Visible;
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        var fit = FitComboBox.SelectedIndex switch
        {
            1 => WallpaperFit.Contain,
            2 => WallpaperFit.Fill,
            _ => WallpaperFit.Cover
        };
        var proposed = new AppSettings
        {
            Enabled = EnabledCheckBox.IsChecked == true,
            MediaPath = string.IsNullOrWhiteSpace(MediaPathBox.Text) ? null : MediaPathBox.Text,
            MediaType = MediaHelper.Detect(MediaPathBox.Text),
            Opacity = OpacitySlider.Value / 100.0,
            Fit = fit,
            Video = new VideoSettings
            {
                Muted = MutedCheckBox.IsChecked == true,
                Loop = LoopCheckBox.IsChecked == true,
                PauseWhenUnfocused = PauseUnfocusedCheckBox.IsChecked == true
            },
            LaunchAtLogin = LaunchAtLoginCheckBox.IsChecked == true
        };

        var error = _applySettings(proposed);
        if (error is not null)
        {
            SetStatus(error, true);
            System.Windows.MessageBox.Show(this, error, "Codex Wallpaper", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Restore_Click(object sender, RoutedEventArgs e) => _restore();

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (OpacityValueText is not null)
        {
            OpacityValueText.Text = $"{Math.Round(e.NewValue):0}%";
        }
    }

    private void LoadPreview(string? path)
    {
        StopPreview();
        var kind = MediaHelper.Detect(path);
        if (kind == MediaKind.None || string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            PreviewPlaceholder.Visibility = Visibility.Visible;
            return;
        }

        try
        {
            PreviewPlaceholder.Visibility = Visibility.Collapsed;
            var stretch = FitComboBox.SelectedIndex switch
            {
                1 => Stretch.Uniform,
                2 => Stretch.Fill,
                _ => Stretch.UniformToFill
            };
            PreviewImage.Stretch = stretch;
            PreviewVideo.Stretch = stretch;

            if (kind == MediaKind.Png)
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.UriSource = new Uri(path!, UriKind.Absolute);
                image.EndInit();
                PreviewImage.Source = image;
                PreviewImage.Visibility = Visibility.Visible;
                return;
            }

            PreviewVideo.Source = new Uri(path!, UriKind.Absolute);
            PreviewVideo.Visibility = Visibility.Visible;
            PreviewVideo.Play();
        }
        catch (Exception ex)
        {
            SetStatus($"预览失败：{ex.Message}", true);
            PreviewPlaceholder.Visibility = Visibility.Visible;
        }
    }

    private void StopPreview()
    {
        PreviewVideo.Stop();
        PreviewVideo.Source = null;
        PreviewVideo.Visibility = Visibility.Collapsed;
        PreviewImage.Source = null;
        PreviewImage.Visibility = Visibility.Collapsed;
    }

    private void SetStatus(string message, bool error)
    {
        StatusText.Text = message;
        StatusBorder.Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(error ? "#FFF0F0" : "#EAF2FF"));
        StatusText.Foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(error ? "#A12727" : "#1C3D66"));
    }
}
