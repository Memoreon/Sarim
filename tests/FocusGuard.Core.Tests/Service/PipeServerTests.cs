using System.Buffers.Binary;
using System.IO.Pipes;
using FocusGuard.Core.Ipc;
using FocusGuard.Service.Ipc;
using Microsoft.Extensions.Logging.Abstractions;

namespace FocusGuard.Core.Tests.Service;

public sealed class PipeServerTests : IAsyncLifetime
{
    private readonly string _pipeName = "FocusGuard_Test_" + Guid.NewGuid().ToString("N");
    private PipeServer _server = null!;

    public async Task InitializeAsync()
    {
        _server = new PipeServer(_pipeName, new EchoHandler(), NullLogger<PipeServer>.Instance);
        await _server.StartAsync(CancellationToken.None);
    }

    public async Task DisposeAsync()
    {
        await _server.StopAsync(CancellationToken.None);
        _server.Dispose();
    }

    private FocusGuardPipeClient Client() => new(_pipeName, TimeSpan.FromSeconds(5));

    [Fact]
    public async Task Request_gets_matching_response()
    {
        var request = new IpcRequest(IpcCommands.GetStatus);

        var response = await Client().SendAsync(request, CancellationToken.None);

        Assert.True(response.Success);
        Assert.Equal(request.RequestId, response.RequestId);
        Assert.Equal(IpcCommands.GetStatus, response.GetPayload<string>());
    }

    [Fact]
    public async Task Several_clients_can_be_served_concurrently()
    {
        var responses = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(i => Client().SendAsync(new IpcRequest($"cmd{i}"), CancellationToken.None)));

        Assert.All(responses, r => Assert.True(r.Success));
    }

    [Fact]
    public async Task Malformed_client_does_not_break_the_server()
    {
        await using (var bad = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, PipeOptions.Asynchronous))
        {
            await bad.ConnectAsync(5000);
            var header = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(header, int.MaxValue);
            await bad.WriteAsync(header);
        }

        var response = await Client().SendAsync(new IpcRequest(IpcCommands.GetStatus), CancellationToken.None);

        Assert.True(response.Success);
    }

    [Fact]
    public async Task Client_refuses_a_pipe_owned_by_an_untrusted_account()
    {
        // A standard user could squat the pipe name while the service is down; the UI must not talk to it.
        var client = new FocusGuardPipeClient(_pipeName, TimeSpan.FromSeconds(5), isTrustedServerOwner: _ => false);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => client.SendAsync(new IpcRequest(IpcCommands.GetStatus), CancellationToken.None));
    }

    [Fact]
    public async Task Client_sees_the_account_that_created_the_pipe()
    {
        System.Security.Principal.SecurityIdentifier? seen = null;
        var client = new FocusGuardPipeClient(_pipeName, TimeSpan.FromSeconds(5), isTrustedServerOwner: sid => { seen = sid; return true; });

        var response = await client.SendAsync(new IpcRequest(IpcCommands.GetStatus), CancellationToken.None);

        Assert.True(response.Success);
        Assert.NotNull(seen);
        var me = System.Security.Principal.WindowsIdentity.GetCurrent();
        Assert.True(seen == me.User || seen == me.Owner, $"owner {seen} is neither {me.User} nor {me.Owner}");
    }

    [Theory]
    [InlineData("S-1-5-18", true)]
    [InlineData("S-1-5-32-544", true)]
    [InlineData("S-1-5-21-1-2-3-1001", false)]
    [InlineData("S-1-1-0", false)]
    public void Only_system_and_administrators_count_as_the_genuine_service(string sid, bool trusted) =>
        Assert.Equal(trusted, FocusGuardPipeClient.IsServiceAccountOwner(new System.Security.Principal.SecurityIdentifier(sid)));

    private sealed class EchoHandler : IIpcRequestHandler
    {
        public Task<IpcResponse> HandleAsync(IpcRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(IpcResponse.Ok(request.RequestId, request.Command));
    }
}
