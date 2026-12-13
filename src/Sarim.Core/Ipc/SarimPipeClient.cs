using System.IO.Pipes;
using System.Security.Principal;

namespace Sarim.Core.Ipc;

/// <summary>One request per connection. Used by Sarim.UI (and tests) to talk to the service.</summary>
/// <param name="isTrustedServerOwner">
/// When set, the owner of the connected pipe is checked before anything is sent. A standard user can create a pipe
/// called <see cref="SarimConstants.PipeName"/> while the service is stopped ("pipe squatting"), but cannot make
/// it owned by LocalSystem or Administrators; <see cref="IsServiceAccountOwner"/> rejects such an impostor.
/// </param>
public sealed class SarimPipeClient(
    string pipeName = SarimConstants.PipeName,
    TimeSpan? connectTimeout = null,
    Func<SecurityIdentifier?, bool>? isTrustedServerOwner = null)
{
    private readonly TimeSpan _connectTimeout = connectTimeout ?? TimeSpan.FromSeconds(3);

    /// <summary>Client for the installed service: only talks to a pipe created by LocalSystem/Administrators.</summary>
    public static SarimPipeClient ForInstalledService(TimeSpan connectTimeout) =>
        new(SarimConstants.PipeName, connectTimeout, IsServiceAccountOwner);

    public static bool IsServiceAccountOwner(SecurityIdentifier? owner) =>
        owner is not null &&
        (owner.IsWellKnown(WellKnownSidType.LocalSystemSid) || owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid));

    /// <exception cref="TimeoutException">The service is not running or not accepting connections.</exception>
    /// <exception cref="UnauthorizedAccessException">The pipe is not owned by a trusted account.</exception>
    public async Task<IpcResponse> SendAsync(IpcRequest request, CancellationToken cancellationToken)
    {
        // Anonymous: even if a squatter answers before the owner check below, it cannot impersonate the caller's token.
        await using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous,
            TokenImpersonationLevel.Anonymous);
        await pipe.ConnectAsync(_connectTimeout, cancellationToken).ConfigureAwait(false);

        if (isTrustedServerOwner is not null && !isTrustedServerOwner(GetOwner(pipe)))
            throw new UnauthorizedAccessException($"Pipe '{pipeName}' is not owned by the Sarim service account; refusing to use it.");

        await PipeFraming.WriteAsync(pipe, request, cancellationToken).ConfigureAwait(false);
        return await PipeFraming.ReadAsync<IpcResponse>(pipe, cancellationToken).ConfigureAwait(false)
               ?? throw new IOException("Sarim service closed the connection without replying.");
    }

    private static SecurityIdentifier? GetOwner(NamedPipeClientStream pipe)
    {
        try
        {
            return pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException or IOException)
        {
            return null;
        }
    }
}
