using System.IO.Pipes;

namespace FocusGuard.Core.Ipc;

/// <summary>One request per connection. Used by FocusGuard.UI (and tests) to talk to the service.</summary>
public sealed class FocusGuardPipeClient(string pipeName = FocusGuardConstants.PipeName, TimeSpan? connectTimeout = null)
{
    private readonly TimeSpan _connectTimeout = connectTimeout ?? TimeSpan.FromSeconds(3);

    /// <exception cref="TimeoutException">The service is not running or not accepting connections.</exception>
    public async Task<IpcResponse> SendAsync(IpcRequest request, CancellationToken cancellationToken)
    {
        await using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(_connectTimeout, cancellationToken).ConfigureAwait(false);

        await PipeFraming.WriteAsync(pipe, request, cancellationToken).ConfigureAwait(false);
        return await PipeFraming.ReadAsync<IpcResponse>(pipe, cancellationToken).ConfigureAwait(false)
               ?? throw new IOException("FocusGuard service closed the connection without replying.");
    }
}
