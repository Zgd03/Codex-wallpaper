using System.Text.Json.Serialization;

namespace CodexWallpaper.Models;

[JsonConverter(typeof(JsonStringEnumConverter<WallpaperFit>))]
internal enum WallpaperFit
{
    Cover,
    Contain,
    Fill
}

[JsonConverter(typeof(JsonStringEnumConverter<MediaKind>))]
internal enum MediaKind
{
    None,
    Png,
    Mp4
}

internal sealed record VideoSettings
{
    public bool Muted { get; init; } = true;
    public bool Loop { get; init; } = true;
    public bool PauseWhenUnfocused { get; init; } = true;
}

internal sealed record AppSettings
{
    public int Version { get; init; } = 1;
    public bool Enabled { get; init; } = true;
    public string? MediaPath { get; init; }
    public MediaKind MediaType { get; init; } = MediaKind.None;
    public double Opacity { get; init; } = 0.86;
    public WallpaperFit Fit { get; init; } = WallpaperFit.Cover;
    public VideoSettings Video { get; init; } = new();
    public bool LaunchAtLogin { get; init; }

    public AppSettings Normalize()
    {
        var normalizedPath = string.IsNullOrWhiteSpace(MediaPath)
            ? null
            : Path.GetFullPath(MediaPath.Trim());
        var detected = MediaHelper.Detect(normalizedPath);

        return this with
        {
            Version = 1,
            MediaPath = normalizedPath,
            MediaType = detected,
            Opacity = Math.Clamp(Opacity, 0.65, 0.95),
            Video = Video ?? new VideoSettings()
        };
    }
}

internal static class MediaHelper
{
    public static MediaKind Detect(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return MediaKind.None;
        }

        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".png" => MediaKind.Png,
            ".mp4" => MediaKind.Mp4,
            _ => MediaKind.None
        };
    }

    public static bool IsReadable(AppSettings settings, out string reason)
    {
        if (settings.MediaType == MediaKind.None || string.IsNullOrWhiteSpace(settings.MediaPath))
        {
            reason = "请选择 PNG 或 MP4 壁纸。";
            return false;
        }

        if (!File.Exists(settings.MediaPath))
        {
            reason = "壁纸文件不存在或已被移动。";
            return false;
        }

        try
        {
            using var stream = new FileStream(settings.MediaPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            reason = string.Empty;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            reason = "壁纸文件不可读取。";
            return false;
        }
    }
}

