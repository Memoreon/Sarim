using System.Text.Json;
using Sarim.Core.Ipc;

namespace Sarim.Core.Tests.Ipc;

/// <summary>
/// Diagnostics show the folder the running service really uses (a dev service runs on dev-data/), falling back
/// to %ProgramData%\Sarim only when the service can't be reached or is too old to say.
/// </summary>
public class ServiceStatusDataDirectoryTests
{
    private static ServiceStatus Status(string? dataDirectory) =>
        new("1.0", false, false, false, [], 0, DateTimeOffset.UnixEpoch, [], dataDirectory);

    [Fact]
    public void Reported_data_directory_is_shown() =>
        Assert.Equal(@"C:\src\Sarim\dev-data", Status(@"C:\src\Sarim\dev-data").DisplayDataDirectory());

    [Fact]
    public void Unreachable_service_falls_back_to_the_default_folder() =>
        Assert.Equal(SarimPaths.DataDirectory, ((ServiceStatus?)null).DisplayDataDirectory());

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Service_that_does_not_report_a_folder_falls_back_to_the_default(string? reported) =>
        Assert.Equal(SarimPaths.DataDirectory, Status(reported).DisplayDataDirectory());

    [Fact]
    public void Data_directory_travels_as_camel_case_json()
    {
        var json = JsonSerializer.Serialize(Status(@"D:\data"), IpcJson.Options);

        Assert.Contains("\"dataDirectory\":", json);
        Assert.Equal(@"D:\data", JsonSerializer.Deserialize<ServiceStatus>(json, IpcJson.Options)!.DataDirectory);
    }

    [Fact]
    public void Status_from_an_older_service_without_the_field_still_parses()
    {
        var json = JsonSerializer.Serialize(Status(null), IpcJson.Options).Replace(",\"dataDirectory\":null", "");
        Assert.DoesNotContain("dataDirectory", json);

        var status = JsonSerializer.Deserialize<ServiceStatus>(json, IpcJson.Options)!;

        Assert.Null(status.DataDirectory);
        Assert.Equal(SarimPaths.DataDirectory, status.DisplayDataDirectory());
    }
}
