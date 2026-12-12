using System.Net;
using FocusGuard.Core;
using FocusGuard.Core.Data;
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
_ = app.Services.GetRequiredService<AuthTokenStore>(); // create auth.token before the extension needs it

app.MapExtensionApi();
await app.RunAsync();
