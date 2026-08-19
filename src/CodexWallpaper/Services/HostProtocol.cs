using System.Text.Json;

namespace CodexWallpaper.Services;

internal sealed record HostSnapshot(
    int BoundWindows,
    string Message,
    bool IsError,
    bool IsPaused,
    bool IsTemporarilyRestored)
{
    public static HostSnapshot Starting { get; } = new(
        0,
        "后台壁纸宿主正在启动…",
        false,
        false,
        false);
}

internal static class HostProtocol
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string Serialize(HostSnapshot snapshot) =>
        JsonSerializer.Serialize(snapshot, Options);

    public static HostSnapshot? Deserialize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<HostSnapshot>(value, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
