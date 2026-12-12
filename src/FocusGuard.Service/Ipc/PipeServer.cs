using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using FocusGuard.Core.Ipc;

namespace FocusGuard.Service.Ipc;

/// <summary>
/// Named-pipe server for FocusGuard.UI. Several listener loops each own one pipe instance; every
/// connection carries length-prefixed JSON requests (see <see cref="PipeFraming"/>).
/// The pipe ACL lets Authenticated Users read/write (connect) but not create instances, denies network access and
/// gives full control only to SYSTEM, Administrators and the creating identity. Lock state is enforced per command
/// in <see cref="CommandDispatcher"/>, never by the ACL, so no client can cancel, shorten or bypass a strict lock.
/// </summary>
public sealed class PipeServer(string pipeName, IIpcRequestHandler handler, ILogger<PipeServer> logger) : BackgroundService
{
    public const int MaxInstances = 4;
    private static readonly TimeSpan IdleClientTimeout = TimeSpan.FromSeconds(30);

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(Enumerable.Range(0, MaxInstances).Select(_ => Task.Run(() => ListenLoopAsync(stoppingToken), stoppingToken)));

    private async Task ListenLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            NamedPipeServerStream server;
            try
            {
                server = CreateServerStream();
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Could not create pipe instance {Pipe}; retrying.", pipeName);
                await DelayQuietly(TimeSpan.FromSeconds(1), ct);
                continue;
            }

            await using (server)
            {
                try
                {
                    await server.WaitForConnectionAsync(ct);
                    await ServeClientAsync(server, ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or OperationCanceledException)
                {
                    logger.LogDebug(ex, "Pipe client dropped.");
                }
                catch (Exception ex)
                {
                    // Never let one bad client end a listener loop: a faulted BackgroundService stops the whole host.
                    logger.LogError(ex, "Unexpected error while serving a pipe client; listener continues.");
                    await DelayQuietly(TimeSpan.FromMilliseconds(200), ct);
                }
            }
        }
    }

    private async Task ServeClientAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        while (pipe.IsConnected)
        {
            using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
            idle.CancelAfter(IdleClientTimeout);

            var request = await PipeFraming.ReadAsync<IpcRequest>(pipe, idle.Token);
            if (request is null)
                return;

            var response = await handler.HandleAsync(request, ct);
            await PipeFraming.WriteAsync(pipe, response, ct);
        }
    }

    private NamedPipeServerStream CreateServerStream()
    {
        var security = new PipeSecurity();
        var self = WindowsIdentity.GetCurrent().User!;
        security.AddAccessRule(new PipeAccessRule(self, PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));

        return NamedPipeServerStreamAcl.Create(pipeName, PipeDirection.InOut, MaxInstances, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous, inBufferSize: 0, outBufferSize: 0, security);
    }

    private static async Task DelayQuietly(TimeSpan delay, CancellationToken ct)
    {
        try { await Task.Delay(delay, ct); }
        catch (OperationCanceledException) { }
    }
}
