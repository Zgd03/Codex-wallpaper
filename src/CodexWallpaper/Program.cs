using System.Windows;
using System.Windows.Threading;
using CodexWallpaper.Interop;
using CodexWallpaper.Services;

namespace CodexWallpaper;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length > 0 && string.Equals(args[0], "--watchdog", StringComparison.OrdinalIgnoreCase))
        {
            return WatchdogRunner.Run(args);
        }

        var command = args.Any(arg => string.Equals(arg, "--shutdown", StringComparison.OrdinalIgnoreCase))
            ? "shutdown"
            : "show";
        using var singleInstance = new SingleInstanceService();
        if (!singleInstance.IsOwner)
        {
            SingleInstanceService.NotifyExistingAsync(command).GetAwaiter().GetResult();
            return 0;
        }

        if (command == "shutdown")
        {
            return 0;
        }

        EnsureWpfEnvironment();
        NativeMethods.SetProcessDpiAwarenessContext(NativeMethods.DpiAwarenessPerMonitorV2);
        AppPaths.EnsureCreated();
        var logger = new AppLogger();
        var application = new System.Windows.Application
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown
        };
        using var host = new AppHost(application, singleInstance, logger);

        application.DispatcherUnhandledException += (_, eventArgs) =>
        {
            logger.Error("未处理的界面异常。", eventArgs.Exception);
            eventArgs.Handled = true;
            host.Quit();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
            logger.Error("未处理的进程异常。", eventArgs.ExceptionObject as Exception);
        application.SessionEnding += (_, _) => host.Quit();

        var background = args.Any(arg => string.Equals(arg, "--background", StringComparison.OrdinalIgnoreCase));
        host.Start(background);
        return application.Run();
    }

    private static void EnsureWpfEnvironment()
    {
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WINDIR")))
        {
            return;
        }

        var systemRoot = Environment.GetEnvironmentVariable("SystemRoot");
        if (!string.IsNullOrWhiteSpace(systemRoot))
        {
            Environment.SetEnvironmentVariable("WINDIR", systemRoot, EnvironmentVariableTarget.Process);
        }
    }
}
