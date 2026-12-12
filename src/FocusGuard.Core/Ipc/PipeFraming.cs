using System.Buffers.Binary;
using System.Text.Json;

namespace FocusGuard.Core.Ipc;

/// <summary>
/// Length-prefixed JSON framing for the named pipe: a 4-byte little-endian payload length
/// followed by UTF-8 JSON. Lengths above <see cref="MaxMessageBytes"/> are rejected before
/// any buffer is allocated.
/// </summary>
public static class PipeFraming
{
    public const int MaxMessageBytes = 1024 * 1024;

    public static async Task WriteAsync<T>(Stream stream, T message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(message, IpcJson.Options);
        if (payload.Length > MaxMessageBytes)
            throw new InvalidDataException($"IPC message of {payload.Length} bytes exceeds the {MaxMessageBytes}-byte limit.");

        var header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);

        await stream.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <returns>The message, or <c>null</c> if the stream ended cleanly before a new message.</returns>
    public static async Task<T?> ReadAsync<T>(Stream stream, CancellationToken cancellationToken) where T : class
    {
        var header = new byte[4];
        var read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken)
                               .ConfigureAwait(false);
        if (read == 0)
            return null;
        if (read < header.Length)
            throw new EndOfStreamException("IPC stream ended inside a message header.");

        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length <= 0 || length > MaxMessageBytes)
            throw new InvalidDataException($"Invalid IPC message length {length}.");

        var payload = new byte[length];
        await stream.ReadExactlyAsync(payload, cancellationToken).ConfigureAwait(false);

        return JsonSerializer.Deserialize<T>(payload, IpcJson.Options)
               ?? throw new InvalidDataException("IPC message deserialized to null.");
    }
}
