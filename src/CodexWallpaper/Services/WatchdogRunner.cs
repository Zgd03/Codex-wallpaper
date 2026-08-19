using System.Diagnostics;

namespace CodexWallpaper.Services;

internal static class WatchdogRunner
{
    public static int Run(string[] args)
    {
        if (args.Length < 3 || !int.TryParse(args[1], out var parentProcessId))
        {
            return 2;
        }

        var recoveryPath = args[2];
        try
        {
            using var parent = Process.GetProcessById(parentProcessId);
            parent.WaitForExit();
        }
        catch (ArgumentException)
        {
            // The parent already exited; recovery is still required.
        }

        var document = RecoveryStore.Read(recoveryPath);
        foreach (var entry in document.Entries)
        {
            WindowRecovery.TryRestore(entry);
        }

        try
        {
            if (File.Exists(recoveryPath))
            {
                File.Delete(recoveryPath);
            }
        }
        catch
        {
            // A stale recovery file is harmless; the next normal startup will retry it.
        }

        return 0;
    }
}

