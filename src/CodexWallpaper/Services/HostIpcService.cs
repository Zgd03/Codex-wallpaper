using System.Diagnostics;
using System.IO.Pipes;
using System.Text;

namespace CodexWallpaper.Services;

internal sealed class HostIpcService : IDisposable
{
    private const string MutexName = @"Local\CodexWallpaper.BackgroundHost.v1";
    private const string PipeName = "CodexWallpaper.BackgroundHost.v1";
    private readonly Mutex _mutex;
    private readonly CancellationTokenSource _cancellation = new();
    private Task? _serverTask;

    public HostIpcService()
    {
        _mutex = new Mutex(true, MutexName, out var createdNew);
        IsOwner = createdNew;
    }

    public bool IsOwner { get; }
    public Func<string, string>? CommandReceived { get; set; }

    public void StartServer()
    {
        if (!IsOwner || _serverTask is not null)
        {
            return;
        }

        _serverTask = Task.Run(ServerLoopAsync);
    }

    public static async Task<string?> SendAsync(
        string command,
        TimeSpan? timeout = null)
    {
        try
        {
            using var client = new NamedPipeClientStream(
                ".",
                PipeName,
                PipeDirection.InOut,
                PipeOptions.Asynchronous);
            using var timeoutSource = new CancellationTokenSource(timeout ?? TimeSpan.FromSeconds(2));
            await client.ConnectAsync(timeoutSource.Token).ConfigureAwait(false);
            await using var writer = new StreamWriter(client, new UTF8Encoding(false), 1024, true)
            {
                AutoFlush = true
            };
            using var reader = new StreamReader(client, Encoding.UTF8, false, 1024, true);
            await writer.WriteLineAsync(command).ConfigureAwait(false);
            return await reader.ReadLineAsync(timeoutSource.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    public static async Task<bool> EnsureHostRunningAsync()
    {
        if (await SendAsync("status", TimeSpan.FromMilliseconds(300)).ConfigureAwait(false) is not null)
        {
            return true;
        }

        var executable = Environment.ProcessPath
            ?? throw new InvalidOperationException("无法确定程序路径。");
        var startInfo = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = AppContext.BaseDirectory
        };
        startInfo.ArgumentList.Add("--host");
        Process.Start(startInfo);

        for (var attempt = 0; attempt < 30; attempt++)
        {
            await Task.Delay(100).ConfigureAwait(false);
            if (await SendAsync("status", TimeSpan.FromMilliseconds(300)).ConfigureAwait(false) is not null)
            {
                return true;
            }
        }

        return false;
    }

    public void Dispose()
    {
        _cancellation.Cancel();
        if (IsOwner)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // Already released.
            }
        }

        _mutex.Dispose();
        _cancellation.Dispose();
    }

    private async Task ServerLoopAsync()
    {
        while (!_cancellation.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(
                    PipeName,
                    PipeDirection.InOut,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(_cancellation.Token).ConfigureAwait(false);
                using var reader = new StreamReader(server, Encoding.UTF8, false, 1024, true);
                await using var writer = new StreamWriter(server, new UTF8Encoding(false), 1024, true)
                {
                    AutoFlush = true
                };
                var command = await reader.ReadLineAsync(_cancellation.Token).ConfigureAwait(false);
                var response = string.IsNullOrWhiteSpace(command)
                    ? HostProtocol.Serialize(HostSnapshot.Starting)
                    : CommandReceived?.Invoke(command) ?? HostProtocol.Serialize(HostSnapshot.Starting);
                await writer.WriteLineAsync(response).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException)
            {
                if (!_cancellation.IsCancellationRequested)
                {
                    await Task.Delay(100, _cancellation.Token).ConfigureAwait(false);
                }
            }
        }
    }
}
