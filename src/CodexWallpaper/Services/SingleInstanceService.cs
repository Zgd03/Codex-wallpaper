using System.IO.Pipes;
using System.Text;

namespace CodexWallpaper.Services;

internal sealed class SingleInstanceService : IDisposable
{
    private const string MutexName = @"Local\CodexWallpaper.SingleInstance.v1";
    private const string PipeName = "CodexWallpaper.Activation.v1";
    private readonly Mutex _mutex;
    private readonly CancellationTokenSource _cancellation = new();
    private Task? _serverTask;

    public SingleInstanceService()
    {
        _mutex = new Mutex(true, MutexName, out var createdNew);
        IsOwner = createdNew;
    }

    public bool IsOwner { get; }
    public event Action<string>? CommandReceived;

    public void StartServer()
    {
        if (!IsOwner || _serverTask is not null)
        {
            return;
        }

        _serverTask = Task.Run(ServerLoopAsync);
    }

    public static async Task NotifyExistingAsync(string command)
    {
        try
        {
            using var client = new NamedPipeClientStream(
                ".",
                PipeName,
                PipeDirection.Out,
                PipeOptions.Asynchronous);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await client.ConnectAsync(timeout.Token).ConfigureAwait(false);
            await using var writer = new StreamWriter(client, new UTF8Encoding(false)) { AutoFlush = true };
            await writer.WriteLineAsync(command).ConfigureAwait(false);
        }
        catch
        {
            // The existing instance may still be starting; a second launch should exit quietly.
        }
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
                    PipeDirection.In,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(_cancellation.Token).ConfigureAwait(false);
                using var reader = new StreamReader(server, Encoding.UTF8, false, 1024, true);
                var command = await reader.ReadLineAsync(_cancellation.Token).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(command))
                {
                    CommandReceived?.Invoke(command);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch
            {
                await Task.Delay(250, _cancellation.Token).ConfigureAwait(false);
            }
        }
    }
}
