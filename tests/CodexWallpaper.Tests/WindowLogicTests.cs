using CodexWallpaper.Interop;
using CodexWallpaper.Models;
using CodexWallpaper.Services;

namespace CodexWallpaper.Tests;

[TestClass]
public sealed class WindowLogicTests
{
    [TestMethod]
    [DataRow(0.65, 166)]
    [DataRow(0.86, 219)]
    [DataRow(0.95, 242)]
    [DataRow(0.10, 166)]
    [DataRow(1.00, 242)]
    public void OpacityConversionUsesSafeRange(double opacity, int expected)
    {
        Assert.AreEqual((byte)expected, WallpaperSession.ToAlpha(opacity));
    }

    [TestMethod]
    public void ZeroHandleNeverMatchesCodex()
    {
        Assert.IsFalse(CodexWindowFinder.TryMatch(IntPtr.Zero, null, out var target));
        Assert.IsNull(target);
    }

    [TestMethod]
    public void LocationEventsUseFastPositionPath()
    {
        Assert.AreEqual(WindowChangeKind.Location,
            CodexWindowFinder.ClassifyObjectEvent(NativeMethods.EventObjectLocationChange));
        Assert.AreEqual(WindowChangeKind.Lifecycle,
            CodexWindowFinder.ClassifyObjectEvent(NativeMethods.EventObjectDestroy));
    }

    [TestMethod]
    public void RecoveryStorePersistsAndRemovesEntry()
    {
        var directory = Path.Combine(Path.GetTempPath(), "CodexWallpaperTests", Guid.NewGuid().ToString("N"));
        var file = Path.Combine(directory, "recovery.json");
        try
        {
            var store = new RecoveryStore(file);
            store.Add(new RecoveryEntry
            {
                Hwnd = 1234,
                ProcessId = 55,
                OriginalExStyle = 99
            });

            var document = RecoveryStore.Read(file);
            Assert.HasCount(1, document.Entries);
            Assert.AreEqual(1234, document.Entries[0].Hwnd);

            store.Remove(new IntPtr(1234));
            Assert.IsFalse(File.Exists(file));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }
    }
}
