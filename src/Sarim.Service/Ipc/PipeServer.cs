using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;
using Sarim.Core.Ipc;

namespace Sarim.Service.Ipc;

/// <summary>
/// Named-pipe server for Sarim.UI. Several listener loops each own one pipe instance; every
/// connection carries length-prefixed JSON requests (see <see cref="PipeFraming"/>).
/// The pipe ACL lets Authenticated Users read/write (connect) but not create instances, denies network access and
/// gives full control only to SYSTEM, Administrators and the creating identity. Lock state is enforced per command
/// in <see cref="CommandDispatcher"/>, never by the ACL, so no client can cancel, shorten or bypass a strict lock.
/// <para>
/// Squatting: the first instance is created with <see cref="PipeOptions.FirstPipeInstance"/>, so if another process
/// already owns the name the service refuses to add instances behind it (clients would otherwise be split between the
/// impostor and the real service) and keeps retrying until the name is free. Clients also check the pipe owner.
/// </para>
/// <para>
/// Exhaustion: each connection carries one request and is dropped after <see cref="IdleClientTimeout"/> if it sends
/// nothing, and the pool has <see cref="MaxInstances"/> instances, so idle connections cannot starve the UI or uninstaller.
/// </para>
/// <para>
/// Caller identity: the client process id (<c>GetNamedPipeClientProcessId</c>) is passed to the handler so lock creation
/// can be limited to the active interactive console session.
/// </para>
/// </summary>
public sealed partial class PipeServer(string pipeName, IIpcRequestHandler handler, ILogger<PipeServer> logger) : BackgroundService
{
    public const int MaxInstances = 16;
    public static readonly TimeSpan IdleClientTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan FirstInstanceRetryDelay = TimeSpan.FromSeconds(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var first = await CreateFirstInstanceAsync(stoppingToken);
        if (first is null)
            return; // stopping

        var loops = Enumerable.Range(0, MaxInstances)
            .Select(i => Task.Run(() => ListenLoopAsync(i == 0 ? first : null, stoppingToken), stoppingToken))
            .ToArray();
        await Task.WhenAll(loops);
    }

    /// <summary>
    /// Creates the instance that claims the pipe name. Fails while any other process holds an instance of that name,
    /// so a squatter that started first cannot end up sharing the name with the genuine service.
    /// </summary>
    private async Task<NamedPipeServerStream?> CreateFirstInstanceAsync(CancellationToken ct)
    {
        var warned = false;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                return CreateServerStream(PipeOptions.FirstPipeInstance);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                if (!warned)
                {
                    logger.LogCritical(ex, "Pipe {Pipe} already exists in another process (possible squatting); IPC is offline until it is released.", pipeName);
                    warned = true;
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Could not create first pipe instance {Pipe}; retrying.", pipeName);
            }
            await DelayQuietly(FirstInstanceRetryDelay, ct);
        }
        return null;
    }

    private async Task ListenLoopAsync(NamedPipeServerStream? initial, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            NamedPipeServerStream server;
            try
            {
                server = initial ?? CreateServerStream(PipeOptions.None);
                initial = null;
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

    /// <summary>Serves exactly one request, then the caller disconnects and recycles the instance.</summary>
    private async Task ServeClientAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(IdleClientTimeout);

        var request = await PipeFraming.ReadAsync<IpcRequest>(pipe, deadline.Token);
        if (request is null)
            return;

        var response = await handler.HandleAsync(request, IdentifyClient(pipe), ct);
        await PipeFraming.WriteAsync(pipe, response, deadline.Token);
    }

    /// <summary>Reads the connected client's process id from the pipe handle (used to check its session).</summary>
    private IpcCaller IdentifyClient(NamedPipeServerStream pipe)
    {
        if (GetNamedPipeClientProcessId(pipe.SafePipeHandle, out var pid) && pid is > 0 and <= int.MaxValue)
            return new IpcCaller((int)pid);

        logger.LogDebug("Could not read the pipe client process id (error {Error}).", Marshal.GetLastPInvokeError());
        return IpcCaller.Unknown;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint clientProcessId);

    private NamedPipeServerStream CreateServerStream(PipeOptions extraOptions)
    {
        var security = new PipeSecurity();
        var self = WindowsIdentity.GetCurrent().User!;
        security.AddAccessRule(new PipeAccessRule(self, PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));

        return NamedPipeServerStreamAcl.Create(pipeName, PipeDirection.InOut, MaxInstances, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | extraOptions, inBufferSize: 0, outBufferSize: 0, security);
    }

    private static async Task DelayQuietly(TimeSpan delay, CancellationToken ct)
    {
        try { await Task.Delay(delay, ct); }
        catch (OperationCanceledException) { }
    }
}
