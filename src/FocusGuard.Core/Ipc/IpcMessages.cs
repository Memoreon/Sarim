using System.Text.Json;

namespace FocusGuard.Core.Ipc;

public sealed record IpcRequest(string Command, JsonElement? Payload = null)
{
    public Guid RequestId { get; init; } = Guid.NewGuid();

    public static IpcRequest Create<T>(string command, T payload) =>
        new(command, JsonSerializer.SerializeToElement(payload, IpcJson.Options));

    public T? GetPayload<T>() => Payload is { } p ? p.Deserialize<T>(IpcJson.Options) : default;
}

public sealed record IpcResponse(
    Guid RequestId,
    bool Success,
    string? ErrorCode = null,
    string? Error = null,
    JsonElement? Payload = null)
{
    public static IpcResponse Ok(Guid requestId) => new(requestId, true);

    public static IpcResponse Ok<T>(Guid requestId, T payload) =>
        new(requestId, true, Payload: JsonSerializer.SerializeToElement(payload, IpcJson.Options));

    public static IpcResponse Fail(Guid requestId, string errorCode, string error) =>
        new(requestId, false, errorCode, error);

    public T? GetPayload<T>() => Payload is { } p ? p.Deserialize<T>(IpcJson.Options) : default;
}
