using System.Net;
using FocusGuard.Core;
using FocusGuard.Core.Data;
using FocusGuard.Core.Http;
using FocusGuard.Service;
using FocusGuard.Service.Http;
using Microsoft.Extensions.Hosting.WindowsServices;

var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = WindowsServiceHelpers.IsWindowsService() ? AppContext.BaseDirectory : null,
});

builder.Services.AddWindowsService(o => o.ServiceName = FocusGuardConstants.ServiceName);

var options = builder.Configuration.GetSection(FocusGuardServiceOptions.SectionName).Get<FocusGuardServiceOptions>()
              ?? new FocusGuardServiceOptions();

builder.WebHost.ConfigureKestrel(kestrel =>
{
    kestrel.AddServerHeader = false;
    kestrel.Limits.MaxRequestBodySize = 64 * 1024;
    kestrel.Listen(IPAddress.Loopback, options.HttpPort); // never reachable from the network
});

builder.Services.AddFocusGuardJson();
builder.Services.AddFocusGuardService(options, builder.Environment.ContentRootPath);

var app = builder.Build();

await app.Services.GetRequiredService<FocusGuardDatabase>().InitializeAsync();
var authToken = app.Services.GetRequiredService<AuthTokenStore>(); // create auth.token before the extension needs it
if (options.PublishExtensionPolicy)
{
    try
    {
        app.Services.GetRequiredService<ExtensionPolicyPublisher>().Publish(authToken.Token);
    }
    catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
    {
        app.Logger.LogWarning(ex, "Could not publish the extension token to browser policy; paste it into the extension popup instead.");
    }
}

app.MapExtensionApi();
await app.RunAsync();
