using System.Text.Json;
using System.Text.Json.Serialization;

namespace FocusGuard.Core.Ipc;

/// <summary>Shared JSON settings for the named pipe and the extension HTTP API.</summary>
public static class IpcJson
{
    public static JsonSerializerOptions Options { get; } = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        return options;
    }
}
