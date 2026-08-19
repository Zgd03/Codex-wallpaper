using CodexWallpaper.Models;
using CodexWallpaper.Services;

namespace CodexWallpaper.Tests;

[TestClass]
public sealed class SettingsTests
{
    [TestMethod]
    [DataRow("wallpaper.png", 1)]
    [DataRow("wallpaper.PNG", 1)]
    [DataRow("wallpaper.mp4", 2)]
    [DataRow("wallpaper.jpg", 0)]
    [DataRow(null, 0)]
    public void DetectMediaTypeUsesStrictAllowList(string? path, int expected)
    {
        Assert.AreEqual((MediaKind)expected, MediaHelper.Detect(path));
    }

    [TestMethod]
    public void NormalizeClampsOpacityAndDerivesMediaType()
    {
        var settings = new AppSettings
        {
            MediaPath = "wallpaper.mp4",
            MediaType = MediaKind.Png,
            Opacity = 0.1
        }.Normalize();

        Assert.AreEqual(0.65, settings.Opacity, 0.0001);
        Assert.AreEqual(MediaKind.Mp4, settings.MediaType);
        Assert.IsTrue(Path.IsPathFullyQualified(settings.MediaPath!));
    }

    [TestMethod]
    public void ReadabilityRejectsMissingFile()
    {
        var settings = new AppSettings
        {
            MediaPath = Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.png")
        }.Normalize();

        Assert.IsFalse(MediaHelper.IsReadable(settings, out var reason));
        StringAssert.Contains(reason, "不存在");
    }

    [TestMethod]
    public void JsonStorageReplacesFileAtomically()
    {
        var directory = Path.Combine(Path.GetTempPath(), "CodexWallpaperTests", Guid.NewGuid().ToString("N"));
        var file = Path.Combine(directory, "settings.json");
        try
        {
            JsonStorage.WriteAtomic(file, new AppSettings { Opacity = 0.75 });
            JsonStorage.WriteAtomic(file, new AppSettings { Opacity = 0.9 });
            var loaded = JsonStorage.Read<AppSettings>(file);

            Assert.IsNotNull(loaded);
            Assert.AreEqual(0.9, loaded.Opacity, 0.0001);
            Assert.AreEqual(0, Directory.GetFiles(directory, "*.tmp").Length);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }
    }

    [TestMethod]
    public void HostProtocolRoundTripsStatus()
    {
        var expected = new HostSnapshot(2, "已绑定 2 个 Codex 窗口。", false, true, false);
        var actual = HostProtocol.Deserialize(HostProtocol.Serialize(expected));

        Assert.AreEqual(expected, actual);
        Assert.IsNull(HostProtocol.Deserialize("not-json"));
        Assert.IsNull(HostProtocol.Deserialize(null));
    }
}
