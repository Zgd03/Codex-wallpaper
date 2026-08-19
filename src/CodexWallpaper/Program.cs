using System.Windows;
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

        if (HasArgument(args, "--shutdown"))
        {
            HostIpcService.SendAsync("shutdown").GetAwaiter().GetResult();
            SingleInstanceService.NotifyExistingAsync("quit").GetAwaiter().GetResult();
            return 0;
        }

        if (HasArgument(args, "--exit-controller"))
        {
            SingleInstanceService.NotifyExistingAsync("quit").GetAwaiter().GetResult();
            return 0;
        }

        if (HasArgument(args, "--host") || HasArgument(args, "--background"))
        {
            return RunWallpaperHost();
        }

        return RunController();
    }

    private static int RunWallpaperHost()
    {
        using var ipc = new HostIpcService();
        if (!ipc.IsOwner)
        {
            return 0;
        }

        EnsureWpfEnvironment();
        NativeMethods.SetProcessDpiAwarenessContext(NativeMethods.DpiAwarenessPerMonitorV2);
        AppPaths.EnsureCreated();
        var logger = new AppLogger();
        var application = CreateApplication();
        using var host = new WallpaperHost(application, ipc, logger);

        application.DispatcherUnhandledException += (_, eventArgs) =>
        {
            logger.Error("后台宿主发生未处理异常。", eventArgs.Exception);
            eventArgs.Handled = true;
            host.Quit();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
            logger.Error("后台宿主发生未处理的进程异常。", eventArgs.ExceptionObject as Exception);
        application.SessionEnding += (_, _) => host.Quit();

        host.Start();
        return application.Run();
    }

    private static int RunController()
    {
        using var singleInstance = new SingleInstanceService();
        if (!singleInstance.IsOwner)
        {
            SingleInstanceService.NotifyExistingAsync("show").GetAwaiter().GetResult();
            return 0;
        }

        if (!HostIpcService.EnsureHostRunningAsync().GetAwaiter().GetResult())
        {
            return 2;
        }

        EnsureWpfEnvironment();
        NativeMethods.SetProcessDpiAwarenessContext(NativeMethods.DpiAwarenessPerMonitorV2);
        AppPaths.EnsureCreated();
        var logger = new AppLogger();
        var application = CreateApplication();
        using var host = new AppHost(application, singleInstance, logger);

        application.DispatcherUnhandledException += (_, eventArgs) =>
        {
            logger.Error("控制界面发生未处理异常。", eventArgs.Exception);
            eventArgs.Handled = true;
            host.ExitController();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
            logger.Error("控制界面发生未处理的进程异常。", eventArgs.ExceptionObject as Exception);
        application.SessionEnding += (_, _) => host.ExitController();

        host.Start();
        return application.Run();
    }

    private static System.Windows.Application CreateApplication() => new()
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown
    };

    private static bool HasArgument(IEnumerable<string> args, string expected) =>
        args.Any(arg => string.Equals(arg, expected, StringComparison.OrdinalIgnoreCase));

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
