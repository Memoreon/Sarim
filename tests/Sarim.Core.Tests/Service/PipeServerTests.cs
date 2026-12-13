using System.Buffers.Binary;
using System.IO.Pipes;
using Sarim.Core.Ipc;
using Sarim.Service.Ipc;
using Microsoft.Extensions.Logging.Abstractions;

namespace Sarim.Core.Tests.Service;

public sealed class PipeServerTests : IAsyncLifetime
{
    private readonly string _pipeName = "Sarim_Test_" + Guid.NewGuid().ToString("N");
    private readonly EchoHandler _handler = new();
    private PipeServer _server = null!;

    public async Task InitializeAsync()
    {
        _server = new PipeServer(_pipeName, _handler, NullLogger<PipeServer>.Instance);
        await _server.StartAsync(CancellationToken.None);
    }

    public async Task DisposeAsync()
    {
        await _server.StopAsync(CancellationToken.None);
        _server.Dispose();
    }

    private SarimPipeClient Client() => new(_pipeName, TimeSpan.FromSeconds(5));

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
    public async Task Handler_receives_the_client_process_id_from_the_pipe()
    {
        var response = await Client().SendAsync(new IpcRequest(IpcCommands.GetStatus), CancellationToken.None);

        Assert.True(response.Success);
        Assert.Equal(Environment.ProcessId, _handler.LastCaller?.ProcessId);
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
    public async Task Many_clients_at_once_are_all_served()
    {
        var responses = await Task.WhenAll(Enumerable.Range(0, PipeServer.MaxInstances * 2)
            .Select(i => new SarimPipeClient(_pipeName, TimeSpan.FromSeconds(15)).SendAsync(new IpcRequest($"cmd{i}"), CancellationToken.None)));

        Assert.All(responses, r => Assert.True(r.Success));
        Assert.Equal(PipeServer.MaxInstances * 2, responses.Select(r => r.GetPayload<string>()).Distinct().Count());
    }

    [Fact]
    public void Pool_is_large_enough_that_a_few_idle_clients_cannot_starve_the_ui() =>
        Assert.True(PipeServer.MaxInstances >= 16);

    [Fact]
    public async Task Idle_clients_holding_every_instance_are_dropped_so_a_real_client_gets_through()
    {
        var idle = new List<NamedPipeClientStream>();
        try
        {
            for (var i = 0; i < PipeServer.MaxInstances; i++)
            {
                var c = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
                await c.ConnectAsync(5000);
                idle.Add(c);
            }

            var started = System.Diagnostics.Stopwatch.StartNew();
            var response = await new SarimPipeClient(_pipeName, TimeSpan.FromSeconds(20))
                .SendAsync(new IpcRequest(IpcCommands.GetStatus), CancellationToken.None);

            Assert.True(response.Success);
            Assert.True(started.Elapsed < PipeServer.IdleClientTimeout + TimeSpan.FromSeconds(5),
                $"waited {started.Elapsed} for a free instance");
        }
        finally
        {
            foreach (var c in idle) await c.DisposeAsync();
        }
    }

    [Fact]
    public async Task Connection_is_closed_after_one_request()
    {
        await using var pipe = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(5000);
        await PipeFraming.WriteAsync(pipe, new IpcRequest(IpcCommands.GetStatus), CancellationToken.None);
        Assert.NotNull(await PipeFraming.ReadAsync<IpcResponse>(pipe, CancellationToken.None));

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        Assert.Null(await PipeFraming.ReadAsync<IpcResponse>(pipe, timeout.Token));
    }

    [Fact]
    public async Task Server_will_not_share_a_pipe_name_that_another_process_already_created()
    {
        // A squatter that grabbed the name first must not end up interleaved with genuine instances: the service
        // creates its first instance with FirstPipeInstance and only starts serving once it owns the name.
        var name = "Sarim_Test_" + Guid.NewGuid().ToString("N");
        var squatter = new NamedPipeServerStream(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var server = new PipeServer(name, new EchoHandler(), NullLogger<PipeServer>.Instance);
        await server.StartAsync(CancellationToken.None);
        try
        {
            var squatterAccept = squatter.WaitForConnectionAsync();
            await using var victim = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            await victim.ConnectAsync(5000);
            await squatterAccept; // the squatter's only instance is now busy

            await Assert.ThrowsAsync<TimeoutException>(() =>
                new SarimPipeClient(name, TimeSpan.FromSeconds(2)).SendAsync(new IpcRequest(IpcCommands.GetStatus), CancellationToken.None));

            await squatter.DisposeAsync();
            await victim.DisposeAsync();

            var response = await new SarimPipeClient(name, TimeSpan.FromSeconds(10))
                .SendAsync(new IpcRequest(IpcCommands.GetStatus), CancellationToken.None);
            Assert.True(response.Success);
        }
        finally
        {
            await squatter.DisposeAsync();
            await server.StopAsync(CancellationToken.None);
            server.Dispose();
        }
    }

    [Fact]
    public async Task Client_refuses_a_pipe_owned_by_an_untrusted_account()
    {
        // A standard user could squat the pipe name while the service is down; the UI must not talk to it.
        var client = new SarimPipeClient(_pipeName, TimeSpan.FromSeconds(5), isTrustedServerOwner: _ => false);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => client.SendAsync(new IpcRequest(IpcCommands.GetStatus), CancellationToken.None));
    }

    [Fact]
    public async Task Client_sees_the_account_that_created_the_pipe()
    {
        System.Security.Principal.SecurityIdentifier? seen = null;
        var client = new SarimPipeClient(_pipeName, TimeSpan.FromSeconds(5), isTrustedServerOwner: sid => { seen = sid; return true; });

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
        Assert.Equal(trusted, SarimPipeClient.IsServiceAccountOwner(new System.Security.Principal.SecurityIdentifier(sid)));

    private sealed class EchoHandler : IIpcRequestHandler
    {
        public IpcCaller? LastCaller { get; private set; }

        public Task<IpcResponse> HandleAsync(IpcRequest request, IpcCaller caller, CancellationToken cancellationToken)
        {
            LastCaller = caller;
            return Task.FromResult(IpcResponse.Ok(request.RequestId, request.Command));
        }
    }
}
