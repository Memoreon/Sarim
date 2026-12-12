using System.Buffers.Binary;
using FocusGuard.Core.Ipc;

namespace FocusGuard.Core.Tests.Ipc;

public class PipeFramingTests
{
    [Fact]
    public async Task Message_round_trips_through_stream()
    {
        using var stream = new MemoryStream();
        var request = IpcRequest.Create(IpcCommands.AddRule, new AddRuleRequest(3, Models.RuleType.Domain, "reddit.com"));

        await PipeFraming.WriteAsync(stream, request, CancellationToken.None);
        stream.Position = 0;
        var read = await PipeFraming.ReadAsync<IpcRequest>(stream, CancellationToken.None);

        Assert.NotNull(read);
        Assert.Equal(request.RequestId, read.RequestId);
        Assert.Equal(IpcCommands.AddRule, read.Command);
        Assert.Equal(new AddRuleRequest(3, Models.RuleType.Domain, "reddit.com"), read.GetPayload<AddRuleRequest>());
    }

    [Fact]
    public async Task Consecutive_messages_are_read_in_order()
    {
        using var stream = new MemoryStream();
        await PipeFraming.WriteAsync(stream, new IpcRequest(IpcCommands.GetStatus), CancellationToken.None);
        await PipeFraming.WriteAsync(stream, new IpcRequest(IpcCommands.GetBlockLists), CancellationToken.None);
        stream.Position = 0;

        var first = await PipeFraming.ReadAsync<IpcRequest>(stream, CancellationToken.None);
        var second = await PipeFraming.ReadAsync<IpcRequest>(stream, CancellationToken.None);
        var end = await PipeFraming.ReadAsync<IpcRequest>(stream, CancellationToken.None);

        Assert.Equal(IpcCommands.GetStatus, first!.Command);
        Assert.Equal(IpcCommands.GetBlockLists, second!.Command);
        Assert.Null(end);
    }

    [Fact]
    public async Task Empty_stream_returns_null()
    {
        using var stream = new MemoryStream();

        Assert.Null(await PipeFraming.ReadAsync<IpcRequest>(stream, CancellationToken.None));
    }

    [Fact]
    public async Task Truncated_header_throws()
    {
        using var stream = new MemoryStream([0x10, 0x00]);

        await Assert.ThrowsAsync<EndOfStreamException>(() => PipeFraming.ReadAsync<IpcRequest>(stream, CancellationToken.None));
    }

    [Fact]
    public async Task Oversized_declared_length_is_rejected_before_allocating()
    {
        var header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, PipeFraming.MaxMessageBytes + 1);
        using var stream = new MemoryStream(header);

        await Assert.ThrowsAsync<InvalidDataException>(() => PipeFraming.ReadAsync<IpcRequest>(stream, CancellationToken.None));
    }

    [Fact]
    public async Task Truncated_payload_throws()
    {
        var bytes = new byte[4 + 3];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, 50);
        using var stream = new MemoryStream(bytes);

        await Assert.ThrowsAsync<EndOfStreamException>(() => PipeFraming.ReadAsync<IpcRequest>(stream, CancellationToken.None));
    }
}
