using System.Net;
using Sarim.Core;
using Sarim.Core.Data;
using Sarim.Core.Http;
using Sarim.Service;
using Sarim.Service.Http;
using Sarim.Service.Infrastructure;
using Microsoft.Extensions.Hosting.WindowsServices;

var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = WindowsServiceHelpers.IsWindowsService() ? AppContext.BaseDirectory : null,
});

builder.Services.AddWindowsService(o => o.ServiceName = SarimConstants.ServiceName);

var options = builder.Configuration.GetSection(SarimServiceOptions.SectionName).Get<SarimServiceOptions>()
              ?? new SarimServiceOptions();

builder.WebHost.ConfigureKestrel(kestrel =>
{
    ExtensionApiEndpoints.ApplyHardenedLimits(kestrel);
    kestrel.Listen(IPAddress.Loopback, options.HttpPort); // never reachable from the network
});

builder.Services.AddSarimJson();
builder.Services.AddSarimService(options, builder.Environment.ContentRootPath);

var app = builder.Build();

// As LocalSystem, secure %ProgramData%\Sarim before anything is created in it (a standard user may have
// pre-created the folder, a junction, or planted files there before the first start).
var dataDirectory = ServiceSetup.ResolveDataDirectory(options, builder.Environment.ContentRootPath);
var tokenPath = Path.Combine(dataDirectory, "auth.token");
void HardenDataDirectory()
{
    if (!DataDirectorySecurity.ShouldHarden())
        return;
    try
    {
        DataDirectorySecurity.Harden(dataDirectory, [tokenPath], app.Logger);
    }
    catch (Exception ex)
    {
        app.Logger.LogCritical(ex, "Could not secure {Path}; run scripts/install-service.ps1 to repair its permissions.", dataDirectory);
#if !DEBUG
        // Fail closed: running as LocalSystem on a folder a standard user may still control (planted links, writable
        // database, DEV_BYPASS.flag) is worse than not starting. DEBUG builds keep going so development isn't blocked.
        throw new InvalidOperationException($"Refusing to start: {dataDirectory} could not be secured.", ex);
#endif
    }
}

HardenDataDirectory();
await app.Services.GetRequiredService<SarimDatabase>().InitializeAsync();
var authToken = app.Services.GetRequiredService<AuthTokenStore>(); // create auth.token before the extension needs it
HardenDataDirectory(); // again, so the new database and token files get their final ACLs (auth.token user-readable)

void PublishToken(string token)
{
    if (!options.PublishExtensionPolicy)
        return;
    try
    {
        app.Services.GetRequiredService<ExtensionPolicyPublisher>().Publish(token);
    }
    catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
    {
        app.Logger.LogWarning(ex, "Could not publish the extension token to browser policy; paste it into the extension popup instead.");
    }
}

PublishToken(authToken.Token);
authToken.TokenChanged += token =>
{
    app.Logger.LogInformation("auth.token was rotated; republishing it to the browser policy.");
    PublishToken(token);
};

app.MapExtensionApi();
await app.RunAsync();
