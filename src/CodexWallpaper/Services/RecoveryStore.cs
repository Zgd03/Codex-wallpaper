using CodexWallpaper.Interop;
using CodexWallpaper.Models;

namespace CodexWallpaper.Services;

internal sealed class RecoveryStore
{
    private readonly object _gate = new();
    private readonly string _path;
    private readonly AppLogger? _logger;
    private RecoveryDocument _document;

    public RecoveryStore(string path, AppLogger? logger = null)
    {
        _path = path;
        _logger = logger;
        _document = Read(path);
    }

    public void Add(RecoveryEntry entry)
    {
        lock (_gate)
        {
            _document.Entries.RemoveAll(item => item.Hwnd == entry.Hwnd);
            _document.Entries.Add(entry);
            Persist();
        }
    }

    public void Remove(IntPtr hwnd)
    {
        lock (_gate)
        {
            _document.Entries.RemoveAll(item => item.Hwnd == hwnd.ToInt64());
            Persist();
        }
    }

    public void RestoreAllAndClear()
    {
        List<RecoveryEntry> entries;
        lock (_gate)
        {
            entries = [.. _document.Entries];
        }

        foreach (var entry in entries)
        {
            WindowRecovery.TryRestore(entry, _logger);
        }

        lock (_gate)
        {
            _document = new RecoveryDocument();
            Persist();
        }
    }

    public static RecoveryDocument Read(string path)
    {
        try
        {
            return JsonStorage.Read<RecoveryDocument>(path) ?? new RecoveryDocument();
        }
        catch
        {
            return new RecoveryDocument();
        }
    }

    private void Persist()
    {
        if (_document.Entries.Count == 0)
        {
            if (File.Exists(_path))
            {
                File.Delete(_path);
            }

            return;
        }

        JsonStorage.WriteAtomic(_path, _document);
    }
}

internal static class WindowRecovery
{
    public static bool TryRestore(RecoveryEntry entry, AppLogger? logger = null)
    {
        var hwnd = new IntPtr(entry.Hwnd);
        try
        {
            if (!CodexWindowFinder.TryMatch(hwnd, entry.ProcessId, out _))
            {
                return false;
            }

            NativeMethods.SetExtendedStyle(hwnd, entry.OriginalExStyle);
            if (entry.HadLayeredStyle)
            {
                if (!NativeMethods.SetLayeredWindowAttributes(
                        hwnd,
                        entry.OriginalColorKey,
                        entry.OriginalAlpha,
                        entry.OriginalFlags))
                {
                    throw new InvalidOperationException("无法恢复原始 layered 属性。");
                }
            }

            NativeMethods.RefreshFrame(hwnd);
            logger?.Info($"已恢复 Codex 窗口 {entry.Hwnd}。");
            return true;
        }
        catch (Exception ex)
        {
            logger?.Error($"恢复 Codex 窗口 {entry.Hwnd} 失败。", ex);
            return false;
        }
    }
}

